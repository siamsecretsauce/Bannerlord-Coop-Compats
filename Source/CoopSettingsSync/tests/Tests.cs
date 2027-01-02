// The server and a player's PC in one process, with the real settings classes of real mods, MCM's own file format, Useful Companions
// itself and Coop's own serializer. Only the connection, the campaign and MCM's list of mods are made up.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Autofac;
using Common;
using Common.Messaging;
using Common.Network;
using Common.Serialization;
using Coop.Core.Server.Connections.Messages;
using CoopSettingsSync;
using CoopSettingsSync.Net;
using GameInterface;
using LiteNetLib;
using MCM.Abstractions;
using MCM.Abstractions.Base;
using MCM.Implementation;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;

class Fake : DispatchProxy
{
    Func<MethodInfo, object[], object> _answer;

    protected override object Invoke(MethodInfo method, object[] arguments)
    {
        object result = _answer(method, arguments);
        return result == null && method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : result;
    }

    public static T Of<T>(Func<MethodInfo, object[], object> answer) where T : class
    {
        T fake = DispatchProxy.Create<T, Fake>();
        ((Fake)(object)fake)._answer = answer;
        return fake;
    }
}

/// <summary>Stands in for MCM's list of mods. Saving uses MCM's own format.</summary>
class Options : BaseSettingsProvider
{
    public readonly Dictionary<string, BaseSettings> Known = new();
    public readonly Dictionary<string, string> Files = new();
    static readonly JsonSettingsFormat Format = new(null);
    public static string Json(BaseSettings settings) => Format.SaveJson(settings);
    public override BaseSettings GetSettings(string id) => Known.TryGetValue(id, out var found) ? found : null;
    public override void SaveSettings(BaseSettings settings) => Files[settings.Id] = Json(settings);
    public override IEnumerable<SettingsDefinition> SettingsDefinitions => Known.Keys.Select(id => new SettingsDefinition(id));
    public override void ResetSettings(BaseSettings settings) { }
    public override void OverrideSettings(BaseSettings settings) { }
    public override IEnumerable<ISettingsPreset> GetPresets(string id) => Enumerable.Empty<ISettingsPreset>();
    public override IEnumerable<UnavailableSetting> GetUnavailableSettings() => Enumerable.Empty<UnavailableSetting>();
    public override IEnumerable<SettingSnapshot> SaveAvailableSnapshots() => Enumerable.Empty<SettingSnapshot>();
    public override IEnumerable<BaseSettings> LoadAvailableSnapshots(IEnumerable<SettingSnapshot> snapshots) => Enumerable.Empty<BaseSettings>();
}

static class Tests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static int _count, _failed;
    static double _seconds;
    static IContainer _session;
    static ICommonSerializer _serializer;
    static readonly Queue<byte[]> ToServer = new(), ToPlayer = new();
    static readonly List<string> Said = new();
    static readonly NetPeer Peer = (NetPeer)RuntimeHelpers.GetUninitializedObject(typeof(NetPeer));
    static Options _options;
    static string _folder;
    static BaseSettings _heal, _forge;
    static object _companions;

    static void Ok(bool good, string what)
    {
        _count++;
        if (!good) _failed++;
        Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what);
    }

    static void Part(string name, Action test)
    {
        Console.WriteLine(name);
        try { test(); }
        catch (Exception e) { _count++; _failed++; Console.WriteLine("  FAIL  stopped by " + e); }
    }

    static object Get(object target, string name)
    {
        for (Type type = target as Type ?? target.GetType(); type != null; type = type.BaseType)
        {
            object from = target is Type ? null : target;
            if (type.GetProperty(name, Any) is { } property) return property.GetValue(from);
            if (type.GetField(name, Any) is { } field) return field.GetValue(from);
        }
        throw new MissingMemberException(name);
    }

    static void Set(object target, string name, object value)
    {
        for (Type type = target as Type ?? target.GetType(); type != null; type = type.BaseType)
        {
            object from = target is Type ? null : target;
            if ((type.GetField(name, Any) ?? type.GetField("<" + name + ">k__BackingField", Any)) is { } field) { field.SetValue(from, value); return; }
            if (type.GetProperty(name, Any) is { CanWrite: true } property) { property.SetValue(from, value); return; }
        }
        throw new MissingMemberException(name);
    }

    static BaseSettings Settings(string dll, string type) => (BaseSettings)Activator.CreateInstance(Assembly.Load(dll).GetType(type, true), true);
    static object Companion(string key) => ((IDictionary)Get(_companions, "configMod"))[key].GetType().GetField("Item1").GetValue(((IDictionary)Get(_companions, "configMod"))[key]);
    static int Models => ((IList)Get(_companions, "ModelDelegates")).Count;
    static int Behaviors => ((IList)Get(_companions, "BehaviorDelegates")).Count;
    static void InWorld(bool yes)
    {
        if (!yes) { Set(typeof(Campaign), "Current", null); return; }
        var game = (Game)RuntimeHelpers.GetUninitializedObject(typeof(Game));
        var hero = (Hero)RuntimeHelpers.GetUninitializedObject(typeof(Hero));
        var character = (CharacterObject)RuntimeHelpers.GetUninitializedObject(typeof(CharacterObject));
        Set(character, "_heroObject", hero);
        Set(game, "PlayerTroop", character);
        Set(typeof(Game), "_current", game);
        Set(typeof(Campaign), "Current", RuntimeHelpers.GetUninitializedObject(typeof(Campaign)));
    }

    static void Connect()
    {
        _serializer = new ProtoBufSerializer(new SerializableTypeMapper());
        var network = Fake.Of<INetwork>((method, a) =>
        {
            object message = a == null ? null : a.LastOrDefault(x => x is IMessage);
            if (message != null) (message is CssAsk ? ToServer : ToPlayer).Enqueue(_serializer.Serialize(message));
            return null;
        });
        var builder = new ContainerBuilder();
        builder.RegisterInstance(network).As<INetwork>();
        builder.RegisterInstance(new SerializableTypeMapper()).As<ISerializableTypeMapper>();
        _session = builder.Build();
        ContainerProvider.SetContainer(_session);
    }

    static void Disconnect()
    {
        ContainerProvider.Clear();
        ToServer.Clear();
        ToPlayer.Clear();
    }

    /// <summary>Frames on both machines, and everything they send each other.</summary>
    static void Turn(int rounds = 4)
    {
        for (int i = 0; i < rounds; i++)
        {
            _seconds += 1;
            ModInformation.IsServer = false;
            Client.Tick();
            ModInformation.IsServer = true;
            while (ToServer.Count > 0) MessageBroker.Instance.Publish(Peer, (CssAsk)_serializer.Deserialize(ToServer.Dequeue()));
            ModInformation.IsServer = false;
            while (ToPlayer.Count > 0) MessageBroker.Instance.Publish(Peer, (CssSettings)_serializer.Deserialize(ToPlayer.Dequeue()));
        }
    }

    static void HostFile(string path, string text)
    {
        string file = Path.Combine(_folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, text);
    }

    static void HostLooks()
    {
        ModInformation.IsServer = true;
        Server.Look();
        ModInformation.IsServer = false;
    }

    public static int Run()
    {
        string home = Path.Combine(Path.GetTempPath(), "css-" + Guid.NewGuid().ToString("N"));
        _folder = Path.Combine(home, "Settings");
        Directory.CreateDirectory(_folder);
        Environment.SetEnvironmentVariable("HOME", home);
        Directory.CreateDirectory(Path.Combine(home, "Documents"));
        typeof(GameThread).GetMethod("Initialize", Any)?.Invoke(GameThread.Instance, null);
        Set(GameThread.Instance, "m_GameLoopThreadId", Environment.CurrentManagedThreadId);
        InformationManager.DisplayMessageInternal += m => Said.Add(m.Information);
        try
        {
            Part("Files", Files);
            Part("Setup", Setup);
            Part("The server itself", ServerItself);
            Part("Xorberax's file is shared with its compat module", Shared);
            Part("personal settings", Own);
            Part("Joining", Joining);
            Part("While the world loads", Loading);
            Part("In the world", World);
            Part("The host changes a file", Changes);
            Part("Leaving", Leaving);
            Part("Joining again, late answer", Again);
            Part("Odd files and values", Odd);
        }
        finally { try { Directory.Delete(home, true); } catch { } }
        Console.WriteLine(_count - _failed + " of " + _count + " passed");
        return _failed;
    }

    static void Files()
    {
        var log = new List<string>();
        var values = Json.Read("\uFEFF{ \"a\": true, \"b\" : -1.5e2, \"c\": \"x \\\"y\\\" \\u00e9\\n\", \"d\": null, \"e\": { \"f\": [1, \"}\"] }, \"g\": 3 }").ToDictionary(v => v.Key, v => v.Value);
        Ok(values.Count == 4 && values["a"] == "true" && values["b"] == "-1.5e2" && values["c"] == "x \"y\" é\n" && values["g"] == "3", "JSON is read, nested parts are skipped");
        Ok(Json.Read("{}").Count == 0, "an empty file is fine");
        HostFile("Global/Broken/Broken.json", "{ \"a\": tru");
        HostFile("notes.txt", "hello");
        HostFile("Global/Fine/Fine.json", "{ \"a\": 1 }");
        var groups = SettingsFiles.Read(_folder, log.Add);
        Ok(groups.Count == 1 && groups[0].Id == "Fine" && log.Any(l => l.StartsWith("ERROR") && l.Contains("Broken")), "a broken file is reported and the others still count");
        foreach (string file in Directory.GetFiles(_folder, "*", SearchOption.AllDirectories)) File.Delete(file);
    }

    static void Setup()
    {
        // MCM's own search for a class's settings.
        object discoverer = Activator.CreateInstance(typeof(JsonSettingsFormat).Assembly.GetType("MCM.Implementation.AttributeSettingsPropertyDiscoverer", true), true);
        Set(typeof(BUTR.DependencyInjection.GenericServiceProvider), "GlobalServiceProvider", Fake.Of<BUTR.DependencyInjection.IGenericServiceProvider>((method, x) =>
        {
            if (method.Name != "GetService") return null;
            Type wanted = method.GetGenericArguments()[0];
            if (wanted.IsInstanceOfType(discoverer)) return discoverer;
            if (!wanted.IsGenericType || wanted.GetGenericTypeDefinition() != typeof(IEnumerable<>) || !wanted.GetGenericArguments()[0].IsInstanceOfType(discoverer)) return null;
            Array list = Array.CreateInstance(wanted.GetGenericArguments()[0], 1);
            list.SetValue(discoverer, 0);
            return list;
        }));
        _options = new Options();
        typeof(BaseSettingsProvider).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { _options });
        _heal = Settings("HealthOnKill", "HealthOnKill.HoKSettings");
        _forge = Settings("ForgeMaster", "ForgeMaster.McmSettings");
        _options.Known[_heal.Id] = _heal;
        _options.Known[_forge.Id] = _forge;

        // What the host chose, written by MCM's own format.
        BaseSettings heal = Settings("HealthOnKill", "HealthOnKill.HoKSettings"), forge = Settings("ForgeMaster", "ForgeMaster.McmSettings");
        Set(heal, "playerHealing", 7); Set(heal, "playerLifeLeechPercent", 0.3f); Set(heal, "healHorsesToo", false);
        Set(forge, "XpSmeltMultiplier", 2.5f); Set(Get(forge, "QualityMode"), "SelectedIndex", 2);
        HostFile("Global/HoK/" + heal.Id + ".json", Options.Json(heal));
        HostFile("ModSettings/Global/ForgeMaster/" + forge.Id + ".json", Options.Json(forge));
        HostFile("UsefulCompanions/config.xml", "<?xml version=\"1.0\" encoding=\"utf-8\"?><properties><UC_party_size_model value=\"False\">x (True / False)</UC_party_size_model><UC_clan_tier_model value=\"True\">x</UC_clan_tier_model><wanderers_min_spawn value=\"55\">x</wanderers_min_spawn></properties>");

        // What this player chose.
        Set(_heal, "playerHealing", 99); Set(_heal, "playerLifeLeechPercent", 0.123f);

        TaleWorlds.Library.Common.PlatformFileHelper = new PlatformFileHelperPC("BannerlordTest");
        _companions = Activator.CreateInstance(Assembly.Load("UsefulCompanions").GetType("UsefulCompanions.UsefulCompanions", true));
        _companions.GetType().GetMethod("OnSubModuleLoad", Any).Invoke(_companions, null);
        Ok(Models == 5 && Behaviors == 6, "Useful Companions has started with its defaults (" + Models + " models, " + Behaviors + " behaviours)");

        Server.Folder = _folder;
        ModInformation.IsServer = true;
        Server.Start();
        Client.Start();
        Client.Seconds = () => _seconds;
        ModInformation.IsServer = false;
        var mapper = new SerializableTypeMapper();
        Ok(mapper.TryGetId(typeof(CssAsk), out _) && mapper.TryGetId(typeof(CssSettings), out _), "Coop finds the messages by itself");
        Turn();
        Ok((int)Get(_heal, "playerHealing") == 99, "nothing happens without a session");
    }

    /// <summary>Banks and so on come from Xorberax Coop Compat, battles from here, the camera from nobody.</summary>
    static void Shared()
    {
        string file = "Global/XorberaxLegacy/XorberaxLegacy.json";
        HostFile(file, "{ \"PaymentLimit\": 400, \"EnableDeadlyCombatMod\": true, \"DamageRetainedPerCut\": 0.8, \"ThirdPersonFieldOfView\": 70, \"EnableShoulderCameraMod\": true, \"OnFootPositionXOffset\": 0.35 }");
        HostLooks();
        Func<string> sent = () => string.Join(",", ((CssSettings)typeof(Server).GetField("_now", Any).GetValue(null)).Groups.Where(g => g.Id == "XorberaxLegacy").SelectMany(g => g.Keys).OrderBy(k => k));
        Ok(sent() == "DamageRetainedPerCut,EnableDeadlyCombatMod,PaymentLimit", "without that module every rule in the file is sent, but no camera: " + sent());
        System.Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("XorberaxCoopCompat.Core"), System.Reflection.Emit.AssemblyBuilderAccess.Run);
        HostFile(file, "{ \"PaymentLimit\": 401, \"EnableDeadlyCombatMod\": true, \"DamageRetainedPerCut\": 0.8, \"ThirdPersonFieldOfView\": 70, \"EnableShoulderCameraMod\": true, \"OnFootPositionXOffset\": 0.35 }");
        HostLooks();
        Ok(sent() == "DamageRetainedPerCut,EnableDeadlyCombatMod", "with it only the battle settings: " + sent());
        string all = System.IO.File.ReadAllText(Environment.GetEnvironmentVariable("XORBERAX_JSON") ?? Path.Combine(_folder, file));
        HostFile(file, all + " ");
        HostLooks();
        Ok(!sent().Contains("Camera") && !sent().Contains("MaxBankBalance") && sent().Contains("DeadlyCombat"), "a whole file: " + sent().Split(',').Length + " settings");
        File.Delete(Path.Combine(_folder, file));
        HostLooks();
    }

    /// <summary>Cameras, messages and effects stay each player's own. The host can change the list.</summary>
    static void Own()
    {
        Func<string, string> sent = id => string.Join(",", ((CssSettings)typeof(Server).GetField("_now", Any).GetValue(null)).Groups.Where(g => g.Id == id).SelectMany(g => g.Keys).OrderBy(k => k));
        string list = Path.Combine(_folder, "PersonalSettings.txt");
        Ok(File.Exists(list) && File.ReadAllText(list).Replace("\r", "") == Personal.Standard.Replace("\r", ""), "a missing list is written down for the host");
        HostFile("DeliriumBL_v1.json", "{ \"LogOn\": true, \"CameraFall\": true, \"KickForce\": 2.0, \"MaxBodies\": 32 }");
        HostFile("AIKickNBash.json", "{ \"EnableDebugLog\": true }");
        HostLooks();
        Ok(sent("DeliriumBL_v1") == "KickForce", "names and stars: only the rule is left (" + sent("DeliriumBL_v1") + ")");
        Ok(sent("AIKickNBash") == "", "a file with nothing but personal settings isn't sent");
        File.WriteAllText(list, "Everything: is a rule now.\nSome text: more\n deliriumbl_V1 : kick*\n");
        HostLooks();
        Ok(sent("DeliriumBL_v1") == "CameraFall,LogOn,MaxBodies" && sent("AIKickNBash") == "EnableDebugLog", "a changed list counts right away, without a restart");
        Func<string, string, bool> fits = (name, key) => Personal.Is(Personal.Parse("M: " + name), new CssGroup { Id = "M" }, key);
        Ok(fits("*Camera*", "EnableShoulderCameraMod") && fits("Camera*", "Camera") && !fits("Camera*", "MyCamera") && fits("a*b*c", "aXbYbc") && !fits("a*b*c", "aXbYb") && !fits("Distance", "MarkDistance") && fits("*", ""), "stars stand for any letters, and whole names only");
        foreach (string f in new[] { "DeliriumBL_v1.json", "AIKickNBash.json" }) File.Delete(Path.Combine(_folder, f));
        File.WriteAllText(list, Personal.Standard);
        HostLooks();
    }

    /// <summary>A server whose Mod Configuration Menu has loaded what was saved on that PC.</summary>
    static void ServerItself()
    {
        BaseSettings heal = Settings("HealthOnKill", "HealthOnKill.HoKSettings"), forge = Settings("ForgeMaster", "ForgeMaster.McmSettings");
        Set(heal, "playerHealing", 99); Set(heal, "playerLifeLeechPercent", 0.9f);
        _options.Known[heal.Id] = heal; _options.Known[forge.Id] = forge; _options.Files.Clear();
        Server.UseHere();
        Ok((int)Get(heal, "playerHealing") == 7 && (float)Get(heal, "playerLifeLeechPercent") == 0.3f && (float)Get(forge, "XpSmeltMultiplier") == 2.5f && (int)Get(Get(forge, "QualityMode"), "SelectedIndex") == 2,
            "a server uses the folder, not what was saved on its PC");
        Set(heal, "playerHealing", 99);
        Server.UseHere();
        Ok((int)Get(heal, "playerHealing") == 7, "also when a mod loads its settings again later");
        Ok(_options.Files.Count == 0, "the file saved on that PC is not changed");
        _options.Known[_heal.Id] = _heal; _options.Known[_forge.Id] = _forge;
    }

    static void Check(string when)
    {
        Ok((int)Get(_heal, "playerHealing") == 7 && (float)Get(_heal, "playerLifeLeechPercent") == 0.3f && !(bool)Get(_heal, "healHorsesToo"), "whole numbers, decimals and switches are the server's " + when);
        Ok((float)Get(_forge, "XpSmeltMultiplier") == 2.5f && (int)Get(Get(_forge, "QualityMode"), "SelectedIndex") == 2, "so are lists to choose from");
        Ok((ushort)Companion("wanderers_min_spawn") == 55 && !(bool)Companion("UC_party_size_model") && (bool)Companion("UC_clan_tier_model"), "and Useful Companions' settings");
    }

    static void Joining()
    {
        Connect();
        // The first message of a joining player, before any of this player's frames.
        ModInformation.IsServer = true;
        MessageBroker.Instance.Publish(Peer, (NetworkModuleVersionsValidate)RuntimeHelpers.GetUninitializedObject(typeof(NetworkModuleVersionsValidate)));
        ModInformation.IsServer = false;
        Ok(ToPlayer.Count == 1, "the server answers the first message of a joining player at once");
        MessageBroker.Instance.Publish(Peer, (CssSettings)_serializer.Deserialize(ToPlayer.Dequeue()));
        Check("before the world is loaded");
        Ok(Models == 5 && Behaviors == 6, "Useful Companions decided again what it adds, without a restart (" + Models + " models, " + Behaviors + " behaviours)");
        var added = ((IList)Get(_companions, "ModelDelegates")).Cast<Delegate>().SelectMany(d => d.Method.GetGenericArguments()).Select(t => t.Name).ToList();
        Ok(added.Contains("UCClanModel") && !added.Contains("UCPartySizeLimitModel"), "the clan limits are in and the party size is out");
        Turn();
        Check("after a few seconds");
    }

    static void Frames(int count)
    {
        ModInformation.IsServer = false;
        MethodInfo tick = typeof(Client).Assembly.GetType("CoopSettingsSync.Entry", true).GetMethod("Tick", Any);
        for (int i = 0; i < count; i++) { _seconds += 0.3; tick.Invoke(null, null); }
        ToServer.Clear();
    }

    /// <summary>There is a campaign already, but Coop hasn't given the player a character yet. The game throws for Hero.MainHero then.</summary>
    static void Loading()
    {
        Set(typeof(Game), "_current", RuntimeHelpers.GetUninitializedObject(typeof(Game)));
        Set(typeof(Campaign), "Current", RuntimeHelpers.GetUninitializedObject(typeof(Campaign)));
        bool throws = false;
        try { _ = Hero.MainHero; } catch (NullReferenceException) { throws = true; }
        Ok(throws, "the game throws when it is asked for the player's character now");
        Set(_heal, "playerHealing", 50);
        Frames(20);
        Ok((int)Get(_heal, "playerHealing") == 7, "the settings are kept during loading too");
        Frames(200);
        InWorld(true);
        Frames(20);
        Set(_heal, "playerHealing", 50);
        Frames(20);
        Ok((int)Get(_heal, "playerHealing") == 7, "a minute of loading later, in the world, a change is still undone");

        // Whatever else may go wrong: the module must come back.
        IContainer session = _session;
        var broken = new ContainerBuilder();
        broken.Register<INetwork>(c => throw new InvalidOperationException("made to fail")).As<INetwork>();
        ContainerProvider.SetContainer(broken.Build());
        Frames(300);
        ContainerProvider.SetContainer(session);
        System.Threading.Thread.Sleep(5200);
        Frames(60);
        Ok((int)Get(_heal, "playerHealing") == 7, "after a hundred errors it goes on by itself");
        InWorld(false);
        typeof(Client).GetField("_told", Any).SetValue(null, false);
    }

    static void World()
    {
        Said.Clear();
        InWorld(true);
        Turn();
        Ok(Said.Count == 1 && Said[0].Contains("Heal on Kill"), "the player is told once whose settings come from the server");
        Said.Clear();
        Set(_heal, "playerHealing", 50);
        Turn();
        Ok((int)Get(_heal, "playerHealing") == 7 && Said.Count == 1 && Said[0].Contains("undone"), "a change by the player is undone, with a message");
        ToServer.Clear();
        Turn(20);
        Ok(ToServer.Count == 0 && ToPlayer.Count == 0, "then nothing more is sent");
    }

    static void Changes()
    {
        Said.Clear();
        HostFile("Global/HoK/" + _heal.Id + ".json", "{ \"playerHealing\": 11 }");
        HostLooks();
        ModInformation.IsServer = true;
        ContainerProvider.TryResolve<INetwork>(out var network);
        typeof(Server).GetField("_nextLook", Any).SetValue(null, 0.0);
        HostFile("Global/HoK/" + _heal.Id + ".json", "{ \"playerHealing\": 12 }   ");
        Server.Tick();
        ModInformation.IsServer = false;
        Ok(ToPlayer.Count == 1, "a saved file is sent to everyone");
        Turn();
        Ok((int)Get(_heal, "playerHealing") == 12, "the new value counts right away");
        Ok((float)Get(_heal, "playerLifeLeechPercent") == 0.123f, "a setting no longer in the file is the player's own again");
        Ok((float)Get(_forge, "XpSmeltMultiplier") == 2.5f, "the other files still count");
        File.Delete(Path.Combine(_folder, "ModSettings/Global/ForgeMaster/" + _forge.Id + ".json"));
        typeof(Server).GetField("_nextLook", Any).SetValue(null, 0.0);
        ModInformation.IsServer = true;
        Server.Tick();
        ModInformation.IsServer = false;
        Turn();
        Ok((float)Get(_forge, "XpSmeltMultiplier") == 1f && (int)Get(Get(_forge, "QualityMode"), "SelectedIndex") == 0, "a mod whose file was removed is the player's own again");
    }

    static void Leaving()
    {
        // The player saved the options screen during the session, so their file now holds the server's value.
        _options.SaveSettings(_heal);
        Disconnect();
        Turn(1);
        Ok((int)Get(_heal, "playerHealing") == 99 && (float)Get(_heal, "playerLifeLeechPercent") == 0.123f, "the player's own values are back, exactly");
        Ok(_options.Files[_heal.Id].Contains("\"playerHealing\": 99"), "also in their file");
        string config = File.ReadAllText(Directory.GetFiles(Environment.GetEnvironmentVariable("HOME"), "config.xml", SearchOption.AllDirectories).Single(f => !f.StartsWith(_folder)));
        Ok((ushort)Companion("wanderers_min_spawn") == 30 && config.Contains("wanderers_min_spawn value=\"30\""), "Useful Companions' too, in the game and in its file");
        InWorld(false);
        Turn(2);
        var added = ((IList)Get(_companions, "ModelDelegates")).Cast<Delegate>().SelectMany(d => d.Method.GetGenericArguments()).Select(t => t.Name).ToList();
        Ok(added.Contains("UCPartySizeLimitModel") && !added.Contains("UCClanModel"), "once the world is closed it adds the player's own choice again");
        Turn(5);
        Ok((int)Get(_heal, "playerHealing") == 99, "and it stays that way");
        ModInformation.IsServer = false;
        Client.Apply(new CssSettings { Protocol = 1, Stamp = "late", Groups = new List<CssGroup> { new() { Kind = "mcm", Id = _heal.Id, Keys = new() { "playerHealing" }, Values = new() { "1" } } } });
        Ok((int)Get(_heal, "playerHealing") == 99, "an answer that comes too late is ignored");
    }

    static void Again()
    {
        Connect();
        InWorld(true);
        Turn();
        Ok((int)Get(_heal, "playerHealing") == 12, "without the early answer, the player's side asks and gets them");
        Turn(3);
        Ok(Said.Any(s => s.Contains("leave and join again")), "Useful Companions then asks the player to join again");
        Disconnect();
        InWorld(false);
        Turn(3);
    }

    static void Odd()
    {
        HostFile("Global/HoK/" + _heal.Id + ".json", "{ \"playerHealing\": \"many\", \"noSuchSetting\": 1, \"healHorsesToo\": false, \"enemyAIHeroHealing\": 3.0 }");
        HostFile("Global/Nobody/NobodyHasThis.json", "{ \"x\": 1 }");
        HostFile("Global/F/" + _forge.Id + ".json", "{ \"QualityMode\": 77, \"XpOrderMultiplier\": 3 }");
        HostLooks();
        Connect();
        Turn();
        Ok((int)Get(_heal, "playerHealing") == 99 && !(bool)Get(_heal, "healHorsesToo") && (int)Get(_heal, "enemyAIHeroHealing") == 3, "a wrong value is left out and the rest still counts");
        Ok((int)Get(Get(_forge, "QualityMode"), "SelectedIndex") == 0 && (float)Get(_forge, "XpOrderMultiplier") == 3f, "a choice that doesn't exist is left out");
        Client.Apply(new CssSettings { Protocol = 2, Stamp = "new", Groups = null });
        Ok(!(bool)Get(_heal, "healHorsesToo"), "another version of this module changes nothing");
        ModInformation.IsServer = false;
        Client.End();
        Ok((bool)Get(_heal, "healHorsesToo") && (float)Get(_forge, "XpOrderMultiplier") == 1f, "closing the game also puts everything back");
    }
}
