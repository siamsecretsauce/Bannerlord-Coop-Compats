using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using XorberaxCoopCompat.Net;

namespace XorberaxCoopCompat
{
    /// <summary>Training the party's troops at a town's arena.</summary>
    internal static class Training
    {
        internal static Result Start(Ledger ledger, Rules rules, Hero hero, Settlement town)
        {
            MobileParty party = hero.PartyBelongedTo;
            long again;
            if (ledger.TrainAgain.TryGetValue(hero.StringId, out again) && again > Clock.Now)
                return Result.No("Your troops have trained recently and need " + Math.Ceiling((again - Clock.Now) / (double)Clock.Hour) + " more hours to recover.");
            if (party.MemberRoster.TotalRegulars <= 0) return Result.No("You have no troops to train.");
            if (party.AttachedTo != null) return Result.No("You cannot train while your party follows an army.");
            if (town.Town.HasTournament) return Result.No("The arena is busy with a tournament.");
            double cost = (double)party.MemberRoster.TotalRegulars * rules.Int("TrainingCostPerUnit")
                + rules.Number("AdditionalFeeForSettlementFactor") * (town.Town.Prosperity + town.Militia);
            if (cost > hero.Gold) return Result.No("You cannot afford to train your troops here. It costs " + Money.Text((long)cost) + ".");
            int price = (int)cost, paid = price > 0 ? Money.Take(hero, price, town) : 0;
            if (paid < price)
            {
                if (paid > 0) Money.Give(hero, paid, town);
                return Result.No("The payment failed.");
            }
            ledger.Activities.Add(new Activity { Hero = hero.StringId, Town = town.StringId, Kind = Ask.Train, Start = Clock.Now, Hours = rules.Int("MaximumHoursToTrain") });
            return Result.Done("Your troops begin to train. You paid " + Money.Text(paid) + ".");
        }

        internal static string Hour(Rules rules, Hero hero, Settlement town, Activity training)
        {
            MobileParty party = hero.PartyBelongedTo;
            training.HoursDone++;
            int basic = (int)(rules.Int("ArenaExperiencePerHour") + town.Militia * rules.Number("AdditionalExperiencePerHourPerSettlementMilitia"));
            bool bySkill = rules.On("EnableSkillBasedExperienceGain"), injuries = rules.On("EnableTrainingInjury");
            double risk = rules.Number("ArenaInjuryProbability");
            int trained = 0, hurt = 0;
            long experience = 0;
            // A copy, because both changes below edit the roster that is being read.
            foreach (var troop in party.MemberRoster.GetTroopRoster().ToList())
            {
                int healthy = troop.Number - troop.WoundedNumber;
                if (troop.Character == null || troop.Character.IsHero || healthy <= 0) continue;
                int each = (int)(basic * (bySkill ? Multiplier(rules, party, troop.Character) : 1));
                int gained = (int)Math.Min((long)each * healthy, 10000000);
                party.MemberRoster.AddXpToTroop(troop.Character, gained);
                int wounded = 0;
                if (injuries) for (int i = 0; i < healthy; i++) if (MBRandom.RandomFloat <= risk) wounded++;
                if (wounded > 0) party.MemberRoster.WoundTroop(troop.Character, wounded);
                trained += healthy;
                hurt += wounded;
                experience += gained;
            }
            return trained + (trained == 1 ? " troop" : " troops") + " gained " + experience.ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture) + " experience."
                + (hurt > 0 ? " " + hurt + (hurt == 1 ? " was" : " were") + " wounded during training." : "");
        }

        internal static void End(Ledger ledger, Rules rules, Activity training)
        {
            ledger.Activities.Remove(training);
            ledger.TrainAgain[training.Hero] = Clock.Now + rules.Int("TrainingCooldownHours") * Clock.Hour;
        }

        // The party's best teachers decide how much a troop learns: the weapon skills it uses, and a random part of the leader skills.
        private static double Multiplier(Rules rules, MobileParty party, CharacterObject troop)
        {
            double most = rules.Int("MaxSkillValue"), sum = 0;
            if (troop.IsRanged) sum += Best(party, DefaultSkills.Bow) + Best(party, DefaultSkills.Crossbow);
            if (troop.IsInfantry) sum += Best(party, DefaultSkills.Polearm) + Best(party, DefaultSkills.OneHanded) + Best(party, DefaultSkills.TwoHanded);
            if (troop.IsMounted) sum += Best(party, DefaultSkills.Riding);
            if (troop.HasThrowingWeapon()) sum += Best(party, DefaultSkills.Throwing);
            sum += (Best(party, DefaultSkills.Leadership) + Best(party, DefaultSkills.Tactics) + Best(party, DefaultSkills.Athletics)) * MBRandom.RandomFloat;
            return 1 + sum / most;
        }

        private static double Best(MobileParty party, SkillObject skill)
        {
            int best = 0;
            for (int i = 0; i < party.MemberRoster.Count; i++)
            {
                CharacterObject who = party.MemberRoster.GetCharacterAtIndex(i);
                if (who.IsHero && !who.HeroObject.IsWounded) best = Math.Max(best, who.GetSkillValue(skill));
            }
            return best;
        }
    }
}
