using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Common;

[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]
[assembly: AssemblyTitle("Coop Settings Sync")]
[assembly: AssemblyProduct("Coop Settings Sync")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: InternalsVisibleTo("CoopSettingsSync.Tests")]

namespace CoopSettingsSync
{
    /// <summary>What the loader (SubModule) calls. Only used when Coop is there. Nothing may escape into the game.</summary>
    internal static class Entry
    {
        private static int _errors;
        private static DateTime _rest;

        private static readonly bool ServerFolder = string.Equals(System.IO.Path.GetFileName(Log.BinFolder()), "Win64_Shipping_Server", StringComparison.OrdinalIgnoreCase);

        internal static void Start() { Guard(ServerFolder ? (Action)StartServer : StartClient); }

        internal static void Tick()
        {
            // Never for good: an error that lasts as long as a world loads once switched the rules off until the game was restarted.
            if (_errors >= 20 && DateTime.UtcNow < _rest) return;
            Guard(ServerFolder ? (Action)TickServer : TickClient);
        }

        internal static void Stop() { if (!ServerFolder) Guard(StopClient); }

        [MethodImpl(MethodImplOptions.NoInlining)] private static void StartServer() { Server.Start(); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void StartClient() { Client.Start(); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void TickServer() { Server.Start(); Server.Tick(); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void TickClient() { Client.Tick(); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void StopClient() { Client.End(); }

        private static void Guard(Action action)
        {
            try { action(); _errors = 0; }
            catch (Exception e)
            {
                _errors++;
                _rest = DateTime.UtcNow.AddSeconds(5);
                Log.Once(e.GetType().Name + e.Message, "an error: " + e);
            }
        }
    }
}
