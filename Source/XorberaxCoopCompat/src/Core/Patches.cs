using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using XorberaxCoopCompat.Net;

namespace XorberaxCoopCompat
{
    /// <summary>
    /// Changes what Xorberax's Legacy does on a player's PC while in a co-op session. Outside of one, every patch lets the mod's own
    /// code run. A patch that fails blocks instead, so the mod's own money code can never run by accident in co-op.
    /// </summary>
    internal static class Patches
    {
        private const string Banks = "EnableBanksofCalradiaMod", Scholars = "EnableScholarsofCalradiaMod", Training = "EnableTrainingFieldMod", Work = "EnableHonestWorkMod";

        private static Harmony _harmony;
        private static readonly List<string> Missing = new List<string>();
        private static readonly HashSet<string> Off = new HashSet<string>();

        internal static void Install()
        {
            if (_harmony != null || !Xorberax.Find()) return;
            _harmony = new Harmony("coop.xorberaxcoopcompat");

            Hook(Banks, Xorberax.Bank, "CanPlayerAccessBankAtSettlement", "BankDoor", true);
            Hook(Banks, Xorberax.Bank, "GetBankDataAtSettlement", "BankDataAt", false);
            Hook(Banks, Xorberax.Bank, "TryOpenBankAccountAtSettlement", "BankOpen", false);
            Hook(Banks, Xorberax.Bank, "CloseBankAccountAtSettlement", "BankClose", false);
            Hook(Banks, Xorberax.Bank, "Deposit", "BankDeposit", false);
            Hook(Banks, Xorberax.Bank, "Withdraw", "BankWithdraw", false);
            Hook(Banks, Xorberax.Bank, "TakeOutLoan", "BankLoan", false);
            Hook(Banks, Xorberax.Bank, "RepayLoanAtSettlement", "BankRepay", false);
            Hook(Banks, Xorberax.Bank, "UpdateBankData", "NotInCoop", false);
            Hook(Banks, Xorberax.Bank, "ApplyInitialBankRetaliationForUnpaidLoan", "NotInCoop", false);
            Hook(Banks, Xorberax.Bank, "SyncData", "NotInCoop", false);
            Need(Banks, Xorberax.Bank, "_settlementBankDataBySettlementId");
            foreach (string name in new[] { "SettlementId", "HasAccount", "InterestRate", "Balance", "AccountOpenDate", "LastInterestAccrualDate", "OriginalLoanAmount", "RemainingUnpaidLoan", "LoanStartDate" })
                Need(Banks, Xorberax.BankData, name);

            Hook(Scholars, Xorberax.Scholars, "GetCurrentLectureInfoAtSettlement", "LectureAt", false);
            Hook(Scholars, Xorberax.Scholars, "AttendLecture", "LectureAttend", false);
            Hook(Scholars, Xorberax.Scholars, "OnLectureEnd", "LectureEnd", false);
            Hook(Scholars, Xorberax.Scholars, "OnDailyTick", "NotInCoop", false);
            foreach (string name in new[] { "_lectureSkillId", "_heroIdsOfLectureAttendees", "_lectureExperienceGainPerAttendee", "_startTimeOfLecture", "_lectureDurationInHours", "UpdateMenuTextVariables" })
                Need(Scholars, Xorberax.Scholars, name);
            Need(Scholars, Xorberax.LectureInfo, "Skill");
            Need(Scholars, Xorberax.LectureInfo, "ScholarLevelInfo");

            Hook(Training, Xorberax.Training, "BeginTraining", "TrainBegin", false);
            Hook(Training, Xorberax.Training, "OnHourAdvanced", "NotInCoop", false);
            foreach (string name in new[] { "_isTraining", "_trainingHoursRemaining", "_trainingCooldownHoursRemaining" }) Need(Training, Xorberax.Training, name);

            Hook(Work, Xorberax.Work, "BeginWork", "WorkBegin", false);
            Hook(Work, Xorberax.Work, "OnWorkEnded", "WorkEnd", false);
            Hook(Work, Xorberax.Work, "OnHourlyTick", "NotInCoop", false);
            Hook(Work, Xorberax.Work, "OnVillageBeingRaided", "NotInCoop", false);
            foreach (string name in new[] { "_isWorking", "_lastSettlementWorkedAt", "_hoursRemainingUntilShiftFinished", "_hoursRemainingUntilAbleToWork" }) Need(Work, Xorberax.Work, name);

            foreach (string rule in Rules.Names) Setting(rule);
            Battles.Install(_harmony, Xorberax.Settings.Assembly);
            if (Missing.Count > 0) Log.Line("not found in this version of Xorberax's Legacy, so these parts stay blocked in co-op: " + string.Join(", ", Missing));
            Log.Line("player side ready. In co-op, the server now decides about banks, lectures, training and work.");
        }

        private static void Hook(string feature, Type type, string method, string patch, bool after)
        {
            try
            {
                MethodInfo original = type == null ? null : type.GetMethod(method, Xorberax.Any);
                if (original == null) { Lost(feature, method); return; }
                var mine = new HarmonyMethod(typeof(Patches).GetMethod(patch, BindingFlags.Static | BindingFlags.Public));
                _harmony.Patch(original, after ? null : mine, after ? mine : null);
            }
            catch (Exception e) { Lost(feature, method + " (" + e.GetBaseException().Message + ")"); }
        }

        private static void Need(string feature, Type type, string member)
        {
            if (type == null || type.GetMember(member, Xorberax.Any).Length == 0) Lost(feature, member);
        }

        private static void Lost(string feature, string member) { Off.Add(feature); Missing.Add(member); }

        private static string Blocked(string feature)
        {
            if (Off.Contains(feature)) return "Closed: Xorberax Coop Compat doesn't fit this version of Xorberax's Legacy.";
            try { return ClientBlocked(feature); }
            catch (Exception) { return "Closed: Xorberax Coop Compat doesn't fit this version of Coop."; }
        }

        /// <summary>
        /// Without Coop the mod is left alone. With a Coop version this module can't work with, even asking fails; then the answer
        /// is yes, so the mod's own money code stays blocked.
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

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Session() { return Client.InSession; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ClientBlocked(string feature) { return Client.Blocked(feature); }

        /// <summary>Returns true when the mod's own code should run.</summary>
        private static bool Ask(string feature, int kind, Settlement place, int amount, string lecture, List<string> people, object data)
        {
            try
            {
                if (!InCoop) return true;
                string blocked = Blocked(feature);
                if (blocked != null) Tell(blocked, true);
                else Send(feature, kind, place, amount, lecture, people, data);
            }
            catch (Exception e) { Log.Line("a request could not be sent: " + e); }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Send(string feature, int kind, Settlement place, int amount, string lecture, List<string> people, object data)
        {
            Client.Send(feature, kind, place, amount, lecture, people, data);
        }

        private static void Tell(string text, bool warning) { InformationManager.DisplayMessage(new InformationMessage(text, warning ? Colors.Red : Colors.White)); }

        public static bool NotInCoop() { return !InCoop; }

        // ---- settings: the server's numbers are shown and used during a session

        private static void Setting(string name)
        {
            PropertyInfo property = Xorberax.Settings == null ? null : Xorberax.Settings.GetProperty(name, Xorberax.Any);
            // The switches are read by the mod when a campaign starts and belong to the player.
            if (property == null || property.GetGetMethod() == null || name.StartsWith("Enable", StringComparison.Ordinal)) return;
            string patch = property.PropertyType == typeof(int) ? "IntSetting" : property.PropertyType == typeof(float) ? "FloatSetting" : null;
            if (patch == null) return;
            try { _harmony.Patch(property.GetGetMethod(), null, new HarmonyMethod(typeof(Patches).GetMethod(patch))); }
            catch (Exception e) { Log.Line("setting " + name + " can't follow the server: " + e.GetBaseException().Message); }
        }

        public static void IntSetting(MethodBase __originalMethod, ref int __result)
        {
            double value;
            if (ServerSetting(__originalMethod, out value)) __result = (int)Math.Round(value);
        }

        public static void FloatSetting(MethodBase __originalMethod, ref float __result)
        {
            double value;
            if (ServerSetting(__originalMethod, out value)) __result = (float)value;
        }

        private static bool _broken;
        private static bool Broken()
        {
            if (!_broken) try { ServerRules(); } catch (Exception) { _broken = true; }
            return _broken;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Rules ServerRules() { return Client.Rules; }

        private static bool ServerSetting(MethodBase getter, out double value)
        {
            value = 0;
            if (!InCoop || Broken()) return false;
            Rules rules = ServerRules();
            return rules != null && rules.TryGet(getter.Name.Substring(4), out value);
        }

        // ---- banks

        public static void BankDoor(ref ValueTuple<bool, string> __result)
        {
            try
            {
                if (!InCoop) return;
                string blocked = Blocked(Banks);
                if (blocked != null) __result = new ValueTuple<bool, string>(false, blocked);
            }
            catch (Exception e)
            {
                Log.Once("door", "the bank is closed because of an error: " + e);
                __result = new ValueTuple<bool, string>(false, "Closed because of an error.");
            }
        }

        /// <summary>The mod would also create a banker with a clan here. In co-op a player's PC must not add heroes or clans to the world.</summary>
        public static bool BankDataAt(object __instance, Settlement __0, ref object __result)
        {
            if (!InCoop) return true;
            try { __result = DataAt(__instance, __0); }
            catch (Exception e)
            {
                Log.Once("data", "bank data can't be shown: " + e.GetBaseException().Message);
                __result = Activator.CreateInstance(Xorberax.BankData, true);
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object DataAt(object bank, Settlement town) { return Xorberax.NewBankData(bank, town, Client.AccountAt(town), Client.Rules ?? new Rules()); }

        public static bool BankOpen(Settlement __0, ref bool __result)
        {
            if (Ask(Banks, Net.Ask.Open, __0, 0, null, null, null)) return true;
            __result = false;
            return false;
        }

        public static bool BankClose(Settlement __0) { return Ask(Banks, Net.Ask.Close, __0, 0, null, null, null); }
        public static bool BankDeposit(int __0, Settlement __1) { return Ask(Banks, Net.Ask.Deposit, __1, __0, null, null, null); }
        public static bool BankWithdraw(int __0, Settlement __1) { return Ask(Banks, Net.Ask.Withdraw, __1, __0, null, null, null); }
        public static bool BankLoan(int __0, Settlement __1) { return Ask(Banks, Net.Ask.Loan, __1, __0, null, null, null); }
        public static bool BankRepay(Settlement __0) { return Ask(Banks, Net.Ask.Repay, __0, 0, null, null, null); }

        // ---- scholars

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Offer OfferAt(Settlement town)
        {
            return Blocked(Scholars) != null || Client.HadLecture(town) ? null : Offer.At(Client.Rules, town.StringId, Clock.Today);
        }

        // What the scholar's menu shows stays the same until the player leaves it, whatever happens to the day or the connection meanwhile.
        private static Offer _shown;
        private static string _shownTown;

        private static Offer ShownAt(Settlement town)
        {
            if (_shown != null && _shownTown == town.StringId && Client.InScholarMenu) return _shown;
            _shown = OfferAt(town);
            _shownTown = town.StringId;
            return _shown;
        }

        public static bool LectureAt(Settlement __0, ref object __result)
        {
            if (!InCoop) return true;
            __result = null;
            try
            {
                Offer offer = ShownAt(__0);
                if (offer != null) __result = Xorberax.NewLectureInfo(offer, Skills.All.First(s => s.StringId == offer.Skill));
            }
            catch (Exception e) { Log.Once("lecture", "lectures can't be shown: " + e); }
            return false;
        }

        public static bool LectureAttend(IEnumerable<Hero> __1)
        {
            if (!InCoop) return true;
            try
            {
                Settlement town = Settlement.CurrentSettlement;
                Offer offer = ShownAt(town);
                if (offer == null) { Tell("There is no lecture here now.", true); return false; }
                List<string> people = __1.Where(h => h != null).Select(h => h.StringId).ToList();
                return Ask(Scholars, Net.Ask.Lecture, town, 0, offer.Code, people, new KeyValuePair<Offer, List<string>>(offer, people));
            }
            catch (Exception e) { Log.Line("the lecture could not be requested: " + e); return false; }
        }

        public static bool LectureEnd()
        {
            if (!InCoop) return true;
            try { LectureOver(); }
            catch (Exception e) { Log.Line("the end of a lecture could not be reported: " + e); }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LectureOver() { Client.LectureOver(); }

        // ---- training and work

        public static bool TrainBegin()
        {
            return Ask(Training, Net.Ask.Train, Settlement.CurrentSettlement, 0, null, null, null);
        }

        public static bool WorkBegin()
        {
            return Ask(Work, Net.Ask.Work, Settlement.CurrentSettlement, 0, null, null, null);
        }

        /// <summary>The mod would pay out here. Leaving the menu is enough: the server notices it from Client.WatchMenu and pays.</summary>
        public static bool WorkEnd()
        {
            if (!InCoop) return true;
            try { GameMenu.SwitchToMenu("village"); }
            catch (Exception e) { Log.Line("the working menu could not be closed: " + e); }
            return false;
        }
    }
}
