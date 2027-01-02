using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;

namespace CoopBannerColourFix
{
    /// <summary>
    /// A clan that joins a kingdom gets the kingdom's two colours on its banner, and one that leaves gets two colours stored beside
    /// the banner. Its own colours are gone by then. So they are remembered when a player clan's banner is repainted in a kingdom,
    /// and put back when the clan leaves. A banner the player edited while in the kingdom is kept as it is. What was remembered
    /// is saved with the world (ColourMemory).
    /// Coop also repaints every other clan of a kingdom when its ruler edits the banner, which the game itself doesn't do. Player
    /// clans keep the banner they have then.
    /// </summary>
    internal static class KingdomColours
    {
        private sealed class Kept
        {
            internal string Shape;
            internal int[] Original, Painted;
        }

        internal sealed class Paint
        {
            internal object Clan, Own;
            internal int[] Colours;
        }

        internal sealed class Leaving
        {
            internal object Clan;
            internal int[] Colours;
            internal bool Edited, Unknown;
        }

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Kept> Memory = new Dictionary<string, Kept>();
        private static PropertyInfo _isServer;
        private static bool _keepOwn;

        // The banner wears a kingdom's colours and nobody knows its own, as in worlds from before 1.2.0.
        [ThreadStatic] private static bool _unknown;

        internal static void Install(Harmony harmony)
        {
            string missing = GameApi.ResolvePainting();
            if (missing != null)
            {
                Log.Line(missing + " was not found in this game version. Leaving a kingdom repaints the banner as the game does.");
                return;
            }
            Type mod = GameApi.Find("Common.ModInformation", "Common");
            _isServer = mod == null ? null : mod.GetProperty("IsServer", GameApi.Any);
            try { ReadSetting(); }
            catch (Exception e) { Log.Line("the settings file could not be read: " + e.Message); }
            if (_keepOwn) Log.Line("KeepOwnColoursInKingdom is on. On a server, player clans keep their own colours in a kingdom.");
            // First, so that a failure further on can't make loading or joining look like a ruler's edit.
            foreach (MethodInfo method in new[] { GameApi.ClanPreAfterLoad, GameApi.ClanSetKingdomInternal, GameApi.ClanKingdomSetter })
                if (method != null) harmony.Patch(method, GamePaints.Hook("Enter"), null, null, GamePaints.Hook("Leave"));
            harmony.Patch(GameApi.ClanRepaint, Hook("BeforePaint", Priority.First), Hook("AfterPaint", Priority.Last));
            foreach (MethodInfo method in new[] { GameApi.ClanSetKingdomInternal, GameApi.ClanKingdomSetter })
                if (method != null) harmony.Patch(method, Hook("BeforeChange", Priority.Last), Hook("AfterChange", Priority.First));
        }

        private static bool OnServer { get { return _isServer != null && (bool)_isServer.GetValue(null, null); } }

        /// <summary>Settings\CoopBannerColourFix.ini in this module's folder on the server.</summary>
        private static void ReadSetting()
        {
            string file = Path.Combine(Log.ModuleFolder(), "Settings", "CoopBannerColourFix.ini");
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file))
            {
                string[] parts = line.Split('=');
                if (parts.Length == 2 && parts[0].Trim().Equals("KeepOwnColoursInKingdom", StringComparison.OrdinalIgnoreCase)) _keepOwn = parts[1].Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
            }
        }

        private static HarmonyMethod Hook(string name, int priority)
        {
            return new HarmonyMethod(typeof(KingdomColours).GetMethod(name)) { priority = priority };
        }

        /// <summary>The game repaints while a world loads and when a clan changes kingdom. Any other repaint is a ruler's edit.</summary>
        internal static class GamePaints
        {
            [ThreadStatic] private static int _depth;

            internal static bool Now { get { return _depth > 0; } }

            internal static HarmonyMethod Hook(string name)
            {
                return new HarmonyMethod(typeof(GamePaints).GetMethod(name)) { priority = Priority.First };
            }

            public static void Enter(out bool __state)
            {
                __state = true;
                _depth++;
            }

            // A finalizer, so it also runs when the game's method fails.
            public static void Leave(bool __state)
            {
                if (__state) _depth--;
            }
        }

        // ---- the game paints a clan's banner ----

        public static void BeforePaint(object __instance, out Paint __state)
        {
            __state = null;
            try
            {
                if (_unknown || GameApi.KingdomOf(__instance) == null || !GameApi.IsCoopPlayerClan(__instance)) return;
                object own = GameApi.OwnBanner(__instance);
                int[] colours = GameApi.ReadLayerColours(own);
                if (colours != null) __state = new Paint { Clan = __instance, Own = own, Colours = colours };
            }
            catch (Exception e) { Log.Once("paint1", "could not read a banner before it is repainted: " + e.GetBaseException().Message); }
        }

        public static void AfterPaint(Paint __state)
        {
            if (__state == null) return;
            try
            {
                int[] now = GameApi.ReadLayerColours(__state.Own);
                if (now == null || Same(now, __state.Colours)) return;
                // The server's banner is the one everybody gets.
                bool rulersEdit = !GamePaints.Now;
                if ((rulersEdit || _keepOwn && OnServer) && !GameApi.Rules(__state.Clan, GameApi.KingdomOf(__state.Clan)))
                {
                    GameApi.WriteLayerColours(__state.Own, __state.Colours);
                    if (rulersEdit) Log.Line("kingdom: its ruler changed the banner, " + GameApi.Describe(__state.Clan) + " keeps the one it has");
                    return;
                }
                string id = GameApi.Id(__state.Clan), shape = GameApi.Shape(__state.Own);
                lock (Gate)
                {
                    Kept kept;
                    // Already in some kingdom's colours: what is remembered stays.
                    bool painted = Memory.TryGetValue(id, out kept) && kept.Shape == shape && Same(kept.Painted, __state.Colours);
                    Memory[id] = new Kept { Shape = shape, Original = painted ? kept.Original : __state.Colours, Painted = now };
                    if (painted) return;
                }
                Log.Line("kingdom: " + GameApi.Describe(__state.Clan) + " got the kingdom's colours, its own are remembered");
            }
            catch (Exception e) { Log.Once("paint2", "could not remember a banner's colours: " + e.GetBaseException().Message); }
        }

        // ---- a clan changes kingdom ----

        public static void BeforeChange(object __instance, object __0, out Leaving __state)
        {
            __state = null;
            try
            {
                object kingdom = GameApi.KingdomOf(__instance);
                if (kingdom == null || ReferenceEquals(kingdom, __0) || !GameApi.IsCoopPlayerClan(__instance)) return;
                object own = GameApi.OwnBanner(__instance);
                int[] colours = GameApi.ReadLayerColours(own);
                if (colours == null) return;
                Kept kept;
                lock (Gate) Memory.TryGetValue(GameApi.Id(__instance), out kept);
                if (kept != null && kept.Shape != GameApi.Shape(own)) kept = null;
                bool painted = kept != null && Same(kept.Painted, colours) || Same(GameApi.PaintedWith(own, kingdom), colours);
                var leaving = new Leaving { Clan = __instance, Edited = !painted };
                leaving.Colours = !painted ? colours : kept == null || Same(kept.Original, colours) ? null : kept.Original;
                if (__0 != null)
                {
                    // Straight into another kingdom, which paints it again.
                    if (!painted || kept != null || _unknown) return;
                    _unknown = leaving.Unknown = true;
                    leaving.Colours = null;
                }
                __state = leaving;
            }
            catch (Exception e) { Log.Once("leave1", "could not read the banner of a clan that leaves its kingdom: " + e.GetBaseException().Message); }
        }

        public static void AfterChange(Leaving __state)
        {
            if (__state == null) return;
            if (__state.Unknown) _unknown = false;
            try
            {
                if (GameApi.KingdomOf(__state.Clan) != null) return;
                bool changed = GameApi.WriteLayerColours(GameApi.OwnBanner(__state.Clan), __state.Colours);
                lock (Gate) Memory.Remove(GameApi.Id(__state.Clan));
                if (!changed) return;
                // Coop sends the clan's two colours along with the banner when the server is done with the change.
                if (OnServer) GameApi.StoreColours(__state.Clan);
                Log.Line("left a kingdom: " + GameApi.Describe(__state.Clan) + (__state.Edited ? ", its banner stays as it was" : ", its own colours are back")
                    + ": " + GameApi.Code(GameApi.ShownBanner(__state.Clan)));
            }
            catch (Exception e) { Log.Once("leave2", "could not put a clan's own colours back: " + e.GetBaseException().Message); }
        }

        private static bool Same(int[] a, int[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ---- saved with the world ----

        internal static void Forget() { lock (Gate) Memory.Clear(); }

        internal static string Write()
        {
            var text = new StringBuilder();
            lock (Gate)
                foreach (KeyValuePair<string, Kept> kept in Memory)
                    text.Append(kept.Key).Append('|').Append(kept.Value.Shape).Append('|').Append(Join(kept.Value.Original)).Append('|').Append(Join(kept.Value.Painted)).Append(';');
            return text.ToString();
        }

        internal static void Read(string text)
        {
            lock (Gate)
            {
                Memory.Clear();
                foreach (string entry in (text ?? "").Split(';'))
                {
                    string[] parts = entry.Split('|');
                    if (parts.Length != 4) continue;
                    int[] original = Split(parts[2]), painted = Split(parts[3]);
                    if (original != null && painted != null && original.Length == painted.Length) Memory[parts[0]] = new Kept { Shape = parts[1], Original = original, Painted = painted };
                }
            }
        }

        private static string Join(int[] numbers)
        {
            return string.Join(",", Array.ConvertAll(numbers, n => n.ToString(CultureInfo.InvariantCulture)));
        }

        private static int[] Split(string text)
        {
            string[] parts = text.Split(',');
            var numbers = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i])) return null;
            return numbers;
        }
    }
}
