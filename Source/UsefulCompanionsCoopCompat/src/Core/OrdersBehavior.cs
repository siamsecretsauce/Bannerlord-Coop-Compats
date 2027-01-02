using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>Server only: keeps the orders in the world's save and passes on the campaign's events.</summary>
    public sealed class OrdersBehavior : CampaignBehaviorBase
    {
        // The game looks for a behaviour's saved data by this id, and by class name if that fails. Neither may change.
        private const string SaveId = "UsefulCompanionsCoopCompat.OrdersBehavior", Key = "orders";

        private static readonly Dictionary<string, int> Errors = new Dictionary<string, int>();

        private string _last = "";

        public OrdersBehavior() : base(SaveId) { }

        public override void RegisterEvents()
        {
            CampaignEvents.OnSettlementLeftEvent.AddNonSerializedListener(this, (party, place) => Guard("shopping", () => Server.Left(party, place)));
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, () => Guard("day", Work.Day));
            CampaignEvents.SettlementEntered.AddNonSerializedListener(this, (party, place, hero) => Guard("caravan", () => Work.Entered(party, place)));
            CampaignEvents.OnBuildingLevelChangedEvent.AddNonSerializedListener(this, (town, building, change) => Guard("building", () => Work.Built(town, building, change)));
            CampaignEvents.TournamentFinished.AddNonSerializedListener(this, (winner, all, town, prize) => Guard("tournament", () => Work.TournamentWon(winner)));
        }

        public override void SyncData(IDataStore dataStore)
        {
            string saved = null;
            if (dataStore.IsSaving)
            {
                // A problem here must never stop the world from being saved.
                try { _last = Server.Orders.Write(); }
                catch (Exception e) { Log.Line("the orders could not be written, the last good copy is saved instead: " + e); }
                saved = _last;
            }
            dataStore.SyncData(Key, ref saved);
            if (!dataStore.IsLoading) return;
            _last = saved ?? "";
            Server.Load(saved);
        }

        /// <summary>Nothing may escape into the game. The same kind of error is logged three times at most.</summary>
        internal static void Guard(string what, Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                int count;
                Errors.TryGetValue(what, out count);
                Errors[what] = ++count;
                if (count <= 3) Log.Line("an error (" + what + (count == 3 ? ", no more of these are written" : "") + "): " + e);
            }
        }
    }
}
