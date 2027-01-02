using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;

[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyFileVersion("1.0.2.0")]
[assembly: AssemblyProduct("Useful Companions Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyTitle("Useful Companions Coop Compat")]
[assembly: InternalsVisibleTo("UsefulCompanionsCoopCompat.Tests")]

namespace UsefulCompanionsCoopCompat
{
    /// <summary>What the loader (SubModule) calls. Only used when Coop is there.</summary>
    internal static class Entry
    {
        private static int _tickErrors;

        internal static void Menu()
        {
            if (!SubModule.OnServerFolder) InstallPlayerSide();
        }

        internal static void GameStart(CampaignGameStarter starter)
        {
            if (SubModule.OnServerFolder) Try(() => StartServer(starter));
            else
            {
                InstallPlayerSide();
                Try(() => StartServerIfHosting(starter));
            }
        }

        internal static void Tick()
        {
            if (_tickErrors >= 20 || SubModule.OnServerFolder) return;
            try { TickPlayerSide(); _tickErrors = 0; }
            catch (Exception e)
            {
                if (++_tickErrors == 1) Log.Line("an error while talking to the server: " + e);
                if (_tickErrors == 20) Log.Line("too many errors, the quartermaster's orders are no longer sent until the game is restarted.");
            }
        }

        // The methods below name Coop's and Harmony's types. They are never inlined, so a missing one is caught by the caller.

        /// <summary>The patches come first and on their own: they keep the mod from changing one PC only, even if the rest can't work with this Coop version.</summary>
        private static void InstallPlayerSide()
        {
            Try(Patch);
            Try(Listen);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Patch() { Patches.Install(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Listen() { Client.Listen(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartServer(CampaignGameStarter starter)
        {
            Server.Prepare();
            starter.AddBehavior(new OrdersBehavior());
            Try(() => Models.Add(starter, Server.Options));
        }

        // A server started from a player's own game folder.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartServerIfHosting(CampaignGameStarter starter) { if (Coop.IsServer) StartServer(starter); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TickPlayerSide() { Client.Tick(); }

        private static void Try(Action action)
        {
            try { action(); }
            catch (Exception e) { Log.Once("start " + e.GetBaseException().Message, "could not start: " + e.GetBaseException().Message); }
        }
    }
}
