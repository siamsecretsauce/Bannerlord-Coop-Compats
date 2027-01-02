using System;
using System.Reflection;
using System.Runtime.CompilerServices;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyProduct("Coop Reinforcements")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyTitle("Coop Reinforcements")]
[assembly: InternalsVisibleTo("CoopReinforcements.Tests")]

namespace CoopReinforcements
{
    /// <summary>What the loader (SubModule) calls. Only used on a server with Coop.</summary>
    internal static class Entry
    {
        private static int _errors;
        private static bool _ready, _tried;

        internal static void Start()
        {
            if (_tried) return;
            _tried = true;
            Guard(Find);
        }

        internal static void Tick() { if (_ready && _errors < 20) Guard(Battles.Tick); }

        // Never inlined, so a missing type of Coop is caught here.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Find()
        {
            string missing = Coop.Find();
            _ready = missing == null;
            Log.Line(_ready ? "ready. " + Settings.Now() : "off: this version of Bannerlord Coop has no " + missing + ". Coop's own reinforcements still work.");
        }

        internal static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                _errors++;
                Log.Once(e.GetBaseException().Message, "ERROR: " + e.GetBaseException());
                if (_errors == 20) Log.Line("too many errors, this module does nothing more until the server is restarted.");
            }
        }
    }
}
