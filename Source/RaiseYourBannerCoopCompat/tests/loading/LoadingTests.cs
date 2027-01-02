// Starts the module in the order the game uses: every DLL is loaded and all its types are read before any module starts, and Coop's DLLs
// can't be found until Coop itself has loaded them. C# 5, so that it also runs on .NET Framework and Mono.
// Arguments: none = with both mods. "nomod", "nocoop" = without one of them. "server" = the dedicated server's folder.
// "nocore" = this module's second DLL is gone. "oldmod", "oldcoop", "nomark" = a version of a mod in which a name is missing.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;

static class LoadingTests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static int _failed;

    static void Ok(bool good, string what) { if (!good) _failed++; Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what); }
    static string Folder(string variable) { return Path.GetFullPath(Environment.GetEnvironmentVariable(variable)); }
    static Assembly Loaded(string name) { return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name); }

    static string AllTypes(Assembly assembly)
    {
        try { assembly.GetTypes(); return null; }
        catch (ReflectionTypeLoadException e) { return string.Join(" | ", e.LoaderExceptions.Select(x => x.Message.Split('\n')[0]).Distinct().ToArray()); }
    }

    static object Mission(out IList behaviors)
    {
        Type type = Loaded("TaleWorlds.MountAndBlade").GetType("TaleWorlds.MountAndBlade.Mission", true);
#pragma warning disable SYSLIB0050
        object mission = FormatterServices.GetUninitializedObject(type);
#pragma warning restore SYSLIB0050
        GC.SuppressFinalize(mission);
        behaviors = null;
        foreach (string list in new[] { "<MissionBehaviors>k__BackingField", "<MissionLogics>k__BackingField", "_otherMissionBehaviors" })
        {
            FieldInfo field = type.GetField(list, Any);
            object made = Activator.CreateInstance(field.FieldType);
            field.SetValue(mission, made);
            if (behaviors == null) behaviors = (IList)made;
        }
        return mission;
    }

    static void Add(object mission, Assembly from, string type) { mission.GetType().GetMethod("AddMissionBehavior").Invoke(mission, new[] { Activator.CreateInstance(from.GetType(type, true), true) }); }

    static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "";
        string game = Folder("GAME_BIN"), coop = Folder("COOP_BIN"), dll = Folder("MODULE_DLL"), stubs = Folder("STUBS");
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
        {
            Assembly same = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.FullName == request.Name);
            string file = Path.Combine(game, new AssemblyName(request.Name).Name + ".dll");
            return same ?? (new AssemblyName(request.Name).Name.StartsWith("TaleWorlds") && File.Exists(file) ? Assembly.LoadFrom(file) : null);
        };

        // This module first: the worst place in the list
        Assembly module = Assembly.LoadFrom(dll);
        string problem = AllTypes(module);
        Ok(problem == null, "the game can read the module before Coop and the mod have started" + (problem == null ? "" : ": " + problem));
        if (problem != null) return 1;
        Ok(module.GetReferencedAssemblies().All(a => a.Name.StartsWith("TaleWorlds") || a.Name.StartsWith("System") || a.Name == "netstandard" || a.Name == "mscorlib"), "it refers only to the game's DLLs");
        Type type = module.GetType("RaiseYourBannerCoopCompat.SubModule", true);
        object submodule = Activator.CreateInstance(type);
        Action<string, object[]> call = (name, with) => type.GetMethod(name, Any).Invoke(submodule, with);
        call("OnSubModuleLoad", null);
        call("OnApplicationTick", new object[] { 0.1f });
        Ok(Loaded("RaiseYourBannerCoopCompat.Core") == null, "nothing more is loaded before the main menu");

        Assembly mod = null, battle = null;
        if (mode != "nomod") mod = Assembly.LoadFrom(mode == "oldmod" ? Path.Combine(stubs, "oldmod", "Raise your Banner.dll") : Path.Combine(Folder("RYB_MODULE"), "bin", "Win64_Shipping_Client", "Raise your Banner.dll"));
        if (mode != "nocoop") battle = Assembly.LoadFrom(mode == "oldcoop" || mode == "nomark" ? Path.Combine(stubs, mode, "GameInterface.dll") : Path.Combine(coop, "GameInterface.dll"));
        call("OnBeforeInitialModuleScreenSetAsRoot", null);
        call("OnApplicationTick", new object[] { 0.1f });
        call("OnGameStart", new object[] { null, null });
        string file2 = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(dll))), "RaiseYourBannerCoopCompat.log");
        string log = File.Exists(file2) ? File.ReadAllText(file2).Trim() : "";
        Assembly core = Loaded("RaiseYourBannerCoopCompat.Core");

        // A battle outside co-op: the mod's own code has to stay, whatever is missing
        IList list;
        object mission = Mission(out list);
        if (mod != null) Add(mission, mod, "Raise_your_Banner.RYB_Core");
        int before = list.Count;
        call("OnMissionBehaviorInitialize", new[] { mission });
        Ok(list.Count == before && (mod == null || list[0].GetType().Name == "RYB_Core"), "outside co-op a battle stays as it is");

        // A co-op battle
        mission = Mission(out list);
        if (mode == "nomark") Add(mission, Assembly.LoadFrom(Path.Combine(stubs, "nomark", "Missions.dll")), "Missions.Battles.CoopBattleController");
        else if (battle != null) battle.GetType("GameInterface.Services.MapEvents.BattleSpawnGate", true).GetMethod("BeginBattle", Any).Invoke(null, new object[] { "battle" });
        if (mod != null) Add(mission, mod, "Raise_your_Banner.RYB_Core");
        call("OnMissionBehaviorInitialize", new[] { mission });
        string left = string.Join(",", list.Cast<object>().Select(b => b.GetType().Name).ToArray());
        if (mode == "")
        {
            Ok(core != null && AllTypes(core) == null, "in the main menu the rest is loaded and can be read");
            Ok(log.Contains("ready."), "everything it needs was found in these versions of both mods: " + log);
            Ok(left == "Banners", "in a co-op battle this module stands in for the mod (" + left + ")");
            log = File.ReadAllText(file2);
            Ok(log.Contains("settings of this PC: large 1 in") && !log.Contains("ERROR"), "it can read the mod's settings");
            foreach (string name in new[] { "GameInterface", "Raise your Banner", "RaiseYourBannerCoopCompat" })
                Ok(AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name == name) == 1, "one copy of " + name + " in memory");
        }
        else if (mode == "nomod" || mode == "server" || mode == "nocoop")
        {
            Ok(core == null && left == (mode == "nomod" ? "" : "RYB_Core"), "nothing more is loaded, nothing is changed");
            Ok(log.Contains(mode == "server" ? "nothing to do here" : mode == "nomod" ? "nothing to do" : "left alone"), "the log says so: " + log);
        }
        else
        {
            Ok(left == (mode == "nomark" ? "CoopBattleController" : ""), "the mod does nothing in a co-op battle, and neither does this module (" + left + ")");
            Ok(log.Contains(mode == "nocore" ? "is missing. Copy" : "has no ") && log.Contains("does nothing in co-op battles"), "the log says why: " + log);
        }
        Console.WriteLine(_failed == 0 ? "loading: all passed" : "loading: " + _failed + " failed");
        return _failed;
    }
}
