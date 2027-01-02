using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Buildings;
using TaleWorlds.Core;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>
    /// What the mod does by itself, for the clans of all players, on the server. Experience, prisoners, troops and gold changed here
    /// reach the players through Coop. The amounts are the mod's.
    /// </summary>
    internal static class Work
    {
        private const int CaravanReserve = 1500, CaravanGuardTier = 4, TournamentGold = 500;

        private static bool On(string feature) { return Coop.IsServer && Server.Options.On(feature); }

        private static void Learn(Hero hero, SkillObject skill, float xp) { if (hero != null && hero.IsAlive && xp > 0) hero.AddSkillXp(skill, xp); }

        internal static void Day()
        {
            if (!Coop.IsServer) return;
            OrdersBehavior.Guard("connections", Server.ForgetClosed);
            var away = new HashSet<Hero>(Coop.Players().Where(p => p.Peer == null).Select(p => p.Hero));
            foreach (MobileParty party in MobileParty.All.ToList())
            {
                // The party of a player who is offline stands still, and so does the learning in it.
                if (party.LeaderHero == null || !Coop.IsPlayers(party.ActualClan) || away.Contains(party.LeaderHero)) continue;
                if (On("CompanionXp")) OrdersBehavior.Guard("party experience", () => PartyDay(party));
                if (On("PrisonerRecruiting") && party.PartyComponent is WarPartyComponent) OrdersBehavior.Guard("prisoners", () => PrisonerDay(party));
            }
            if (!On("GovernorXp")) return;
            foreach (Town town in Town.AllFiefs.ToList())
                if (town.Governor != null && town.Governor.GovernorOf != null && Coop.IsPlayers(town.Governor.Clan)) OrdersBehavior.Guard("governor experience", () => GovernorDay(town));
        }

        internal static void PartyDay(MobileParty party)
        {
            Hero leader = party.LeaderHero, scout = party.EffectiveScout, quartermaster = party.EffectiveQuartermaster;
            Learn(scout, DefaultSkills.Roguery, party.Party.NumberOfPrisoners * 5);
            if (scout != leader) Learn(scout, DefaultSkills.Scouting, 25);
            Learn(party.EffectiveSurgeon, DefaultSkills.Steward, party.Party.NumberOfPackAnimals);
            Learn(quartermaster, DefaultSkills.Charm, (party.Morale - 65) * 5);
            if (quartermaster != leader) Learn(quartermaster, DefaultSkills.Steward, 25); // the mod gives this to the scout by mistake
            if (!party.IsCaravan) return;
            Learn(leader, DefaultSkills.Steward, party.Party.NumberOfRegularMembers * 5);
            Learn(leader, DefaultSkills.Scouting, 50);
            if (Server.Options.Mods("caravanXP_to_player") != 0 && leader.Clan != null)
                Learn(leader.Clan.Leader, DefaultSkills.Trade, Campaign.Current.Models.ClanFinanceModel.CalculateOwnerIncomeFromCaravan(party) / 25);
        }

        internal static void GovernorDay(Town town)
        {
            Hero governor = town.Governor;
            if (town.IsTown) Learn(governor, DefaultSkills.Trade, town.TradeTaxAccumulated / 10);
            Learn(governor, DefaultSkills.Engineering, town.IsTown ? 50 : 25);
            SkillObject[] weapons = { DefaultSkills.OneHanded, DefaultSkills.TwoHanded, DefaultSkills.Polearm, DefaultSkills.Bow, DefaultSkills.Crossbow, DefaultSkills.Throwing };
            Learn(governor, weapons[MBRandom.RandomInt(weapons.Length)], Math.Min(10, town.Militia / 20));
            Learn(governor, DefaultSkills.Steward, Math.Max(town.ProsperityChange * 5, 0) + town.Settlement.BoundVillages.Count * 5);
            Learn(governor, DefaultSkills.Leadership, town.GetNumberOfTroops() / 5);
            Learn(governor, DefaultSkills.Charm, town.Loyalty);
        }

        /// <summary>
        /// The quartermaster talks prisoners round. The mod's own call has the troop's position and the amount swapped for this game
        /// version, so there it changes the wrong prisoners, or none.
        /// </summary>
        internal static void PrisonerDay(MobileParty party)
        {
            Hero talker = party.EffectiveQuartermaster;
            TroopRoster prisoners = party.PrisonRoster;
            if (talker == null || prisoners == null || prisoners.Count == 0) return;
            int charm = talker.GetSkillValue(DefaultSkills.Charm), amount = 1 + charm / 20, groups = Math.Min(1 + charm / 10, prisoners.Count);
            int start = MBRandom.RandomInt(prisoners.Count);
            for (int i = 0; i < prisoners.Count && groups > 0; i++)
            {
                int index = (start + i) % prisoners.Count;
                CharacterObject troop = prisoners.GetCharacterAtIndex(index);
                if (!troop.IsRegular || prisoners.GetElementXp(index) >= prisoners.GetElementNumber(index) * troop.ConformityNeededToRecruitPrisoner) continue;
                PerkObject perk = talker.IsFemale != troop.IsFemale ? DefaultPerks.Charm.InBloom : DefaultPerks.Charm.YoungAndRespectful;
                int bonus = talker.GetPerkValue(perk) ? (int)(amount * perk.PrimaryBonus) : 0;
                prisoners.AddXpToTroopAtIndex(index, amount + bonus);
                Learn(talker, DefaultSkills.Charm, troop.Tier * 5 + 5);
                groups--;
            }
        }

        /// <summary>A players' caravan hires guards in towns with its own trade gold.</summary>
        internal static void Entered(MobileParty party, Settlement place)
        {
            if (party == null || place == null || !party.IsCaravan || !place.IsTown || party.LeaderHero == null || !On("CaravanRecruiting") || !Coop.IsPlayers(party.ActualClan)) return;
            Hero leader = party.LeaderHero;
            Learn(leader, DefaultSkills.Trade, 10);
            int members = party.Party.NumberOfRegularMembers, limit = party.Party.PartySizeLimit;
            if (members >= limit - 1) return;
            int highest = CaravanGuardTier + leader.GetSkillValue(DefaultSkills.Leadership) / 25;
            List<CharacterObject> guards = CharacterObject.All.Where(c => c.Occupation == Occupation.CaravanGuard && c.Culture == place.Culture && c.Tier <= highest).ToList();
            if (guards.Count == 0) return;
            CharacterObject guard = guards[MBRandom.RandomInt(guards.Count)];
            int price = Campaign.Current.Models.PartyWageModel.GetTroopRecruitmentCost(guard, leader).RoundedResultNumber;
            int count = Math.Min(members < limit / 2 ? 5 : 1, limit - members);
            if (price > 0) count = Math.Min(count, (party.PartyTradeGold - CaravanReserve) / price);
            if (count <= 0) return;
            party.MemberRoster.AddToCounts(guard, count);
            if (price > 0) party.PartyTradeGold -= price * count;
            Learn(leader, DefaultSkills.Leadership, guard.Tier * 2 * count);
            Learn(leader, DefaultSkills.Tactics, guard.Tier * 2 * count);
        }

        internal static void Built(Town town, Building building, int change)
        {
            if (change > 0 && town != null && building != null && town.Governor != null && On("GovernorXp") && Coop.IsPlayers(town.Governor.Clan))
                Learn(town.Governor, DefaultSkills.Engineering, building.GetConstructionCost());
        }

        /// <summary>A companion or relative, not a player, won a tournament.</summary>
        internal static void TournamentWon(CharacterObject winner)
        {
            Hero hero = winner == null ? null : winner.HeroObject;
            if (hero == null || hero.Clan == null || hero.Clan.Leader == null || !On("TournamentGold") || !Coop.IsPlayers(hero.Clan) || Coop.IsPlayer(hero)) return;
            GiveGoldAction.ApplyBetweenCharacters(null, hero.Clan.Leader, TournamentGold);
        }
    }
}
