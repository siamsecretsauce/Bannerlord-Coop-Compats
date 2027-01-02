// Added in the community edition (v1.18.0). Contains no code from Bellum Civile: it starts the copy that is installed on the server.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace BellumCivileCoopCompat
{
    // Dedicated server: runs the installed Bellum Civile where the server skipped it.
    //
    // Bellum only ships a build for players' PCs (bin\Win64_Shipping_Client). A dedicated server looks in
    // bin\Win64_Shipping_Server, finds nothing and goes on without Bellum's code; server tools mark such a module
    // "DedicatedServerType none" for the same reason. Bellum then decides nothing anywhere, because this module keeps players'
    // PCs from deciding.
    //
    // So this module loads that DLL itself, while modules are starting: the game collects what can be saved right after that
    // (SaveManager.InitializeGlobalDefinitionContext), and finds Bellum's records as if the server had loaded it. It then
    // passes the game's calls on to Bellum's own start-up class. Left out are its screens: UIExtenderEx, the War Sails kingdom
    // screen, the betrothal pop-up and the war score widget. Where the server already runs Bellum, nothing is done here.
    public static class ServerHost
    {
        private const string Entry = "BellumCivile.SubModule", BellumHarmony = "com.bellumcivile.patch", Id = "modderlords.bellumcivile.coopcompat.host";

        private static MBSubModuleBase _bellum;
        private static bool _menuPassed;
        private static readonly List<string> Complaints = new List<string>();

        /// <summary>This module started Bellum on this server.</summary>
        public static bool Hosting => _bellum != null;

        /// <summary>Why Bellum does not run on this server, or null.</summary>
        public static string Problem { get; private set; }

        public static void Start()
        {
            if (!Installed.OnDedicatedServer) return;
            try
            {
                if (Installed.Loaded(Installed.Bellum))
                {
                    SubModule.Log("Server: it already runs Bellum Civile by itself. Nothing to start.");
                    LetCoopRead(new Harmony(Id));
                    return;
                }
                if (!Installed.IsActive(Installed.Bellum, assumeWhenUnknown: true)) { Fail("Bellum Civile is not turned on in the server's mod list."); return; }
                var version = Installed.Version(Installed.Bellum);
                if (!Installed.IsMade(version)) { Fail("Bellum Civile " + (version ?? "(unknown version)") + " is installed, and only " + Installed.Made + " is started, to keep the world safe."); return; }
                var file = Installed.FindDll(Installed.Bellum, "BellumCivile.dll");
                if (file == null) { Fail("BellumCivile.dll was not found in the server's Modules folder (looked in bin\\Win64_Shipping_Server and bin\\Win64_Shipping_Client)."); return; }

                ResolveLibraries();
                foreach (var library in new[] { "0Harmony", "MCMv5", "Bannerlord.UIExtenderEx" })
                {
                    // The module's own copy before one a server tool put beside the engine, which can be older than Bellum needs.
                    try { if (!Installed.Loaded(library) && (OwnCopy(library) is string own)) Assembly.LoadFrom(own); else Assembly.Load(library); }
                    catch (Exception) { Fail(library + ".dll was not found. Copy Harmony, Mod Configuration Menu and UIExtenderEx into the server's Modules folder too (Bellum needs them)."); return; }
                }

                var code = Assembly.LoadFrom(file);
                var harmony = new Harmony(Id);
                WithoutScreens(harmony, code);
                LetCoopRead(harmony);
                ServerSettings.Load(harmony, code);
                _bellum = (MBSubModuleBase)Activator.CreateInstance(code.GetType(Entry, true));
                Call("OnSubModuleLoad");

                var count = Patched();
                if (count == 0) { Stop("it started but changed nothing in the game"); return; }
                SubModule.Log("Server: Bellum Civile " + version + " runs on this server, started from " + file + " (" + count + " game methods changed"
                    + (Complaints.Count > 0 ? ", " + Complaints.Count + " of its patches not applied" : "") + ").");
                foreach (var complaint in Complaints) SubModule.Log("Server: Bellum says: " + complaint);
            }
            catch (Exception ex) { Stop(ex.GetBaseException().GetType().Name + ": " + ex.GetBaseException().Message); }
        }

        /// <summary>
        /// The save being opened holds Bellum's records and Bellum does not run: the next save would be missing them for good.
        /// So the world isn't opened. A new campaign, or a world that never had Bellum, always opens.
        /// </summary>
        public static void RefuseLoss(Func<Game, bool> hasBellum, Game game)
        {
            if (!Installed.OnDedicatedServer || _bellum != null || Problem == null && Installed.Loaded(Installed.Bellum) || !hasBellum(game)) return;
            var text = "The world was not opened, to protect it. It contains Bellum Civile's titles, factions, councils and laws, and Bellum can't run now: "
                + (Problem ?? Installed.Warnings.FirstOrDefault()) + " The next save would lose them. Put that right. To go on without Bellum for good, turn this module off.";
            SubModule.Log("ERROR: " + text);
            throw new InvalidOperationException(text);
        }

        /// <summary>The game is starting: after every module before this one, so Bellum builds on the models they set.</summary>
        public static void GameStart(Game game, IGameStarter starter)
        {
            if (_bellum == null) return;
            try
            {
                if (starter is CampaignGameStarter before && Behaviours(before) > 0) { SubModule.Log("Server: Bellum's behaviours are there already; not added again."); return; }
                Call("OnGameStart", game, starter);
                if (starter is CampaignGameStarter campaign)
                {
                    SubModule.Log("Server: Bellum Civile joined the campaign (" + Behaviours(campaign) + " behaviours, " + Patched() + " game methods changed).");
                }
            }
            catch (Exception ex)
            {
                // Half a Bellum would write half its state over the world's.
                Problem = "Bellum Civile could not join the campaign: " + ex.GetBaseException().Message;
                SubModule.Log("ERROR: " + Problem + " Stop the server without saving and restore the last save. " + ex);
                throw;
            }
        }

        public static void Menu()
        {
            if (_bellum == null || _menuPassed) return;
            _menuPassed = true;
            Pass("OnBeforeInitialModuleScreenSetAsRoot");
        }

        public static void GameEnd(Game game) => Pass("OnGameEnd", game);

        private static void Pass(string method, params object[] arguments)
        {
            if (_bellum == null) return;
            try { Call(method, arguments); }
            catch (Exception ex) { SubModule.Log("Server: Bellum's " + method + " failed: " + ex.GetBaseException().Message); }
        }

        private static void Fail(string why)
        {
            Problem = why;
            SubModule.Log("ERROR: Bellum Civile does NOT run on this server: " + why);
        }

        private static void Stop(string why)
        {
            _bellum = null;
            try { new Harmony(Id).UnpatchAll(BellumHarmony); }
            catch { }
            Fail(why);
        }

        private static int Patched() => Harmony.GetAllPatchedMethods().Count(m => Harmony.GetPatchInfo(m)?.Owners.Contains(BellumHarmony) == true);

        private static int Behaviours(CampaignGameStarter starter) => starter.CampaignBehaviors.Count(b => b.GetType().Assembly == _bellum.GetType().Assembly);

        private static void Call(string method, params object[] arguments)
        {
            var found = AccessTools.DeclaredMethod(_bellum.GetType(), method);
            if (found == null) return;
            try { found.Invoke(_bellum, arguments); }
            catch (TargetInvocationException ex) when (ex.InnerException != null) { throw ex.InnerException; }
        }

        // What Bellum itself needs: the module that brings it. Nothing else may be looked up here, see below.
        private static readonly Dictionary<string, string> Libraries = new Dictionary<string, string> { { "MCMv5", "Bannerlord.MBOptionScreen" }, { "Bannerlord.UIExtenderEx", "Bannerlord.UIExtenderEx" } };

        // Not Harmony: the copy made for players' PCs can't patch on a server's .NET, and the server has its own, which this module uses.
        private static string OwnCopy(string library) => Libraries.TryGetValue(library, out var module) ? Installed.FindDll(module, library + ".dll") : null;

        // Bellum's libraries: the server lists their modules but does not load them, as they too are for players' PCs.
        // .NET asks this for every DLL that anything in the server misses, Coop's included, and the first answer counts for good. The
        // server's own module, which knows where Coop's are, starts later. Up to 1.18.3 ButterLib's folder was looked in too, so Coop got
        // ButterLib's old Serilog and could not open any world.
        private static void ResolveLibraries()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
            {
                try
                {
                    var name = new AssemblyName(request.Name).Name;
                    foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                        if (loaded.GetName().Name == name) return loaded;
                    var file = OwnCopy(name) ?? CoopsCopy(name);
                    return file == null ? null : Assembly.LoadFrom(file);
                }
                catch (Exception) { return null; }
            };
        }

        // .NET also remembers when nobody had an answer. Coop's log library is asked for as soon as somebody looks through Coop's types,
        // which can be before the server's own module has started. So it is answered here, with Coop's copy and no other.
        private static string CoopsCopy(string library)
        {
            if (library != "Serilog" && !library.StartsWith("Serilog.", StringComparison.Ordinal)) return null;
            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (loaded.IsDynamic || loaded.GetName().Name != "Common" && loaded.GetName().Name != "GameInterface" || string.IsNullOrEmpty(loaded.Location)) continue;
                var file = Path.Combine(Path.GetDirectoryName(loaded.Location), library + ".dll");
                if (File.Exists(file)) return file;
            }
            return null;
        }

        // ---- Bellum's start-up, without what needs a screen ----

        private static void WithoutScreens(Harmony harmony, Assembly code)
        {
            var start = AccessTools.DeclaredMethod(code.GetType(Entry, true), "OnSubModuleLoad");
            _taken = 0;
            harmony.Patch(start, transpiler: new HarmonyMethod(typeof(ServerHost), nameof(StartTranspiler)));
            if (_taken != 5) throw new InvalidOperationException("its start-up code is not the one this module knows (" + _taken + " of 5 places)");
            var widget = AccessTools.DeclaredMethod(code.GetType("BellumCivile.Behaviors.WarScoreMapWidgetBehavior", true), "RegisterEvents");
            harmony.Patch(widget, prefix: new HarmonyMethod(typeof(ServerHost), nameof(No)));
            var log = AccessTools.DeclaredMethod(code.GetType("BellumCivile.BellumCivileLogger", true), "Log", new[] { typeof(string) });
            harmony.Patch(log, postfix: new HarmonyMethod(typeof(ServerHost), nameof(Heard)));
        }

        // Coop looks at the attributes of every type of every loaded DLL for its network messages. One of Bellum's (the war score
        // widget's) is from the game's screen library. Where a server has no such library, that look throws, and Coop could not
        // start its session: a type that can't be read is no network message.
        internal static void LetCoopRead(Harmony harmony)
        {
            var mapper = AccessTools.TypeByName("Common.Serialization.SerializableTypeMapper");
            if (mapper == null) return;
            var asks = AccessTools.Method(typeof(MemberInfo), nameof(MemberInfo.IsDefined), new[] { typeof(Type), typeof(bool) });
            var count = 0;
            foreach (var method in new[] { mapper }.Concat(mapper.GetNestedTypes(AccessTools.all)).SelectMany(AccessTools.GetDeclaredMethods))
            {
                if (method.ReturnType != typeof(bool) || method.ContainsGenericParameters || method.GetParameters() is var p && (p.Length != 1 || p[0].ParameterType != typeof(Type))) continue;
                if (!PatchProcessor.GetOriginalInstructions(method).Any(c => c.operand is MethodInfo m && m.Name == asks.Name && m.GetParameters().Length == 2)) continue;
                harmony.Patch(method, finalizer: new HarmonyMethod(typeof(ServerHost), nameof(Unreadable)));
                count++;
            }
            if (count == 0) SubModule.Log("Server: Coop's search for network messages has changed shape. If Coop stops with a missing TaleWorlds.MountAndBlade.View, tell the makers of this module.");
        }

        private static Exception Unreadable(Exception __exception, ref bool __result)
        {
            if (!(__exception is FileNotFoundException || __exception is TypeLoadException || __exception is FileLoadException)) return __exception;
            __result = false;
            return null;
        }

        private static int _taken;

        private static IEnumerable<CodeInstruction> StartTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            _taken = 0;   // Harmony reads a method again each time another patch joins it
            foreach (var code in instructions)
            {
                var called = code.operand as MethodInfo;
                var type = called?.DeclaringType?.FullName;
                string instead = null;
                if (type == "Bannerlord.UIExtenderEx.UIExtender") instead = called.Name == "Create" ? nameof(NoScreens) : called.Name == "Register" ? nameof(NoRegister) : called.Name == "Enable" ? nameof(NoEnable) : null;
                else if (type == "BellumCivile.Patches.BetrothalOfferPopupPatch" && called.Name == "Initialize") instead = nameof(Nothing);
                else if (called != null && called.Name == "GetTypes" && typeof(Assembly).IsAssignableFrom(called.DeclaringType)) instead = nameof(TypesOf);
                if (instead != null)
                {
                    code.opcode = OpCodes.Call;
                    code.operand = AccessTools.Method(typeof(ServerHost), instead);
                    _taken++;
                }
                yield return code;
            }
        }

        // In place of UIExtender.Create, Register and Enable. Bellum's War Sails screen patch leaves too when there is no extender.
        public static object NoScreens(string module) => null;
        public static void NoRegister(object extender, Assembly assembly) { }
        public static void NoEnable(object extender) { }
        public static void Nothing() { }
        private static bool No() => false;

        /// <summary>What of Bellum can load here. A screen class whose libraries a server lacks must not stop the rest.</summary>
        public static Type[] TypesOf(Assembly assembly)
        {
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t != null).ToArray(); }
        }

        private static void Heard(string message)
        {
            if (message == null || !message.StartsWith("Failed", StringComparison.Ordinal) || Complaints.Count >= 50) return;
            var line = message.Split('\n')[0].Trim();
            lock (Complaints) Complaints.Add(line.Length > 300 ? line.Substring(0, 300) : line);
        }
    }
}
