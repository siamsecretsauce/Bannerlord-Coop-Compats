// Combat Animations Coop Compat. Written from scratch; contains no code from Artem's Cinematic Combat, HEMA Combat Animation Overhaul, Bannerlord Coop or any other mod.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyTitle("Combat Animations Coop Compat")]
[assembly: AssemblyProduct("Combat Animations Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: InternalsVisibleTo("CombatAnimationsCoopCompat.Core")]
[assembly: InternalsVisibleTo("CombatAnimationsCoopCompat.Tests")]

namespace CombatAnimationsCoopCompat
{
    /// <summary>
    /// The part the game loads. The game reads every type of every module's DLL before it starts the first module, when Coop's and Harmony's
    /// DLLs can't be found yet, and refuses a module with a type that needs them. So this DLL uses only the game's own DLLs.
    /// On a dedicated server it keeps the animation lists of the combat mods away from the engine, which needs nothing else.
    /// Everything that needs Harmony or Coop is in CombatAnimationsCoopCompat.Core.dll, which is loaded once Coop is there.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        private const string CoreName = "CombatAnimationsCoopCompat.Core";
        private static readonly string[] CoopFiles = { "Common", "GameInterface", "Missions", "Autofac", "0Harmony" };

        private static bool _resolving, _failed, _coop;
        private static Action _start;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            try
            {
                if (!_resolving)
                {
                    _resolving = true;
                    AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                }
                // The engine asks for the animation lists after the last module has started, so the place in the load order doesn't matter.
                if (Log.OnServer) ServerData.Apply(true);
            }
            catch (Exception e) { Log.Once("load", "ERROR while starting: " + e.GetBaseException().Message); }
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            Begin();
        }

        // Once more right before a battle, in case Coop wasn't ready yet when the campaign started.
        public override void OnBeforeMissionBehaviorInitialize(Mission mission)
        {
            base.OnBeforeMissionBehaviorInitialize(mission);
            Begin();
        }

        private static void Begin()
        {
            try
            {
                if (Log.OnServer) ServerData.Apply(false);
                if (Ready()) _start();
            }
            catch (Exception e) { Log.Once("begin", "ERROR while starting: " + e.GetBaseException().Message); }
        }

        private static bool Ready()
        {
            if (_start != null) return true;
            if (_failed || !CoopLoaded) return false;
            try
            {
                string file = Path.Combine(Log.BinFolder(), CoreName + ".dll");
                if (!File.Exists(file)) throw new FileNotFoundException(file + " is missing. Copy the whole module folder again, and look whether your antivirus removed the file.");
                Type entry = Assembly.LoadFrom(file).GetType("CombatAnimationsCoopCompat.Entry", true);
                _start = (Action)Delegate.CreateDelegate(typeof(Action), entry.GetMethod("Start", BindingFlags.Static | BindingFlags.NonPublic));
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Line("ERROR: the co-op fixes for battles and the campaign don't work: " + e.GetBaseException().Message);
                return false;
            }
        }

        // Only for the few DLLs the rest needs: the copy in memory, or else the one in the folder that Coop was started from.
        private static Assembly Resolve(object sender, ResolveEventArgs request)
        {
            string name = new AssemblyName(request.Name).Name;
            bool coop = CoopFiles.Contains(name);
            if (!coop && name != "CombatAnimationsCoopCompat") return null;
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

        private static bool CoopLoaded
        {
            get
            {
                if (!_coop) foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) _coop |= loaded.GetName().Name == "GameInterface";
                return _coop;
            }
        }
    }
}
