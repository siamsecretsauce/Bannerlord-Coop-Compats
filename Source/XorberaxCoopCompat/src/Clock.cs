using TaleWorlds.CampaignSystem;

namespace XorberaxCoopCompat
{
    /// <summary>Campaign time as whole milliseconds, which can be stored and sent without losing anything.</summary>
    internal static class Clock
    {
        internal static long Now { get { return (long)CampaignTime.Now.ToMilliseconds; } }
        internal static long Day { get { return (long)CampaignTime.Days(1f).ToMilliseconds; } }
        internal static long Hour { get { return (long)CampaignTime.Hours(1f).ToMilliseconds; } }
        internal static int Today { get { return (int)(Now / Day); } }

        internal static CampaignTime At(double milliseconds) { return CampaignTime.Milliseconds((long)milliseconds); }
    }
}
