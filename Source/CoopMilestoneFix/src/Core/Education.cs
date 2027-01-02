using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GameInterface;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.Core;

namespace CoopMilestoneFix
{
    /// <summary>
    /// The game's private education code and Coop's part of it, found by name.
    ///
    /// The cause of the refusals: a stage is built with random numbers. So that the server and the player's PC build the same one, Coop
    /// makes the seed from the child's id and the name of the stage. The game's list of stages gives two of them two names each: 0 is
    /// "Year2" and "First", 5 is "Year16" and "Last". Which one a program gets is up to its .NET version: the older .NET on the players'
    /// PCs says "First" and "Last", the newer one on the server says "Year2" and "Year16". The seeds differ, and with them the last page.
    /// </summary>
    internal static class Education
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        private static Type _states;
        private static MethodInfo _getStage, _age, _seed, _pageCount, _getPage, _options, _available;
        private static FieldInfo _pending, _activeStage, _activeChild;
        private static PropertyInfo _random;
        private static readonly Dictionary<short, MethodInfo> Create = new Dictionary<short, MethodInfo>();

        /// <summary>Coop's method that checks and applies a player's choices.</summary>
        internal static MethodInfo Update { get; private set; }

        /// <summary>Null, or what isn't there. Then nothing may be changed.</summary>
        internal static string Find()
        {
            Assembly coop = typeof(ContainerProvider).Assembly;
            Type service = coop.GetType("GameInterface.Services.Education.Interfaces.EducationCampaignBehaviorInterface");
            Type hash = coop.GetType("GameInterface.Utils.StableHash");
            if (service == null) return "education service";
            Update = service.GetMethod("UpdateEducationStage", Any, null, new[] { typeof(Hero), typeof(short), typeof(List<string>), typeof(string) }, null);
            if (Update == null || Update.IsStatic || Update.ReturnType != typeof(bool) || !Update.GetParameters().Select(p => p.Name).SequenceEqual(new[] { "child", "target", "chosenOptions", "senderControllerId" })) return "UpdateEducationStage";
            _pending = service.GetField("pendingNotifications", Any);
            if (_pending == null || _pending.FieldType != typeof(Dictionary<ValueTuple<Hero, int>, string>)) return "list of pending stages";
            _seed = hash == null ? null : hash.GetMethod("FromString", Any, null, new[] { typeof(string) }, null);
            if (_seed == null || _seed.ReturnType != typeof(uint)) return "seed";

            Type game = typeof(EducationCampaignBehavior);
            _states = game.GetNestedType("ChildAgeState", Any);
            Type stage = game.GetNestedType("EducationStage", Any), page = game.GetNestedType("EducationPage", Any);
            if (_states == null || !_states.IsEnum || stage == null || page == null) return "education stages";
            _getStage = game.GetMethod("GetStage", Any, null, new[] { typeof(Hero), _states }, null);
            _age = game.GetMethod("ChildStateToAge", Any, null, new[] { _states }, null);
            _activeStage = game.GetField("_activeStage", Any);
            _activeChild = game.GetField("_activeChild", Any);
            if (_getStage == null || _getStage.ReturnType != stage || _age == null || _activeStage == null || _activeStage.FieldType != stage || _activeChild == null || _activeChild.FieldType != typeof(Hero)) return "GetStage";
            _pageCount = Getter(stage, "PageCount");
            _getPage = stage.GetMethod("GetPage", Any, null, new[] { typeof(List<string>) }, null);
            _options = stage.GetMethod("StringIdToEducationOption", Any, null, new[] { typeof(List<string>) }, null);
            _available = page.GetMethods(Any).FirstOrDefault(m => m.Name == "GetAvailableOptions" && m.GetParameters().Length == 1 && m.ReturnType == typeof(string[]));
            if (_pageCount == null || _getPage == null || _options == null || _available == null) return "education pages";
            _random = typeof(Game).GetProperty("RandomGenerator", Any);
            if (_random == null || _random.GetGetMethod(true) == null || _random.GetSetMethod(true) == null) return "random generator";
            Create.Clear();
            foreach (string name in Enum.GetNames(_states))
            {
                // "Year8" is built by CreateStage8. Not taken from ChildStateToAge: Bellum Civile changes the ages there.
                if (!name.StartsWith("Year", StringComparison.Ordinal)) continue;
                MethodInfo create = game.GetMethod("CreateStage" + name.Substring(4), Any, null, new[] { typeof(Hero) }, null);
                if (create == null || create.ReturnType != stage) return "CreateStage" + name.Substring(4);
                Create[Convert.ToInt16(Enum.Parse(_states, name))] = create;
            }
            return Create.Count == 0 ? "education stages" : null;
        }

        private static MethodInfo Getter(Type type, string name)
        {
            PropertyInfo property = type.GetProperty(name, Any);
            return property == null ? null : property.GetGetMethod(true);
        }

        /// <summary>The age at which Coop asks for this stage, or -1. Other mods may have changed it, so it is asked for each time.</summary>
        internal static int Age(short target) { return (int)_age.Invoke(null, new[] { Enum.ToObject(_states, target) }); }

        /// <summary>The player who was asked for this stage, or null.</summary>
        internal static string Asked(object service, Hero child, int age)
        {
            var pending = (Dictionary<ValueTuple<Hero, int>, string>)_pending.GetValue(service);
            string player;
            return pending != null && pending.TryGetValue(new ValueTuple<Hero, int>(child, age), out player) ? player : null;
        }

        /// <summary>The stage that Coop itself is about to use.</summary>
        internal static object CoopsStage(EducationCampaignBehavior behavior, Hero child, short target)
        {
            return _getStage.Invoke(behavior, new[] { child, Enum.ToObject(_states, target) });
        }

        internal static bool Exists(short target) { return Create.ContainsKey(target); }

        /// <summary>Every name the game's list has for this stage. Coop's own program knows one of them.</summary>
        internal static string[] NamesOf(short target)
        {
            return Enum.GetNames(_states).Where(n => Convert.ToInt16(Enum.Parse(_states, n)) == target).ToArray();
        }

        /// <summary>A new stage, built by the game with the seed that a PC uses which knows the stage by this name.</summary>
        internal static object Build(EducationCampaignBehavior behavior, Hero child, short target, string name)
        {
            uint seed = (uint)_seed.Invoke(null, new object[] { child.StringId + "_" + name });
            object before = _random.GetValue(Game.Current, null);
            _random.SetValue(Game.Current, new MBFastRandom(seed), null);
            try { return Create[target].Invoke(behavior, new object[] { child }); }
            finally { _random.SetValue(Game.Current, before, null); }
        }

        /// <summary>The game keeps the last stage it built. Coop then checks the choices against this one.</summary>
        internal static void Use(EducationCampaignBehavior behavior, Hero child, object stage)
        {
            _activeChild.SetValue(behavior, stage == null ? null : child);
            _activeStage.SetValue(behavior, stage);
        }

        internal static int Pages(object stage) { return (int)_pageCount.Invoke(stage, null); }

        /// <summary>What the next page offers after these choices. Empty if there is no such page.</summary>
        internal static string[] Offers(object stage, List<string> before)
        {
            object page = _getPage.Invoke(stage, new object[] { before });
            return page == null ? new string[0] : (string[])_available.Invoke(page, new[] { _options.Invoke(stage, new object[] { before }) });
        }

        /// <summary>For the log.</summary>
        internal static string Names()
        {
            var twice = new List<string>();
            foreach (short target in Create.Keys)
            {
                string[] names = NamesOf(target);
                if (names.Length > 1) twice.Add("stage " + target + " is called " + Enum.ToObject(_states, target) + " here (possible: " + string.Join(", ", names) + ")");
            }
            return "This server runs .NET " + Environment.Version + (twice.Count == 0 ? "." : "; " + string.Join("; ", twice.ToArray()) + ".");
        }

        /// <summary>For the log: the attributes in the order of the game's list.</summary>
        internal static string AttributesOf(Hero hero)
        {
            return hero == null ? "nobody" : hero.StringId + " (" + string.Join(", ", Attributes.All.Select(a => a.StringId + " " + hero.GetAttributeValue(a)).ToArray()) + ")";
        }
    }
}
