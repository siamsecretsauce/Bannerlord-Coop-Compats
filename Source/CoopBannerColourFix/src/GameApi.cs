using System;
using System.Collections;
using System.Reflection;

namespace CoopBannerColourFix
{
    /// <summary>The few game members used, looked up by name so a changed game version is reported and not crashed on.</summary>
    internal static class GameApi
    {
        internal const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        // What the game returns for a colour number it does not know, and for a banner without that layer.
        private const uint UnknownColour = 0xDEADBEEF, NoColour = uint.MaxValue;

        internal static Type ClanType;
        internal static MethodInfo ClanPreAfterLoad, ClanSetKingdomInternal, ClanKingdomSetter, ClanRepaint;
        private static FieldInfo _clanOwnBanner, _codeCache;
        private static PropertyInfo _clanBanner, _clanKingdom, _clanName, _stringId, _color, _color2, _layers, _layerColour, _layerColour2;
        private static PropertyInfo _kingdomBanner, _kingdomRuler, _kingdomName, _kingdomPrimary, _kingdomSecondary;
        private static ConstructorInfo _copyBanner;
        private static PropertyInfo _mesh;
        private static MethodInfo _paintPrimary, _paintIcons;
        private static MethodInfo _serialize, _deserialize, _primary, _icon, _storeColours;

        /// <summary>Returns null when everything was found, otherwise the name of what is missing.</summary>
        internal static string Resolve()
        {
            Type clan = Find("TaleWorlds.CampaignSystem.Clan", "TaleWorlds.CampaignSystem");
            Type banner = Find("TaleWorlds.Core.Banner", "TaleWorlds.Core");
            if (clan == null) return "Clan";
            if (banner == null) return "Banner";
            Type layer = banner.Assembly.GetType("TaleWorlds.Core.BannerData", false);
            if (layer == null) return "BannerData";

            Type kingdom = Find("TaleWorlds.CampaignSystem.Kingdom", "TaleWorlds.CampaignSystem");
            if (kingdom == null) return "Kingdom";

            ClanPreAfterLoad = clan.GetMethod("PreAfterLoad", Any | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            _clanOwnBanner = clan.GetField("_banner", Any);
            _clanBanner = clan.GetProperty("Banner", Any);
            _clanKingdom = clan.GetProperty("Kingdom", Any);
            _clanName = clan.GetProperty("Name", Any);
            _stringId = clan.GetProperty("StringId", Any);
            _color = clan.GetProperty("Color", Any);
            _color2 = clan.GetProperty("Color2", Any);
            _storeColours = clan.GetMethod("UpdateBannerColor", Any, null, new[] { typeof(uint), typeof(uint) }, null);
            _serialize = banner.GetMethod("Serialize", Any, null, Type.EmptyTypes, null);
            _deserialize = banner.GetMethod("Deserialize", Any, null, new[] { typeof(string) }, null);
            _codeCache = banner.GetField("_bannerCode", Any);
            _layers = banner.GetProperty("BannerDataList", Any);
            _layerColour = layer.GetProperty("ColorId", Any);
            _layerColour2 = layer.GetProperty("ColorId2", Any);
            _primary = banner.GetMethod("GetPrimaryColor", Any, null, Type.EmptyTypes, null);
            _icon = banner.GetMethod("GetFirstIconColor", Any, null, Type.EmptyTypes, null);

            ClanSetKingdomInternal = clan.GetMethod("SetKingdomInternal", Any, null, new[] { kingdom }, null);
            ClanKingdomSetter = _clanKingdom == null ? null : _clanKingdom.GetSetMethod(true);
            _kingdomBanner = kingdom.GetProperty("Banner", Any);
            _kingdomRuler = kingdom.GetProperty("RulingClan", Any);
            _kingdomName = kingdom.GetProperty("Name", Any);
            _kingdomPrimary = kingdom.GetProperty("PrimaryBannerColor", Any);
            _kingdomSecondary = kingdom.GetProperty("SecondaryBannerColor", Any);
            _copyBanner = banner.GetConstructor(Any, null, new[] { banner }, null);

            if (ClanPreAfterLoad == null || ClanPreAfterLoad.IsAbstract) return "Clan.PreAfterLoad";
            if (_clanOwnBanner == null) return "Clan._banner";
            if (_clanBanner == null) return "Clan.Banner";
            if (_clanKingdom == null) return "Clan.Kingdom";
            if (_stringId == null) return "Clan.StringId";
            if (_kingdomBanner == null || !_kingdomBanner.CanWrite) return "Kingdom.Banner";
            if (_kingdomRuler == null) return "Kingdom.RulingClan";
            if (_copyBanner == null) return "Banner(Banner)";
            if (_color == null || _color2 == null) return "Clan.Color";
            if (_storeColours == null) return "Clan.UpdateBannerColor";
            if (_serialize == null || _serialize.ReturnType != typeof(string)) return "Banner.Serialize";
            if (_deserialize == null) return "Banner.Deserialize";
            if (_codeCache == null) return "Banner._bannerCode";
            if (_layers == null || !typeof(IList).IsAssignableFrom(_layers.PropertyType)) return "Banner.BannerDataList";
            if (_layerColour == null || _layerColour2 == null || !_layerColour.CanWrite || !_layerColour2.CanWrite) return "BannerData.ColorId";
            if (_primary == null || _icon == null || _primary.ReturnType != typeof(uint) || _icon.ReturnType != typeof(uint)) return "Banner colours";
            ClanType = clan;
            return null;
        }

        /// <summary>What only leaving a kingdom needs. Returns null when everything was found, otherwise the name of what is missing.</summary>
        internal static string ResolvePainting()
        {
            Type banner = _copyBanner.DeclaringType;
            ClanRepaint = ClanType.GetMethod("UpdateBannerColorsAccordingToKingdom", Any, null, Type.EmptyTypes, null);
            _paintPrimary = banner.GetMethod("ChangePrimaryColor", Any, null, new[] { typeof(uint) }, null);
            _paintIcons = banner.GetMethod("ChangeIconColors", Any, null, new[] { typeof(uint) }, null);
            _mesh = _layerColour.DeclaringType.GetProperty("MeshId", Any);
            if (ClanSetKingdomInternal == null && ClanKingdomSetter == null) return "Clan.Kingdom's setter";
            if (ClanRepaint == null) return "Clan.UpdateBannerColorsAccordingToKingdom";
            if (_paintPrimary == null || _paintIcons == null) return "Banner.ChangePrimaryColor";
            if (_mesh == null) return "BannerData.MeshId";
            if (_kingdomPrimary == null || _kingdomSecondary == null) return "Kingdom.PrimaryBannerColor";
            return null;
        }

        /// <summary>The layer colours this banner has in the kingdom's two colours. The banner itself is not changed.</summary>
        internal static int[] PaintedWith(object banner, object kingdom)
        {
            object copy = _copyBanner.Invoke(new[] { banner });
            _paintPrimary.Invoke(copy, new[] { _kingdomPrimary.GetValue(kingdom, null) });
            _paintIcons.Invoke(copy, new[] { _kingdomSecondary.GetValue(kingdom, null) });
            return ReadLayerColours(copy);
        }

        /// <summary>The pictures of a banner's layers, to tell whether remembered colours still belong to it.</summary>
        internal static string Shape(object banner)
        {
            var layers = (IList)_layers.GetValue(banner, null);
            var shape = new string[layers.Count];
            for (int i = 0; i < shape.Length; i++) shape[i] = Convert.ToString(_mesh.GetValue(layers[i], null), System.Globalization.CultureInfo.InvariantCulture);
            return string.Join(",", shape);
        }

        internal static string Id(object clan) { return (string)_stringId.GetValue(clan, null); }

        internal static Type Find(string fullName, string assembly)
        {
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (loaded.GetName().Name != assembly) continue;
                Type type = loaded.GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }

        /// <summary>
        /// Coop gives the clan of every player who joins an id that starts with "Player". The game's own clans and the
        /// single player clan ("player_faction") never do, so nothing outside a co-op world is touched.
        /// </summary>
        internal static bool IsCoopPlayerClan(object clan)
        {
            string id = clan == null ? null : _stringId.GetValue(clan, null) as string;
            return id != null && id.StartsWith("Player", StringComparison.Ordinal);
        }

        internal static object OwnBanner(object clan) { return _clanOwnBanner.GetValue(clan); }

        /// <summary>What the game shows for the clan. For a ruling clan this is the kingdom's banner.</summary>
        internal static object ShownBanner(object clan) { return _clanBanner.GetValue(clan, null); }

        internal static object KingdomOf(object clan) { return _clanKingdom.GetValue(clan, null); }

        internal static object BannerOf(object kingdom) { return _kingdomBanner.GetValue(kingdom, null); }

        internal static bool Rules(object clan, object kingdom) { return kingdom != null && ReferenceEquals(_kingdomRuler.GetValue(kingdom, null), clan); }

        /// <summary>
        /// A kingdom founded during play gets the very same banner object as its founder's clan, and saving keeps it that
        /// way. Coop gives a ruler's own clan banner just two colours after every edit, so a shared object costs the kingdom
        /// its colours too. This gives the kingdom its own copy.
        /// </summary>
        internal static bool SeparateKingdomBanner(object clan)
        {
            object kingdom = KingdomOf(clan), own = OwnBanner(clan);
            if (kingdom == null || own == null || !ReferenceEquals(BannerOf(kingdom), own)) return false;
            _kingdomBanner.SetValue(kingdom, _copyBanner.Invoke(new[] { own }), null);
            return true;
        }

        /// <summary>
        /// Makes the kingdom's two banner colours match its banner, as Coop does after a ruler's edit. The game paints the
        /// kingdom's other clans with them.
        /// </summary>
        internal static void StoreKingdomColours(object kingdom)
        {
            object banner = BannerOf(kingdom);
            if (banner == null || _kingdomPrimary == null || _kingdomSecondary == null || !_kingdomPrimary.CanWrite || !_kingdomSecondary.CanWrite) return;
            var background = (uint)_primary.Invoke(banner, null);
            var icon = (uint)_icon.Invoke(banner, null);
            if (!Known(background) || !Known(icon)) return;
            if ((uint)_kingdomPrimary.GetValue(kingdom, null) != background) _kingdomPrimary.SetValue(kingdom, background, null);
            if ((uint)_kingdomSecondary.GetValue(kingdom, null) != icon) _kingdomSecondary.SetValue(kingdom, icon, null);
        }

        private static bool Known(uint colour) { return colour != UnknownColour && colour != NoColour; }

        internal static string Code(object banner) { return banner == null ? null : (string)_serialize.Invoke(banner, null); }

        internal static void SetCode(object banner, string code) { _deserialize.Invoke(banner, new object[] { code }); }

        /// <summary>The two colours of every layer, or null for a missing or empty banner.</summary>
        internal static int[] ReadLayerColours(object banner)
        {
            var layers = banner == null ? null : (IList)_layers.GetValue(banner, null);
            if (layers == null || layers.Count == 0) return null;
            var colours = new int[layers.Count * 2];
            for (int i = 0; i < layers.Count; i++)
            {
                colours[2 * i] = (int)_layerColour.GetValue(layers[i], null);
                colours[2 * i + 1] = (int)_layerColour2.GetValue(layers[i], null);
            }
            return colours;
        }

        /// <summary>Puts back what was read. Only colours are written: a banner code rounds sizes, positions and rotation.</summary>
        internal static bool WriteLayerColours(object banner, int[] colours)
        {
            int[] now = ReadLayerColours(banner);
            if (now == null || colours == null || now.Length != colours.Length) return false;
            var layers = (IList)_layers.GetValue(banner, null);
            bool changed = false;
            for (int i = 0; i < layers.Count; i++)
            {
                if (now[2 * i] == colours[2 * i] && now[2 * i + 1] == colours[2 * i + 1]) continue;
                _layerColour.SetValue(layers[i], colours[2 * i], null);
                _layerColour2.SetValue(layers[i], colours[2 * i + 1], null);
                changed = true;
            }
            if (changed) _codeCache.SetValue(banner, null);
            return changed;
        }

        internal static string Colours(object clan) { return _color.GetValue(clan, null) + "|" + _color2.GetValue(clan, null); }

        /// <summary>
        /// Writes the banner's two main colours onto the clan, as the game's own banner screen does when it is confirmed.
        /// They colour the clan's troops, and the game paints with them when the clan leaves a kingdom. A clan in someone
        /// else's kingdom keeps its background colour, again like the game's screen.
        /// </summary>
        internal static void StoreColours(object clan)
        {
            object banner = ShownBanner(clan);
            if (banner == null) return;
            var background = (uint)_primary.Invoke(banner, null);
            var icon = (uint)_icon.Invoke(banner, null);
            object kingdom = KingdomOf(clan);
            if (kingdom != null && !Rules(clan, kingdom)) background = (uint)_color.GetValue(clan, null);
            if (!Known(background) || !Known(icon)) return;
            if ((uint)_color.GetValue(clan, null) != background) _color.SetValue(clan, background, null);
            if ((uint)_color2.GetValue(clan, null) != icon) _color2.SetValue(clan, icon, null);
            _storeColours.Invoke(clan, new object[] { background, icon });
        }

        internal static string Describe(object clan)
        {
            object kingdom = KingdomOf(clan);
            string place = kingdom == null ? "no kingdom"
                : (Rules(clan, kingdom) ? "rules " : "in ") + (_kingdomName == null ? "a kingdom" : "kingdom " + _kingdomName.GetValue(kingdom, null));
            return _stringId.GetValue(clan, null) + " (" + (_clanName == null ? null : _clanName.GetValue(clan, null)) + ", " + place + ")";
        }
    }
}
