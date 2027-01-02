using System;
using System.Collections.Generic;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace RaiseYourBannerCoopCompat
{
    /// <summary>What this module uses of Raise your Banner, all found by name. The mod itself isn't changed.</summary>
    internal static class Mod
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly string[] Numbers =
        {
            "Infantry", "Archer", "Cavalry", "HorseArcher", "Etc", "Infantry2", "Archer2", "Cavalry2", "HorseArcher2", "Etc2", "MinLevel", "MaxLevel"
        };
        private static readonly string[] Switches = { "RYBMode", "SpawnedBearerNoAttack", "UseSpearBannerAsWeapon", "AttackerInSiege", "DefenderInSiege" };

        private static Type _settings;
        private static MethodInfo _arm;
        private static FieldInfo _colours;

        /// <summary>The culture whose banners a soldier gets. True: that of the kingdom he fights for, false: his own.</summary>
        internal static Func<Agent, bool, string> Culture;
        /// <summary>The banners for a culture and a kind of troop, with their weights.</summary>
        internal static Func<string, string, List<ValueTuple<string, int>>> Choices;
        /// <summary>Shows one weapon as another, without changing the weapon.</summary>
        internal static Action<Agent, EquipmentIndex, MissionWeapon, MissionWeapon> ShowAs;
        private static Func<Agent, Banner, string> _recolour;

        /// <summary>The name that is missing, or null.</summary>
        internal static string Find()
        {
            Assembly mod = Battle.Loaded("Raise your Banner");
            Type core = mod.GetType("Raise_your_Banner.RYB_Core", false), store = mod.GetType("Raise_your_Banner.RYB_Store", false), loader = mod.GetType("Raise_your_Banner.SettingsLoader", false);
            _settings = mod.GetType("Raise_your_Banner.Settings", false);
            if (core == null) return "RYB_Core";
            if (store == null) return "RYB_Store";
            if (_settings == null || _settings.GetProperty("Instance", Any) == null) return "Settings.Instance";
            foreach (string name in Numbers) if (!Has(name, typeof(int))) return "setting " + name;
            foreach (string name in Switches) if (!Has(name, typeof(bool))) return "setting " + name;
            _arm = core.GetMethod("MakeBearerEquipment", Any, null, new[] { typeof(Agent), typeof(MissionWeapon) }, null);
            if (_arm == null || _arm.IsStatic) return "RYB_Core.MakeBearerEquipment";
            Culture = Static<Func<Agent, bool, string>>(store, "SearchCulture", typeof(Agent), typeof(bool));
            if (Culture == null) return "RYB_Store.SearchCulture";
            ShowAs = Static<Action<Agent, EquipmentIndex, MissionWeapon, MissionWeapon>>(store, "SwapWeaponVisual", typeof(Agent), typeof(EquipmentIndex), typeof(MissionWeapon), typeof(MissionWeapon));
            if (ShowAs == null) return "RYB_Store.SwapWeaponVisual";
            Type list = store.GetNestedType("XMLParser", Any);
            Choices = list == null ? null : Static<Func<string, string, List<ValueTuple<string, int>>>>(list, "GetFormationItems", typeof(string), typeof(string));
            if (Choices == null) return "RYB_Store.XMLParser.GetFormationItems";
            _recolour = Static<Func<Agent, Banner, string>>(store, "POCApply", typeof(Agent), typeof(Banner));
            if (_recolour == null) return "RYB_Store.POCApply";
            _colours = loader == null ? null : loader.GetField("POC_Mode", Any);
            return _colours == null || _colours.FieldType != typeof(bool) ? "SettingsLoader.POC_Mode" : null;
        }

        private static bool Has(string name, Type type)
        {
            PropertyInfo property = _settings.GetProperty(name, Any);
            return property != null && property.PropertyType == type;
        }

        private static T Static<T>(Type type, string name, params Type[] with) where T : class
        {
            MethodInfo method = type.GetMethod(name, Any, null, with, null);
            return method == null || !method.IsStatic ? null : Delegate.CreateDelegate(typeof(T), method, false) as T;
        }

        /// <summary>The mod's own way to make a bearer: shields stay, other weapons go, a sword and the banner come.</summary>
        internal static Action<Agent, MissionWeapon> Armourer(MissionBehavior core)
        {
            return (Action<Agent, MissionWeapon>)Delegate.CreateDelegate(typeof(Action<Agent, MissionWeapon>), core, _arm);
        }

        /// <summary>The cloth on a large banner. With the mod PocColor, that one may choose it.</summary>
        internal static Banner Cloth(Agent man, Banner given)
        {
            Banner own = man.Origin.Banner;
            if (!(bool)_colours.GetValue(null) || given == null) return own;
            string code = _recolour(man, given);
            return code == null ? own : new Banner(code);
        }

        /// <summary>The player's settings now, from Mod Options or config.xml, whichever the mod uses.</summary>
        internal static Settings Read()
        {
            object now = _settings.GetProperty("Instance", Any).GetValue(null, null);
            Func<string, int> number = name => (int)_settings.GetProperty(name, Any).GetValue(now, null);
            Func<string, bool> on = name => (bool)_settings.GetProperty(name, Any).GetValue(now, null);
            return new Settings
            {
                Large = new[] { number("Infantry"), number("Archer"), number("Cavalry"), number("HorseArcher"), number("Etc") },
                Small = new[] { number("Infantry2"), number("Archer2"), number("Cavalry2"), number("HorseArcher2"), number("Etc2") },
                MinLevel = number("MinLevel"),
                MaxLevel = number("MaxLevel"),
                Extra = on("RYBMode"),
                Peaceful = on("SpawnedBearerNoAttack"),
                OnSpears = on("UseSpearBannerAsWeapon"),
                Attackers = on("AttackerInSiege"),
                Defenders = on("DefenderInSiege")
            };
        }
    }
}
