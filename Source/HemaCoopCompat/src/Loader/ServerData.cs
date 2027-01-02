using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using TaleWorlds.Engine;
using TaleWorlds.ObjectSystem;

namespace HemaCoopCompat
{
    /// <summary>
    /// A dedicated server's engine loads animations from a module's DsAssetPackages folder only. The mod brings its own in AssetPackages,
    /// so every animation its action lists name is missing there. The engine warns about each one, and on a server every new warning can write
    /// a crash dump while everything else waits. The server runs no battles, so it can do without these lists.
    /// </summary>
    internal static class ServerData
    {
        private const string Mod = "CombatAnimationOverhaul";

        internal static void Apply(bool first)
        {
            try { if (Settings.SkipAnimationData) Skip(Mod, first); }
            catch (Exception e) { Log.Once("skip", "ERROR: the mod's animation lists could not be kept away from the engine: " + e.GetBaseException().Message); }
            if (!Settings.NoDumpsForWarnings) return;
            // Again on later calls, because the server's own start may have set it back.
            try { NoDumps(); if (first) Log.Line("The engine no longer writes a crash dump for a mere warning. Real crashes still do. (NoDumpsForWarnings=1)"); }
            catch (Exception e) { Log.Once("dumps", "The engine's dumps for warnings could not be switched off: " + e.GetBaseException().Message); }
        }

        /// <summary>The list the game fills from every module's ModuleData\project.mbproj right before it starts the modules.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Skip(string module, bool report)
        {
            List<MbObjectXmlInformation> all = XmlResource.MbprojXmls;
            MbObjectXmlInformation[] files = all.Where(x => string.Equals(x.ModuleName, module, StringComparison.OrdinalIgnoreCase)).ToArray();
            all.RemoveAll(x => string.Equals(x.ModuleName, module, StringComparison.OrdinalIgnoreCase));
            if (files.Length > 0) Log.Line("The server leaves out the engine data of " + module + ": " + string.Join(", ", files.Select(f => f.Name).ToArray()) + ". It has no animations for it and runs no battles.");
            else if (report) Log.Line(module + " has no engine data on this server.");
            return files.Length;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NoDumps() { Utilities.SetCreateDumpOnWarnings(false); }
    }
}
