using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CombatAnimationsCoopCompat
{
    /// <summary>Settings\CombatAnimationsCoopCompat.ini in this module's folder. A missing file or line means the default.</summary>
    internal static class Settings
    {
        private static Dictionary<string, string> _values;

        internal static string[] SkipAnimationDataFrom
        {
            get { return Text("SkipAnimationDataFrom", "ArtemsCinematicCombat, CombatAnimationOverhaul, CleaveDismemberment").Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray(); }
        }

        internal static bool NoDumpsForWarnings { get { return Flag("NoDumpsForWarnings", true); } }
        internal static bool SlowMotion { get { return Flag("SlowMotion", false); } }
        internal static bool ShowMovesToOthers { get { return Flag("ShowMovesToOthers", true); } }
        internal static bool PairedMovesWithOthersSoldiers { get { return Flag("PairedMovesWithOthersSoldiers", false); } }

        internal static void Read(string[] lines)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                int at = line.IndexOf('=');
                if (at > 0 && line[0] != ';' && line[0] != '#' && line[0] != '[') values[line.Substring(0, at).Trim()] = line.Substring(at + 1).Trim();
            }
            _values = values;
        }

        private static string Text(string name, string standard)
        {
            if (_values == null)
            {
                string[] lines = new string[0];
                try
                {
                    string file = Path.Combine(Path.Combine(Log.ModuleFolder(), "Settings"), "CombatAnimationsCoopCompat.ini");
                    if (File.Exists(file)) lines = File.ReadAllLines(file);
                }
                catch (Exception e) { Log.Once("ini", "The settings file can't be read, so the defaults are used: " + e.Message); }
                Read(lines);
            }
            string value;
            return _values.TryGetValue(name, out value) ? value : standard;
        }

        private static bool Flag(string name, bool standard)
        {
            string value = Text(name, standard ? "1" : "0").ToLowerInvariant();
            if (value == "1" || value == "true" || value == "yes" || value == "on") return true;
            if (value == "0" || value == "false" || value == "no" || value == "off") return false;
            Log.Once("ini " + name, name + "=" + value + " in the settings file is neither 1 nor 0, so the default is used.");
            return standard;
        }
    }
}
