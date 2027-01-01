// Added in the community edition (v1.18.0) for Bellum Civile 1.5.10. Based on PlueRyvius' Bellum Civile Coop Compat.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Localization;

namespace BellumCivileCoopCompat
{
    // Bellum 1.5.10 features that can't work in co-op are switched off on both sides, and the log says which.
    //
    // Dynastic Continuity lets the player step aside for an heir, or go on as the head of a cadet branch. Bellum does that by
    // changing who "the player" is in the game it runs in. In co-op the server owns which hero a player plays, and neither
    // change has a road through Coop: on a player's PC it would change only that PC, and on the server "the player" is a
    // placeholder nobody plays. Coop's own choice of an heir after a death, with Bellum's law and regents (Regencies), stays.
    //
    // Persuading a house to change its court faction is a set of lines of IdeologyBehavior, which PlayerActions keeps hidden.
    public static class CoopLimits
    {
        private const string Accession = "BellumCivile.Behaviors.CrownAccessionBehavior";
        private const string Court = "BellumCivile.Behaviors.CourtAgendaBehavior";

        public const string NoHandover = "In co-op you can't hand your house to an heir or move to another branch. Your character is the server's to change.";

        private static FieldInfo _offers;

        public static void Install(Harmony harmony)
        {
            var missing = new List<string>();
            var type = AccessTools.TypeByName(Accession);
            void Off(string name, string prefix)
            {
                var method = type == null ? null : AccessTools.GetDeclaredMethods(type).FirstOrDefault(m => m.Name == name);
                if (method == null) { missing.Add("CrownAccessionBehavior." + name); return; }
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(CoopLimits), prefix) { priority = Priority.First });
            }
            Off("RelinquishBlock", nameof(BlockPrefix));          // why the button in the clan screen is grey
            Off("SelectHouseholdHeir", nameof(HeirPrefix));       // the button itself
            Off("WaitForHouseholdChoice", nameof(NoPrefix));      // an heir who inherits a crown goes to it, as before 1.5.10
            Off("CanArrangeDynasticRegency", nameof(NoPrefix));
            Off("PrepareDynasticChoice", nameof(SkipPrefix));     // after a death: follow another branch?
            Off("OfferSurvivingHouses", nameof(SkipPrefix));      // after a death without an heir
            Off("ReviewDynasticChoice", nameof(SkipPrefix));
            InstallOffers(harmony, missing);

            SubModule.Log("Off in co-op: Dynastic Continuity (relinquishing leadership, continuing as a cadet branch) and persuading a house to change its court faction.");
            if (missing.Count > 0) SubModule.Log("Co-op limits: not found in this Bellum version: " + string.Join(", ", missing));
        }

        private static bool BlockPrefix(ref TextObject __result)
        {
            if (!Coop.InSession) return true;
            __result = new TextObject("{=!}" + NoHandover);
            return false;
        }

        private static bool HeirPrefix()
        {
            if (!Coop.InSession) return true;
            if (Coop.OnPlayerPc) SubModule.Tell(NoHandover);
            return false;
        }

        private static bool NoPrefix(ref bool __result)
        {
            if (!Coop.InSession) return true;
            __result = false;
            return false;
        }

        private static bool SkipPrefix() => !Coop.InSession;

        // ---- rewards offered after a civil war ----
        //
        // Bellum 1.5.10 asks "the player" before it rewards them with a title or fief after a civil war, and keeps those offers in
        // one list. On the server a real player's house is rewarded at once, as in 1.5.9, so the list stays empty there. A world
        // played alone before can bring an offer along. Bellum goes through the list as one player and drops each offer that isn't
        // theirs, so with several players it would lose the others': each player is shown only their own.

        private static void InstallOffers(Harmony harmony, List<string> missing)
        {
            var court = AccessTools.TypeByName(Court);
            var ask = court == null ? null : AccessTools.DeclaredMethod(court, "ProcessTribunalRewardInquiry", Type.EmptyTypes);
            _offers = court == null ? null : AccessTools.Field(court, "_tribunalOffers");
            if (ask == null || ask.ReturnType != typeof(bool) || _offers == null) { missing.Add("CourtAgendaBehavior.ProcessTribunalRewardInquiry"); return; }
            harmony.Patch(ask, prefix: new HarmonyMethod(typeof(CoopLimits), nameof(OffersPrefix)), finalizer: new HarmonyMethod(typeof(CoopLimits), nameof(OffersFinalizer)));
        }

        private static bool OffersPrefix(object __instance, ref bool __result, out List<object> __state)
        {
            __state = null;
            if (!Coop.OnServer) return true;
            var house = AsPlayer.Current?.Clan;
            var list = _offers.GetValue(__instance) as IList;
            if (house == null || list == null) { __result = false; return false; }
            __state = list.Cast<object>().Where(o => !ReferenceEquals(Recipient(o), house)).ToList();
            foreach (var other in __state) list.Remove(other);
            return true;
        }

        private static void OffersFinalizer(object __instance, List<object> __state)
        {
            if (__state == null || !(_offers.GetValue(__instance) is IList list)) return;
            foreach (var other in __state) list.Add(other);
        }

        private static Clan Recipient(object offer) => offer == null ? null
            : (AccessTools.Property(offer.GetType(), "Recipient")?.GetValue(offer, null) ?? AccessTools.Field(offer.GetType(), "Recipient")?.GetValue(offer)) as Clan;
    }
}
