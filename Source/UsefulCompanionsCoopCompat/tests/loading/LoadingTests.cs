// Starts the module in the order the game uses: every DLL is loaded and all its types are read before any module starts, and
// Coop's DLLs can't be found until Coop itself has loaded them. Written in C# 5 so that it also runs on .NET Framework and Mono.
using System;
using System.IO;
using System.Linq;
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

    static int Main(string[] arguments)
    {
        string game = Folder("GAME_BIN"), coop = Folder("COOP_BIN"), harmony = Folder("HARMONY_BIN"), dll = Folder("MODULE_DLL");
        Assembly.LoadFrom(Path.Combine(harmony, "0Harmony.dll"));
        // As in the game: its own folder, and what is already in memory under exactly the same name.
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
        {
            Assembly same = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.FullName == request.Name);
            string file = Path.Combine(game, new AssemblyName(request.Name).Name + ".dll");
            return same ?? (new AssemblyName(request.Name).Name.StartsWith("TaleWorlds") && File.Exists(file) ? Assembly.LoadFrom(file) : null);
        };

        Assembly module = Assembly.LoadFrom(dll);
        string problem = AllTypes(module);
        Ok(problem == null, "the game can read the module before Coop has started" + (problem == null ? "" : ": " + problem));
        if (problem != null) return 1;
        Ok(module.GetReferencedAssemblies().All(a => a.Name.StartsWith("TaleWorlds") || a.Name.StartsWith("System") || a.Name == "netstandard" || a.Name == "mscorlib"), "it refers only to the game's DLLs");

        Type type = module.GetType("UsefulCompanionsCoopCompat.SubModule", true);
        object submodule = Activator.CreateInstance(type);
        type.GetMethod("OnSubModuleLoad", Any).Invoke(submodule, null);
        type.GetMethod("OnApplicationTick", Any).Invoke(submodule, new object[] { 0.1f });
        Ok(Loaded("UsefulCompanionsCoopCompat.Core") == null, "without Coop the rest is not loaded");

        Assembly.LoadFrom(Path.Combine(coop, "GameInterface.dll"));   // Coop starts
        type.GetMethod("OnApplicationTick", Any).Invoke(submodule, new object[] { 0.1f });
        Assembly core = Loaded("UsefulCompanionsCoopCompat.Core");
        if (arguments.Length > 0)
        {
            // Run with a copy of the module whose Core DLL was deleted, as an antivirus might do.
            type.GetMethod("OnApplicationTick", Any).Invoke(submodule, new object[] { 0.1f });
            string log = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(dll))), "UsefulCompanionsCoopCompat.log"));
            Ok(core == null && log.Contains("is missing") && log.Contains("antivirus"), "a missing Core DLL: no error in the game, and the log says what to do");
            Console.WriteLine(_failed == 0 ? "loading: all passed" : "loading: " + _failed + " failed");
            return _failed;
        }
        Ok(core != null, "once Coop is there the rest is loaded");
        if (core == null) return 1;
        problem = AllTypes(core);
        int marked = problem != null ? 0 : core.GetTypes().Count(t => t.GetCustomAttributes(false).Any(a => a.GetType().FullName == "ProtoBuf.ProtoContractAttribute"));
        Ok(problem == null, "all its types can be read" + (problem == null ? "" : ": " + problem));
        foreach (string name in new[] { "Common", "GameInterface", "LiteNetLib", "protobuf-net.Core", "UsefulCompanionsCoopCompat" })
        {
            Assembly[] copies = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == name).ToArray();
            Ok(copies.Length == 1, "one copy of " + name + " in memory (" + copies.Length + ")");
        }
        Type command = Loaded("Common").GetType("Common.Messaging.ICommand", true);
        Ok(new[] { "UccRequest", "UccReply" }.All(n => command.IsAssignableFrom(core.GetType("UsefulCompanionsCoopCompat.Net." + n, true))), "its messages are messages to Coop");
        Ok(marked == 2, "Coop's search for messages finds both");
        // Translates every method to machine code, which fails if it uses anything that the game, Coop or this runtime doesn't have.
        int count = 0;
        string broken = null;
        foreach (Type t in module.GetTypes().Concat(core.GetTypes()).Where(t => !t.ContainsGenericParameters))
            foreach (MethodBase m in t.GetMethods(Any | BindingFlags.DeclaredOnly).Cast<MethodBase>().Concat(t.GetConstructors(Any | BindingFlags.DeclaredOnly)).Where(m => !m.IsAbstract && !m.ContainsGenericParameters))
                try { count++; System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); }
                catch (Exception e) { broken = broken ?? t.Name + "." + m.Name + ": " + e.GetBaseException().Message; }
        Ok(broken == null && count > 200, "all " + count + " methods find everything they use" + (broken == null ? "" : ": " + broken));
        Console.WriteLine(_failed == 0 ? "loading: all passed" : "loading: " + _failed + " failed");
        return _failed;
    }
}
