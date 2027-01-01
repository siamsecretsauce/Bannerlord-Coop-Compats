using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using XorberaxCoopCompat.Net;

namespace XorberaxCoopCompat
{
    /// <summary>Working a shift at a village.</summary>
    internal static class HonestWork
    {
        internal static Result Start(Ledger ledger, Rules rules, Hero hero, Settlement village)
        {
            if (village.Village.VillageState != Village.VillageStates.Normal) return Result.No("Nobody can work here now.");
            KeyValuePair<string, long> last;
            if (ledger.WorkAgain.TryGetValue(hero.StringId, out last) && last.Key == village.StringId)
            {
                if (last.Value > Clock.Now) return Result.No("You will be able to work again in this village in " + Math.Ceiling((last.Value - Clock.Now) / (double)Clock.Hour) + " hours.");
            }
            else
            {
                float hour = CampaignTime.Now.CurrentHourInDay;
                if (hour <= 6f || hour >= 20f) return Result.No("The villagers only work by day.");
            }
            ledger.Activities.Add(new Activity { Hero = hero.StringId, Town = village.StringId, Kind = Ask.Work, Start = Clock.Now, Hours = rules.Int("HoursInShift") });
            return Result.Done("You begin to work.");
        }

        /// <summary>Ends the shift and pays for the full hours worked. The pay and the gift are taken from the village.</summary>
        internal static string End(Ledger ledger, Rules rules, Hero hero, Settlement village, Activity work)
        {
            ledger.Activities.Remove(work);
            int hour = (int)CampaignTime.Now.CurrentHourInDay;
            ledger.WorkAgain[work.Hero] = new KeyValuePair<string, long>(work.Town, Clock.Now + (rules.Int("WorkCooldownInHours") + (hour < 6 ? 6 : 24) - hour) * Clock.Hour);
            int hours = Math.Min(work.HoursDone, work.Hours);
            if (hours <= 0) return "You stopped working.";

            double share = hours / (double)work.Hours;
            int relation = (int)(rules.Int("RelationChangeWithVillageNotablesFromFullShift") * share);
            if (relation > 0) foreach (Hero notable in village.Notables.ToList()) ChangeRelationAction.ApplyRelationChangeBetweenHeroes(hero, notable, relation, false);
            hero.AddSkillXp(DefaultSkills.Athletics, (float)(rules.Int("AthleticsExperienceGainedFromFullShift") * share));

            string gift = Gift(rules, hero, village);
            int funds = village.SettlementComponent.Gold;
            double hourly = Math.Floor(funds * MBRandom.RandomFloat * rules.Number("MaxPercentageOfSettlementFundsToEarnFromFullShift"));
            hourly += Math.Floor(hourly * Workers(hero) * rules.Number("BonusPercentageOfPaymentGainedPerWorker"));
            int pay = (int)Math.Max(0, Math.Min(hourly * hours, Math.Min(funds, rules.Int("PaymentLimit"))));
            if (!Money.Fits(hero, pay)) pay = 0;
            int paid = pay > 0 ? Money.Give(hero, pay, village) : 0;
            if (paid > 0) return "You were paid " + Money.Text(paid) + " for " + hours + (hours == 1 ? " hour" : " hours") + " of work" + (gift == null ? "." : ", and received " + gift + ".");
            return gift == null ? "The villagers can't afford to pay you for your work." : "The villagers gave you " + gift + " as payment for your work.";
        }

        private static string Gift(Rules rules, Hero hero, Settlement village)
        {
            if (village.ItemRoster.Count == 0 || MBRandom.RandomFloat > rules.Number("ProbabilityOfReceivingGift")) return null;
            ItemRosterElement item = village.ItemRoster.GetElementCopyAtIndex(MBRandom.RandomInt(village.ItemRoster.Count));
            int count = Math.Min(MBRandom.RandomInt(Math.Max(item.Amount, 1)), rules.Int("MaxGiftQuantity"));
            if (count <= 0) return null;
            village.ItemRoster.AddToCounts(item.EquipmentElement, -count);
            hero.PartyBelongedTo.ItemRoster.AddToCounts(item.EquipmentElement, count);
            return count + " " + item.EquipmentElement.Item.Name;
        }

        private static int Workers(Hero hero)
        {
            return hero.PartyBelongedTo.MemberRoster.GetTroopRoster().Where(t => t.Character != null && !t.Character.IsHero && t.Character.Occupation == Occupation.Soldier).Sum(t => t.Number);
        }
    }
}
