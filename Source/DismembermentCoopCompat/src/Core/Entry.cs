using System;
using System.Reflection;
using System.Runtime.CompilerServices;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyTitle("Dismemberment Coop Compat")]
[assembly: AssemblyProduct("Dismemberment Coop Compat")]
[assembly: AssemblyCompany("siamsecretsauce")]
[assembly: AssemblyDescription("Mount & Blade II: Bannerlord module. Source: github.com/siamsecretsauce/Bannerlord-Coop-Compats")]
[assembly: AssemblyCopyright("GPL-3.0")]
[assembly: InternalsVisibleTo("DismembermentCoopCompat.Tests")]

namespace DismembermentCoopCompat
{
    /// <summary>What the loader calls: Start once in the main menu, Battle at the start of every mission.</summary>
    internal static class Entry
    {
        private static bool _found, _hooked;

        internal static void Start()
        {
            Settings.Read();
            string missing = Mod.Find();
            if (missing != null)
            {
                Log.Line("off: this version of Cleave Dismemberment has no " + missing + ". It runs as it does without this module.");
                return;
            }
            Listen();
            _found = true;
            Log.Line("Cleave Dismemberment found. The rest follows at the first battle of a co-op session. " + Settings.Told());
        }

        internal static void Battle()
        {
            if (!_found || _hooked || !InSession()) return;
            _hooked = true;
            Hook();
            Log.Line("ready.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool InSession() { return Coop.InSession; }

        // Never inlined, so that a missing type of Coop or Harmony is caught by the loader.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Listen() { Coop.Listen(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Hook() { Coop.RegisterMessages(); Patches.Install(); }
    }
}
