// Coop Reinforcements. Written from scratch; contains no code from Reinforcement System, Bannerlord Coop or any other mod.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyProduct("Coop Reinforcements")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyTitle("Coop Reinforcements")]
[assembly: InternalsVisibleTo("CoopReinforcements.Core")]
[assembly: InternalsVisibleTo("CoopReinforcements.Tests")]

namespace CoopReinforcements
{
    /// <summary>
    /// The part the game loads. The game reads every type of every module's DLL before it starts the first module, so Coop's own DLLs
    /// can't be found yet, and it refuses a module with a type that needs them. This DLL therefore uses nothing of Coop. Everything
    /// else is in CoopReinforcements.Core.dll, which is loaded as soon as Coop is there. Without Coop it is never loaded, and the
    /// mod is left alone.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        private const string CoreName = "CoopReinforcements.Core";
        private static readonly string[] CoopFiles = { "Common", "GameInterface", "Missions", "LiteNetLib", "protobuf-net.Core", "Autofac" };

        private static bool _resolving, _failed, _coop;
        private static Action _start, _tick;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            if (!_resolving)
            {
                _resolving = true;
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
            }
            Ready();
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (Ready()) _start();
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            if (Ready()) _start();
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (Ready()) _tick();
        }

        /// <summary>Loads the rest once Coop is there. True when it is loaded.</summary>
        private static bool Ready()
        {
            if (!OnServerFolder) return false;   // only a server decides who joins a battle
            if (_tick != null) return true;
            if (_failed || !CoopLoaded) return false;
            try
            {
                string file = Path.Combine(Log.BinFolder(), CoreName + ".dll");
                if (!File.Exists(file)) throw new FileNotFoundException(file + " is missing. Copy the whole module folder again, and look whether your antivirus removed the file.");
                Type entry = Assembly.LoadFrom(file).GetType("CoopReinforcements.Entry", true);
                _start = (Action)Delegate.CreateDelegate(typeof(Action), Method(entry, "Start"));
                _tick = (Action)Delegate.CreateDelegate(typeof(Action), Method(entry, "Tick"));
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Line("ERROR: nothing of this module works: " + e.GetBaseException().Message);
                return false;
            }
        }

        private static MethodInfo Method(Type entry, string name) { return entry.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }

        // Only for the few DLLs the rest needs: the copy in memory, or else the one in the folder that Coop was started from.
        private static Assembly Resolve(object sender, ResolveEventArgs request)
        {
            string name = new AssemblyName(request.Name).Name;
            bool coop = CoopFiles.Contains(name);
            if (!coop && name != "0Harmony" && name != "CoopReinforcements") return null;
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

        /// <summary>Whether Coop is running at all. Uses no Coop type.</summary>
        internal static bool CoopLoaded
        {
            get
            {
                if (!_coop) foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) _coop |= loaded.GetName().Name == "GameInterface";
                return _coop;
            }
        }

        internal static readonly bool OnServerFolder = string.Equals(Path.GetFileName(Log.BinFolder()), "Win64_Shipping_Server", StringComparison.OrdinalIgnoreCase);
    }
}
