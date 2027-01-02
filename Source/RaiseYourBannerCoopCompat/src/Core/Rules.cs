using System;

namespace RaiseYourBannerCoopCompat
{
    /// <summary>Raise your Banner's settings as they are at the start of a battle. "One in N" for infantry, archers, cavalry, horse archers, others.</summary>
    internal sealed class Settings
    {
        internal int[] Large, Small;
        internal int MinLevel, MaxLevel;
        internal bool Extra, Peaceful, OnSpears, Attackers, Defenders;

        public override string ToString()
        {
            return "large 1 in " + string.Join("/", Large) + ", small 1 in " + string.Join("/", Small) + ", level " + MinLevel + "-" + MaxLevel
                + ", extra bearers " + Extra + (Extra && Peaceful ? " (they don't attack)" : "") + ", spears " + OnSpears + ", siege " + Attackers + "/" + Defenders;
        }
    }

    [Flags]
    internal enum Carries { Nothing = 0, Large = 1, Small = 2 }

    /// <summary>
    /// Who carries what. Everything comes from the number the server gave the soldier and his troop type, which are the same on every PC.
    /// No counters and no game randomness, so neither the order nor the PC matters.
    /// </summary>
    internal static class Rules
    {
        internal static Carries Decide(Settings settings, bool siege, bool attacker, int group, int level, int seed, string troop)
        {
            if (seed == 0 || level < settings.MinLevel || level > settings.MaxLevel) return Carries.Nothing;
            if (siege && !(attacker ? settings.Attackers : settings.Defenders)) return Carries.Nothing;
            if (group < 0 || group > 4) group = 4;
            bool archer = group == 1 || group == 3;
            // In a siege everybody is on foot.
            int kind = siege && group < 4 ? group % 2 : group;
            return (!(siege && archer) && OneIn(settings.Large[kind], seed, troop, "large") ? Carries.Large : Carries.Nothing)
                | (OneIn(settings.Small[kind], seed, troop, "small") ? Carries.Small : Carries.Nothing);
        }

        /// <summary>0 switches a kind of troop off, as in the mod.</summary>
        private static bool OneIn(int n, int seed, string troop, string what) { return n > 0 && Pick(n, seed, troop, what) == 0; }

        internal static int Pick(int n, int seed, string troop, string what) { return (int)(Hash(seed, troop, what) % (uint)n); }

        // FNV-1a with a final mix. string.GetHashCode can differ from PC to PC.
        private static uint Hash(int seed, string troop, string what)
        {
            unchecked
            {
                uint hash = 2166136261;
                for (int shift = 0; shift < 32; shift += 8) hash = (hash ^ (byte)(seed >> shift)) * 16777619;
                foreach (char c in troop + "|" + what) hash = (hash ^ c) * 16777619;
                hash = (hash ^ (hash >> 16)) * 0x85ebca6b;
                hash = (hash ^ (hash >> 13)) * 0xc2b2ae35;
                return hash ^ (hash >> 16);
            }
        }
    }
}
