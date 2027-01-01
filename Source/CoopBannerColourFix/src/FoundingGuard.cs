using System;
using System.Reflection;
using HarmonyLib;

namespace CoopBannerColourFix
{
    /// <summary>
    /// When a player founds a kingdom, the game gives it the clan's banner and then repaints that banner with two colours,
    /// because every clan that enters a kingdom is repainted. Coop then sends the repainted banner to everyone. This keeps
    /// the colours of a player clan that enters a kingdom it already rules, which only happens when founding one, and gives
    /// the kingdom its own copy of the banner. Joining someone else's kingdom still repaints, as in the normal game.
    /// </summary>
    internal static class FoundingGuard
    {
        internal sealed class Saved
        {
            internal object Clan, Kingdom, Own, Shown;
            internal int[] OwnColours, ShownColours;
        }

        internal static void Install()
        {
            var harmony = new Harmony("coop.bannercolourfix");
            int hooked = 0;
            // The setter does nothing but call the inner method, which may be compiled into it. Whichever runs is covered,
            // and doing it twice changes nothing.
            foreach (MethodInfo method in new[] { GameApi.ClanSetKingdomInternal, GameApi.ClanKingdomSetter })
            {
                if (method == null) continue;
                harmony.Patch(method, Hook("Before", Priority.Last), Hook("After", Priority.First));
                hooked++;
            }
            if (hooked == 0) Log.Line("Clan.Kingdom was not found in this game version. Founding a kingdom may still repaint the banner.");
        }

        private static HarmonyMethod Hook(string name, int priority)
        {
            return new HarmonyMethod(typeof(FoundingGuard).GetMethod(name)) { priority = priority };
        }

        public static void Before(object __instance, object __0, out Saved __state)
        {
            __state = null;
            try
            {
                if (__0 == null || !GameApi.Rules(__instance, __0) || !GameApi.IsCoopPlayerClan(__instance)) return;
                if (ReferenceEquals(GameApi.KingdomOf(__instance), __0)) return;
                var saved = new Saved { Clan = __instance, Kingdom = __0, Own = GameApi.OwnBanner(__instance), Shown = GameApi.BannerOf(__0) };
                saved.OwnColours = GameApi.ReadLayerColours(saved.Own);
                saved.ShownColours = GameApi.ReadLayerColours(saved.Shown);
                __state = saved;
            }
            catch (Exception e) { Log.Once("founding1", "could not read a founder's banner: " + e.GetBaseException().Message); }
        }

        public static void After(Saved __state)
        {
            if (__state == null || !ReferenceEquals(GameApi.KingdomOf(__state.Clan), __state.Kingdom)) return;
            try
            {
                bool repainted = GameApi.WriteLayerColours(__state.Own, __state.OwnColours);
                repainted |= GameApi.WriteLayerColours(__state.Shown, __state.ShownColours);
                bool shared = GameApi.SeparateKingdomBanner(__state.Clan);
                GameApi.StoreKingdomColours(__state.Kingdom);
                if (!repainted && !shared) return;
                Log.Line("founding: " + GameApi.Describe(__state.Clan) + (repainted ? ", repainted by the game and put back" : ", unchanged")
                    + ", kingdom banner " + GameApi.Code(GameApi.ShownBanner(__state.Clan)));
            }
            catch (Exception e) { Log.Once("founding2", "could not keep a founder's banner: " + e.GetBaseException().Message); }
        }
    }
}
