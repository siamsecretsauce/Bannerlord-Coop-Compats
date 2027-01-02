// Coop Settings Sync. Written from scratch; contains no code from Bannerlord Coop, MCM, NoHarmony or any other mod.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]
[assembly: AssemblyTitle("Coop Settings Sync")]
[assembly: AssemblyProduct("Coop Settings Sync")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: InternalsVisibleTo("CoopSettingsSync.Core")]
[assembly: InternalsVisibleTo("CoopSettingsSync.Tests")]

namespace CoopSettingsSync
{
    /// <summary>
    /// The part the game loads. The game reads every type of every module's DLL before it starts the first module, when Coop's own DLLs
    /// can't be found yet, and refuses a module with a type that needs them. So this DLL uses nothing of Coop. Everything else is in
    /// CoopSettingsSync.Core.dll, which is loaded once Coop is there. Without Coop it is never loaded.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        private const string CoreName = "CoopSettingsSync.Core";
        private static readonly string[] CoopFiles = { "Common", "GameInterface", "Coop.Core", "LiteNetLib", "protobuf-net.Core", "Autofac" };

        private static bool _resolving, _failed, _coop;
        private static Action _start, _tick, _stop;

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

        protected override void OnSubModuleUnloaded()
        {
            if (_stop != null) _stop();
            base.OnSubModuleUnloaded();
        }

        private static bool Ready()
        {
            if (_tick != null) return true;
            if (_failed || !CoopLoaded) return false;
            try
            {
                string file = Path.Combine(Log.BinFolder(), CoreName + ".dll");
                if (!File.Exists(file)) throw new FileNotFoundException(file + " is missing. Copy the whole module folder again, and look whether your antivirus removed the file.");
                Type entry = Assembly.LoadFrom(file).GetType("CoopSettingsSync.Entry", true);
                _start = Method(entry, "Start");
                _stop = Method(entry, "Stop");
                _tick = Method(entry, "Tick");
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Line("ERROR: nothing of this module works: " + e.GetBaseException().Message);
                return false;
            }
        }

        private static Action Method(Type entry, string name) { return (Action)Delegate.CreateDelegate(typeof(Action), entry.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)); }

        // Only for the few DLLs the rest needs: the copy in memory, or else the one in the folder that Coop was started from.
        private static Assembly Resolve(object sender, ResolveEventArgs request)
        {
            string name = new AssemblyName(request.Name).Name;
            bool coop = CoopFiles.Contains(name);
            if (!coop && name != "CoopSettingsSync") return null;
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
