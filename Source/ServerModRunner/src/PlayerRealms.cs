using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;

namespace CoopServerModRunner
{
    /// <summary>
    /// Cultural Integration helps "the player's realm" and asks the game for its one player. A server has none of its own, so here it means
    /// the realm of any player who has joined.
    /// </summary>
    internal static class PlayerRealms
    {
        internal static void Install(Assembly code)
        {
            MethodInfo question = code.GetType("CulturalIntegration.Behaviors.CulturalIntegrationBehavior", true).GetMethod("IsInPlayerRealm", new[] { typeof(Settlement) });
            if (question == null || question.ReturnType != typeof(bool)) { Log.Line("CulturalIntegration: player realms can't be recognised in this version, so it only follows the server's own character."); return; }
            new Harmony("coop.servermodrunner").Patch(question, new HarmonyMethod(typeof(PlayerRealms).GetMethod("Answer")));
            Log.Line("CulturalIntegration: counts the realm of every player.");
        }

        public static bool Answer(Settlement settlement, ref bool __result)
        {
            __result = Belongs(settlement == null ? null : settlement.OwnerClan);
            return false;
        }

        private static bool Belongs(Clan owner)
        {
            if (owner == null) return false;
            if (IsPlayer(owner)) return true;
            Kingdom kingdom = owner.Kingdom;
            if (kingdom == null) return false;
            foreach (Clan clan in kingdom.Clans)
                if (IsPlayer(clan)) return true;
            return false;
        }

        // Coop gives the clan of every player who joins an id that starts with "Player". The game's own clans never have one.
        private static bool IsPlayer(Clan clan)
        {
            return clan != null && !clan.IsEliminated && clan.StringId != null && clan.StringId.StartsWith("Player", StringComparison.Ordinal);
        }
    }
}
