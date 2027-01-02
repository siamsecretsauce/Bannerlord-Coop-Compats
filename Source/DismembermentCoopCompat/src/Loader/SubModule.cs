// Dismemberment Coop Compat. Written from scratch; contains no code from Cleave Dismemberment, Bannerlord Coop or any other mod.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyTitle("Dismemberment Coop Compat")]
[assembly: AssemblyProduct("Dismemberment Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: InternalsVisibleTo("DismembermentCoopCompat.Core")]
[assembly: InternalsVisibleTo("DismembermentCoopCompat.Tests")]

namespace DismembermentCoopCompat
{
    /// <summary>
    /// The part the game loads. The game reads every type of every module's DLL before it starts the first module, when Coop's and
    /// Harmony's DLLs can't be found yet, and refuses a module with a type that needs them. So this DLL uses only the game's own.
    /// Everything else is in DismembermentCoopCompat.Core.dll, which is loaded once Coop is there, wherever this module stands in the list.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        private const string CoreName = "DismembermentCoopCompat.Core";
        private static readonly string[] CoopFiles = { "Common", "GameInterface", "Missions", "LiteNetLib", "protobuf-net.Core", "Autofac", "0Harmony" };

        private static bool _resolving, _done, _menu;
        private static Action _battle;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            if (_resolving) return;
            _resolving = true;
            if (Log.BinFolder().EndsWith("_Server", StringComparison.OrdinalIgnoreCase)) { _done = true; SpareTheServer(); return; }
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        /// <summary>
        /// The dedicated server skips the mod's code, but not its data: the game merges the action files of every module in the list and
        /// hands them to the engine. They name 298 animations from the mod's AssetPackages folder, which a server doesn't load. A server
        /// plays no battles, so it can do without. The game has filled this list by now, and the engine asks for the result later.
        /// </summary>
        private static void SpareTheServer()
        {
            try
            {
                int left = XmlResource.MbprojXmls.RemoveAll(x => x.ModuleName == "CleaveDismemberment");
                Log.Line("server: " + (left > 0 ? "left out " + left + " animation files of Cleave Dismemberment, which only players need." : "Cleave Dismemberment has no animation files in the list (it is off, or another patch left them out already)."));
            }
            catch (Exception e) { Log.Line("server: ERROR, Cleave Dismemberment's animation files stay in: " + e.GetBaseException().Message); }
        }

        // By now every module's DLL is loaded, so the order of the list doesn't matter.
        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            _menu = true;
            Begin(false);
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            _menu = true;
            Begin(true);
        }

        // Before any battle, and after Coop has patched the game, which it does when a player joins. See Patches.Install.
        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            try { if (_battle != null) _battle(); }
            catch (Exception e)
            {
                _battle = null;
                Log.Line("ERROR: nothing of this module works, Cleave Dismemberment runs as it does without it: " + e.GetBaseException().Message);
            }
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (_menu && !_done) Begin(false);
        }

        private static void Begin(bool last)
        {
            if (_done) return;
            if (!Loaded("CleaveDismemberment"))
            {
                _done = true;
                Log.Line("Cleave Dismemberment isn't running here, so there is nothing to do.");
                return;
            }
            if (!Loaded("GameInterface"))
            {
                if (last) Log.Once("coop", "Bannerlord Coop isn't running, so Cleave Dismemberment is left alone.");
                return;
            }
            _done = true;
            try
            {
                string file = Path.Combine(Log.BinFolder(), CoreName + ".dll");
                if (!File.Exists(file)) throw new FileNotFoundException(file + " is missing. Copy the whole module folder again, and look whether your antivirus removed the file.");
                Type entry = Assembly.LoadFrom(file).GetType("DismembermentCoopCompat.Entry", true);
                Method(entry, "Start")();
                _battle = Method(entry, "Battle");
            }
            catch (Exception e)
            {
                Log.Line("ERROR: nothing of this module works, Cleave Dismemberment runs as it does without it: " + e.GetBaseException().Message);
            }
        }

        private static Action Method(Type entry, string name) { return (Action)Delegate.CreateDelegate(typeof(Action), entry.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)); }

        private static bool Loaded(string name)
        {
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) if (loaded.GetName().Name == name) return true;
            return false;
        }

        // Only for the few DLLs the rest needs: the copy in memory, or else the one in the folder that Coop was started from.
        private static Assembly Resolve(object sender, ResolveEventArgs request)
        {
            string name = new AssemblyName(request.Name).Name;
            bool coop = CoopFiles.Contains(name);
            if (!coop && name != "DismembermentCoopCompat") return null;
            string folder = null;
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                string other = loaded.GetName().Name;
                if (other == name) return loaded;
                if (other == "GameInterface" && !loaded.IsDynamic) folder = Path.GetDirectoryName(loaded.Location);
            }
            if (!coop || string.IsNullOrEmpty(folder)) return null;
            string file = Path.Combine(folder, name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        }
    }
}
