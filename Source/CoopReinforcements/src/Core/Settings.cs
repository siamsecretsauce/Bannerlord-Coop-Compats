using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CoopReinforcements
{
    /// <summary>Settings\CoopReinforcements.ini. Everything has a default, the file may be missing.</summary>
    internal sealed class Settings
    {
        internal float Distance = 50, SecondsPerHour = 45, FirstArrival = 30, LeastShare = 20;
        internal int ChanceForPlayers = 50, ChanceForEnemies = 50, MostParties = 5;
        internal bool Bandits = true, Caravans = true, Villagers = true, FromSettlements = true, Messages = true;

        private static string _stamp;
        private static Settings _now = new Settings();

        internal static string File_ { get { return Path.Combine(Path.Combine(Log.ModuleFolder(), "Settings"), "CoopReinforcements.ini"); } }

        /// <summary>The file as it is now.</summary>
        internal static Settings Now()
        {
            try
            {
                var file = new FileInfo(File_);
                string stamp = file.Exists ? file.Length + "|" + file.LastWriteTimeUtc.Ticks : "";
                if (stamp == _stamp) return _now;
                _stamp = stamp;
                _now = Read(file.Exists ? File.ReadAllLines(File_) : new string[0], Log.Line);
                Log.Line("settings: " + _now);
            }
            catch (Exception e) { Log.Once("settings", "the settings can't be read, the last ones are used: " + e.Message); }
            return _now;
        }

        internal static Settings Read(string[] lines, Action<string> log)
        {
            var s = new Settings();
            foreach (string line in lines)
            {
                string text = line.Trim();
                int equals = text.IndexOf('=');
                if (equals < 1 || text[0] == ';' || text[0] == '#') continue;
                string name = text.Substring(0, equals).Trim();
                float n;
                if (!float.TryParse(text.Substring(equals + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out n) || float.IsNaN(n)) { log("settings: '" + text + "' has no number, so it is ignored."); continue; }
                switch (name.ToLowerInvariant())
                {
                    case "distance": s.Distance = Between(n, 0, 200); break;
                    case "secondsperhour": s.SecondsPerHour = Between(n, 0, 600); break;
                    case "firstarrival": s.FirstArrival = Between(n, 5, 3600); break;
                    case "leastshare": s.LeastShare = Between(n, 0, 100); break;
                    case "chanceforplayers": s.ChanceForPlayers = (int)Between(n, 0, 100); break;
                    case "chanceforenemies": s.ChanceForEnemies = (int)Between(n, 0, 100); break;
                    case "mostparties": s.MostParties = (int)Between(n, 0, 50); break;
                    case "bandits": s.Bandits = n != 0; break;
                    case "caravans": s.Caravans = n != 0; break;
                    case "villagers": s.Villagers = n != 0; break;
                    case "fromsettlements": s.FromSettlements = n != 0; break;
                    case "messages": s.Messages = n != 0; break;
                    default: log("settings: '" + name + "' is unknown."); break;
                }
            }
            return s;
        }

        private static float Between(float n, float least, float most) { return Math.Max(least, Math.Min(most, n)); }

        /// <summary>Real seconds until a party is there.</summary>
        internal double Delay(float distance, float speed, double chance)
        {
            // A little earlier or later, so that not everyone arrives at once.
            return FirstArrival + distance / Math.Max(1f, speed) * SecondsPerHour * (0.85 + 0.3 * chance);
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "distance {0}, {1} s per hour, first after {2} s, chance {3}% for players and {4}% for enemies, at most {5} parties a side, least share {6}%",
                Distance, SecondsPerHour, FirstArrival, ChanceForPlayers, ChanceForEnemies, MostParties, LeastShare);
        }
    }
}
