using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using TaleWorlds.Engine;
using TaleWorlds.ObjectSystem;

namespace CombatAnimationsCoopCompat
{
    /// <summary>
    /// A dedicated server's engine loads animations from a module's DsAssetPackages folder only. The combat mods bring theirs in AssetPackages,
    /// so every animation their action lists name is missing there. The engine warns about each one, and on a server every new warning can write
    /// a crash dump while everything else waits. The server runs no battles, so it can do without these lists.
    /// </summary>
    internal static class ServerData
    {
        internal static void Apply(bool first)
        {
            try { Skip(Settings.SkipAnimationDataFrom, first); }
            catch (Exception e) { Log.Once("skip", "ERROR: the combat mods' animation lists could not be kept away from the engine: " + e.GetBaseException().Message); }
            if (!Settings.NoDumpsForWarnings) return;
            // Again on later calls, because the server's own start may have set it back.
            try { NoDumps(); if (first) Log.Line("The engine no longer writes a crash dump for a mere warning. Real crashes still do. (NoDumpsForWarnings=1)"); }
            catch (Exception e) { Log.Once("dumps", "The engine's dumps for warnings could not be switched off: " + e.GetBaseException().Message); }
        }

        /// <summary>The list the game fills from every module's ModuleData\project.mbproj right before it starts the modules.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Skip(string[] modules, bool report)
        {
            List<MbObjectXmlInformation> all = XmlResource.MbprojXmls;
            int removed = 0;
            foreach (string module in modules)
            {
                // A pack with a part made for servers is fine as it is.
                MbObjectXmlInformation[] files = all.Where(x => string.Equals(x.ModuleName, module, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (files.Length == 0) continue;
                all.RemoveAll(x => string.Equals(x.ModuleName, module, StringComparison.OrdinalIgnoreCase));
                removed += files.Length;
                Log.Line("The server leaves out the engine data of " + module + ": " + string.Join(", ", files.Select(f => f.Name).ToArray()) + ". It has no animations for it and runs no battles.");
            }
            if (report && removed == 0) Log.Line("None of these mods has engine data on this server: " + string.Join(", ", modules) + ".");
            return removed;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NoDumps() { Utilities.SetCreateDumpOnWarnings(false); }
    }
}
