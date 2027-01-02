using System;
using HarmonyLib;

namespace CoopBannerColourFix
{
    /// <summary>
    /// The game repaints every clan banner while a save loads (Clan.PreAfterLoad): with the kingdom's two colours, or for
    /// a clan without a kingdom with two colours stored beside the banner, which are wrong if an editor never updated them.
    /// It also gives every layer above the background the same colour. So the colours of a player clan's saved banner are remembered
    /// just before and put back just after. This works whether or not another mod also blocks the repaint. Runs on the server
    /// and on every player's side, because each player loads the server's save when joining. Repaints during play, such as
    /// on joining a kingdom, are not touched.
    /// </summary>
    internal static class LoadGuard
    {
        internal sealed class Saved
        {
            internal object Clan, Own, Shown;
            internal int[] OwnColours, ShownColours;
        }

        private static bool _installed;

        internal static void Install(bool lastTry)
        {
            if (_installed) return;
            string missing = GameApi.Resolve();
            if (missing != null)
            {
                if (lastTry) Log.Once("missing", missing + " was not found in this game version, nothing is changed.");
                return;
            }
            // Last prefix: Coop's own repair of empty banners is a prefix on the same method and has to run first.
            new Harmony("coop.bannercolourfix").Patch(GameApi.ClanPreAfterLoad, Hook("Before"), Hook("After"));
            _installed = true;
            Log.Line("v1.2.0 ready. Player clan banners keep their saved colours when a world loads.");
            FoundingGuard.Install();
            try { KingdomColours.Install(new Harmony("coop.bannercolourfix")); }
            catch (Exception e) { Log.Line("leaving a kingdom repaints the banner as the game does: " + e.GetBaseException().Message); }
        }

        private static HarmonyMethod Hook(string name)
        {
            return new HarmonyMethod(typeof(LoadGuard).GetMethod(name)) { priority = Priority.Last };
        }

        public static void Before(object __instance, out Saved __state)
        {
            __state = null;
            try
            {
                if (!GameApi.IsCoopPlayerClan(__instance)) return;
                var saved = new Saved { Clan = __instance, Own = GameApi.OwnBanner(__instance), Shown = GameApi.ShownBanner(__instance) };
                saved.OwnColours = GameApi.ReadLayerColours(saved.Own);
                if (!ReferenceEquals(saved.Own, saved.Shown)) saved.ShownColours = GameApi.ReadLayerColours(saved.Shown);
                __state = saved;
            }
            catch (Exception e) { Log.Once("before", "could not read a banner: " + e.GetBaseException().Message); }
        }

        public static void After(Saved __state)
        {
            if (__state == null) return;
            try
            {
                // An empty banner is left to the game and to Coop's repair. Not one expression: a ruling clan has two banners and both have to be checked.
                bool repainted = GameApi.WriteLayerColours(__state.Own, __state.OwnColours);
                repainted |= GameApi.WriteLayerColours(__state.Shown, __state.ShownColours);
                bool shared = GameApi.SeparateKingdomBanner(__state.Clan);
                if (GameApi.KingdomOf(__state.Clan) == null) GameApi.StoreColours(__state.Clan);
                object shown = GameApi.ShownBanner(__state.Clan);
                Log.Line("load: " + GameApi.Describe(__state.Clan) + (repainted ? ", repainted by the game and put back" : ", unchanged")
                    + ", banner " + GameApi.Code(__state.Own)
                    + (ReferenceEquals(shown, __state.Own) ? "" : ", kingdom banner " + GameApi.Code(shown))
                    + (shared ? ", kingdom and clan shared one banner and now have their own" : ""));
            }
            catch (Exception e) { Log.Once("after", "could not put a banner back: " + e.GetBaseException().Message); }
        }
    }
}
