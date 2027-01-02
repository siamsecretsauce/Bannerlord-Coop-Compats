using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>
    /// Stops what the mod would change only on one player's PC while in a co-op session. Outside of one, every patch lets the mod's
    /// own code run.
    /// </summary>
    internal static class Patches
    {
        private static Harmony _harmony;
        internal static int Count;

        internal static void Install()
        {
            if (_harmony != null || !Mod.Find()) return;
            _harmony = new Harmony("coop.usefulcompanionscoopcompat");

            Before("Dialogues.UCQuarterMaster", "SupplyShopping", "NotInCoop");
            Before("Behaviors.UCMainBehavior", "OnDailyTick", "NotInCoop");
            Before("Behaviors.UCMainBehavior", "OnSettlementEntered", "NotInCoop");
            Before("Behaviors.UCMainBehavior", "OnBuildingLevelChanged", "NotInCoop");
            Before("Behaviors.UCRewards", "OnTournamentWon", "NotInCoop");
            Before("Behaviors.UCWanderers", "WeeklyTickEvent", "NotInCoop");
            foreach (string name in new[] { "OnMapEventEnded", "OnPlayerBattleEnd", "OnClanDailyTick", "OnQuarterDailyPartyTick", "OnDailyTickSettlement" }) Before("Behaviors.UCPartyHeal", name, "NotInCoop");
            Before("Dialogues.UCHideoutMenus", "Hideout_lure_wait_on_consequence", "NoLure");
            Before("Dialogues.UCHideoutMenus", "Hidout_result_fight_on_consequence", "NoLure");
            After("Dialogues.UCHideoutMenus", "Engineer_bandit_hideout_condition", "LureOption");
            Before("Dialogues.UCDialogues", "Respec_Companion_Consequence", "ResetSkills");
            After("Dialogues.UCDialogues", "Respec_Companion_Condition", "OwnCompanion");
            After("Dialogues.UCDialogues", "Clan_member_manage_inventory_condition", "OwnParty");

            if (Mod.Missing.Count > 0) Log.Line("WARNING: not found in this version of Useful Companions, so these parts may misbehave in co-op: " + string.Join(", ", Mod.Missing));
            Log.Line("player side ready, " + Count + " parts of the mod adjusted for co-op.");
        }

        private static void Before(string type, string method, string patch) { Hook(type, method, patch, false); }
        private static void After(string type, string method, string patch) { Hook(type, method, patch, true); }

        private static void Hook(string type, string method, string patch, bool after)
        {
            MethodInfo original = Mod.Method(type, method);
            if (original == null) return;
            try
            {
                var mine = new HarmonyMethod(typeof(Patches).GetMethod(patch, BindingFlags.Static | BindingFlags.Public));
                _harmony.Patch(original, after ? null : mine, after ? mine : null);
                Count++;
            }
            catch (Exception e) { Mod.Missing.Add(method + " (" + e.GetBaseException().Message + ")"); }
        }

        /// <summary>
        /// With a Coop version this module can't work with, even asking fails. Then the answer is yes, so nothing is changed on
        /// one PC only.
        /// </summary>
        private static bool InCoop
        {
            get
            {
                if (!SubModule.CoopLoaded) return false;
                try { return Session(); }
                catch (Exception e)
                {
                    Log.Once("session", "this Coop version can't be used, so the mod's campaign features stay blocked: " + e.GetBaseException().Message);
                    return true;
                }
            }
        }

        // Never inlined, so a missing Coop type is caught by the caller.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Session() { return Client.InSession; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Requested(Hero companion) { return new SkillReset(companion).Possible && Client.AskReset(companion); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool May(Hero companion) { return Coop.MayManage(Hero.MainHero, companion); }

        public static bool NotInCoop() { return !InCoop; }

        /// <summary>The server resets the points. The companion's answer in the dialogue is true if there is something to reset.</summary>
        public static bool ResetSkills(object __instance)
        {
            if (!InCoop) return true;
            bool answer = false;
            try { answer = Requested(Hero.OneToOneConversationHero); }
            catch (Exception e) { Log.Once("reset", "skills can't be reset: " + e); }
            Mod.SetAnswer(__instance, answer);
            return false;
        }

        /// <summary>In a clan with more than one player, other players and their companions are not the player's to change.</summary>
        public static void OwnCompanion(ref bool __result) { __result = __result && Mine(); }
        public static void OwnParty(ref bool __result) { __result = __result && Mine(); }

        private static bool Mine()
        {
            if (!InCoop) return true;
            try { return May(Hero.OneToOneConversationHero); }
            catch (Exception e) { Log.Once("may", "a dialogue option stays hidden: " + e.GetBaseException().Message); return false; }
        }

        public static void LureOption(MenuCallbackArgs __0, ref bool __result)
        {
            if (!__result || !InCoop) return;
            try
            {
                __0.IsEnabled = false;
                __0.Tooltip = new TextObject("Not possible in co-op.");
            }
            catch (Exception) { __result = false; }
        }

        public static bool NoLure()
        {
            if (!InCoop) return true;
            try { GameMenu.SwitchToMenu("hideout_place"); } catch (Exception e) { Log.Once("lure", "the hideout menu could not be closed: " + e.GetBaseException().Message); }
            return false;
        }
    }
}
