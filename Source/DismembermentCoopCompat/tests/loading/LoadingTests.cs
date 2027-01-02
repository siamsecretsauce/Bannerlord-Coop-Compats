// Starts the module in the order the game uses: every DLL is loaded and all its types are read before any module starts, and Coop's
// and Harmony's DLLs can't be found until Coop itself has loaded them. C# 5, so that it also runs on .NET Framework and Mono.
// Argument "nomod": without Cleave Dismemberment. "nocoop": with it, but without Coop.
// "server": as the dedicated server does it, from Win64_Shipping_Server.
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;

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

    static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "";
        string game = Folder("GAME_BIN"), coop = Folder("COOP_BIN"), dll = Folder("MODULE_DLL");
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
        Type type = module.GetType("DismembermentCoopCompat.SubModule", true);
        object submodule = Activator.CreateInstance(type);
        Action<string, object[]> call = (name, with) => type.GetMethod(name, Any).Invoke(submodule, with);
        // The game's list of engine data, as it is when it starts the modules
        Type xml = Assembly.LoadFrom(Path.Combine(game, "TaleWorlds.ObjectSystem.dll")).GetType("TaleWorlds.ObjectSystem.XmlResource", true);
        var list = (IList)xml.GetField("MbprojXmls").GetValue(null);
        Type entry = list.GetType().GetGenericArguments()[0];
        foreach (string of in new[] { "Native/soln_action_sets", "CleaveDismemberment/soln_action_sets", "CleaveDismemberment/soln_action_types", "RealisticWeather/soln_module_sound" })
        {
            object one = Activator.CreateInstance(entry);
            entry.GetField("ModuleName").SetValue(one, of.Split('/')[0]);
            entry.GetField("Id").SetValue(one, of.Split('/')[1]);
            list.Add(one);
        }
        call("OnSubModuleLoad", null);
        int mods = list.Cast<object>().Count(x => (string)entry.GetField("ModuleName").GetValue(x) == "CleaveDismemberment");
        if (mode == "server")
        {
            Ok(mods == 0 && list.Count == 2, "on the server the mod's animation files are left out, and only those");
            call("OnBeforeInitialModuleScreenSetAsRoot", null);
            call("OnGameStart", new object[] { null, null });
            call("OnApplicationTick", new object[] { 0.1f });
            Ok(Loaded("DismembermentCoopCompat.Core") == null, "and nothing else happens there");
            return _failed;
        }
        Ok(mods == 2 && list.Count == 4, "a player's PC keeps them all");
        call("OnApplicationTick", new object[] { 0.1f });
        Ok(Loaded("DismembermentCoopCompat.Core") == null, "nothing more is loaded before the main menu");
        if (mode != "nomod") Assembly.LoadFrom(Path.Combine(Folder("CLEAVE_BIN"), "CleaveDismemberment.dll"));
        if (mode != "nocoop") Assembly.LoadFrom(Path.Combine(coop, "GameInterface.dll"));
        call("OnBeforeInitialModuleScreenSetAsRoot", null);
        call("OnApplicationTick", new object[] { 0.1f });
        call("OnMissionBehaviorInitialize", new object[] { null });
        string log = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(dll))), "DismembermentCoopCompat.log"));
        if (mode == "nocoop") call("OnGameStart", new object[] { null, null });
        Assembly core = Loaded("DismembermentCoopCompat.Core");
        if (mode != "")
        {
            Ok(core == null, mode == "nomod" ? "without Cleave Dismemberment the rest is not loaded" : "without Coop the rest is not loaded");
            Ok(mode != "nomod" || log.Contains("nothing to do"), "and the log says so");
            return _failed;
        }
        Ok(core != null, "in the main menu the rest is loaded");
        if (core == null) { Console.WriteLine(log); return 1; }
        problem = AllTypes(core);
        Ok(problem == null, "all its types can be read" + (problem == null ? "" : ": " + problem));
        Ok(log.Contains("Cleave Dismemberment found"), "everything it needs was found in this version of the mod: " + log.Trim());
        foreach (string name in new[] { "Common", "GameInterface", "Missions", "0Harmony", "DismembermentCoopCompat" })
            Ok(AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name == name) == 1, "one copy of " + name + " in memory");
        Ok(core.GetTypes().Count(t => t.GetCustomAttributes(false).Any(a => a.GetType().FullName == "ProtoBuf.ProtoContractAttribute")) == 2, "Coop's search for messages finds them");
        Console.WriteLine(_failed == 0 ? "loading: all passed" : "loading: " + _failed + " failed");
        return _failed;
    }
}
