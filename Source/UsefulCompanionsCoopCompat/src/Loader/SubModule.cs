// Useful Companions Coop Compat. Written from scratch; contains no code from Useful Companions, NoHarmony, Bannerlord Coop or any other mod.
// Useful Companions is only used if it is installed, and its members are found by name at run time.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: AssemblyProduct("Useful Companions Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyTitle("Useful Companions Coop Compat")]
[assembly: InternalsVisibleTo("UsefulCompanionsCoopCompat.Core")]
[assembly: InternalsVisibleTo("UsefulCompanionsCoopCompat.Tests")]

namespace UsefulCompanionsCoopCompat
{
    /// <summary>
    /// The part the game loads. The game reads every type of every module's DLL before it starts the first module, so Coop's own DLLs
    /// can't be found yet, and it refuses a module with a type that needs them. This DLL therefore uses nothing of Coop. Everything
    /// else is in UsefulCompanionsCoopCompat.Core.dll, which is loaded as soon as Coop is there. Without Coop it is never loaded, and the
    /// mod is left alone.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        private const string CoreName = "UsefulCompanionsCoopCompat.Core";
        private static readonly string[] CoopFiles = { "Common", "GameInterface", "LiteNetLib", "protobuf-net.Core", "Autofac" };

        private static bool _resolving, _failed, _told, _coop;
        private static Action _menu, _tick;
        private static Action<CampaignGameStarter> _start;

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
            if (Ready()) _menu();
            Tell();
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            _told = false;
            var starter = gameStarterObject as CampaignGameStarter;
            if (starter == null) return;
            if (Ready()) _start(starter);
            // The game drops the saved data of a behaviour that isn't there, at the next save. So if the rest can't start, the orders are still kept.
            if (OnServerFolder && !starter.CampaignBehaviors.Any(b => b.StringId == KeepOrders.SaveId)) starter.AddBehavior(new KeepOrders());
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (Ready()) _tick();
            else if (_failed && Campaign.Current != null) Tell();
        }

        /// <summary>Loads the rest once Coop is there. True when it is loaded.</summary>
        private static bool Ready()
        {
            if (_tick != null) return true;
            if (_failed || !CoopLoaded) return false;
            try
            {
                string file = Path.Combine(Log.BinFolder(), CoreName + ".dll");
                if (!File.Exists(file)) throw new FileNotFoundException(file + " is missing. Copy the whole module folder again, and look whether your antivirus removed the file.");
                Type entry = Assembly.LoadFrom(file).GetType("UsefulCompanionsCoopCompat.Entry", true);
                _menu = (Action)Delegate.CreateDelegate(typeof(Action), Method(entry, "Menu"));
                _start = (Action<CampaignGameStarter>)Delegate.CreateDelegate(typeof(Action<CampaignGameStarter>), Method(entry, "GameStart"));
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

        private static void Tell()
        {
            if (!_failed || _told || OnServerFolder) return;
            _told = true;
            InformationManager.DisplayMessage(new InformationMessage("Useful Companions Coop Compat could not start. Your quartermaster will not buy food. See UsefulCompanionsCoopCompat.log."));
        }

        // Only for the few DLLs the rest needs: the copy in memory, or else the one in the folder that Coop was started from.
        private static Assembly Resolve(object sender, ResolveEventArgs request)
        {
            string name = new AssemblyName(request.Name).Name;
            bool coop = CoopFiles.Contains(name);
            if (!coop && name != "0Harmony" && name != "UsefulCompanionsCoopCompat") return null;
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

    /// <summary>Hands the saved orders back unread. Only used on a server where the rest could not start.</summary>
    internal sealed class KeepOrders : CampaignBehaviorBase
    {
        internal const string SaveId = "UsefulCompanionsCoopCompat.OrdersBehavior"; // the same as OrdersBehavior's

        private string _saved;

        public KeepOrders() : base(SaveId) { }
        public override void RegisterEvents() { }
        public override void SyncData(IDataStore dataStore) { if (_saved == null) _saved = ""; dataStore.SyncData("orders", ref _saved); }
    }
}
