// Added in the community edition (v1.18.0). Does without ModderLords what its KingdomVoteTimeoutAi and StandaloneBellum did for
// this module. Based on PlueRyvius' ModderLords.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Election;

namespace BellumCivileCoopCompat
{
    // Server: a treaty vote whose ruler never answered, and telling a realm's players what became of a treaty.
    //
    // TreatyVote needs to know that the ruler let the round run out, so Bellum's council decides instead of whatever Coop's
    // election made of the silence. Only ModderLords told it. Here Coop's own deadline does. Where ModderLords is installed it
    // still does it first, and hearing it twice changes nothing.
    public static class VoteDeadline
    {
        private const string Manager = "GameInterface.Services.Kingdoms.KingdomDecisionVoteManager";
        private static PropertyInfo _votes, _decision;
        private static MethodInfo _tryGetClan;
        private static bool _done;
        private static Harmony _harmony;

        public static void Install(Harmony harmony)
        {
            _harmony = harmony;
            if (Hooks.TellRealm == null) Hooks.TellRealm = Tell;
            TryHook();
        }

        /// <summary>Coop may load later than this module; called from the tick until it is there.</summary>
        public static void TryHook()
        {
            if (_done || _harmony == null) return;
            var manager = AccessTools.TypeByName(Manager);
            if (manager == null) return;
            _done = true;
            var target = AccessTools.DeclaredMethod(manager, "ApplyMissingAbstentions");
            var state = target?.GetParameters() is ParameterInfo[] p && p.Length == 1 ? p[0].ParameterType : null;
            _votes = state == null ? null : AccessTools.Property(state, "FinalVotes");
            _decision = state == null ? null : AccessTools.Property(state, "Decision");
            _tryGetClan = AccessTools.DeclaredMethod(manager, "TryGetClan");
            if (target == null || _votes == null || _decision == null || _tryGetClan == null || _tryGetClan.GetParameters().Length != 3)
            {
                SubModule.Log("Vote deadline: Coop's vote manager has changed shape; a treaty vote a ruler doesn't answer ends as Coop decides it.");
                return;
            }
            _harmony.Patch(target, postfix: new HarmonyMethod(typeof(VoteDeadline), nameof(Postfix)));
            SubModule.Log("Vote deadline: where a player ruler lets a treaty vote run out, the realm's council decides.");
        }

        private static void Postfix(object __instance, object __0)
        {
            try
            {
                if (!(_decision.GetValue(__0, null) is KingdomDecision decision) || decision.Kingdom == null) return;
                TreatyVote.OnDeadline(decision, RulerVoted(__instance, decision, _votes.GetValue(__0, null) as IDictionary));
            }
            catch (Exception ex) { SubModule.Log("Vote deadline: could not read Coop's votes: " + ex.GetBaseException().Message); }
        }

        private static bool RulerVoted(object manager, KingdomDecision decision, IDictionary votes)
        {
            if (votes == null) return false;
            foreach (var id in votes.Keys)
            {
                var args = new[] { id, decision.Kingdom, null };
                if (_tryGetClan.Invoke(_tryGetClan.IsStatic ? null : manager, args) is true && args[2] is Clan clan && clan == decision.Kingdom.RulingClan) return true;
            }
            return false;
        }

        private static void Tell(Kingdom realm, string text)
        {
            foreach (var hero in Hero.AllAliveHeroes.Where(h => h.Clan?.Kingdom == realm && Coop.IsConnectedPlayer(h)).ToList())
                Agency.ToPlayer(hero, "notice", text);
        }
    }
}
