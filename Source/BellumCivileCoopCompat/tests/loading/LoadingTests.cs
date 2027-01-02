// Starts the module in the order the game uses: every DLL is loaded and all its types are read before any module starts, when
// neither Harmony nor Coop can be found yet. Written in C# 5 so that it also runs on .NET Framework and Mono.
// Argument "without-harmony": Harmony is nowhere, and a world that had Bellum must not be opened.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;

static class LoadingTests
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    const string Name = "BellumCivile.CoopCompat.Community";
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
        bool harmony = args.Length == 0;
        string game = Folder("GAME_BIN"), kind = Environment.GetEnvironmentVariable("KIND") ?? "Win64_Shipping_Server";
        string modules = Path.Combine(Path.GetTempPath(), "bellum-loading-" + Guid.NewGuid().ToString("N"), "Modules"), own = Path.Combine(modules, Name), bin = Path.Combine(own, "bin", kind);
        Directory.CreateDirectory(bin);
        foreach (string file in Directory.GetFiles(Path.Combine(Folder("MODULE"), "bin", kind))) File.Copy(file, Path.Combine(bin, Path.GetFileName(file)));
        if (harmony)
        {
            string coop = Path.Combine(modules, "CoOp", "bin", kind);
            Directory.CreateDirectory(coop);
            File.Copy(Path.Combine(Folder("HARMONY_BIN"), "0Harmony.dll"), Path.Combine(coop, "0Harmony.dll"));
        }
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
        {
            Assembly same = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.FullName == request.Name);
            string file = Path.Combine(game, new AssemblyName(request.Name).Name + ".dll");
            return same ?? (new AssemblyName(request.Name).Name.StartsWith("TaleWorlds") && File.Exists(file) ? Assembly.LoadFrom(file) : null);
        };

        Assembly module = Assembly.LoadFrom(Path.Combine(bin, Name + ".dll"));
        string problem = AllTypes(module);
        Ok(problem == null, "the game can read the module before Harmony and Coop are there" + (problem == null ? "" : ": " + problem));
        if (problem != null) return 1;
        Ok(module.GetReferencedAssemblies().All(a => a.Name.StartsWith("TaleWorlds") || a.Name.StartsWith("System") || a.Name == "netstandard" || a.Name == "mscorlib"), "it refers only to the game's DLLs");
        Type type = module.GetType("BellumCivileCoopCompat.Loader", true);
        object submodule = Activator.CreateInstance(type);
        type.GetMethod("OnSubModuleLoad", Any).Invoke(submodule, null);
        string log = File.ReadAllText(Path.Combine(own, "BellumCoopCompat.log"));
        Assembly core = Loaded(Name + ".Core");
        if (harmony)
        {
            Ok(Loaded("0Harmony") != null, "Harmony is found in Coop's folder");
            Ok(core != null && !log.Contains("could not start"), "the rest is loaded and started");
            if (core != null) { problem = AllTypes(core); Ok(problem == null, "all its types can be read" + (problem == null ? "" : ": " + problem)); }
            // Coop starts: only what it has used so far is in memory. The network part has to load all the same.
            string network = Path.Combine(Folder("COOP_BIN"), "GameInterface.dll");
            Assembly.LoadFrom(network);
            problem = AllTypes(Assembly.LoadFrom(Path.Combine(bin, Name + ".Net.dll")));
            Ok(problem == null, "the network part loads once Coop is there" + (problem == null ? "" : ": " + problem));
            foreach (string name in new[] { "Common", "LiteNetLib" })
                Ok(AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name == name) <= 1, "no second copy of " + name + " in memory");
        }
        else
        {
            Ok(core == null && log.Contains("0Harmony.dll was not found"), "without Harmony it stays off and the log says why");
            Assembly campaigns = Assembly.LoadFrom(Path.Combine(game, "TaleWorlds.CampaignSystem.dll")), corelib = Assembly.LoadFrom(Path.Combine(game, "TaleWorlds.Core.dll"));
            object running = New(corelib.GetType("TaleWorlds.Core.Game", true));
            running.GetType().GetProperty("GameType", Any).GetSetMethod(true).Invoke(running, new[] { New(campaigns.GetType("TaleWorlds.CampaignSystem.Campaign", true)) });
            Ok(Start(type, submodule, running) == null, "a world that never had Bellum is opened");
            object campaign = running.GetType().GetProperty("GameType", Any).GetValue(running, null);
            Type manages = campaigns.GetTypes().First(t => t.Name == "CampaignBehaviorManager"), stores = campaigns.GetTypes().First(t => t.Name == "CampaignBehaviorDataStore");
            object manager = New(manages), store = Activator.CreateInstance(stores, true);
            var saved = (System.Collections.IDictionary)stores.GetField("_behaviorDict", Any).GetValue(store);
            campaign.GetType().GetField("_campaignBehaviorManager", Any).SetValue(campaign, manager);
            manages.GetField("_campaignBehaviorDataStore", Any).SetValue(manager, store);
            Ok(Start(type, submodule, running) == null, "a saved world without Bellum's records is opened");
            foreach (string record in new[] { "FeudalTitleBehavior", "CivilWarResolutionBehavior" }) saved[record] = New(saved.GetType().GetGenericArguments()[1]);
            Ok(Start(type, submodule, running) is InvalidOperationException, "a world with Bellum's records is not opened");
        }
        Console.WriteLine(_failed == 0 ? "loading: all passed" : "loading: " + _failed + " failed");
        return _failed;
    }

#pragma warning disable SYSLIB0050
    static object New(Type type) { return FormatterServices.GetUninitializedObject(type); }

    static Exception Start(Type type, object submodule, object game)
    {
        try { type.GetMethod("OnGameStart", Any).Invoke(submodule, new[] { game, null }); return null; }
        catch (TargetInvocationException e) { return e.InnerException; }
    }
}
