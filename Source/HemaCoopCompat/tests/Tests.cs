using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using HemaCoopCompat;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using Path = System.IO.Path;
using TaleWorlds.Library;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

/// <summary>
/// Runs the mod's real DLLs, Coop's real DLLs and the game's real DLLs. Only the engine below them is a stand-in.
/// Arguments: "client" or "server", and "unpatched" for the check that the faults are there without the module.
/// </summary>
static class Tests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static bool _patched;
    static int _failed, _faults;

    static void Ok(bool good, string what) { if (!good) _failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }

    /// <summary>Something that has to be right with the module and wrong without it.</summary>
    static void Fixed(bool good, string what)
    {
        if (_patched) { Ok(good, what); return; }
        if (!good) _faults++;
        Ok(!good, "without the module this goes wrong: " + what);
    }

    static Type T(string name) { Type t = AccessTools.TypeByName(name); if (t == null) throw new TypeLoadException(name); return t; }
    static object Call(object on, string type, string method, params object[] a)
    {
        try { return AccessTools.DeclaredMethod(T(type), method).Invoke(on, a); }
        catch (TargetInvocationException e) { throw new InvalidOperationException(type + "." + method + ": " + e.InnerException, e.InnerException); }
    }

    public static int Run(string[] arguments)
    {
        _patched = !arguments.Contains("unpatched");
        FakeEngine.Install();
        foreach (string mod in new[] { "CombatAnimationOverhaul" }) Assembly.Load(new AssemblyName(mod));
        if (arguments.Contains("server")) Server(); else Client();
        Console.WriteLine(_failed == 0 ? "all passed" + (_patched ? "" : " (" + _faults + " faults shown)") : _failed + " FAILED");
        return _failed;
    }

    // ------------------------------------------------------------------ server

    static void Server()
    {
        string modules = Path.GetFullPath(Environment.GetEnvironmentVariable("SERVER_MODULES"));
        Ok(Log.OnServer, "the module knows that it was loaded by a server");
        LoadModuleList(modules);

        // The game's own code, in the game's order: first every module's list of engine data, then the modules start, then the engine asks.
        if (!_patched)
            foreach (string id in new[] { "RealisticCombatAdjustments", "CombatAnimationOverhaul" })
            {
                XmlResource.MbprojXmls.Clear();
                XmlResource.GetMbprojxmls("Native"); XmlResource.GetMbprojxmls(id);
                var native = new HashSet<string>(Regex.Matches(File.ReadAllText(Path.Combine(modules, "Native/ModuleData/action_sets.xml")), "animation=\"([^\"]+)\"").Select(m => m.Groups[1].Value));
                string all = (string)Call(null, "TaleWorlds.MountAndBlade.Module", "CreateProcessedActionSetsXMLForNative");
                Console.WriteLine("        " + id + " alone: " + Regex.Matches(all, "animation=\"([^\"]+)\"").Select(m => m.Groups[1].Value).Where(x => !native.Contains(x)).Distinct().Count() + " different animations the server doesn't have");
            }
        XmlResource.MbprojXmls.Clear();
        foreach (string id in new[] { "Native", "RealisticCombatAdjustments", "CombatAnimationOverhaul" }) XmlResource.GetMbprojxmls(id);
        int before = XmlResource.MbprojXmls.Count;
        Ok(before == 1 + 1 + 2 + 2, "the game has read the lists of all modules (" + before + " files)");
        if (_patched) AccessTools.Method(typeof(SubModule), "OnSubModuleLoad").Invoke(new SubModule(), null);
        string sets = (string)Call(null, "TaleWorlds.MountAndBlade.Module", "CreateProcessedActionSetsXMLForNative");
        string types = (string)Call(null, "TaleWorlds.MountAndBlade.Module", "CreateProcessedActionTypesXMLForNative");

        // A server has the animations of Native's DsAssetPackages and none from the mods' AssetPackages.
        var known = new HashSet<string>(Regex.Matches(File.ReadAllText(Path.Combine(modules, "Native/ModuleData/action_sets.xml")), "animation=\"([^\"]+)\"").Select(m => m.Groups[1].Value));
        string[] wanted = Regex.Matches(sets, "animation=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        int missing = wanted.Where(a => !known.Contains(a)).Distinct().Count();
        Console.WriteLine("        animations the engine would look for: " + wanted.Length + ", without one on the server: " + missing + " different ones");
        Fixed(missing == 0, "the engine isn't told of animations the server doesn't have");
        Ok(wanted.Length >= known.Count && types.Contains("act_ready_slashright_1h"), "the game's own action lists are still complete");
        Ok(XmlResource.MbprojXmls.Count(x => x.ModuleName == "RealisticCombatAdjustments") == 2, "another mod's engine data stays");
        Fixed(FakeEngine.Calls.Contains("dumps for warnings False"), "warnings don't write dumps");
        if (_patched) { AccessTools.Method(typeof(SubModule), "OnGameStart").Invoke(new SubModule(), new object[] { null, null }); Ok(!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "HemaCoopCompat.Core"), "a server doesn't even load the part for battles"); }
    }

    static void LoadModuleList(string modules)
    {
        var loaded = (IDictionary)AccessTools.Field(typeof(ModuleHelper), "_loadedModules")?.GetValue(null);
        if (loaded == null) { var f = AccessTools.Field(typeof(ModuleHelper), "_loadedModules"); loaded = (IDictionary)Activator.CreateInstance(f.FieldType); f.SetValue(null, loaded); }
        foreach (string folder in Directory.GetDirectories(modules))
        {
            var info = (ModuleInfo)RuntimeHelpers.GetUninitializedObject(typeof(ModuleInfo));
            AccessTools.Property(typeof(ModuleInfo), "FolderPath").GetSetMethod(true).Invoke(info, new object[] { folder });
            AccessTools.Property(typeof(ModuleInfo), "Id").GetSetMethod(true).Invoke(info, new object[] { Path.GetFileName(folder) });
            foreach (object key in new object[] { Path.GetFileName(folder), Path.GetFileName(folder).ToLower() }) loaded[key] = info;
        }
    }

    // ------------------------------------------------------------------ players' PCs

    static Agent _mine, _mine2, _theirs;

    static void Client()
    {
        Ok(!Log.OnServer, "the module knows that it was loaded by a player's game");
        People.Coop(true);
        var list = AccessTools.Field(typeof(ModuleHelper), "_loadedModules");
        list.SetValue(null, Activator.CreateInstance(list.FieldType));
        People.Mission = Mission();
        _mine = People.New("mine", "me", AgentControllerType.AI);
        _mine2 = People.New("mine2", "me", AgentControllerType.Player);
        _theirs = People.New("theirs", "someone else", AgentControllerType.None);

        // Coop's own code has run before the module starts in some sessions, so its name list may not be fresh; here it is, as at the first battle.
        Func<bool> patchedAnything = () => Harmony.HasAnyPatches("siamsecretsauce.hemacoopcompat");
        if (_patched)
        {
            AccessTools.Method(typeof(SubModule), "OnGameStart").Invoke(new SubModule(), new object[] { null, null });
            Ok(!patchedAnything(), "before Coop's own patches are in, nothing is patched (a caller of Agent.RegisterBlow would keep an unpatched copy of it)");
        }
        // Coop's real patch on Agent.RegisterBlow, which goes in when a player joins.
        new Harmony("coop").CreateClassProcessor(T("GameInterface.Services.MapEvents.Patches.BattleBlowInterceptPatch")).Patch();
        if (_patched) { AccessTools.Method(typeof(SubModule), "OnGameStart").Invoke(new SubModule(), new object[] { null, null }); Ok(patchedAnything(), "after them it is"); }
        else Ok(!Harmony.HasAnyPatches("siamsecretsauce.hemacoopcompat"), "no patch of the module is in");

        Ok(!Remote.Is(_mine) && !Remote.Is(_mine2) && Remote.Is(_theirs) && !Remote.Is(null), "it knows whose soldier is whose");
        AccessTools.PropertySetter(typeof(Mission), "Current").Invoke(null, new object[] { People.Mission });
        if (_patched)
        {
            string log = Path.Combine(Log.ModuleFolder(), "HemaCoopCompat.log");
            for (int i = 0; i < 2; i++) new SubModule().OnBeforeMissionBehaviorInitialize(People.Mission);
            Ok(File.ReadAllLines(log).Count(l => l.Contains("Check number of ")) == 1, "the check number for the load order is in the log, once");
        }
        Swings(); Alone();
    }

    static Mission Mission()
    {
        var mission = (Mission)RuntimeHelpers.GetUninitializedObject(typeof(Mission));
        foreach (FieldInfo f in typeof(Mission).GetFields(Any).Where(f => !f.IsStatic && f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes) != null)) f.SetValue(mission, Activator.CreateInstance(f.FieldType));
        PropertyInfo record = AccessTools.Property(typeof(Mission), "InitializerRecord");
        object values = RuntimeHelpers.GetUninitializedObject(record.PropertyType);
        AccessTools.Field(record.PropertyType, "SceneName").SetValue(values, "test_scene");
        record.GetSetMethod(true).Invoke(mission, new[] { values });
        return mission;
    }

    static object Swing(Agent agent)
    {
        object logic = RuntimeHelpers.GetUninitializedObject(T("RealisticSwings.RegresosLogic"));
        FieldInfo fighters = AccessTools.Field(logic.GetType(), "_luchadores");
        fighters.SetValue(logic, Array.CreateInstance(fighters.FieldType.GetElementType(), 2048));
        return Call(logic, "RealisticSwings.RegresosLogic", "De", agent);
    }

    static void Swings()
    {
        Ok(Swing(_mine) != null && Swing(_mine2) != null, "the soldiers of this PC get their swings from the mod");
        Fixed(Swing(_theirs) == null, "another player's soldier doesn't");
    }

    static void Alone()
    {
        People.Coop(false);
        Ok(Swing(_theirs) != null, "in single player the mod is left alone");
    }
}
