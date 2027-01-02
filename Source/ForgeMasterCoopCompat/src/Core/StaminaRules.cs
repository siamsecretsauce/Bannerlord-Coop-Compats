using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ForgeMasterCoopCompat.Net;
using GameInterface.Services.Smithing.Interfaces;
using HarmonyLib;
using LiteNetLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;

namespace ForgeMasterCoopCompat
{
    /// <summary>
    /// The server's side of the mod's stamina settings. In the game's own tabs (smelting, refining, weapons) Coop's server does the work
    /// and counts the stamina, and it refuses a smith who has 10 or less. It knows nothing of the mod, so a player with endless stamina saw a
    /// full bar and was still held up. Here every smith gets the settings of the player he belongs to.
    /// </summary>
    internal static class StaminaRules
    {
        internal sealed class Work
        {
            internal bool Endless;
            internal float Cost;
            internal int Before;
        }

        private static readonly Dictionary<NetPeer, FmcStamina> Known = new Dictionary<NetPeer, FmcStamina>(new Coop.SamePeer());
        private static bool _tried;

        internal static void Clear() { Known.Clear(); }

        internal static void Learn(NetPeer peer, FmcStamina settings)
        {
            foreach (NetPeer gone in Known.Keys.Where(p => p.ConnectionState != ConnectionState.Connected).ToList()) Known.Remove(gone);
            if (!(settings.Cost >= 0 && settings.Cost <= 100)) settings.Cost = 1;
            FmcStamina old;
            bool news = !Known.TryGetValue(peer, out old) || old.EndlessPlayer != settings.EndlessPlayer || old.EndlessCompanions != settings.EndlessCompanions || old.Cost != settings.Cost;
            Known[peer] = settings;
            if (!_tried)
            {
                _tried = true;
                try { Install(); } catch (Exception e) { Log.Line("ERROR: the mod's stamina settings don't count in the game's own smithing tabs: " + e.GetBaseException()); }
            }
            if (!news) return;
            Hero player = Coop.HeroOf(peer);
            Log.Line("stamina settings of " + (player == null ? "a player" : player.Name + "") + ": endless for the player " + (settings.EndlessPlayer ? "on" : "off")
                + ", for companions " + (settings.EndlessCompanions ? "on" : "off") + ", cost x" + settings.Cost.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        }

        // Only now: patching compiles Coop's methods anew, and by now Coop has changed the game's methods that they call.
        private static void Install()
        {
            var harmony = new Harmony("coop.forgemastercoopcompat.server");
            try
            {
                foreach (string name in new[] { "DoSmelting", "DoRefinement", "CreateCraftedWeaponInternal" })
                {
                    MethodInfo method = typeof(CraftingCampaignBehaviorInterface).GetMethod(name);
                    if (method == null) throw new MissingMethodException("Coop's " + name);
                    harmony.Patch(method, Own("Before"), null, null, Own("After"));
                }
                Log.Line("server ready: the mod's stamina settings count in the game's own smithing tabs too.");
            }
            catch (Exception)
            {
                harmony.UnpatchAll(harmony.Id);
                throw;
            }
        }

        private static HarmonyMethod Own(string name) { return new HarmonyMethod(typeof(StaminaRules).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)); }

        private static void Before(CraftingCampaignBehavior craftingBehavior, Hero craftingHero, out Work __state)
        {
            __state = null;
            try
            {
                Work work = For(craftingHero);
                if (work == null) return;
                work.Before = craftingBehavior.GetHeroCraftingStamina(craftingHero);
                __state = work;
                if (work.Endless) craftingBehavior.SetHeroCraftingStamina(craftingHero, craftingBehavior.GetMaxHeroCraftingStamina(craftingHero));
            }
            catch (Exception e) { Log.Once("before", "ERROR: stamina settings were not used: " + e.GetBaseException()); }
        }

        // A finalizer, so the smith's own stamina comes back even if Coop's method fails. Coop tells the players what is returned here.
        private static void After(CraftingCampaignBehavior craftingBehavior, Hero craftingHero, ref int __result, Work __state)
        {
            if (__state == null) return;
            try
            {
                int now = __state.Before;
                if (!__state.Endless)
                {
                    int spent = __state.Before - craftingBehavior.GetHeroCraftingStamina(craftingHero);
                    now = Math.Max(0, __state.Before - (int)Math.Round(spent * (double)__state.Cost, MidpointRounding.AwayFromZero));
                }
                craftingBehavior.SetHeroCraftingStamina(craftingHero, now);
                __result = now;
            }
            catch (Exception e) { Log.Once("after", "ERROR: the stamina could not be set: " + e.GetBaseException()); }
        }

        /// <summary>Null when nothing is different from the game.</summary>
        private static Work For(Hero smith)
        {
            if (smith == null) return null;
            bool isPlayer = Coop.IsPlayer(smith);
            foreach (KeyValuePair<NetPeer, FmcStamina> known in Known)
            {
                Hero player = Coop.HeroOf(known.Key);
                if (player == null) continue;
                // A companion belongs to the player who leads the party.
                if (isPlayer ? player != smith : smith.PartyBelongedTo == null || smith.PartyBelongedTo.LeaderHero != player) continue;
                bool endless = isPlayer ? known.Value.EndlessPlayer : known.Value.EndlessCompanions;
                return endless || known.Value.Cost != 1 ? new Work { Endless = endless, Cost = known.Value.Cost } : null;
            }
            return null;
        }
    }
}
