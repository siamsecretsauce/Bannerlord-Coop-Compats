// Raise your Banner Coop Compat. Written from scratch; contains no code from Raise your Banner, Bannerlord Coop or any other mod.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: AssemblyTitle("Raise your Banner Coop Compat")]
[assembly: AssemblyProduct("Raise your Banner Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: InternalsVisibleTo("RaiseYourBannerCoopCompat.Core")]
[assembly: InternalsVisibleTo("RaiseYourBannerCoopCompat.Tests")]

namespace RaiseYourBannerCoopCompat
{
    /// <summary>
    /// The part the game loads. It uses only the game's own DLLs, so the game can read it before Coop has started. The rest is in
    /// RaiseYourBannerCoopCompat.Core.dll, loaded in the main menu if both mods are there. If that fails, this part still keeps
    /// Raise your Banner out of co-op battles.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        private const string CoreName = "RaiseYourBannerCoopCompat.Core";

        private static bool _menu, _done, _both;
        private static Action<Mission> _battle;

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

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (_menu && !_done) Begin(false);
        }

        // Called when a battle has loaded, before anyone is in it.
        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            if (!_both) return;
            try
            {
                if (!Battle.IsCoop(mission)) return;
                if (_battle != null) _battle(mission);
                else Battle.TakeOut(mission);
            }
            catch (Exception e)
            {
                Log.Line("ERROR: no banners in this co-op battle: " + e.GetBaseException().Message);
                try { Battle.TakeOut(mission); } catch (Exception) { }
            }
        }

        private static void Begin(bool last)
        {
            if (_done) return;
            if (Log.BinFolder().EndsWith("_Server", StringComparison.OrdinalIgnoreCase))
            {
                _done = true;
                Log.Line("server: nothing to do here, battles run on the players' PCs.");
                return;
            }
            if (Battle.Loaded("Raise your Banner") == null)
            {
                _done = true;
                Log.Line("Raise your Banner isn't running here, so there is nothing to do.");
                return;
            }
            if (Battle.Loaded("GameInterface") == null)
            {
                if (last) Log.Once("coop", "Bannerlord Coop isn't running, so Raise your Banner is left alone.");
                return;
            }
            _done = true;
            _both = true;
            try
            {
                string file = Path.Combine(Log.BinFolder(), CoreName + ".dll");
                if (!File.Exists(file)) throw new FileNotFoundException(file + " is missing. Copy the whole module folder again, and look whether your antivirus removed the file.");
                MethodInfo start = Assembly.LoadFrom(file).GetType("RaiseYourBannerCoopCompat.Entry", true).GetMethod("Start", BindingFlags.Static | BindingFlags.NonPublic);
                _battle = ((Func<Action<Mission>>)Delegate.CreateDelegate(typeof(Func<Action<Mission>>), start))();
            }
            catch (Exception e)
            {
                Log.Line("ERROR: Raise your Banner does nothing in co-op battles, single player is as usual: " + e.GetBaseException().Message);
            }
        }
    }
}
