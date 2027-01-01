// Added in the community edition (v1.18.1).
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.18.1.0")]
[assembly: AssemblyTitle("Bellum Civile Coop Compat (Community Edition)")]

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
                _module = Activator.CreateInstance(Assembly.LoadFrom(Path.Combine(Bin, Core + ".dll")).GetType("BellumCivileCoopCompat.SubModule", true));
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
            // As ServerHost does: a world that had Bellum would lose Bellum's part at the next save.
            var marker = Path.Combine(Module, "bellum-runs-on-this-server.txt");
            if (!(game?.GameType is Campaign) || !File.Exists(marker)) return;
            var text = "The world was not opened, to protect it. Bellum Civile ran on this server before and does not now: " + _problem
                + " Opening the world anyway would lose Bellum's titles, factions, councils and laws at the next save. Put that right, or, to go on without Bellum for good, delete " + marker + ".";
            Write("ERROR: " + text);
            throw new InvalidOperationException(text);
        }

        public override void OnGameEnd(Game game)
        {
            if (_module != null) _end(game);
            base.OnGameEnd(game);
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (_module != null) _tick(dt);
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
            var near = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "0Harmony.dll");
            if (File.Exists(near)) return Assembly.LoadFrom(near);
            var kind = Path.GetFileName(Bin);
            var folders = Directory.GetDirectories(modules);
            foreach (var id in new[] { "Coop", "Bannerlord.Harmony" })
                foreach (var folder in folders.Where(f => string.Equals(Path.GetFileName(f), id, StringComparison.OrdinalIgnoreCase)))
                {
                    var file = Path.Combine(folder, "bin", kind, "0Harmony.dll");
                    if (File.Exists(file)) return Assembly.LoadFrom(file);
                }
            return null;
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
