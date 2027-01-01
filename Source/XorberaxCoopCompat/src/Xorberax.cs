using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using XorberaxCoopCompat.Net;

namespace XorberaxCoopCompat
{
    /// <summary>The members of Xorberax's Legacy that are used, all found by name at run time. Nothing of the mod is copied or shipped.</summary>
    internal static class Xorberax
    {
        internal const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        internal static Type Settings, Bank, BankData, Scholars, LectureInfo, LevelInfo, ScholarTools, Training, Work;

        internal static bool Find()
        {
            Assembly mod = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "XorberaxLegacy");
            if (mod == null) return false;
            Settings = mod.GetType("XorberaxLegacy.Settings.Settings");
            Bank = mod.GetType("XorberaxLegacy.Logic.BanksofCalradiaCampaignBehavior");
            BankData = mod.GetType("XorberaxLegacy.Objects.BanksofCalradia.BankData");
            Scholars = mod.GetType("XorberaxLegacy.Logic.ScholarsofCalradiaCampaignBehavior");
            LectureInfo = mod.GetType("XorberaxLegacy.Objects.ScholarsofCalradia.LectureInfo");
            LevelInfo = mod.GetType("XorberaxLegacy.Objects.ScholarsofCalradia.ScholarLevelInfo");
            ScholarTools = mod.GetType("XorberaxLegacy.Utilities.ScholarsofCalradiaUtilities");
            Training = mod.GetType("XorberaxLegacy.Logic.TrainingFieldCampaignBehavior");
            Work = mod.GetType("XorberaxLegacy.Logic.HonestWorkCampaignBehavior");
            return true;
        }

        internal static object Get(Type type, object target, string name)
        {
            FieldInfo field = type.GetField(name, Any);
            if (field != null) return field.GetValue(target);
            PropertyInfo property = type.GetProperty(name, Any);
            if (property == null) throw new MissingMemberException(type.Name, name);
            return property.GetValue(target, null);
        }

        internal static void Set(Type type, object target, string name, object value)
        {
            FieldInfo field = type.GetField(name, Any);
            if (field != null) { field.SetValue(target, value); return; }
            PropertyInfo property = type.GetProperty(name, Any);
            if (property == null) throw new MissingMemberException(type.Name, name);
            property.SetValue(target, value, null);
        }

        internal static object Call(Type type, object target, string name, params object[] arguments)
        {
            MethodInfo method = type.GetMethod(name, Any);
            if (method == null) throw new MissingMethodException(type.Name, name);
            return method.Invoke(target, arguments);
        }

        /// <summary>The mod's behaviour in the running campaign, or null if the player switched that part of the mod off.</summary>
        internal static object Behaviour(Type type)
        {
            if (type == null || Campaign.Current == null || Campaign.Current.CampaignBehaviorManager == null) return null;
            return Campaign.Current.CampaignBehaviorManager.GetBehaviors<CampaignBehaviorBase>().FirstOrDefault(b => b.GetType() == type);
        }

        // ---- bank

        internal static object NewBankData(object bank, Settlement town, XcAccount account, Rules rules)
        {
            object data = Activator.CreateInstance(BankData, true);
            Set(BankData, data, "SettlementId", town.StringId);
            bool open = account != null && account.Open;
            Set(BankData, data, "HasAccount", open);
            // Without an account the mod shows the interest a new one would get.
            Set(BankData, data, "InterestRate", open ? account.Interest : (float)global::XorberaxCoopCompat.Bank.Interest(rules, town, 0));
            if (account == null) return data;
            Set(BankData, data, "Balance", account.Balance);
            Set(BankData, data, "AccountOpenDate", Clock.At(account.Opened));
            Set(BankData, data, "LastInterestAccrualDate", Clock.At(account.LastInterest));
            Set(BankData, data, "OriginalLoanAmount", account.Loan);
            Set(BankData, data, "RemainingUnpaidLoan", account.Owed);
            // The mod works out the last day itself from the first one and the loan term. The server's last day is what counts.
            if (account.Owed > 0) Set(BankData, data, "LoanStartDate", Clock.At(account.LoanDue - rules.Int("LoanTerm") * Clock.Day + Clock.Hour));
            return data;
        }

        /// <summary>Replaces everything the mod believes about banks with what the server said.</summary>
        internal static void ShowAccounts(object bank, IEnumerable<XcAccount> accounts, Rules rules)
        {
            var known = (IDictionary)Get(Bank, bank, "_settlementBankDataBySettlementId");
            if (known == null)
            {
                known = (IDictionary)Activator.CreateInstance(Bank.GetField("_settlementBankDataBySettlementId", Any).FieldType);
                Set(Bank, bank, "_settlementBankDataBySettlementId", known);
            }
            known.Clear();
            foreach (XcAccount account in accounts)
            {
                Settlement town = Settlement.Find(account.Town);
                if (town != null && town.Town != null) known[account.Town] = NewBankData(bank, town, account, rules);
            }
        }

        // ---- scholars

        internal static object NewLectureInfo(Offer offer, SkillObject skill)
        {
            object level = Activator.CreateInstance(LevelInfo, true);
            string name = Offer.Levels[offer.Level];
            try { name = (string)Get(LevelInfo, Call(ScholarTools, null, "GetScholarLevelInfo", offer.Level), "ScholarLevelName"); }
            catch (Exception) { } // only the translated name
            Set(LevelInfo, level, "ScholarLevelName", name);
            Set(LevelInfo, level, "ExperienceGainPerAttendee", offer.Xp);
            Set(LevelInfo, level, "CostPerAttendee", offer.Cost);
            Set(LevelInfo, level, "LectureDurationInHours", offer.Hours);
            object info = Activator.CreateInstance(LectureInfo, true);
            Set(LectureInfo, info, "Skill", skill);
            Set(LectureInfo, info, "ScholarLevelInfo", level);
            return info;
        }
    }
}
