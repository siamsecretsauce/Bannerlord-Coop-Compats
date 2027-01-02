using System;
using System.IO;

namespace DismembermentCoopCompat
{
    /// <summary>DismembermentCoopCompat.ini in the module's folder. Everything has a default, the file may be missing.</summary>
    internal static class Settings
    {
        /// <summary>Soldiers who lose a limb and live on, if the mod's own setting for it is on too.</summary>
        internal static bool LivingAmputations;
        /// <summary>Open wounds and bent armour are sent to the others too.</summary>
        internal static bool WoundsAndDents = true;

        /// <summary>Off: this player doesn't want to see limbs, heads and bodies come apart. The others still do.</summary>
        internal static bool ShowCuts = true;
        /// <summary>The same for open wounds and bent armour.</summary>
        internal static bool ShowWounds = true;

        internal static void Read()
        {
            try
            {
                string file = Path.Combine(Log.ModuleFolder(), "DismembermentCoopCompat.ini");
                if (File.Exists(file)) Take(File.ReadAllLines(file));
            }
            catch (Exception e) { Log.Line("the settings file can't be read, the defaults are used: " + e.Message); }
        }

        internal static void Take(string[] lines)
        {
            foreach (string line in lines)
            {
                string text = line.Trim();
                int equals = text.IndexOf('=');
                if (equals < 1 || text[0] == '#' || text[0] == ';') continue;
                string name = text.Substring(0, equals).Trim(), value = text.Substring(equals + 1).Trim();
                bool on = value.Equals("on", StringComparison.OrdinalIgnoreCase) || value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1";
                bool off = value.Equals("off", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase) || value == "0";
                if (!on && !off) Log.Line("settings: '" + text + "' is neither on nor off, so it is ignored.");
                else if (name.Equals("LivingAmputations", StringComparison.OrdinalIgnoreCase)) LivingAmputations = on;
                else if (name.Equals("WoundsAndDents", StringComparison.OrdinalIgnoreCase)) WoundsAndDents = on;
                else if (name.Equals("ShowCuts", StringComparison.OrdinalIgnoreCase)) ShowCuts = on;
                else if (name.Equals("ShowWounds", StringComparison.OrdinalIgnoreCase)) ShowWounds = on;
                else Log.Line("settings: '" + name + "' is unknown.");
            }
        }

        internal static string Told()
        {
            return "Settings: LivingAmputations " + (LivingAmputations ? "on" : "off") + ", WoundsAndDents " + (WoundsAndDents ? "on" : "off") + ", ShowCuts " + (ShowCuts ? "on" : "off") + ", ShowWounds " + (ShowWounds ? "on" : "off") + ".";
        }
    }
}
