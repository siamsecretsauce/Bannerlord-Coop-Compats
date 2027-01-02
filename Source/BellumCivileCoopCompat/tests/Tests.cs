using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.Library;
using TaleWorlds.ModuleManager;

/// <summary>Runs one group of tests. Each group gets a process of its own, because it starts as another kind of machine.</summary>
static class Tests
{
    public const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static int _failed, _passed;

    public static int Run(string[] args)
    {
        var groups = new Dictionary<string, Action<string[]>>
        {
            ["server"] = ServerTests.Start, ["server-without-screens"] = ServerTests.StartWithoutScreens, ["server-older-mcm"] = ServerTests.OlderMcm, ["server-has-bellum"] = ServerTests.AlreadyRuns,
            ["server-other-version"] = ServerTests.OtherVersion, ["server-lost-bellum"] = ServerTests.LostBellum, ["twice"] = ServerTests.Twice, ["server-session"] = SessionTests.Run,
            ["pc"] = PlayerTests.Run, ["network"] = NetworkTests.Run, ["logic"] = LogicTests.Run,
            ["save"] = SaveTests.Write, ["save-without-bellum"] = SaveTests.ReadWithoutBellum, ["save-before-bellum"] = SaveTests.OldWorld,
        };
        if (args.Length == 0 || !groups.TryGetValue(args[0], out var run)) { Console.WriteLine("Groups: " + string.Join(" ", groups.Keys)); return 2; }
        try { run(args.Skip(1).ToArray()); }
        catch (Exception ex) { _failed++; Console.WriteLine("  FAIL  stopped: " + ex); }
        Console.WriteLine(args[0] + ": " + _passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }

    public static void Check(string what, bool good, object got = null)
    {
        if (good) _passed++; else _failed++;
        Console.WriteLine((good ? "  ok    " : "  FAIL  ") + what + (good || got == null ? "" : " -> " + got));
    }

    public static Type T(string name) => AccessTools.TypeByName(name) ?? throw new Exception("no type " + name);
    public static Type Mod(string name) => Setup.Module.GetType("BellumCivileCoopCompat." + name, true);
    public static object Static(Type type, string member) => type.GetProperty(member, Any)?.GetValue(null) ?? type.GetField(member, Any)?.GetValue(null);
    public static List<string> Logged => ((List<string>)Static(Mod("SubModule"), "Logged")).ToList();
    public static object Call(object target, string method, params object[] arguments)
    {
        var type = target as Type ?? target.GetType();
        var found = AccessTools.GetDeclaredMethods(type).First(m => m.Name == method && m.GetParameters().Length == arguments.Length);
        try { return found.Invoke(target is Type ? null : target, arguments); }
        catch (TargetInvocationException ex) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
    }
}

/// <summary>A Modules folder made of the real modules, and the packed module in it.</summary>
static class Setup
{
    public static Assembly Module;
    public static string Root;

    public static string Folder(string id) => Path.Combine(Root, id);

    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
        foreach (var folder in Directory.GetDirectories(from)) Copy(folder, Path.Combine(to, Path.GetFileName(folder)));
    }

    /// <summary>The game's list of active modules, as the engine fills it from the same SubModule.xml files.</summary>
    public static void Modules(bool original = false, string bellum = null)
    {
        Root = Path.Combine(Path.GetTempPath(), "bellum-coop-tests-" + Environment.ProcessId, "Modules");
        Directory.CreateDirectory(Root);
        AppDomain.CurrentDomain.ProcessExit += (s, e) => { try { Directory.Delete(Path.GetDirectoryName(Root), true); } catch { } };
        Copy(Boot.Value("MODULE"), Folder("BellumCivile.CoopCompat.Community"));
        Copy(Boot.Value("BELLUM_MODULE"), Folder("BellumCivile"));
        foreach (var (id, bin) in new[] { ("Bannerlord.MBOptionScreen", "MCM_BIN"), ("Bannerlord.UIExtenderEx", "UIX_BIN") })
        {
            var to = Path.Combine(Folder(id), "bin", "Win64_Shipping_Client");
            Directory.CreateDirectory(to);
            foreach (var dll in new[] { "MCMv5.dll", "Bannerlord.UIExtenderEx.dll" }.Select(d => Path.Combine(Boot.Value(bin), d)).Where(File.Exists)) File.Copy(dll, Path.Combine(to, Path.GetFileName(dll)));
            File.WriteAllText(Path.Combine(Folder(id), "SubModule.xml"), "<Module><Name value=\"" + id + "\"/><Id value=\"" + id + "\"/><Version value=\"v1.0.0\"/></Module>");
        }
        if (original) { Directory.CreateDirectory(Folder("BellumCivile.CoopCompat")); File.WriteAllText(Path.Combine(Folder("BellumCivile.CoopCompat"), "SubModule.xml"), "<Module><Name value=\"Original\"/><Id value=\"BellumCivile.CoopCompat\"/><Version value=\"v1.17.2\"/></Module>"); }
        if (bellum != null) { var xml = Path.Combine(Folder("BellumCivile"), "SubModule.xml"); File.WriteAllText(xml, File.ReadAllText(xml).Replace("v1.5.10", bellum)); }
        Register();
    }

    public static void Register()
    {
        var active = new Dictionary<string, ModuleInfo>();
        foreach (var folder in Directory.GetDirectories(Root))
        {
            var info = new ModuleInfo();
            info.LoadWithFullPath(folder);
            typeof(ModuleInfo).GetProperty("IsActive", Tests.Any).GetSetMethod(true).Invoke(info, new object[] { true });
            active[info.Id] = info;
        }
        typeof(ModuleHelper).GetField("_loadedModules", Tests.Any).SetValue(null, active);
    }

    /// <summary>Loads the packed DLL of one platform and returns its start-up object.</summary>
    public static object Load(bool server)
    {
        var bin = Path.Combine(Folder("BellumCivile.CoopCompat.Community"), "bin", server ? "Win64_Shipping_Server" : "Win64_Shipping_Client");
        Module = Assembly.LoadFrom(Path.Combine(bin, "BellumCivile.CoopCompat.Community.Core.dll"));
        return Activator.CreateInstance(Assembly.LoadFrom(Path.Combine(bin, "BellumCivile.CoopCompat.Community.dll")).GetType("BellumCivileCoopCompat.Loader", true));
    }

    public static void Coop(bool server)
    {
        Assembly.Load("GameInterface"); Assembly.Load("Coop.Core"); Assembly.Load("SandBox");
        Common.ModInformation.IsServer = server;
    }

    public static Assembly Bellum => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "BellumCivile");
    public static int PatchedByBellum => Harmony.GetAllPatchedMethods().Count(m => Harmony.GetPatchInfo(m).Owners.Contains("com.bellumcivile.patch"));
}
