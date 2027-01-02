// Added in the community edition (v1.18.1).
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.18.3.0")]
[assembly: AssemblyTitle("Bellum Civile Coop Compat (Community Edition)")]
[assembly: AssemblyFileVersion("1.18.3.0")]
[assembly: AssemblyProduct("Bellum Civile Coop Compat (Community Edition)")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]

namespace BellumCivileCoopCompat
{
    /// <summary>
    /// The part the game loads. The game reads every type of every module's DLL before it starts the first module. On a server Harmony
    /// can't be found yet at that moment, and the game then refuses a module with a type that needs it. This DLL therefore uses only the
    /// game's own DLLs. Everything else is in BellumCivile.CoopCompat.Community.Core.dll, which is loaded when this module starts.
    /// </summary>
    public sealed class Loader : MBSubModuleBase
    {
        private const string Core = "BellumCivile.CoopCompat.Community.Core";
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly string Bin = Path.GetDirectoryName(typeof(Loader).Assembly.Location) ?? "";
        private static readonly string Module = Path.GetDirectoryName(Path.GetDirectoryName(Bin) ?? "") ?? "";
        private static readonly string[] CoopFiles = { "Common", "GameInterface", "LiteNetLib", "protobuf-net", "protobuf-net.Core" };
        private static bool _resolving;

        private object _module;
        private Action _menu;
        private Action<Game, IGameStarter> _start;
        private Action<Game> _end;
        private Action<float> _tick;
        private string _problem;
        private int _tickErrors;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            try
            {
                if (!_resolving)
                {
                    _resolving = true;
                    AppDomain.CurrentDomain.AssemblyResolve += (sender, request) => Find(new AssemblyName(request.Name).Name);
                }
                if (Harmony() == null) throw new FileNotFoundException("0Harmony.dll was not found. Harmony has to be installed and turned on.");
                var core = Path.Combine(Bin, Core + ".dll");
                if (!File.Exists(core)) throw new FileNotFoundException(core + " is missing. Copy the whole module folder again, and look whether your antivirus removed the file.");
                _module = Activator.CreateInstance(Assembly.LoadFrom(core).GetType("BellumCivileCoopCompat.SubModule", true));
                _module.GetType().GetField("HasBellum", BindingFlags.Public | BindingFlags.Static).SetValue(null, (Func<Game, bool>)HasBellum);
                _menu = Method<Action>("OnBeforeInitialModuleScreenSetAsRoot");
                _start = Method<Action<Game, IGameStarter>>("OnGameStart");
                _end = Method<Action<Game>>("OnGameEnd");
                _tick = Method<Action<float>>("OnApplicationTick");
                Method<Action>("OnSubModuleLoad")();
            }
            catch (Exception ex)
            {
                _module = null;
                _problem = ex.GetBaseException().Message;
                Write("ERROR: this module could not start, so Bellum Civile does NOT run in co-op: " + _problem);
            }
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (_module != null) { _menu(); return; }
            try { InformationManager.DisplayMessage(new InformationMessage("Bellum Civile Coop Compat could not start: " + _problem)); }
            catch { }
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            if (_module != null) { _start(game, gameStarterObject); return; }
            if (!string.Equals(Path.GetFileName(Bin), "Win64_Shipping_Server", StringComparison.OrdinalIgnoreCase) || !HasBellum(game)) return;
            var text = "The world was not opened, to protect it. It contains Bellum Civile's titles, factions, councils and laws, and Bellum can't run now: "
                + _problem + " The next save would lose them. Put that right. To go on without Bellum for good, turn this module off.";
            Write("ERROR: " + text);
            throw new InvalidOperationException(text);
        }

        /// <summary>The save being opened holds Bellum's records (never so for a new campaign). Read from the save itself, without Bellum.</summary>
        public static bool HasBellum(Game game)
        {
            const BindingFlags own = Any | BindingFlags.DeclaredOnly;
            try
            {
                if (!(game?.GameType is Campaign campaign)) return false;
                var manager = Field(typeof(Campaign), "_campaignBehaviorManager", own).GetValue(campaign);
                var store = manager == null ? null : Field(manager.GetType(), "_campaignBehaviorDataStore", own).GetValue(manager);
                return store != null && Field(store.GetType(), "_behaviorDict", own).GetValue(store) is System.Collections.IDictionary saved
                    && saved.Contains("FeudalTitleBehavior") && saved.Contains("CivilWarResolutionBehavior");
            }
            catch (Exception ex) { Write("The save could not be checked for Bellum's records: " + ex.Message); return false; }
        }

        private static FieldInfo Field(Type type, string name, BindingFlags flags) => type.GetField(name, flags) ?? throw new MissingFieldException(type.Name, name);

        public override void OnGameEnd(Game game)
        {
            if (_module != null) _end(game);
            base.OnGameEnd(game);
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (_module == null || _tickErrors >= 20) return;
            try { _tick(dt); }
            catch (Exception ex) { if (++_tickErrors <= 3) Write("ERROR: " + ex); }
        }

        private T Method<T>(string name) where T : class
        {
            var types = typeof(T).GetMethod("Invoke").GetParameters().Select(p => p.ParameterType).ToArray();
            return (T)(object)Delegate.CreateDelegate(typeof(T), _module, _module.GetType().GetMethod(name, Any, null, types, null));
        }

        // The one in memory, or else the one that Coop or the Harmony module has for this kind of machine. The copy made for
        // players' PCs can't patch on a server, so only the same bin folder is looked in.
        private static Assembly Harmony()
        {
            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                if (loaded.GetName().Name == "0Harmony") return loaded;
            var modules = Path.GetDirectoryName(Module);
            if (string.IsNullOrEmpty(modules) || !Directory.Exists(modules)) return null;
            var kind = Path.GetFileName(Bin);
            var folders = Directory.GetDirectories(modules);
            foreach (var id in new[] { "Coop", "Bannerlord.Harmony" })
                foreach (var folder in folders.Where(f => string.Equals(Path.GetFileName(f), id, StringComparison.OrdinalIgnoreCase)))
                {
                    var file = Path.Combine(folder, "bin", kind, "0Harmony.dll");
                    if (File.Exists(file)) return Assembly.LoadFrom(file);
                }
            var near = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "0Harmony.dll");
            return File.Exists(near) ? Assembly.LoadFrom(near) : null;
        }

        // The network part needs a few of Coop's DLLs, and Coop may not have used them all yet: the one in memory, or else the one in
        // the folder Coop was started from. Nothing else is answered.
        private static Assembly Find(string name)
        {
            if (name == "0Harmony") return Harmony();
            if (!CoopFiles.Contains(name)) return null;
            string folder = null;
            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                var other = loaded.GetName().Name;
                if (other == name) return loaded;
                if (other == "GameInterface" && !loaded.IsDynamic) folder = Path.GetDirectoryName(loaded.Location);
            }
            var file = string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, name + ".dll");
            return file != null && File.Exists(file) ? Assembly.LoadFrom(file) : null;
        }

        private static void Write(string text)
        {
            try { Debug.Print("[BellumCivile.CoopCompat] " + text); }
            catch { }
            try { File.AppendAllText(Path.Combine(Module, "BellumCoopCompat.log"), DateTime.Now.ToString("HH:mm:ss ") + text + Environment.NewLine); }
            catch { }
        }
    }
}
