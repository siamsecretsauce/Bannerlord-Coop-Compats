using System;
using TaleWorlds.CampaignSystem;

namespace XorberaxCoopCompat
{
    /// <summary>Server only: keeps the ledger in the world's save and passes on the server's hours and days.</summary>
    public sealed class LedgerBehavior : CampaignBehaviorBase
    {
        // The game looks for a behaviour's saved data by this id, and by class name if that fails. Neither may change.
        private const string SaveId = "XorberaxCoopCompat.LedgerBehavior", Key = "ledger";

        private string _last = "";

        public LedgerBehavior() : base(SaveId) { }

        public override void RegisterEvents()
        {
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, () => Guard("hour", Server.Hour));
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, () => Guard("day", Server.Day));
        }

        public override void SyncData(IDataStore dataStore)
        {
            string saved = null;
            if (dataStore.IsSaving)
            {
                // A problem here must never stop the world from being saved.
                try { _last = Server.Ledger.Write(); }
                catch (Exception e) { Log.Line("the ledger could not be written, the last good copy is saved instead: " + e); }
                saved = _last;
            }
            dataStore.SyncData(Key, ref saved);
            if (!dataStore.IsLoading) return;
            _last = saved ?? "";
            Server.Load(saved);
        }

        private static void Guard(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Log.Line("the " + what + " could not be completed: " + e); }
        }
    }
}
