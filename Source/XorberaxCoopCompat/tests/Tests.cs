using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Common;
using Common.Messaging;
using Common.Serialization;
using Autofac;
using GameInterface.Policies;
using GameInterface.Services.Clans.Handlers;
using GameInterface.Services.Heroes.HeirSelection.Messages;
using GameInterface.Services.ObjectManager;
using GameInterface.Services.Players.Data;
using HarmonyLib;
using LiteNetLib;
using MCM.Abstractions.Base;
using MCM.Abstractions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.SaveSystem;
using TaleWorlds.SaveSystem.Load;
using TaleWorlds.SaveSystem.Save;
using XorberaxCoopCompat;
using XorberaxCoopCompat.Net;
using static World;
using Ask = XorberaxCoopCompat.Net.Ask;
using Side = XorberaxCoopCompat.Server;

static class Tests
{
    static int _count, _failed;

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
        catch (Exception e) { _count++; _failed++; Console.WriteLine("  FAIL  stopped by " + (e is TargetInvocationException ? e.InnerException : e)); }
    }

    static Assembly _mod;
    static object _settings, _bank, _scholars, _training, _work;
    static Kingdom _north, _south;
    static Settlement _danustica, _ortysia, _enemyTown, _village;
    static Hero _anna, _bert, _companion;
    static Player _annaPlayer, _bertPlayer;
    static NetPeer _annaPeer, _bertPeer, _serverPeer;
    static double _seconds;
    static int _number;

    static object Mod(object target, string method, params object[] a) => target.GetType().GetMethod(method, Any).Invoke(target, a);
    static bool Coop(string type) { new Harmony("coop").CreateClassProcessor(typeof(GameInterface.ContainerProvider).Assembly.GetType("GameInterface.Services." + type, true)).Patch(); return true; }
    static Account Acc(Hero hero, Settlement town) => Side.Ledger.Find(hero.StringId, town.StringId);
    static long Worth(Hero hero) => hero.Gold + Side.Ledger.Accounts.Where(a => a.Hero == hero.StringId).Sum(a => a.Balance);

    /// <summary>Time for the player's side: frames, requests to the server, answers back.</summary>
    static void Turn(int rounds = 3)
    {
        for (int i = 0; i < rounds; i++)
        {
            _seconds += 1;
            On(Pc);
            Client.Tick();
            Deliver(Pc, Host, _annaPeer);
            Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        }
        On(Pc);
    }

    /// <summary>What a changed or cheating client can send: any request, straight to the server.</summary>
    static XcReply Raw(NetPeer from, XcRequest request)
    {
        if (request.Protocol == 0) request.Protocol = 1;
        if (request.Number == 0) request.Number = ++_number + 1000;
        var serializer = Pc.Container.Resolve<ICommonSerializer>();
        On(Host);
        Host.Outbox.Clear();
        MessageBroker.Instance.Publish(from, (XcRequest)serializer.Deserialize(serializer.Serialize(request)));
        XcReply reply = null;
        foreach (var (to, data) in Host.Outbox) if (to == from) reply = (XcReply)serializer.Deserialize(data);
        Host.Outbox.Clear();
        On(Pc);
        return reply;
    }

    static XcRequest For(Hero hero, int kind, Settlement town, int amount = 0) =>
        new XcRequest { Session = hero == _anna ? 0 : 77, Kind = kind, Town = town?.StringId, Amount = amount, Revision = town == null ? 0 : Acc(hero, town)?.Revision ?? 0 };

    /// <summary>After direct requests the player's side is behind. In the game it can't miss an answer without losing the connection.</summary>
    static void Refresh()
    {
        World.Set(typeof(Client), "_state", null);
        World.Set(typeof(Client), "_nextHello", 0.0);
        Turn();
    }

    static void NextDay(double days = 1)
    {
        for (; days > 0; days--)
        {
            Pass(24);
            On(Host);
            Side.Day();
        }
        Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        On(Pc);
    }

    static void SharedFolder(string module)
    {
        string shared = Path.Combine(Path.GetDirectoryName(module), "CoopSettingsSync"), folder = Path.Combine(shared, "Settings", "Global", "XorberaxLegacy");
        Ok(Rules.ReadForServer().Int("LoanTerm") == 5, "without Coop Settings Sync the module's own file counts");
        Directory.CreateDirectory(folder);
        try
        {
            Ok(Rules.ReadForServer().Int("LoanTerm") == 5, "also when its folder has no such file");
            File.WriteAllText(Path.Combine(folder, "XorberaxLegacy.json"), "{ \"LoanTerm\": 9 }");
            Ok(Rules.ReadForServer().Int("LoanTerm") == 9, "a file in the folder of Coop Settings Sync comes first");
        }
        finally { Directory.Delete(shared, true); }
    }

    // ---- battles: the game's own Mission.RegisterBlow, Coop's own patch on Agent.RegisterBlow and the mod's own mission logic ----

    static class Soldiers
    {
        internal static readonly Dictionary<TaleWorlds.MountAndBlade.Agent, AgentControllerType> Who = new();
        internal static readonly List<TaleWorlds.MountAndBlade.Agent> KilledByMod = new(), HitHere = new();
        public static bool Controller(TaleWorlds.MountAndBlade.Agent __instance, ref AgentControllerType __result) { Who.TryGetValue(__instance, out __result); return false; }
        public static bool Human(ref bool __result) { __result = true; return false; }
        public static bool Nobody(ref TaleWorlds.MountAndBlade.Agent __result) { __result = null; return false; }
        public static bool Die(TaleWorlds.MountAndBlade.Agent __instance) { KilledByMod.Add(__instance); return false; }
        public static bool Hit(TaleWorlds.MountAndBlade.Agent __instance) { HitHere.Add(__instance); return false; }
        public static bool Nothing() => false;
    }

    static void Battle()
    {
        var mission = typeof(TaleWorlds.MountAndBlade.Mission);
        var agent = typeof(TaleWorlds.MountAndBlade.Agent);
        var stage = new Harmony("stage");
        HarmonyMethod Mine(string name) => new(typeof(Soldiers), name);
        // The engine's list of animations.
        stage.Patch(AccessTools.Method(AccessTools.TypeByName("TaleWorlds.MountAndBlade.MBAnimation"), "GetActionCodeWithName"), Mine("Nothing"));
        stage.Patch(AccessTools.PropertyGetter(agent, "Controller"), Mine("Controller"));
        stage.Patch(AccessTools.PropertyGetter(agent, "IsHuman"), Mine("Human"));
        stage.Patch(AccessTools.PropertyGetter(agent, "RiderAgent"), Mine("Nobody"));
        stage.Patch(AccessTools.Method(agent, "Die"), Mine("Die"));
        stage.Patch(AccessTools.Method(mission, "PrintAttackCollisionResults"), Mine("Nothing"));
        stage.Patch(AccessTools.Method(mission, "FindAgentWithIndex"), Mine("Nobody"));
        var intercept = AccessTools.TypeByName("GameInterface.Services.MapEvents.Patches.BattleBlowInterceptPatch");
        stage.Patch(AccessTools.Method(intercept, "PlaySuppressedHitSound"), Mine("Nothing"));
        stage.Patch(AccessTools.Method(agent, "RegisterBlow"), Mine("Hit"));
        stage.CreateClassProcessor(intercept).Patch();
        // Coop's patch decides first, as its own prefix would in the game.
        stage.Unpatch(AccessTools.Method(agent, "RegisterBlow"), AccessTools.Method(typeof(Soldiers), "Hit"));
        stage.Patch(AccessTools.Method(agent, "RegisterBlow"), new HarmonyMethod(typeof(Soldiers), "Hit") { priority = Priority.Last });

        object Blank(Type type) => System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        var here = (TaleWorlds.MountAndBlade.Mission)Blank(mission);
        AccessTools.GetDeclaredFields(mission).First(f => f.IsStatic && f.FieldType == mission).SetValue(null, here);
        var deadlyType = _mod.GetType("XorberaxLegacy.Logic.DeadlyCombatMissionLogic", true);
        var deadly = Activator.CreateInstance(deadlyType);
        var behaviours = Activator.CreateInstance(AccessTools.Property(mission, "MissionBehaviors").PropertyType);
        ((System.Collections.IList)behaviours).Add(deadly);
        World.Set(here, "MissionBehaviors", behaviours);
        World.Set(deadly, "<Mission>k__BackingField", here);
        object settings = deadlyType.GetField("_settings", AccessTools.all).GetValue(null);
        settings.GetType().GetProperty("EnableDeadlyCombatMod").SetValue(settings, true);
        settings.GetType().GetProperty("PercentageOfDamageRequiredToKillUnit").SetValue(settings, 0.75f);

        TaleWorlds.MountAndBlade.Agent Soldier(AgentControllerType who)
        {
            var made = (TaleWorlds.MountAndBlade.Agent)Blank(agent);
            World.Set(made, "HealthLimit", 100f);
            World.Set(made, "_health", 100f);
            Soldiers.Who[made] = who;
            return made;
        }
        var routed = new List<object>();
        Common.Messaging.MessageBroker.Instance.Subscribe<GameInterface.Services.MapEvents.Messages.BattlePuppetHit>(p => routed.Add(p.What));
        Ok(!Harmony.GetAllPatchedMethods().Any(m => m.DeclaringType == mission && Harmony.GetPatchInfo(m).Owners.Contains("coop.xorberaxcoopcompat")), "nothing that calls Agent.RegisterBlow is patched, so Coop keeps seeing every hit");
        void Strike(TaleWorlds.MountAndBlade.Agent victim, int damage, TaleWorlds.MountAndBlade.BoneBodyPartType part = TaleWorlds.MountAndBlade.BoneBodyPartType.Chest, int armour = 0)
        {
            Soldiers.KilledByMod.Clear(); Soldiers.HitHere.Clear(); routed.Clear();
            object data = default(TaleWorlds.MountAndBlade.AttackCollisionData);
            foreach (var (name, value) in new (string, object)[] { ("_isColliderAgent", true), ("VictimHitBodyPart", part) })
                (AccessTools.Field(data.GetType(), name) ?? AccessTools.Field(data.GetType(), "<" + name + ">k__BackingField")).SetValue(data, value);
            var blow = new TaleWorlds.MountAndBlade.Blow(7) { InflictedDamage = damage, AbsorbedByArmor = armour };
            AccessTools.Method(mission, "RegisterBlow").Invoke(here, new object[] { Soldier(AgentControllerType.AI), victim, null, blow, data, default(TaleWorlds.MountAndBlade.MissionWeapon), default(TaleWorlds.MountAndBlade.CombatLogData) }.Select((a, i) => i == 2 ? System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(AccessTools.Method(mission, "RegisterBlow").GetParameters()[2].ParameterType) : a).ToArray());
        }
        int Damage() => routed.Count == 0 ? 0 : ((TaleWorlds.MountAndBlade.Blow)World.Get(routed[0], "Blow")).InflictedDamage;
        var gate = typeof(GameInterface.Services.MapEvents.BattleSpawnGate);
        TaleWorlds.MountAndBlade.Agent mine = Soldier(AgentControllerType.AI), other = Soldier(AgentControllerType.None);

        GameInterface.Services.MapEvents.BattleSpawnGate.BeginBattle("battle");
        Strike(other, 80);
        Ok(Soldiers.KilledByMod.Count == 0 && Soldiers.HitHere.Count == 0, "another PC's soldier is never killed here");
        Ok(routed.Count == 1 && Damage() == 100, "the hit goes to his PC with enough damage to kill (" + Damage() + ")");
        Strike(other, 60);
        Ok(Damage() == 60, "a hit below the limit keeps its damage");
        Strike(other, 80, TaleWorlds.MountAndBlade.BoneBodyPartType.Legs);
        Ok(Damage() == 80, "so does one that isn't to the head, neck or body");
        Strike(other, 80, armour: 90);
        Ok(Damage() == 80, "and one that was mostly stopped by armour");
        Strike(other, 140);
        Ok(Damage() == 140, "a harder hit isn't made weaker");
        Strike(mine, 80);
        Ok(Soldiers.KilledByMod.SequenceEqual(new[] { mine }) && routed.Count == 0, "this PC's own soldiers still die at once, as in the mod");
        settings.GetType().GetProperty("EnableDeadlyCombatMod").SetValue(settings, false);
        Strike(other, 80);
        Ok(Damage() == 80, "nothing changes when Deadly Combat is off");
        settings.GetType().GetProperty("EnableDeadlyCombatMod").SetValue(settings, true);
        GameInterface.Services.MapEvents.BattleSpawnGate.EndBattle();
        Strike(other, 80);
        Ok(Soldiers.KilledByMod.Count == 1, "outside of a co-op battle the mod works as always");

        // Without the two patches: what happened before.
        GameInterface.Services.MapEvents.BattleSpawnGate.BeginBattle("battle");
        var ours = new Harmony("coop.xorberaxcoopcompat");
        ours.Unpatch(AccessTools.Method(agent, "RegisterBlow"), HarmonyPatchType.Prefix, "coop.xorberaxcoopcompat");
        ours.Unpatch(AccessTools.Method(deadlyType, "OnRegisterBlow"), HarmonyPatchType.Prefix, "coop.xorberaxcoopcompat");
        Strike(other, 80);
        Ok(Soldiers.KilledByMod.SequenceEqual(new[] { other }) && Damage() == 80, "(without the patch: dead here, 80 damage on his own PC, so he lives on there)");
        GameInterface.Services.MapEvents.BattleSpawnGate.EndBattle();

        // The camera and a killer who is dead already.
        var cameraType = _mod.GetType("XorberaxLegacy.Logic.ShoulderCameraMissionLogic", true);
        var camera = Activator.CreateInstance(cameraType);
        var onHit = AccessTools.Method(cameraType, "OnAgentHit");
        object[] hit = { mine, null, default(TaleWorlds.MountAndBlade.MissionWeapon), new TaleWorlds.MountAndBlade.Blow(-1), default(TaleWorlds.MountAndBlade.AttackCollisionData) };
        string error = null;
        try { onHit.Invoke(camera, hit); } catch (TargetInvocationException e) { error = e.InnerException.GetType().Name; }
        Ok(error == null, "a death without a killer doesn't stop the camera");
        ours.Unpatch(onHit, HarmonyPatchType.Prefix, "coop.xorberaxcoopcompat");
        try { onHit.Invoke(camera, hit); } catch (TargetInvocationException e) { error = e.InnerException.GetType().Name; }
        Ok(error == "NullReferenceException", "(without the patch: " + error + ")");
        stage.UnpatchAll("stage");
        AccessTools.GetDeclaredFields(mission).First(f => f.IsStatic && f.FieldType == mission).SetValue(null, null);
    }

    static void NextHour()
    {
        Pass(1);
        On(Host);
        Side.Hour();
        Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        On(Pc);
    }

    public static int Run()
    {
        string bin = Path.GetDirectoryName(typeof(SubModule).Assembly.Location), module = Path.GetDirectoryName(Path.GetDirectoryName(bin));
        Directory.CreateDirectory(Path.Combine(module, "Settings"));
        string json = Path.Combine(module, "Settings", "XorberaxLegacy.json");
        File.WriteAllText(json, "{ \"Banks\": { \"BankAccountOpeningCostBase\": 2000, \"MaxBankBalance\": 5000000 }, \"HoursInShift\": 4, \"LoanTerm\": 5, \"ScholarAppearanceProbability\": 1.0, \"ArenaInjuryProbability\": 0.5, \"PaymentLimit\": 1e1 }");
        try
        {
            Part("Setup", Setup);
            Part("Shared settings folder", () => SharedFolder(module));
            Part("Messages", Messages);
            Part("No answer from a server without the module", Silence);
            Part("Joining", Joining);
            Part("Bank, through the mod's own methods", BankWays);
            Part("Interest", InterestWays);
            Part("Loans", Loans);
            Part("Cheating", Cheating);
            Part("Repeated, lost and late messages", Delivery);
            Part("Two players at one bank", TwoPlayers);
            Part("Error in the middle of a payment", BrokenPayment);
            Part("Random sequences", Random);
            Part("Save and load", Saving);
            Part("Heirs, death and retirement", Heirs);
            Part("Scholars", ScholarWays);
            Part("Training", TrainingWays);
            Part("Scholars past midnight", LateScholars);
            Part("Honest work", WorkWays);
            Part("Nine years of interest", NineYears);
            Part("Battles", Battle);
            Part("Outside of co-op", SinglePlayer);
            Part("Missing parts", MissingParts);
        }
        finally { File.Delete(json); Directory.Delete(Path.Combine(module, "Settings")); File.Delete(Path.Combine(module, "XorberaxCoopCompat.log")); }
        Console.WriteLine($"{_count - _failed} of {_count} passed");
        return _failed == 0 ? 0 : 1;
    }

    static void Setup()
    {
        AccessTools.Method(typeof(GameThread), "Initialize")?.Invoke(GameThread.Instance, null);
        World.Set(GameThread.Instance, "m_GameLoopThreadId", Environment.CurrentManagedThreadId);
        Create();

        // Coop's own patches, from its shipped DLL.
        Coop("Actions.Patches.GiveGoldActionPatches");
        Coop("UI.Notifications.Patches.GiveGoldActionPatches");
        Coop("Clans.Patches.ClanRenownPatch");
        Coop("Crime.CrimeRatingGetterPatch");
        Coop("Crime.CrimeRatingSetterPatch");
        Coop("Crime.CrimeRatingActionPatch");
        Coop("TroopRosters.Patches.TroopRosterPatches");

        // The screen, and two effects that need far more of a campaign than there is here.
        var screen = new Harmony("screen");
        screen.Patch(AccessTools.Method(typeof(GameMenu), "SwitchToMenu"), new HarmonyMethod(typeof(Screen), "Switch"));
        screen.Patch(AccessTools.PropertyGetter(typeof(Campaign), "CurrentMenuContext"), new HarmonyMethod(typeof(Screen), "Context"));
        screen.Patch(AccessTools.Method(typeof(Hero), "AddSkillXp"), new HarmonyMethod(typeof(Screen), "Learn"));
        screen.Patch(AccessTools.Method(typeof(ChangeRelationAction), "ApplyRelationChangeBetweenHeroes"), new HarmonyMethod(typeof(Screen), "Relation"));
        screen.Patch(AccessTools.PropertyGetter(typeof(Hero), "IsWounded"), new HarmonyMethod(typeof(Screen), "Healthy"));
        screen.Patch(AccessTools.Method(typeof(TaleWorlds.CampaignSystem.GameComponents.DefaultCrimeModel), "GetEffectiveCrimeChange"), new HarmonyMethod(typeof(Screen), "CrimeSum"));
        foreach (Type faction in new[] { typeof(Clan), typeof(Kingdom) }) screen.Patch(AccessTools.Method(faction, "UpdateFactionsAtWarWith"), new HarmonyMethod(typeof(Screen), "Skip"));
        InformationManager.DisplayMessageInternal += m => Said.Add(m.Information);
        InformationManager.OnShowInquiry += (data, _, _) => Windows.Add(data.Text);

        _north = MakeKingdom("north");
        _south = MakeKingdom("south");
        _danustica = MakeTown("town_ES1", _north, 5000);
        _ortysia = MakeTown("town_EW2", _north, 3000);
        _enemyTown = MakeTown("town_S1", _south, 4000);
        _village = MakeTown("village_ES1_1", _north, 0, village: true);
        World.Set(_village.Village, "_bound", _danustica);
        _anna = MakeHero("Player1", MakeClan("Player1", null, 100), 100000);
        _bert = MakeHero("Player2", MakeClan("Player2", null, 50), 50000);
        _companion = MakeHero("companion_1", _anna.Clan, 0);
        MakeParty(_anna, _companion);
        MakeParty(_bert);
        Me = _anna;

        _mod = Assembly.LoadFrom(Path.Combine(Environment.GetEnvironmentVariable("XORBERAX_BIN"), "XorberaxLegacy.dll"));
        var provider = new TestSettings();
        typeof(BaseSettingsProvider).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { provider });
        _settings = Activator.CreateInstance(_mod.GetType("XorberaxLegacy.Settings.Settings"));
        provider.Add((BaseSettings)_settings);
        object Behaviour(string name) => Activator.CreateInstance(_mod.GetType("XorberaxLegacy.Logic." + name), true);
        _bank = Behaviour("BanksofCalradiaCampaignBehavior");
        _scholars = Behaviour("ScholarsofCalradiaCampaignBehavior");
        _training = Behaviour("TrainingFieldCampaignBehavior");
        _work = Behaviour("HonestWorkCampaignBehavior");
        var behaviours = new List<CampaignBehaviorBase> { (CampaignBehaviorBase)_bank, (CampaignBehaviorBase)_scholars, (CampaignBehaviorBase)_training, (CampaignBehaviorBase)_work };
        World.Set(Realm, "_campaignBehaviorManager", Fake.Of<ICampaignBehaviorManager>((m, a) => m.Name == "GetBehaviors" ? behaviours : null));

        Host = MakeMachine(true);
        Pc = MakeMachine(false);

        // The module's own start on a server. This copy of the DLL is in the server's folder.
        On(Host);
        var submodule = new SubModule();
        var starter = new CampaignGameStarter(null, null);
        typeof(SubModule).GetMethod("OnSubModuleLoad", Any).Invoke(submodule, null);
        typeof(SubModule).GetMethod("OnGameStart", Any).Invoke(submodule, new object[] { null, starter });
        Ok(starter.CampaignBehaviors.OfType<LedgerBehavior>().Count() == 1, "the server part starts and adds its ledger to the campaign");
        Ok(Side.Rules.Int("BankAccountOpeningCostBase") == 2000 && Side.Rules.Int("PaymentLimit") == 10 && Side.Rules.Int("RenownLossForUnpaidLoan") == 20, "settings come from the json file, and the mod's defaults otherwise");
        foreach (string name in Rules.Names)
        {
            PropertyInfo p = _settings.GetType().GetProperty(name);
            new Rules().TryGet(name, out double mine);
            if (p == null || Math.Abs(Convert.ToDouble(p.GetValue(_settings)) - mine) > 0.0001) Ok(false, "default of " + name);
        }
        Ok(true, "all " + Rules.Names.Count() + " setting names and defaults compared with the real mod's");

        On(Pc);
        typeof(Entry).GetMethod("InstallPlayerSide", Any).Invoke(null, null);
        int patched = Harmony.GetAllPatchedMethods().Count(m => m.DeclaringType.Assembly == _mod && Harmony.GetPatchInfo(m).Owners.Contains("coop.xorberaxcoopcompat"));
        var missing = (List<string>)World.Get(typeof(Entry).Assembly.GetType("XorberaxCoopCompat.Patches"), "Missing");
        Ok(missing.Count == 0, "every member of the real Xorberax's Legacy was found " + string.Join(", ", missing));
        Ok(patched > 50, patched + " of its methods and settings are patched");
        Ok(typeof(SubModule).Assembly.GetTypes().Length > 0 && typeof(Entry).Assembly.GetTypes().Length > 0, "all types of the module load");

        foreach (var (hero, id) in new[] { (_anna, "a"), (_bert, "b") })
        {
            var player = new Player(id, "Hero_" + hero.StringId, "MobileParty_party_" + hero.StringId, "Clan_" + hero.Clan.StringId, "");
            ModInformation.IsServer = true;
            Ok(Host.Players.AddPlayer(player), "Coop's player registry accepts " + hero.StringId);
            if (hero == _anna) _annaPlayer = player; else _bertPlayer = player;
        }
        _annaPeer = MakePeer(_annaPlayer);
        _bertPeer = MakePeer(_bertPlayer);
        _serverPeer = MakePeer(null);
        _keep = new ClanRenownHandler(MessageBroker.Instance, Host.Container.Resolve<IObjectManager>(), Host.Container.Resolve<Common.Network.INetwork>());
        Client.Seconds = () => _seconds;
    }

    static object _keep;

    static void Messages()
    {
        var mapper = new SerializableTypeMapper();
        Ok(mapper.TryGetId(typeof(XcRequest), out int a) && mapper.TryGetId(typeof(XcReply), out int b) && a != b && mapper.TryGetType(a, out Type t) && t == typeof(XcRequest), "Coop's type list finds both messages by itself: " + a + ", " + (mapper.TryGetId(typeof(XcReply), out b) ? b : 0));
        uint h = 2166136261;
        int Hash(string name) { h = 2166136261; foreach (char c in name) { h = (h ^ (byte)c) * 16777619; h = (h ^ (byte)(c >> 8)) * 16777619; } return (int)(h & 0x7FFFFFFF); }
        Ok(Hash(typeof(XcRequest).FullName) == a, "the number depends on the type's name only, so a server and a PC agree");
        // Names are read from the files, because not every Coop DLL can be loaded without the whole game.
        var names = new HashSet<string>();
        foreach (string dll in new[] { "Common", "GameInterface", "Coop.Core", "Coop", "Missions" })
        {
            Type[] types;
            try { types = Assembly.Load(dll).GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types; }
            foreach (Type type in types)
                if (type?.FullName != null) names.Add(type.FullName);
        }
        Ok(names.Count > 5000 && !names.Select(Hash).Any(x => x == a || x == b), "no clash with any of the " + names.Count + " types in Coop's DLLs, messages or not");
        Ok(!new[] { "CoodszCoopCompat.GarrisonRecruitmentOrder", "CoodszCoopCompat.GarrisonRecruitmentState" }.Select(Hash).Any(x => x == a || x == b), "no clash with the Improved Garrisons patch");
        var serializer = new ProtoBufSerializer(mapper);
        var request = new XcRequest { Protocol = 1, Session = long.MinValue, Number = 7, Kind = 3, Town = "town_ES1", Amount = int.MaxValue, Revision = 9, Lecture = "x:1:2", People = new List<string> { "a", "b" } };
        var back = (XcRequest)serializer.Deserialize(serializer.Serialize(request));
        Ok(back.Session == long.MinValue && back.Amount == int.MaxValue && back.People.SequenceEqual(request.People) && back.Lecture == "x:1:2" && back.Revision == 9, "a request survives Coop's serializer");
        var reply = new XcReply { Alert = "é", Accounts = new List<XcAccount> { new XcAccount { Town = "t", Open = true, Balance = 5, Interest = 1.5f, LoanDue = 1e14 } }, Lines = new List<string> { "l" }, WorkAgain = 3 };
        var back2 = (XcReply)serializer.Deserialize(serializer.Serialize(reply));
        Ok(back2.Alert == "é" && back2.Accounts[0].Interest == 1.5f && back2.Accounts[0].LoanDue == 1e14 && back2.WorkAgain == 3 && back2.Lines[0] == "l", "an answer does too");
    }

    static (bool, string) Door(Settlement town) { var r = (ValueTuple<bool, string>)Mod(_bank, "CanPlayerAccessBankAtSettlement", town); return (r.Item1, r.Item2); }

    static void Silence()
    {
        Place(_anna, _danustica);
        int gold = _anna.Gold;
        On(Pc);
        Ok(!Door(_danustica).Item1, "closed while nothing is known: " + Door(_danustica).Item2);
        // Joining: there is a campaign already, but no character yet. The game throws for Hero.MainHero then.
        object character = Game.Current.PlayerTroop;
        World.Set(Game.Current, "PlayerTroop", null);
        int thrown = 0;
        for (int i = 0; i < 100; i++) { _seconds += 1; try { Client.Tick(); } catch (NullReferenceException) { thrown++; } }
        World.Set(Game.Current, "PlayerTroop", character);
        Ok(Client.Broken == null && thrown == 0 && Pc.Outbox.Count == 0, "a slow join without a character yet breaks nothing");
        for (int i = 0; i < 30; i++) { _seconds += 1; Client.Tick(); Pc.Outbox.Clear(); }
        Ok(!Door(_danustica).Item1 && Door(_danustica).Item2.Contains("needs"), "then says why: " + Door(_danustica).Item2);
        Mod(_bank, "TryOpenBankAccountAtSettlement", _danustica);
        Mod(_bank, "Deposit", 500, _danustica);
        Mod(_bank, "TakeOutLoan", 500, _danustica);
        Ok(_anna.Gold == gold && Pc.Outbox.Count == 0, "the mod's own money methods do nothing and send nothing");
        var entry = Mod(_bank, "GetBankDataAtSettlement", _danustica);
        Ok(!(bool)entry.GetType().GetProperty("HasAccount").GetValue(entry) && entry.GetType().GetProperty("Banker").GetValue(entry) == null, "no account is made up, and no banker hero is created");
    }

    static void Joining()
    {
        Menu = "town";
        _seconds += 60;
        Turn();
        Ok(Client.Blocked("EnableBanksofCalradiaMod") == null && Door(_danustica).Item1, "the bank opens once the server has answered");
        Ok((int)_settings.GetType().GetProperty("MaxBankBalance").GetValue(_settings) == 5000000 && (int)_mod.GetType("XorberaxLegacy.Settings.ISettings").GetProperty("LoanTerm").GetValue(_settings) == 5, "the mod now shows the server's settings");
    }

    static void BankWays()
    {
        Menu = "bank_account";
        int gold = _anna.Gold;
        int cost = (int)Mod(_bank, "GetBankAccountOpeningCostAtSettlement", _danustica);
        Mod(_bank, "TryOpenBankAccountAtSettlement", _danustica);
        Ok(_anna.Gold == gold && Acc(_anna, _danustica) == null, "a click alone changes nothing");
        Mod(_bank, "TryOpenBankAccountAtSettlement", _danustica);
        Turn(1);
        Ok(Acc(_anna, _danustica).Open && _anna.Gold == gold - cost && cost == 2005, "the server opens the account for the shown price of " + cost + ", once for two clicks");
        Ok(_danustica.Town.Gold == cost, "the town gets the price");
        Ok(Said.Last().StartsWith("You opened"), "message: " + Said.Last());

        Mod(_bank, "Deposit", 30000, _danustica);
        Turn(1);
        Ok(_anna.Gold == gold - cost - 30000 && Acc(_anna, _danustica).Balance == 30000, "deposit: gold goes down and the balance up by the same number");
        Ok((int)Mod(_bank, "GetBalanceAtSettlement", _danustica) == 30000, "the mod's menu shows the server's balance");
        Mod(_bank, "Withdraw", 12345, _danustica);
        Turn(1);
        Ok(Acc(_anna, _danustica).Balance == 17655 && _anna.Gold == gold - cost - 17655, "withdrawal");

        Place(_anna, _ortysia);
        Mod(_bank, "TryOpenBankAccountAtSettlement", _ortysia);
        Turn(1);
        int before = _anna.Gold;
        Mod(_bank, "Deposit", 1000, _ortysia);
        Turn(1);
        Ok(Acc(_anna, _ortysia).Balance == 1000 && Acc(_anna, _danustica).Balance == 17655, "every town has its own account");
        Ok(((IList)Mod(_bank, "BuildBankAccountInquiryElements")).Count == 2, "the mod's list of accounts shows both");
        Mod(_bank, "CloseBankAccountAtSettlement", _ortysia);
        Turn(1);
        Ok(Acc(_anna, _ortysia) == null && _anna.Gold == before, "closing pays the balance back and removes the account");
        Place(_anna, _danustica);
    }

    static void InterestWays()
    {
        Account account = Acc(_anna, _danustica);
        int gold = _anna.Gold;
        double rate = account.Interest;
        NextDay(6);
        Ok(account.Balance == 17655, "nothing before the week is over");
        NextDay(2);
        long expected = 17655 + (long)rate;
        Ok(account.Balance == expected && rate == Math.Round(5000 * 0.0875), "then once the fixed interest of " + rate);
        Ok(account.Interest == Math.Round((expected + 5000) * 0.0875), "and the next one is worked out from the new balance");
        Ok(_anna.Gold == gold, "gold in hand is not touched, so nothing comes back with the daily income");
        Ok((int)Mod(_bank, "GetBalanceAtSettlement", _danustica) == expected && Said.Last().Contains("has grown"), "the player's side is told: " + Said.Last());
        double high = account.Interest;
        Ok(Raw(_annaPeer, For(_anna, Ask.Withdraw, _danustica, (int)account.Balance)).Code == Answer.Ok && account.Interest == rate && high > rate, "money that was taken out earns nothing more");
        Ok(Raw(_annaPeer, For(_anna, Ask.Deposit, _danustica, 20000)).Code == Answer.Ok, "a new deposit");
        account.Balance = 4999999;
        account.Interest = 1000;
        NextDay(8);
        Ok(account.Balance == 5000000, "interest stops at the highest balance");
        NextDay(8);
        Ok(account.Balance == 5000000, "and stays there");
        account.Balance = 20000;
        account.Interest = rate;
        Turn(1);
    }

    static float Crime(Hero hero) => Host.Players.TryGetPlayer(hero, out Player p) && p.CrimeRatings.TryGetValue("Kingdom_north", out float v) ? v : 0f;

    /// <summary>A co-op server runs for years while nobody looks. Interest must never be paid more often than the mod itself would.</summary>
    static void NineYears()
    {
        Account account = Side.Ledger.Ensure(_bert.StringId, _ortysia.StringId);
        account.Open = true;
        account.Owed = 0;
        foreach (Hero hero in new[] { _anna, _bert }) World.Set(hero, "_heroState", Hero.CharacterStates.Active);
        float prosperity = _ortysia.Town.Prosperity;
        long balance = account.Balance, max = Side.Rules.Int("MaxBankBalance"), last = account.LastInterest;
        double interest = account.Interest;
        Side.Rules.ReadJson("{\"MaxBankBalance\": 100000000}");
        account.Balance = 10000;
        account.Interest = Math.Round(prosperity * 0.0875);
        account.LastInterest = Clock.Now;
        // The original mod's own sums, with its float and rounding.
        int original = 10000, paid = 0, paidByOriginal = 0;
        float rate = (float)Math.Round(prosperity * 0.0875f);
        long originalLast = Clock.Now, before = 10000;
        var random = new Random(7);
        double late = 0;
        for (int day = 0; day < 9 * 84; day++)
        {
            // A daily tick comes with the first frame after midnight, so a little later on some days than on others.
            double next = random.NextDouble() * 0.5;
            Pass(24 + next - late);
            late = next;
            On(Host);
            Side.Day();
            Side.Day();   // asking twice on one day must change nothing
            if (Clock.Now - originalLast >= 7 * Clock.Day)
            {
                original = (int)((double)original + (double)rate);
                rate = (float)Math.Round(original * 0.0875f + prosperity * 0.0875f);
                originalLast = Clock.Now;
                paidByOriginal++;
            }
            if (account.Balance != before) { paid++; before = account.Balance; }
            if (day % 84 == 83) Console.WriteLine("        after " + (day + 1) / 84 + " years: " + account.Balance.ToString("#,##0") + " (the original mod: " + original.ToString("#,##0") + "), paid " + paid + " times");
        }
        Ok(paid == paidByOriginal && paid <= 9 * 84 / 7, "paid as often as by the original mod, and never twice in 7 days");
        Ok(Math.Abs(account.Balance - original) < original * 0.0001, "the balance is the original mod's");
        Side.Rules.ReadJson("{\"MaxBankBalance\": " + max + "}");
        account.Balance = balance; account.Interest = interest; account.LastInterest = last;
        foreach (Account other in Side.Ledger.Accounts) other.LastInterest = Math.Max(other.LastInterest, Clock.Now);
        Deliver(Host, Pc, _serverPeer, to => to == _annaPeer);
        Refresh();
    }

    static void Loans()
    {
        Turn(8);
        Place(_anna, _ortysia);
        int gold = _anna.Gold;
        Ok((int)Mod(_bank, "MaxAvailableLoanAtSettlement", _ortysia) == 20000, "100 renown: up to 20,000");
        Sent.Clear();
        Mod(_bank, "TakeOutLoan", 10000, _ortysia);
        Turn(1);
        Account loan = Acc(_anna, _ortysia);
        Ok(loan != null && loan.Owed == 10000 && !loan.Open && _anna.Gold == gold + 10000, "the loan is paid out, without needing an account");
        Ok(_anna.Clan.Renown == 50 && Sent.Any(s => s.Name == "NetworkClanRenownChanged"), "50 renown lost, and Coop sends the new number to everyone");
        Ok((int)Mod(_bank, "GetRemainingUnpaidLoanAtSettlement", _ortysia) == 10000, "the mod's menu shows it");
        var due = (CampaignTime)Mod(_bank, "GetLoanRepayDueDateAtSettlement", _ortysia);
        Ok((long)due.ToMilliseconds == loan.LoanDue, "with the server's last day");
        Ok(Raw(_annaPeer, For(_anna, Ask.Loan, _ortysia, 100)).Code == Answer.Refused, "no second loan at the same bank");
        Mod(_bank, "RepayLoanAtSettlement", _ortysia);
        Turn(1);
        Ok(Acc(_anna, _ortysia) == null && _anna.Gold == gold, "repaid in time, nothing is left of it");

        Mod(_bank, "TakeOutLoan", 5000, _ortysia);
        Turn(1);
        loan = Acc(_anna, _ortysia);
        float renown = _anna.Clan.Renown;
        NextDay(4);
        Ok(!loan.Punished && Said.Any(s => s.Contains("is due in")), "a reminder before the last day");
        Windows.Clear();
        World.Set(_annaPeer, "_connectionState", ConnectionState.Disconnected);
        NextDay(4);
        Ok(!loan.Punished && Crime(_anna) == 0 && loan.Owed == 5000, "no punishment while the player is offline");
        World.Set(_annaPeer, "_connectionState", ConnectionState.Connected);
        Turn(8);
        NextDay();
        Turn(20);
        NextDay();
        Ok(loan.Punished && _anna.Clan.Renown == renown - 20 && Crime(_anna) == 10, "overdue: 20 renown lost and crime rating 10, through Coop's own crime service");
        Ok(Crime(_bert) == 0, "the other player's crime rating is not touched");
        NextDay();
        Ok(_anna.Clan.Renown == renown - 20 && Crime(_anna) == 10, "only once");
        NextDay(7);
        Ok(loan.Owed == 5450 && Crime(_anna) == 30, "a week later: a fee of 450 (prosperity 3000 x 0.15) and crime rating 30");
        NextDay(21);
        Ok(loan.Owed == 6800 && Crime(_anna) == 50, "the crime rating stops at the setting's 50");
        Ok(Raw(_annaPeer, For(_anna, Ask.Open, _ortysia)).Code == Answer.Ok && Raw(_annaPeer, For(_anna, Ask.Deposit, _ortysia, 10)).Code == Answer.Refused, "no deposit while a loan is overdue");
        Ok(Raw(_annaPeer, For(_anna, Ask.Repay, _ortysia)).Code == Answer.Ok && loan.Owed == 0 && loan.Loan == 0 && !loan.Punished, "repaid with fees");
        Ok(Raw(_annaPeer, For(_anna, Ask.Close, _ortysia)).Code == Answer.Ok, "account closed");
        _anna.Clan.Renown = 100;
        Place(_anna, _danustica);
        Turn(10);
    }

    static void Cheating()
    {
        void No(string what, NetPeer peer, XcRequest request)
        {
            long gold = _anna.Gold, gold2 = _bert.Gold;
            string ledger = Side.Ledger.Write();
            XcReply reply = Raw(peer, request);
            Ok((reply == null || reply.Code != Answer.Ok) && gold == _anna.Gold && gold2 == _bert.Gold && ledger == Side.Ledger.Write(), what + ": " + (reply == null ? "ignored" : reply.Lines?.FirstOrDefault() ?? "code " + reply.Code));
        }
        XcRequest With(int kind, int amount) => For(_anna, kind, _danustica, amount);
        No("negative deposit", _annaPeer, With(Ask.Deposit, -5000));
        No("negative withdrawal", _annaPeer, With(Ask.Withdraw, -5000));
        No("smallest number there is", _annaPeer, With(Ask.Withdraw, int.MinValue));
        No("nothing", _annaPeer, With(Ask.Deposit, 0));
        No("more gold than there is", _annaPeer, With(Ask.Deposit, _anna.Gold + 1));
        No("more than the balance", _annaPeer, With(Ask.Withdraw, (int)Acc(_anna, _danustica).Balance + 1));
        No("more than the highest loan", _annaPeer, With(Ask.Loan, 20001));
        No("negative loan", _annaPeer, With(Ask.Loan, -100));
        No("a loan below the smallest", _annaPeer, With(Ask.Loan, 99));
        No("repaying what was never borrowed", _annaPeer, With(Ask.Repay, 0));
        No("a second account", _annaPeer, With(Ask.Open, 0));
        No("a bank in another town", _annaPeer, For(_anna, Ask.Open, _ortysia));
        No("a town that doesn't exist", _annaPeer, new XcRequest { Kind = Ask.Open, Town = "nowhere" });
        No("an unknown request", _annaPeer, new XcRequest { Kind = 55, Town = "town_ES1" });
        Place(_anna, _village);
        No("a bank in a village", _annaPeer, For(_anna, Ask.Open, _village));
        Place(_anna, null);
        No("from the map", _annaPeer, With(Ask.Withdraw, 100));
        Place(_anna, _danustica);
        Place(_bert, _danustica);
        No("another player's account", _bertPeer, new XcRequest { Session = 77, Kind = Ask.Withdraw, Town = "town_ES1", Amount = 100, Revision = Acc(_anna, _danustica).Revision });
        No("a connection without a player", MakePeer(null), With(Ask.Withdraw, 100));
        NetPeer newer = MakePeer(_annaPlayer);
        No("an old connection after a reconnect", _annaPeer, With(Ask.Withdraw, 100));
        Host.Players.TrySetPeer(_annaPlayer, _annaPeer);
        _ = newer;
        World.Set(_anna, "_heroState", Hero.CharacterStates.Prisoner);
        No("a prisoner", _annaPeer, With(Ask.Withdraw, 100));
        World.Set(_anna, "_heroState", Hero.CharacterStates.Active);
        int gold3 = _anna.Gold;
        World.Set(_anna, "_gold", int.MaxValue - 50);
        No("more gold than a hero can hold", _annaPeer, With(Ask.Withdraw, 100));
        No("closing with more gold than a hero can hold", _annaPeer, With(Ask.Close, 0));
        World.Set(_anna, "_gold", 6000000);
        No("more than the highest balance", _annaPeer, With(Ask.Deposit, 4990000));
        World.Set(_anna, "_gold", 100);
        Place(_anna, _ortysia);
        No("an account without the money", _annaPeer, For(_anna, Ask.Open, _ortysia));
        World.Set(_anna, "_gold", gold3);
        Place(_anna, _enemyTown);
        FactionManager.DeclareWar(_anna.Clan, _south);
        No("a bank of the enemy", _annaPeer, For(_anna, Ask.Open, _enemyTown));
        Place(_anna, _danustica);
        No("another version of the module", _annaPeer, new XcRequest { Protocol = 2, Kind = Ask.Withdraw, Town = "town_ES1", Amount = 1, Revision = Acc(_anna, _danustica).Revision });
        Refresh();
    }

    static void Delivery()
    {
        Account account = Acc(_anna, _danustica);
        long worth = Worth(_anna), balance = account.Balance;
        XcRequest request = For(_anna, Ask.Deposit, _danustica, 100);
        request.Number = 900001;
        request.Session = 5;
        Raw(_annaPeer, request);
        for (int i = 0; i < 5; i++) Raw(_annaPeer, request);
        Ok(account.Balance == balance + 100 && Worth(_anna) == worth, "the same message six times counts once");
        request.Session = 6;
        Ok(Raw(_annaPeer, request).Code == Answer.Refused && account.Balance == balance + 100, "sent again under a new connection: refused, the account has changed since");

        // The server does it, but the answer is lost with the connection.
        Refresh();
        balance = account.Balance;
        Mod(_bank, "Deposit", 250, _danustica);
        Deliver(Pc, Host, _annaPeer);
        Host.Outbox.Clear();
        Ok(account.Balance == balance + 250, "answer lost: the deposit was made");
        On(Pc);
        int shown = (int)Mod(_bank, "GetBalanceAtSettlement", _danustica);
        Mod(_bank, "Deposit", 250, _danustica);
        Ok(Pc.Outbox.Count == 0 && Said.Last().Contains("still working"), "no second request meanwhile: " + Said.Last());
        _seconds += 20;
        Client.Tick();
        Ok(!Door(_danustica).Item1 && Pc.Outbox.Count <= 1, "then the bank closes instead of sending it again");
        Turn(8);
        Ok(account.Balance == balance + 250 && (int)Mod(_bank, "GetBalanceAtSettlement", _danustica) == account.Balance && shown == balance && Worth(_anna) == worth, "and shows the true balance after asking the server");

        // The request is lost.
        Mod(_bank, "Withdraw", 70, _danustica);
        Pc.Outbox.Clear();
        _seconds += 20;
        Turn(8);
        Ok(account.Balance == balance + 250 && Worth(_anna) == worth, "request lost: nothing happened anywhere");

        // Interest is paid while a request is on its way.
        On(Pc);
        Mod(_bank, "Withdraw", 70, _danustica);
        account.Interest = 500;
        account.LastInterest = 0;
        var waiting = Pc.Outbox.ToArray();
        Pc.Outbox.Clear();
        NextDay();
        foreach (var w in waiting) Pc.Outbox.Enqueue(w);
        int gold = _anna.Gold;
        Turn(1);
        Ok(_anna.Gold == gold && Said.Last().Contains("changed in the meantime"), "interest during a request: refused and shown again");
        Mod(_bank, "Withdraw", 70, _danustica);
        Turn(1);
        Ok(_anna.Gold == gold + 70, "and the next try works");
        Ok((int)Mod(_bank, "GetBalanceAtSettlement", _danustica) == account.Balance, "the menu shows the new balance");
    }

    static void TwoPlayers()
    {
        Place(_bert, _danustica);
        long a = Worth(_anna);
        int town = _danustica.Town.Gold;
        Ok(Raw(_bertPeer, For(_bert, Ask.Open, _danustica)).Code == Answer.Ok && _danustica.Town.Gold == town + 2005, "the second player opens an account at the same bank");
        long b = Worth(_bert);
        for (int i = 1; i <= 20; i++)
        {
            Raw(_annaPeer, For(_anna, i % 3 == 0 ? Ask.Withdraw : Ask.Deposit, _danustica, i * 7));
            Raw(_bertPeer, For(_bert, i % 4 == 0 ? Ask.Withdraw : Ask.Deposit, _danustica, i * 11));
        }
        Ok(Worth(_anna) == a && Worth(_bert) == b && Acc(_bert, _danustica).Balance > 0, "40 requests by turns: nobody gains or loses anything");
        XcReply reply = Raw(_bertPeer, new XcRequest { Session = 77 });
        Ok(reply.Accounts.Count == 1 && reply.Accounts[0].Balance == Acc(_bert, _danustica).Balance, "each player only sees their own account");
    }

    public static void Throw() => throw new InvalidOperationException("another mod's error");

    public static void Half(ref int goldAmount) => goldAmount /= 2;

    static void BrokenPayment()
    {
        MethodInfo apply = AccessTools.Method(typeof(GiveGoldAction), "ApplyInternal");
        var other = new Harmony("othermod");
        long worth = Worth(_anna), balance = Acc(_anna, _danustica).Balance;
        other.Patch(apply, null, new HarmonyMethod(typeof(Tests), "Throw"));
        Raw(_annaPeer, For(_anna, Ask.Deposit, _danustica, 1000));
        Ok(Acc(_anna, _danustica).Balance == balance + 1000 && Worth(_anna) == worth, "another mod fails after the gold has moved: the deposit still counts");
        Raw(_annaPeer, For(_anna, Ask.Withdraw, _danustica, 1000));
        Ok(Worth(_anna) == worth, "the same for a withdrawal");
        other.UnpatchAll("othermod");
        other.Patch(apply, new HarmonyMethod(typeof(Tests), "Half"));
        Raw(_annaPeer, For(_anna, Ask.Deposit, _danustica, 1000));
        Raw(_annaPeer, For(_anna, Ask.Withdraw, _danustica, 600));
        Ok(Worth(_anna) == worth, "another mod halves every payment: gold and balance still match");
        other.UnpatchAll("othermod");
    }

    static void Random()
    {
        var random = new Random(7);
        int[] kinds = { Ask.Open, Ask.Close, Ask.Deposit, Ask.Withdraw, Ask.Loan, Ask.Repay, Ask.Hello };
        long sunk = 0, made = 0; // paid to towns, and paid out by banks as interest and loans
        int done = 0;
        long start = Worth(_anna) + Worth(_bert);
        long townsBefore = _danustica.Town.Gold + _ortysia.Town.Gold;
        bool same = true, limits = true;
        for (int i = 0; i < 20000; i++)
        {
            Hero hero = random.Next(2) == 0 ? _anna : _bert;
            if (hero.Gold < 3000) { start += 200000 - hero.Gold; World.Set(hero, "_gold", 200000); } // new income, or soon nothing would be possible
            Settlement town = random.Next(3) == 0 ? _ortysia : _danustica;
            if (random.Next(10) != 0) Place(hero, town);
            int amount = random.Next(20) switch { 0 => -random.Next(100000), 1 => int.MaxValue, 2 => int.MinValue, < 8 => random.Next(200000), _ => random.Next(5000) };
            XcRequest request = For(hero, kinds[random.Next(kinds.Length)], town, amount);
            if (random.Next(15) == 0) request.Revision += random.Next(-3, 3);
            long balances = Side.Ledger.Accounts.Sum(x => x.Balance), owed = Side.Ledger.Accounts.Sum(x => x.Owed);
            long gold = (long)_anna.Gold + _bert.Gold, towns = (long)_danustica.Town.Gold + _ortysia.Town.Gold;
            XcReply reply = Raw(hero == _anna ? _annaPeer : _bertPeer, request);
            if (random.Next(5) == 0) Raw(hero == _anna ? _annaPeer : _bertPeer, request); // the same message again
            long loan = Side.Ledger.Accounts.Sum(x => x.Owed) - owed;
            // Gold in hand + balances + gold in the towns only changes by new loans.
            long change = (long)_anna.Gold + _bert.Gold + Side.Ledger.Accounts.Sum(x => x.Balance) + _danustica.Town.Gold + _ortysia.Town.Gold - gold - balances - towns;
            same &= change == (loan > 0 ? loan : 0);
            if (loan > 0) made += loan;
            if (reply != null && reply.Code == Answer.Ok && request.Kind != Ask.Hello) done++;
            limits &= Side.Ledger.Accounts.All(x => x.Balance >= 0 && x.Balance <= 5000000 && x.Owed >= 0) && _anna.Gold >= 0 && _bert.Gold >= 0;
            if (random.Next(40) == 0)
            {
                long b = Side.Ledger.Accounts.Sum(x => x.Balance), o = Side.Ledger.Accounts.Sum(x => x.Owed);
                long g = (long)_anna.Gold + _bert.Gold;
                NextDay();
                made += Side.Ledger.Accounts.Sum(x => x.Balance) - b;
                same &= g == (long)_anna.Gold + _bert.Gold && Side.Ledger.Accounts.Sum(x => x.Owed) >= o;
                _anna.Clan.Renown = Math.Max(_anna.Clan.Renown, 60);
                _bert.Clan.Renown = Math.Max(_bert.Clan.Renown, 60);
            }
            if (random.Next(200) == 0) Side.Load(Side.Ledger.Write()); // a restart
        }
        sunk = _danustica.Town.Gold + _ortysia.Town.Gold - townsBefore;
        Ok(done > 2000, done + " of 20,000 random requests were accepted, with days and restarts in between");
        Ok(same, "after every single one: gold + balances + town gold only changed by loans");
        Ok(Worth(_anna) + Worth(_bert) == start + made - sunk, "and in total: start + loans + interest - paid to towns = end (" + (start + made - sunk) + ")");
        Ok(limits, "no balance, debt or gold was ever below zero or above the limit");
        foreach (Hero hero in new[] { _anna, _bert }) { World.Set(hero, "_gold", 200000); hero.Clan.Renown = 100; Place(hero, _danustica); }
        Side.Load(null);
        Refresh();
    }

    static void Saving()
    {
        Raw(_annaPeer, For(_anna, Ask.Open, _danustica));
        Raw(_annaPeer, For(_anna, Ask.Deposit, _danustica, 54321));
        Raw(_annaPeer, For(_anna, Ask.Loan, _danustica, 3000));
        Side.Ledger.Accounts.Add(new Account { Hero = "strange|id\n,%", Town = "t|own", Open = true, Balance = 3000000000, Revision = 1, Interest = 0.1 });
        string before = Side.Ledger.Write();

        // The game's own save system and its own store for behaviours.
        SaveManager.InitializeGlobalDefinitionContext();
        Type store = typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.CampaignBehaviorDataStore");
        object data = Activator.CreateInstance(store, true);
        On(Host);
        store.GetMethod("SaveBehaviorData", Any).Invoke(data, new object[] { new LedgerBehavior() });
        var driver = new InMemDriver();
        SaveOutput saved = SaveManager.Save(data, new MetaData(), "world", driver);
        Ok(saved.Successful, "the game's save system writes it " + string.Join(", ", (saved.Errors ?? new SaveError[0]).Select(e => e.Message)));
        LoadResult loaded = SaveManager.Load("world", driver, true);
        loaded.InitializeObjects();
        loaded.AfterInitializeObjects();
        Ok(loaded.Successful, "and reads it");
        Side.Load(null);
        store.GetMethod("LoadBehaviorData", Any).Invoke(loaded.Root, new object[] { new LedgerBehavior() });
        Ok(Side.Ledger.Write() == before && Acc(_anna, _danustica).Balance == 54321 && Acc(_anna, _danustica).Owed == 3000, "every account, loan and number is back after a restart");
        var records = (IDictionary)((IDictionary)World.Get(loaded.Root, "_behaviorDict")).Values.Cast<object>().Select(x => World.Get(x, "_records")).First();
        Ok(records.Values.Cast<object>().All(v => v is string), "the save holds one plain string and no type of this module, so it loads without the module");
        Ok(Raw(_annaPeer, For(_anna, Ask.Withdraw, _danustica, 321)).Code == Answer.Ok, "the account works after it");

        On(Host);
        Side.Load(null);
        store.GetMethod("LoadBehaviorData", Any).Invoke(Activator.CreateInstance(store, true), new object[] { new LedgerBehavior() });
        Ok(Side.Ledger.Accounts.Count == 0, "a world without any data starts with no accounts");
        Side.Load(before.Replace("A|Player1|town_ES1|1|54321", "A|Player1|town_ES1|1|5432x1"));
        Ok(Side.Ledger.Write().Contains("5432x1") && Side.Ledger.Accounts.Count == 1, "a damaged line is kept and the others still load");
        Side.Load("xorberax-coop-ledger 2\nwhatever");
        Ok(Side.Ledger.Write() == "xorberax-coop-ledger 2\nwhatever" && Raw(_annaPeer, For(_anna, Ask.Open, _danustica)).Code == Answer.Refused, "data of a newer version is kept and nothing is done");
        Side.Load(before);

        // The mod's own data in an old save, as a player's PC would meet it.
        On(Pc);
        object old = Activator.CreateInstance(store.GetNestedType("BehaviorSaveData", Any), Any, null, new object[] { false }, null);
        ((IDictionary)World.Get(old, "_records"))["_settlementBankDataBySettlementId"] = "something else";
        Mod(_bank, "SyncData", old);
        Ok(true, "the mod's own bank data in an old save is not read and does no harm");
        Refresh();
        Ok((int)Mod(_bank, "GetBalanceAtSettlement", _danustica) == 54321, "the player sees the restored balance after joining");
    }

    static void Heirs()
    {
        Hero heir = MakeHero("heir_1", _anna.Clan, 0);
        World.Set(heir, "_partyBelongedTo", _anna.PartyBelongedTo);
        _anna.PartyBelongedTo.MemberRoster.AddToCounts(heir.CharacterObject, 1);
        On(Host);
        MessageBroker.Instance.Publish(null, new ChangePlayerCharacterAfterHeirSelection(_anna, heir));
        GameThread.Instance.Update(TimeSpan.Zero);
        Ok(Acc(_anna, _danustica) != null && Acc(heir, _danustica) == null, "an heir Coop did not accept gets nothing");

        World.Set(_anna, "_heroState", Hero.CharacterStates.Dead);
        long balance = Acc(_anna, _danustica).Balance;
        XcReply reply = Raw(_annaPeer, For(_anna, Ask.Withdraw, _danustica, 10));
        Ok(reply.Code == Answer.Refused, "a dead hero can't use the bank");
        NextDay(20);
        Ok(Acc(_anna, _danustica).Balance == balance && !Acc(_anna, _danustica).Punished, "their account stands still until there is an heir");

        On(Host);
        var next = new Player("a", "Hero_heir_1", _annaPlayer.MobilePartyId, _annaPlayer.ClanId, "");
        MessageBroker.Instance.Publish(null, new ChangePlayerCharacterAfterHeirSelection(_anna, heir));
        Ok(Host.Players.ReplacePlayer(_annaPlayer, next), "Coop accepts the heir");
        GameThread.Instance.Update(TimeSpan.Zero);
        Ok(Acc(_anna, _danustica) == null && Acc(heir, _danustica).Balance == balance && Acc(heir, _danustica).Owed == 3000, "the heir takes over the balance and the debt, exactly once");
        Me = heir;
        Refresh();
        Ok((int)Mod(_bank, "GetBalanceAtSettlement", _danustica) == balance, "and sees them");

        // Retired without an heir: the player starts over as somebody new.
        On(Host);
        Host.Players.RemovePlayer(next);
        Ok(Raw(_annaPeer, new XcRequest { Kind = Ask.Withdraw, Town = "town_ES1", Amount = 10, Revision = Acc(heir, _danustica).Revision }) == null, "a player without a hero is ignored");
        World.Set(_anna, "_heroState", Hero.CharacterStates.Active);
        Host.Players.AddPlayer(_annaPlayer);
        Host.Players.TrySetPeer(_annaPlayer, _annaPeer);
        Ok(Raw(_annaPeer, new XcRequest()).Accounts == null || Raw(_annaPeer, new XcRequest()).Accounts.Count == 0, "a new hero starts without the old one's accounts");
        Ok(Acc(heir, _danustica).Balance == balance, "which stay in the save, untouched");
        Me = _anna;
        _anna.PartyBelongedTo.MemberRoster.AddToCounts(heir.CharacterObject, -1);
        Side.Load(null);
        Place(_anna, _danustica);
        Refresh();
    }

    static void ScholarWays()
    {
        Menu = "scholar";
        object info = null;
        for (int i = 0; i < 50 && info == null; i++) { info = Mod(_scholars, "GetCurrentLectureInfoAtSettlement", _danustica); if (info == null) NextDay(); }
        object level = info.GetType().GetProperty("ScholarLevelInfo").GetValue(info);
        int Level(string n) => (int)level.GetType().GetField(n).GetValue(level);
        int cost = Level("CostPerAttendee"), hours = Level("LectureDurationInHours"), xp = Level("ExperienceGainPerAttendee");
        Ok(true, "lecture today: " + ((SkillObject)info.GetType().GetProperty("Skill").GetValue(info)).StringId + ", " + level.GetType().GetField("ScholarLevelName").GetValue(level) + ", " + cost + " per person, " + hours + " hours");
        int days = 0, shown = 0;
        for (int d = 0; d < 500; d++) foreach (var t in new[] { "a", "b", "c" }) { days++; if (Offer.At(new Rules(), t, d) != null) shown++; }
        Ok(shown > days * 0.45 && shown < days * 0.75, "with the default settings a town has one on " + 100 * shown / days + "% of days");

        int gold = _anna.Gold;
        IEnumerable<Hero> both = new[] { _anna, _companion };
        Mod(_scholars, "AttendLecture", info, both);
        Ok(_anna.Gold == gold && Menu == "scholar", "a click alone changes nothing");
        Turn(1);
        Ok(_anna.Gold == gold - 2 * cost && Menu == "scholar_lecture_attend_wait", "the server takes " + 2 * cost + ", then the waiting menu opens");
        Ok(Raw(_annaPeer, For(_anna, Ask.Train, _danustica)).Code == Answer.Refused, "no training at the same time");
        On(Pc);
        Learned.Clear();
        Ok(Raw(_annaPeer, For(_anna, Ask.LectureDone, _danustica)).Code == Answer.Ok && Learned.Count == 0, "claiming the end too early gives nothing");
        Pass(hours);
        On(Pc);
        Mod(_scholars, "OnLectureEnd");
        Turn(1);
        Ok(Learned.Count == 2 && Learned[_companion].Single().EndsWith(" " + xp) && Learned[_anna].Count == 1, "at the end both get " + xp + " experience, on the server");
        Ok(Menu == "town" && Mod(_scholars, "GetCurrentLectureInfoAtSettlement", _danustica) == null, "and the lecture is gone for today");
        for (int i = 0; i < 5; i++) NextHour();
        Ok(Learned[_anna].Count == 1, "only once");
        var offer = Offer.At(Side.Rules, _danustica.StringId, Clock.Today);
        XcRequest Attend(string code, params string[] who) => new XcRequest { Kind = Ask.Lecture, Town = "town_ES1", Lecture = code, People = who.ToList() };
        gold = _anna.Gold;
        if (offer != null) Ok(Raw(_annaPeer, Attend(offer.Code, "Player1")).Code == Answer.Refused, "a second time on the same day is refused");
        do { NextDay(); offer = Offer.At(Side.Rules, _danustica.StringId, Clock.Today); } while (offer == null);
        Ok(Raw(_annaPeer, Attend(offer.Code.Replace(":" + offer.Cost, ":1"), "Player1")).Code == Answer.Refused, "a changed price is refused");
        Ok(Raw(_annaPeer, Attend(offer.Code, "Player2")).Code == Answer.Refused, "somebody else's hero is refused");
        Ok(Raw(_annaPeer, Attend(offer.Code)).Code == Answer.Refused, "nobody is refused");
        Ok(_anna.Gold == gold, "none of them cost anything");
        Ok(Raw(_annaPeer, Attend(offer.Code, "Player1", "Player1", "Player1")).Code == Answer.Ok && _anna.Gold == gold - offer.Cost, "the same person three times counts once");
        Side.Load(Side.Ledger.Write());
        Learned.Clear();
        for (int i = 0; i < 13; i++) NextHour();
        Ok(Learned.TryGetValue(_anna, out var l) && l.Count == 1, "a lecture survives a restart, and the server finishes it without the player's menu");
        do { NextDay(); offer = Offer.At(Side.Rules, _danustica.StringId, Clock.Today); } while (offer == null);
        Raw(_annaPeer, Attend(offer.Code, "Player1"));
        Place(_anna, null);
        Learned.Clear();
        for (int i = 0; i < 13; i++) NextHour();
        Ok(Learned.Count == 0 && Side.Ledger.Activities.Count == 0, "leaving the town ends it without experience");
        Place(_anna, _danustica);
        Refresh();
    }

    /// <summary>In co-op time goes on while a menu is open.</summary>
    static void LateScholars()
    {
        Place(_anna, _danustica); Refresh();
        Offer today, next;
        while (true)
        {
            today = Offer.At(Side.Rules, _danustica.StringId, Clock.Today);
            next = Offer.At(Side.Rules, _danustica.StringId, Clock.Today + 1);
            if (today != null && next != null && today.Cost > 0 && next.Code != today.Code) break;
            NextDay();
        }
        On(Pc); Menu = "scholar"; Turn();
        object info = Mod(_scholars, "GetCurrentLectureInfoAtSettlement", _danustica);
        int gold = _anna.Gold;
        NextDay();
        Mod(_scholars, "AttendLecture", info, new[] { _anna });
        Turn(1);
        Ok(_anna.Gold == gold, "a lecture confirmed after midnight is never paid as another one");
        On(Pc); Client.Tick();
        foreach (var x in Side.Ledger.Activities.ToList()) Side.Ledger.Activities.Remove(x);

        Side.Rules.ReadJson("{\"ScholarAppearanceProbability\": 0.25}");
        Menu = "town";
        while (Offer.At(Side.Rules, _danustica.StringId, Clock.Today) == null || Offer.At(Side.Rules, _danustica.StringId, Clock.Today + 1) != null) NextDay();
        Refresh(); On(Pc);
        Ok(Mod(_scholars, "GetCurrentLectureInfoAtSettlement", _danustica) != null, "a scholar is in town");
        Menu = "scholar";
        NextDay(); On(Pc);
        Type main = _mod.GetType("XorberaxLegacy.Main");
        object running = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(main);
        var queue = (IList)main.GetField("ActionsToExecuteNextTick", Any).GetValue(null);
        queue.Clear();
        Mod(_scholars, "AttendLectureAll");
        Exception problem = null;
        try { main.GetMethod("OnApplicationTick", Any).Invoke(running, new object[] { 0.1f }); } catch (TargetInvocationException e) { problem = e.InnerException; }
        Ok(problem == null, "the mod's menu doesn't fail when the scholar left at midnight " + problem);
        queue.Clear();
        Side.Rules.ReadJson("{\"ScholarAppearanceProbability\": 1.0}");
        foreach (var x in Side.Ledger.Activities.ToList()) Side.Ledger.Activities.Remove(x);
        Menu = "town";
        Refresh();
    }

    static void TrainingWays()
    {
        CharacterObject recruit = MakeTroop("recruit"), archer = MakeTroop("archer");
        var roster = _anna.PartyBelongedTo.MemberRoster;
        roster.AddToCounts(recruit, 40);
        roster.AddToCounts(archer, 10, false, 4);
        Registry["roster"] = roster;
        Menu = "town_arena";
        int gold = _anna.Gold, shown = (int)_training.GetType().GetMethod("CalculateCostToTrainTroops", Any).Invoke(null, null);
        Mod(_training, "BeginTraining");
        Mod(_training, "BeginTraining");
        Turn(1);
        Ok(_anna.Gold == gold - shown && shown == 2750 && Menu == "town_arena_train_troops_wait", "the server takes the shown price of " + shown + " once, then the waiting menu opens");
        Turn(5);
        Ok(Menu == "town_arena_train_troops_wait" && Side.Ledger.Activities.Count == 1, "and stays open");
        Sent.Clear();
        NextHour();
        int xp = roster.GetElementXp(recruit), hurt = roster.GetElementWoundedNumber(roster.FindIndexOfTroop(recruit));
        Ok(xp >= 40 * 50 && roster.GetElementXp(archer) >= 6 * 50 && roster.GetElementXp(archer) < 6 * 50 * 2, "an hour: " + xp + " experience for 40 recruits, and the 4 wounded archers get none");
        Ok(hurt > 5 && hurt < 35 && roster.GetTroopCount(recruit) == 40, hurt + " of 40 wounded at a risk of 50%, nobody is lost");
        Ok((int)World.Get(_training, "_trainingHoursRemaining") == 23 && Said.Last().Contains("wounded"), "the player's menu follows: " + Said.Last());
        int first = Said.Count;
        On(Pc);
        Mod(_training, "OnHourAdvanced");
        Ok(roster.GetElementXp(recruit) == xp && Said.Count == first, "the mod's own hour does nothing in co-op");
        Mod(_training, "CancelTraining");
        Ok(Menu == "town_arena", "the mod's own stop button closes the menu");
        Turn(6);
        Ok(Side.Ledger.Activities.Count == 0, "and the server is told");
        Ok((int)World.Get(_training, "_trainingCooldownHoursRemaining") == 72, "72 hours of rest");
        gold = _anna.Gold;
        Ok(Raw(_annaPeer, For(_anna, Ask.Train, _danustica)).Code == Answer.Refused && _anna.Gold == gold, "no training during the rest");
        NextDay(4);
        Refresh();
        Ok(Raw(_annaPeer, For(_anna, Ask.Train, _danustica)).Code == Answer.Ok, "afterwards it works again");
        for (int i = 0; i < 30; i++) NextHour();
        Ok(Side.Ledger.Activities.Count == 0, "and ends by itself after 24 hours");
        NextDay(4);
        Raw(_annaPeer, For(_anna, Ask.Train, _danustica));
        World.Set(_annaPeer, "_connectionState", ConnectionState.Disconnected);
        NextHour();
        Ok(Side.Ledger.Activities.Count == 0, "it ends when the player goes offline");
        World.Set(_annaPeer, "_connectionState", ConnectionState.Connected);
        Refresh();
    }

    static void WorkWays()
    {
        Place(_anna, _village);
        Menu = "village";
        _village.SettlementComponent.ChangeGold(30000);
        foreach (var s in new[] { _village }) ((MBList<Hero>)World.Get(s, "_notablesCache")).Add(MakeHero("notable", null, 0));
        double hour = CampaignTime.Now.CurrentHourInDay;
        Pass((22 - hour + 24) % 24);
        Turn(2);
        Mod(_work, "BeginWork");
        Turn(1);
        Ok(Side.Ledger.Activities.Count == 0 && Menu == "village", "no work at night: " + Said.Last());
        Pass(11);
        Mod(_work, "BeginWork");
        Turn(1);
        Ok(Menu == "village_work_wait" && Side.Ledger.Activities.Count == 1, "work begins in the morning");
        long all = _anna.Gold + _village.SettlementComponent.Gold;
        int gold = _anna.Gold;
        Learned.Clear();
        NextHour();
        Ok(_anna.Gold == gold && (int)_work.GetType().GetProperty("TotalHoursWorked", Any).GetValue(_work) == 1, "after an hour the menu shows 1 hour and nothing is paid yet");
        for (int i = 0; i < 3; i++) NextHour();
        Ok(_anna.Gold > gold && _anna.Gold <= gold + 10 && _anna.Gold + _village.SettlementComponent.Gold == all, "the shift of 4 hours is paid from the village's money, up to the limit: " + Said.Last());
        Ok(Learned[_anna].Single() == "_skillAthletics 50" && Relations.Single() == "Player1 notable 1", "with athletics experience and better relations: " + Learned[_anna].Single() + ", " + Relations.Single());
        Ok(Menu == "village", "the waiting menu closes");
        gold = _anna.Gold;
        for (int i = 0; i < 5; i++) NextHour();
        Ok(_anna.Gold == gold, "it is paid once");
        Ok(Raw(_annaPeer, For(_anna, Ask.Work, _village)).Code == Answer.Refused, "then the village needs a rest");
        Refresh();
        Ok((int)World.Get(_work, "_hoursRemainingUntilAbleToWork") > 24, "the menu shows it: " + World.Get(_work, "_hoursRemainingUntilAbleToWork") + " hours");
        NextDay(3);
        Ok(Raw(_annaPeer, For(_anna, Ask.Work, _village)).Code == Answer.Ok, "after that it works again");
        NextHour();
        World.Set(_village.Village, "_villageState", Village.VillageStates.BeingRaided);
        NextHour();
        Ok(Side.Ledger.Activities.Count == 0, "a raid ends the shift");
        World.Set(_village.Village, "_villageState", Village.VillageStates.Normal);
        Place(_anna, _danustica);
        Refresh();
    }

    static void SinglePlayer()
    {
        On(null);
        ModInformation.IsServer = false;
        Ok((int)_settings.GetType().GetProperty("MaxBankBalance").GetValue(_settings) == 100000000, "the mod's own settings are back");
        ((IDictionary)World.Get(_bank, "_settlementBankDataBySettlementId")).Clear();
        Exception error = null;
        try { Mod(_bank, "GetBankDataAtSettlement", _danustica); } catch (TargetInvocationException e) { error = e.InnerException; }
        // The real method goes on to create a banker, which this small world can't do. That it gets there is the point.
        object own = ((IDictionary)World.Get(_bank, "_settlementBankDataBySettlementId"))["town_ES1"];
        Ok(own != null, "the mod's own bank code runs" + (error == null ? "" : " (" + error.GetType().Name + " where it creates its banker)"));
        On(Pc);
    }

    static void MissingParts()
    {
        Side.Rules.ReadJson("{\"EnableBanksofCalradiaMod\": false}");
        Ok(Raw(_annaPeer, For(_anna, Ask.Open, _danustica)).Code == Answer.Refused, "banks switched off on the server: refused");
        _seconds += 60;
        NextHour();
        World.Set(typeof(Client), "_state", null);
        Turn(3);
        Ok(!Door(_danustica).Item1 && Door(_danustica).Item2.Contains("switched off"), "and the player reads: " + Door(_danustica).Item2);
        Side.Rules.ReadJson("{\"EnableBanksofCalradiaMod\": true}");
        Client.Broken = "test";
        int gold = _anna.Gold;
        Mod(_bank, "TakeOutLoan", 500, _danustica);
        Ok(!Door(_danustica).Item1 && Pc.Outbox.Count == 0 && _anna.Gold == gold, "a player's side that could not start keeps the bank closed: " + Door(_danustica).Item2);
        Client.Broken = null;
    }
}
