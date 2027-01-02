using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.Naval;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace UsefulCompanionsCoopCompat
{
    // The mod changes these limits on the players' PCs only. On the server, which decides, the same is added here for the players'
    // own clans. Everything else is passed on to the model that was there before.

    internal static class Models
    {
        internal static void Add(CampaignGameStarter starter, Options options)
        {
            if (options.PartyLimits && starter.GetModel<PartySizeLimitModel>() != null) starter.AddModel<PartySizeLimitModel>(new PartyLimits());
            if (options.GovernorProsperity && starter.GetModel<SettlementProsperityModel>() != null) starter.AddModel<SettlementProsperityModel>(new GovernorProsperity());
            if (options.ClanLimits && starter.GetModel<ClanTierModel>() != null) starter.AddModel<ClanTierModel>(new ClanLimits());
        }

        internal static bool Players(Clan clan)
        {
            try { return Coop.IsServer && Coop.IsPlayers(clan); }
            catch (Exception e) { Log.Once("models", "the limits can't be changed: " + e.GetBaseException().Message); return false; }
        }
    }

    internal sealed class PartyLimits : PartySizeLimitModel
    {
        public override ExplainedNumber GetPartyMemberSizeLimit(PartyBase party, bool isCurrentlyAtSea, bool includeDescriptions = false)
        {
            ExplainedNumber limit = BaseModel.GetPartyMemberSizeLimit(party, isCurrentlyAtSea, includeDescriptions);
            if (party.IsMobile && party.MobileParty.IsCaravan && party.MobileParty.EffectiveQuartermaster != null && Models.Players(party.MobileParty.ActualClan))
                limit.Add(party.MobileParty.EffectiveQuartermaster.GetSkillValue(DefaultSkills.Steward) / 10, new TextObject("{=UCmps001}Quartermaster"));
            return limit;
        }

        public override ExplainedNumber GetPartyPrisonerSizeLimit(PartyBase party, bool includeDescriptions = false)
        {
            ExplainedNumber limit = BaseModel.GetPartyPrisonerSizeLimit(party, includeDescriptions);
            if (party.IsMobile && party.MobileParty.EffectiveScout != null && Models.Players(party.MobileParty.ActualClan))
                limit.Add(party.MobileParty.EffectiveScout.GetSkillValue(DefaultSkills.Roguery) / 25, new TextObject("{=UCmps002}Scout"));
            return limit;
        }

        public override int MinimumNumberOfVillagersAtVillagerParty { get { return BaseModel.MinimumNumberOfVillagersAtVillagerParty; } }
        public override ExplainedNumber CalculateGarrisonPartySizeLimit(Settlement settlement, bool includeDescriptions = false) { return BaseModel.CalculateGarrisonPartySizeLimit(settlement, includeDescriptions); }
        public override int GetClanTierPartySizeEffectForHero(Hero hero) { return BaseModel.GetClanTierPartySizeEffectForHero(hero); }
        public override int GetNextClanTierPartySizeEffectChangeForHero(Hero hero) { return BaseModel.GetNextClanTierPartySizeEffectChangeForHero(hero); }
        public override int GetAssumedPartySizeForLordParty(Hero leaderHero, IFaction partyMapFaction, Clan actualClan) { return BaseModel.GetAssumedPartySizeForLordParty(leaderHero, partyMapFaction, actualClan); }
        public override int GetIdealVillagerPartySize(Village village) { return BaseModel.GetIdealVillagerPartySize(village); }
        public override TroopRoster FindAppropriateInitialRosterForMobileParty(MobileParty party, PartyTemplateObject partyTemplate) { return BaseModel.FindAppropriateInitialRosterForMobileParty(party, partyTemplate); }
        public override List<Ship> FindAppropriateInitialShipsForMobileParty(MobileParty party, PartyTemplateObject partyTemplate) { return BaseModel.FindAppropriateInitialShipsForMobileParty(party, partyTemplate); }
    }

    /// <summary>While a players' town runs out of food, its governor stops it from growing, and lets it shrink a little if stocks are low.</summary>
    internal sealed class GovernorProsperity : SettlementProsperityModel
    {
        public override ExplainedNumber CalculateProsperityChange(Town fortification, bool includeDescriptions = false)
        {
            ExplainedNumber change = BaseModel.CalculateProsperityChange(fortification, includeDescriptions);
            if (fortification.Governor == null || !Models.Players(fortification.Governor.Clan)) return change;
            float food = fortification.FoodChange;
            if (food >= 0) return change;
            float less = -Math.Max(change.ResultNumber, 0), stock = fortification.FoodStocks;
            int most = fortification.FoodStocksUpperLimit(), skill = fortification.Governor.GetSkillValue(DefaultSkills.Charm) / 25;
            if (stock < most / 4) less += Math.Max(-skill, food * 2);
            else if (stock < most / 2) less += Math.Max(-skill, food);
            change.Add(less, new TextObject("{=UCmp0001}Governor"));
            return change;
        }

        public override ExplainedNumber CalculateHearthChange(Village village, bool includeDescriptions = false) { return BaseModel.CalculateHearthChange(village, includeDescriptions); }
    }

    /// <summary>More companions and parties for the players' clans. Off in the mod unless its settings say otherwise.</summary>
    internal sealed class ClanLimits : ClanTierModel
    {
        public override int GetCompanionLimit(Clan clan) { return BaseModel.GetCompanionLimit(clan) + (Models.Players(clan) ? Server.Options.Mods("clan_member_limit_boost") : 0); }
        public override int GetPartyLimitForTier(Clan clan, int clanTierToCheck) { return BaseModel.GetPartyLimitForTier(clan, clanTierToCheck) + (Models.Players(clan) ? Server.Options.Mods("clan_party_limit_boost") : 0); }

        public override int MinClanTier { get { return BaseModel.MinClanTier; } }
        public override int MaxClanTier { get { return BaseModel.MaxClanTier; } }
        public override int MercenaryEligibleTier { get { return BaseModel.MercenaryEligibleTier; } }
        public override int VassalEligibleTier { get { return BaseModel.VassalEligibleTier; } }
        public override int BannerEligibleTier { get { return BaseModel.BannerEligibleTier; } }
        public override int RebelClanStartingTier { get { return BaseModel.RebelClanStartingTier; } }
        public override int CompanionToLordClanStartingTier { get { return BaseModel.CompanionToLordClanStartingTier; } }
        public override int CalculateInitialRenown(Clan clan) { return BaseModel.CalculateInitialRenown(clan); }
        public override int CalculateInitialInfluence(Clan clan) { return BaseModel.CalculateInitialInfluence(clan); }
        public override int CalculateTier(Clan clan) { return BaseModel.CalculateTier(clan); }
        public override ValueTuple<ExplainedNumber, bool> HasUpcomingTier(Clan clan, out TextObject extraExplanation, bool includeDescriptions = false) { return BaseModel.HasUpcomingTier(clan, out extraExplanation, includeDescriptions); }
        public override int GetRequiredRenownForTier(int tier) { return BaseModel.GetRequiredRenownForTier(tier); }
    }
}
