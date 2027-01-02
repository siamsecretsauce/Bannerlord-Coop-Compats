using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using TaleWorlds.CampaignSystem;

[assembly: AssemblyVersion("1.0.5.0")]
[assembly: AssemblyFileVersion("1.0.5.0")]
[assembly: AssemblyProduct("Xorberax Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyTitle("Xorberax Coop Compat")]
[assembly: InternalsVisibleTo("XorberaxCoopCompat.Tests")]

namespace XorberaxCoopCompat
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
                if (_tickErrors == 20) Block();
            }
        }

        // The methods below name Coop's and Harmony's types. They are never inlined, so a missing one is caught by the caller.

        /// <summary>The patches come first and on their own: they keep the bank closed even if the rest can't work with this Coop version.</summary>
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
            starter.AddBehavior(new LedgerBehavior());
        }

        // A server started from a player's own game folder.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartServerIfHosting(CampaignGameStarter starter) { if (Coop.IsServer) StartServer(starter); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TickPlayerSide() { Client.Tick(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StayClosed() { Client.Broken = "too many errors, see its log"; Log.Line("too many errors, everything stays closed until the game is restarted."); }

        private static void Try(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                Log.Once("start", "could not start: " + e.GetBaseException().Message);
                Block();
            }
        }

        private static void Block()
        {
            try { StayClosed(); } catch (Exception) { }
        }
    }
}
