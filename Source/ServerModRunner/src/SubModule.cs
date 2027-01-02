// Coop Server Mod Runner. Written from scratch. It contains no code from the mods it starts or from Bannerlord Coop:
// it loads the copies that are already installed on the server.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyTitle("Coop Server Mod Runner")]

namespace CoopServerModRunner
{
    /// <summary>
    /// Some campaign mods tell a dedicated server to skip their code. In Coop the server decides the campaign, so they then do
    /// nothing. This starts the two that are known to be safe there and passes the game's start and end calls on to them.
    /// </summary>
    public sealed class SubModule : MBSubModuleBase
    {
        private readonly List<HostedMod> _mods = new List<HostedMod>();
        private bool _menuPassed;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            try
            {
                string bin = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (!string.Equals(Path.GetFileName(bin), "Win64_Shipping_Server", StringComparison.OrdinalIgnoreCase))
                {
                    Log.Line("this is not a dedicated server, nothing is started.");
                    return;
                }

                string own = Path.GetDirectoryName(Path.GetDirectoryName(bin));
                var modules = new ModuleFolders(Path.GetDirectoryName(own));
                // Not ButterLib: it brings old copies of libraries that Coop uses too, and Coop would get those. The two mods don't need it.
                modules.ResolveMissingLibraries("Bannerlord.MBOptionScreen", "Bannerlord.UIExtenderEx", "Bannerlord.Harmony");
                ModSettings.Prepare(own, bin);

                Start(modules, "AutoResolveRebalanced", "AutoResolveRebalanced.dll", "AutoResolveRebalanced.Main", "AutoResolveRebalanced.CustomSettings", "CIMO.AutoResolveRebalanced");
                HostedMod culture = Start(modules, "CulturalIntegration", "CulturalIntegration.dll", "CulturalIntegration.SubModule", "CulturalIntegration.Settings", "com.darkstyleee.culturalintegration");
                if (culture != null) PlayerRealms.Install(culture.Code);
            }
            catch (Exception e) { Log.Line("could not start: " + e.GetBaseException().Message); }
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (_menuPassed) return;
            _menuPassed = true;
            foreach (HostedMod mod in _mods) mod.Pass("OnBeforeInitialModuleScreenSetAsRoot");
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            foreach (HostedMod mod in _mods) mod.Pass("OnGameStart", game, gameStarterObject);
        }

        public override void OnGameEnd(Game game)
        {
            base.OnGameEnd(game);
            foreach (HostedMod mod in _mods) mod.Pass("OnGameEnd", game);
        }

        private HostedMod Start(ModuleFolders modules, string id, string dll, string entry, string settings, string harmonyId)
        {
            HostedMod mod = HostedMod.Start(modules, id, dll, entry, settings, harmonyId);
            if (mod != null) _mods.Add(mod);
            return mod;
        }
    }
}
