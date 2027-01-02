using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>The host's choices: this module's own file, and the mod's config.xml for what the mod has a setting for.</summary>
    internal sealed class Options
    {
        internal const string FileName = "UsefulCompanionsCoopCompat.ini";

        internal static readonly string[] Names = { "Quartermaster", "CompanionXp", "GovernorXp", "PrisonerRecruiting", "CaravanRecruiting", "TournamentGold", "SkillReset", "PartyLimits", "GovernorProsperity", "ClanLimits" };

        private readonly Dictionary<string, bool> _own = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // Names and defaults as in Useful Companions 0.5.5.
        private readonly Dictionary<string, int> _mods = new Dictionary<string, int>
        {
            { "UC_party_size_model", 1 }, { "UC_prosperity_model", 1 }, { "UC_clan_tier_model", 0 }, { "clan_member_limit_boost", 0 }, { "clan_party_limit_boost", 0 }, { "caravanXP_to_player", 0 }
        };

        internal Options() { foreach (string name in Names) _own[name] = true; }

        internal bool On(string name) { return _own[name]; }
        internal int Mods(string name) { return _mods[name]; }
        internal bool PartyLimits { get { return On("PartyLimits") && Mods("UC_party_size_model") != 0; } }
        internal bool GovernorProsperity { get { return On("GovernorProsperity") && Mods("UC_prosperity_model") != 0; } }
        internal bool ClanLimits { get { return On("ClanLimits") && Mods("UC_clan_tier_model") != 0; } }

        internal void ReadOwn(IEnumerable<string> lines)
        {
            foreach (string line in lines)
            {
                string text = line.Trim();
                int at = text.IndexOf('=');
                if (at <= 0 || text[0] == '#' || text[0] == ';') continue;
                string name = text.Substring(0, at).Trim(), value = text.Substring(at + 1).Trim().ToLowerInvariant();
                if (!_own.ContainsKey(name)) Log.Line(FileName + ": unknown setting " + name + ".");
                else if (value == "true" || value == "on" || value == "1") _own[name] = true;
                else if (value == "false" || value == "off" || value == "0") _own[name] = false;
                else Log.Line(FileName + ": " + name + " must be true or false.");
            }
        }

        internal int ReadMods(string xml)
        {
            var document = new XmlDocument { XmlResolver = null };
            document.LoadXml(xml);
            int count = 0;
            foreach (XmlElement element in document.DocumentElement.ChildNodes.OfType<XmlElement>().Where(e => _mods.ContainsKey(e.Name)))
            {
                string text = element.GetAttribute("value").Trim();
                bool flag;
                int number;
                if (bool.TryParse(text, out flag)) number = flag ? 1 : 0;
                else if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number > ushort.MaxValue) continue;
                _mods[element.Name] = number;
                count++;
            }
            return count;
        }

        /// <summary>Where the host puts the file for Coop Settings Sync, which gives it to the players. Comes first, so both use the same one.</summary>
        private static IEnumerable<string> Shared(string module)
        {
            try
            {
                string folder = Path.Combine(Path.GetDirectoryName(module), "CoopSettingsSync", "Settings");
                if (Directory.Exists(folder))
                    return Directory.GetFiles(folder, "config.xml", SearchOption.AllDirectories)
                        .Where(f => string.Equals(Path.GetFileName(Path.GetDirectoryName(f)), "UsefulCompanions", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(f => f, StringComparer.Ordinal);
            }
            catch (Exception e) { Log.Line("could not look into the folder of Coop Settings Sync: " + e.Message); }
            return new string[0];
        }

        internal static Options ReadForServer()
        {
            var options = new Options();
            string module = Log.ModuleFolder(), settings = Path.Combine(module, "Settings");
            try
            {
                string own = Path.Combine(settings, FileName);
                if (File.Exists(own)) options.ReadOwn(File.ReadAllLines(own));
            }
            catch (Exception e) { Log.Line("could not read " + FileName + ", so everything is on: " + e.Message); }

            string[] files = Shared(module).Concat(new[]
            {
                Path.Combine(settings, "UsefulCompanions", "config.xml"),
                Path.Combine(settings, "config.xml"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mount and Blade II Bannerlord", "Configs", "ModSettings", "UsefulCompanions", "config.xml")
            }).ToArray();
            foreach (string file in files)
            {
                try
                {
                    if (!File.Exists(file)) continue;
                    Log.Line(options.ReadMods(File.ReadAllText(file)) + " of the mod's settings read from " + file);
                    return options;
                }
                catch (Exception e) { Log.Line("could not read " + file + ": " + e.Message); }
            }
            Log.Line("no config.xml of Useful Companions found, so the mod's default settings are used.");
            return options;
        }
    }
}
