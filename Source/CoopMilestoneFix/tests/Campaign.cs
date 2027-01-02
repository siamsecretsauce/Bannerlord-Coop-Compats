// A small campaign made of the game's own objects. The PC program (older .NET or Mono) and the server tests (new .NET) share it, so
// that both build a child's education from the same data.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

/// <summary>The game's own one asks for perks, which need more campaign than this.</summary>
class Xp : DefaultGenericXpModel { public override float GetXpMultiplier(Hero hero) { return 1; } }

static class World
{
    public const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static T New<T>() { return (T)FormatterServices.GetUninitializedObject(typeof(T)); }

    public static FieldInfo Field(Type type, string name)
    {
        for (Type t = type; t != null; t = t.BaseType)
        {
            FieldInfo field = t.GetField(name, Any | BindingFlags.DeclaredOnly) ?? t.GetField("<" + name + ">k__BackingField", Any | BindingFlags.DeclaredOnly);
            if (field != null) return field;
        }
        throw new Exception("no field " + type.Name + "." + name);
    }

    public static void Set(object target, string name, object value) { Field(target as Type ?? target.GetType(), name).SetValue(target is Type ? null : target, value); }
    public static object Get(object target, string name) { return Field(target as Type ?? target.GetType(), name).GetValue(target is Type ? null : target); }

    public static Campaign Realm;
    public static EducationCampaignBehavior Behavior;
    public static MBList<CharacterAttribute> Attributes;
    public static readonly Dictionary<string, object> Registry = new Dictionary<string, object>();
    static CharacterAttribute[] Inborn;   // in the game's first order
    static uint _numbers = 1000;

    public static void Create()
    {
        // The game counts 10 ticks per millisecond and 24 hours per day.
        var times = new Dictionary<string, long>
        {
            { "TimeTicksPerMillisecond", 10 }, { "TimeTicksPerSecond", 10000 }, { "TimeTicksPerMinute", 600000 }, { "TimeTicksPerHour", 36000000 }, { "TimeTicksPerDay", 864000000 },
            { "TimeTicksPerWeek", 6048000000 }, { "TimeTicksPerSeason", 18144000000 }, { "TimeTicksPerYear", 72576000000 },
            { "SunRise", 6 }, { "SunSet", 22 }, { "MillisecondInSecond", 1000 }, { "SecondsInMinute", 60 }, { "MinutesInHour", 60 }, { "HoursInDay", 24 }, { "DaysInWeek", 7 }, { "WeeksInSeason", 3 }, { "SeasonsInYear", 4 }
        };
        foreach (KeyValuePair<string, long> time in times)
        {
            FieldInfo field = Field(typeof(CampaignTime), time.Key);
            field.SetValue(null, Convert.ChangeType(time.Value, field.FieldType));
        }
        GameTexts.Initialize(new GameTextManager());
        Realm = New<Campaign>();
        Set(typeof(Campaign), "Current", Realm);
        var game = New<Game>();
        Set(typeof(Game), "_current", game);
        Set(game, "RandomGenerator", new MBFastRandom(42));
        Set(Realm, "CurrentGame", game);
        Type tracker = typeof(Campaign).Assembly.GetType("TaleWorlds.CampaignSystem.MapTimeTracker");
        Set(Realm, "MapTimeTracker", Activator.CreateInstance(tracker, Any, null, new object[] { CampaignTime.Days(84 * 1100) }, null));
        var events = (CampaignEventReceiver)Activator.CreateInstance(typeof(CampaignEvents), true);
        Set(Realm, "CampaignEvents", events);
        Set(Realm, "CampaignEventDispatcher", Activator.CreateInstance(typeof(CampaignEventDispatcher), Any, null, new object[] { new[] { events } }, null));
        Set(Realm, "Options", Activator.CreateInstance(typeof(CampaignOptions), true));
        Set(Realm, "CampaignObjectManager", New<CampaignObjectManager>());
        var models = New<GameModels>();
        Set(models, "CharacterDevelopmentModel", new DefaultCharacterDevelopmentModel());
        Set(models, "GenericXpModel", new Xp());
        Set(models, "AgeModel", new DefaultAgeModel());
        Set(Realm, "_gameModels", models);

        // The game's own object manager and its own lists of attributes and skills.
        MBObjectManager.Init();
        MBObjectManager.Instance.RegisterType<CharacterAttribute>("CharacterAttribute", "CharacterAttributes", 8u);
        MBObjectManager.Instance.RegisterType<SkillObject>("Skill", "Skills", 9u);
        Set(game, "ObjectManager", MBObjectManager.Instance);
        Set(game, "DefaultCharacterAttributes", Activator.CreateInstance(typeof(DefaultCharacterAttributes), true));
        Set(game, "DefaultSkills", Activator.CreateInstance(typeof(DefaultSkills), true));
        Attributes = (MBList<CharacterAttribute>)MBObjectManager.Instance.GetObjectTypeList<CharacterAttribute>();
        Inborn = Attributes.ToArray();
        Set(Realm, "AllCharacterAttributes", Attributes);
        Set(Realm, "AllSkills", MBObjectManager.Instance.GetObjectTypeList<SkillObject>());

        NewBehavior();
        Set(game, "PlayerTroop", MakeHero("main_hero", 0).CharacterObject);
    }

    /// <summary>As after a restart of the program.</summary>
    public static void NewBehavior()
    {
        Behavior = new EducationCampaignBehavior();
        Set(Realm, "_campaignBehaviorManager", new CampaignBehaviorManager(new CampaignBehaviorBase[] { Behavior }));
    }

    public static Hero MakeHero(string id, int number)
    {
        var hero = New<Hero>();
        hero.StringId = id;
        Set(hero, "Id", new MBGUID(_numbers++));
        Set(hero, "_name", new TextObject(id));
        Set(hero, "_firstName", new TextObject(id));
        Set(hero, "_heroState", Hero.CharacterStates.Active);
        var character = New<CharacterObject>();
        character.StringId = id;
        Set(character, "_heroObject", hero);
        Set(character, "_basicName", new TextObject(id));
        Set(hero, "_characterObject", character);
        var attributes = new PropertyOwner<CharacterAttribute>();
        // 2 to 6 points each, always the same for the same number.
        for (int i = 0; i < Inborn.Length; i++) attributes.SetPropertyValue(Inborn[i], 2 + (number * 7 + i * i * 3 + number / 5 * i) % 5);
        Set(hero, "_characterAttributes", attributes);
        var culture = New<CultureObject>();
        culture.StringId = new[] { "empire", "khuzait", "battania" }[number % 3];
        Set(hero, "Culture", culture);
        Set(hero, "_children", Activator.CreateInstance(Field(typeof(Hero), "_children").FieldType));
        Set(hero, "_heroSkills", new PropertyOwner<SkillObject>());
        Set(hero, "_heroPerks", new PropertyOwner<PerkObject>());
        Set(hero, "_heroDeveloper", Activator.CreateInstance(typeof(HeroDeveloper), Any, null, new object[] { hero }, null));
        Registry["Hero_" + id] = hero;
        return hero;
    }

    public static Hero MakeChild(int number, Hero father = null)
    {
        Hero child = MakeHero("Created_" + number, number);
        Set(child, "_characterAttributes", new PropertyOwner<CharacterAttribute>());
        Set(child, "_father", father ?? MakeHero("father_" + number, number));
        Set(child, "_mother", MakeHero("mother_" + number, number + 3));
        return child;
    }

    public static void BornYearsAgo(Hero child, float years) { Set(child, "_birthDay", CampaignTime.YearsFromNow(-years)); }

    // ---- education

    public static readonly Type States = typeof(EducationCampaignBehavior).GetNestedType("ChildAgeState", Any);

    /// <summary>The stage as this program builds it: the game's code with Coop's seed patch on it.</summary>
    public static object Stage(Hero child, int target)
    {
        return AccessTools.Method(typeof(EducationCampaignBehavior), "GetStage", new[] { typeof(Hero), States }).Invoke(Behavior, new[] { child, Enum.ToObject(States, target) });
    }

    public static int Pages(object stage) { return (int)stage.GetType().GetProperty("PageCount", Any).GetValue(stage, null); }

    /// <summary>What the education screen asks the game for on each page.</summary>
    public static string[] Offers(object stage, List<string> before)
    {
        object page = AccessTools.Method(stage.GetType(), "GetPage").Invoke(stage, new object[] { before });
        object options = AccessTools.Method(stage.GetType(), "StringIdToEducationOption").Invoke(stage, new object[] { before });
        return (string[])AccessTools.Method(page.GetType(), "GetAvailableOptions").Invoke(page, new[] { options });
    }

    /// <summary>Walks through all pages. The number decides which option is taken.</summary>
    public static List<string> Choose(object stage, int number)
    {
        var chosen = new List<string>();
        while (chosen.Count < Pages(stage))
        {
            string[] offers = Offers(stage, chosen);
            chosen.Add(offers[number % offers.Length]);
            number = number / 2 + 1;
        }
        return chosen;
    }

    /// <summary>What these choices give the child, by the stage on which they were made.</summary>
    public static string Gains(object stage, List<string> chosen)
    {
        var gains = new List<string>();
        foreach (string key in chosen)
        {
            object option = AccessTools.Method(stage.GetType(), "GetOption").Invoke(stage, new object[] { key });
            gains.AddRange(((CharacterAttribute[])Get(option, "Attributes")).Select(a => a.StringId));
            gains.AddRange(((SkillObject[])Get(option, "Skills")).Select(s => s.StringId));
        }
        return string.Join(" ", gains.OrderBy(g => g, StringComparer.Ordinal).ToArray());
    }

    /// <summary>What the child really has.</summary>
    public static string Has(Hero child)
    {
        var has = new List<string>();
        foreach (CharacterAttribute a in Attributes) for (int i = 0; i < child.GetAttributeValue(a); i++) has.Add(a.StringId);
        foreach (SkillObject s in TaleWorlds.CampaignSystem.Extensions.Skills.All) for (int i = 0; i < child.HeroDeveloper.GetFocus(s); i++) has.Add(s.StringId);
        return string.Join(" ", has.OrderBy(g => g, StringComparer.Ordinal).ToArray());
    }

    public static bool Link(Hero __instance, ref TextObject __result) { __result = __instance.Name; return false; }

    /// <summary>Puts Coop's own seed patch on the game. The link into the encyclopedia in the texts needs more campaign than this.</summary>
    public static void PatchSeed()
    {
        new Harmony("engine").Patch(AccessTools.PropertyGetter(typeof(Hero), "EncyclopediaLinkWithName"), new HarmonyMethod(typeof(World), "Link"));
        new PatchClassProcessor(new Harmony("coop"), typeof(GameInterface.ContainerProvider).Assembly.GetType("GameInterface.Services.Education.Patches.EducationStageSeedPatch", true)).Patch();
    }
}
