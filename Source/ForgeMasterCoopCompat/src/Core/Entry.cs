using System;
using System.Reflection;
using System.Runtime.CompilerServices;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyProduct("ForgeMaster Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyTitle("ForgeMaster Coop Compat")]
[assembly: InternalsVisibleTo("ForgeMasterCoopCompat.Tests")]

namespace ForgeMasterCoopCompat
{
    /// <summary>What the loader (SubModule) calls. Only used when Coop is there.</summary>
    internal static class Entry
    {
        private static int _errors;

        /// <summary>In the main menu and whenever a world starts.</summary>
        internal static void Start() { if (SubModule.OnServerFolder) Guard(StartServer); else Guard(StartIfHosting); }

        internal static void Tick() { if (!SubModule.OnServerFolder && _errors < 10) Guard(TickPlayer); }

        // The methods below name Coop's and Harmony's types. They are never inlined, so a missing one is caught here.

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartServer() { Server.Start(); }

        // A server started from a player's own game folder.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartIfHosting() { if (Coop.IsServer) Server.Start(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TickPlayer() { Client.Tick(); }

        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                _errors++;
                Log.Once(e.GetBaseException().Message, "ERROR: " + e.GetBaseException());
            }
        }
    }
}
