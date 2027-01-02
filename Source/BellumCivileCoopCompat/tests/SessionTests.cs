using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Autofac;

/// <summary>
/// Opening a world on a dedicated server, with the folders and the order of a real one: ButterLib is installed (it brings an old Serilog),
/// this module starts before the server's own module, and only that one knows where Coop's DLLs are. Coop then builds its session and
/// compiles its generated code, which fails if the wrong copy of a library is in memory.
/// </summary>
static class SessionTests
{
    static string _coop;

    public static void Run(string[] _)
    {
        Boot.WithoutCoop = true;
        Setup.Modules();
        Folders();
        object module = Setup.Load(server: true);
        // Something has to have been loaded from a path before, as in the game, whose loader does it with every module.
        Tests.Call(module, "OnSubModuleLoad");
        Tests.Check("the module starts Bellum", Tests.Logged.Any(l => l.StartsWith("Server: Bellum Civile v1.5.10 runs on this server")), string.Join(" | ", Tests.Logged));
        // The server's own module starts now.
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
        {
            string file = Path.Combine(_coop, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(file) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(file) : null;
        };
        Session(module);
    }

    static void Folders()
    {
        _coop = Path.Combine(Setup.Folder("Coop"), "bin", "Win64_Shipping_Server");
        Directory.CreateDirectory(_coop);
        foreach (string file in Directory.GetFiles(Boot.Value("COOP_BIN"), "*.dll"))
            if (!Path.GetFileName(file).StartsWith("System.")) File.Copy(file, Path.Combine(_coop, Path.GetFileName(file)));
        File.Copy(Path.Combine(Boot.Value("HARMONY_BIN"), "0Harmony.dll"), Path.Combine(_coop, "0Harmony.dll"), true);
        File.WriteAllText(Path.Combine(Setup.Folder("Coop"), "SubModule.xml"), "<Module><Name value=\"Coop\"/><Id value=\"Coop\"/><Version value=\"v0.1.9\"/></Module>");
        string butter = Path.Combine(Setup.Folder("Bannerlord.ButterLib"), "bin", "Win64_Shipping_Client");
        Directory.CreateDirectory(butter);
        foreach (string file in Directory.GetFiles(Boot.Value("BUTTERLIB_BIN"), "*.dll")) File.Copy(file, Path.Combine(butter, Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(Setup.Folder("Bannerlord.ButterLib"), "SubModule.xml"), "<Module><Name value=\"ButterLib\"/><Id value=\"Bannerlord.ButterLib\"/><Version value=\"v2.12.0\"/></Module>");
        // A server's Coop folder also holds stand-ins for the game's screen libraries.
        foreach (string screen in new[] { "TaleWorlds.MountAndBlade.View", "TaleWorlds.ScreenSystem", "TaleWorlds.MountAndBlade.GauntletUI", "TaleWorlds.PlayerServices" })
        {
            string file = Path.Combine(_coop, screen + ".dll");
            if (File.Exists(Path.Combine(Boot.Value("GAME_BIN"), screen + ".dll"))) continue;
            var made = new System.Reflection.Emit.PersistedAssemblyBuilder(new AssemblyName(screen) { Version = new Version(1, 0, 0, 0) }, typeof(object).Assembly);
            made.DefineDynamicModule(screen);
            made.Save(file);
        }
        // Older copies of Coop's libraries lie among the game's own files here. On a server Coop's are used.
        foreach (string file in Directory.GetFiles(_coop)) if (Path.GetFileName(file) != "0Harmony.dll") Boot.Missing.Add(Path.GetFileNameWithoutExtension(file));
        Setup.Register();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Session(object module)
    {
        foreach (string name in new[] { "Common", "GameInterface", "Missions", "Coop.Core" }) Assembly.Load(name);
        Tests.Call(module, "OnBeforeInitialModuleScreenSetAsRoot");
        Common.ModInformation.IsServer = true;
        Logger();
        Assembly serilog = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "Serilog");
        Tests.Check("Coop gets its own Serilog, not ButterLib's", serilog.GetName().Version.Major == 4 && Path.GetDirectoryName(serilog.Location) == _coop, serilog.GetName().Version + " from " + serilog.Location.Replace(Setup.Root, ""));
        List<string> wrong = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.Location.Contains("Bannerlord.ButterLib")).Select(a => a.GetName().Name).ToList();
        Tests.Check("nothing of ButterLib is loaded", wrong.Count == 0, string.Join(", ", wrong));
        Compile();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Logger() { Common.Logging.LogManager.GetLogger<object>().Debug("hello"); }

    /// <summary>The step at which a real server stopped (CoopartiveMultiplayerExperience.StartAsServerCore, GameInterface.PatchAll, AutoSyncBuilder.Build).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Compile()
    {
        // Coop's own AutoSyncModule and its parts. One library of the game's screens may be missing here, so only what can be read is used.
        Assembly coop = typeof(GameInterface.AutoSync.IAutoSync).Assembly;
        Type[] readable;
        try { readable = coop.GetTypes(); } catch (ReflectionTypeLoadException e) { readable = e.Types.Where(t => t != null).ToArray(); }
        readable = readable.Where(t => { try { return t.Namespace != null && t.GetInterfaces() != null; } catch (Exception e) when (e is FileNotFoundException || e is TypeLoadException) { return false; } }).ToArray();
        var builder = new ContainerBuilder();
        builder.RegisterInstance(new HarmonyLib.Harmony("session"));
        foreach (Type type in readable.Where(t => t.IsClass && !t.IsAbstract && !t.IsGenericType && (t.Namespace == "GameInterface.AutoSync" || t.Namespace == "GameInterface.AutoSync.Builders") && !t.IsNested)) builder.RegisterType(type).AsSelf().SingleInstance();
        // War Sails isn't here, so Coop leaves its ships out as it does without that DLC.
        List<Type> parts = readable.Where(t => t.IsClass && !t.IsAbstract && !t.IsGenericType && t.GetInterface("IAutoSync") != null && t.Name != "ShipSync").ToList();
        foreach (Type type in parts) builder.RegisterType(type).AsSelf().SingleInstance();
        // Stand-ins for the rest of Coop (network, object lists), which has nothing to do here.
        foreach (Type part in readable.Where(t => t.Namespace.StartsWith("GameInterface.AutoSync")).Concat(parts).SelectMany(t => t.GetConstructors()).SelectMany(c => c.GetParameters()).Select(q => q.ParameterType).Where(t => t.IsInterface).Distinct())
            builder.RegisterInstance(typeof(Nobody).GetMethod("Of").MakeGenericMethod(part).Invoke(null, null)).As(part);
        IContainer container = builder.Build();
        Activator.CreateInstance(coop.GetType("GameInterface.Surrogates.SurrogateCollection", true), true);
        foreach (Type type in parts) container.Resolve(type);
        int syncs = parts.Count;
        Assembly made = container.Resolve<GameInterface.AutoSync.Builders.AutoSyncBuilder>().Build();
        int types = made.GetTypes().Length;
        Tests.Check("Coop can compile its generated code (" + syncs + " parts, " + types + " types)", types > 100, types);
    }
}

/// <summary>Stands in for a part of Coop that has nothing to do here. Every question gets "yes" or nothing.</summary>
public class Nobody : DispatchProxy
{
    public static T Of<T>() where T : class { return Create<T, Nobody>(); }
    protected override object Invoke(MethodInfo method, object[] arguments)
    {
        for (int i = 0; i < arguments.Length; i++) if (method.GetParameters()[i].IsOut) arguments[i] = null;
        // Coop sends what it can by value, and the game's own objects by their number.
        if (method.ReturnType == typeof(bool)) return !(arguments.Length == 1 && arguments[0] is Type type && ProtoBuf.Meta.RuntimeTypeModel.Default.CanSerialize(type));
        return method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null;
    }
}
