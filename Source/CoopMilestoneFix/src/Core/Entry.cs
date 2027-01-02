using System;
using System.Reflection;
using System.Runtime.CompilerServices;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyProduct("Coop Milestone Fix")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: AssemblyTitle("Coop Milestone Fix")]
[assembly: InternalsVisibleTo("CoopMilestoneFix.Tests")]

namespace CoopMilestoneFix
{
    /// <summary>What the loader (SubModule) calls. Only used on a server with Coop.</summary>
    internal static class Entry
    {
        private static bool _done;

        /// <summary>May be called often. After an error it tries again the next time.</summary>
        internal static void Start()
        {
            if (_done) return;
            try { _done = Patch(); }
            catch (Exception e) { Log.Once("start", "ERROR, not started: " + e.GetBaseException()); }
        }

        // Never inlined, so a missing type of Coop is caught here.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Patch()
        {
            string missing = Education.Find();
            if (missing != null)
            {
                Log.Once("missing", "off: this version of Bannerlord Coop or the game has no " + missing + ". Coop works as it does without this module.");
                return true;
            }
            Choices.Install();
            Log.Line("ready. " + Education.Names());
            return true;
        }
    }
}
