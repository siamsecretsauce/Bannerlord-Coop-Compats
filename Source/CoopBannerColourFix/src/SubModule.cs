// Coop Banner Colour Fix. Written from scratch; contains no code from Banner Editor, Bannerlord Coop or any
// other mod. Every game and Coop type is found by name at run time, and Banner Editor is not used at all.
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyTitle("Coop Banner Colour Fix")]

namespace CoopBannerColourFix
{
    public sealed class SubModule : MBSubModuleBase
    {
        private static bool _tickBroken;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            Start(false);
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            Start(false);
        }

        // A dedicated server may never reach the main menu, so this is the last chance to start.
        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            Start(true);
            try { Remember(gameStarterObject); }
            catch (Exception e) { Log.Once("remember", "colours are not saved with the world: " + e.GetBaseException().Message); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Remember(IGameStarter starter)
        {
            var campaign = starter as CampaignGameStarter;
            if (campaign != null) campaign.AddBehavior(new ColourMemory());
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);
            if (_tickBroken) return;
            try { EditWatch.Tick(); }
            catch (Exception e)
            {
                _tickBroken = true;
                Log.Line("edit check switched off: " + e.GetBaseException().Message);
            }
        }

        private static void Start(bool lastTry)
        {
            try { Install(lastTry); }
            catch (Exception e)
            {
                // Also reached when Harmony itself is missing, because Install is never inlined here.
                if (lastTry) Log.Once("start", "could not start, nothing is changed: " + e.GetBaseException().Message);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Install(bool lastTry) { LoadGuard.Install(lastTry); }
    }
}
