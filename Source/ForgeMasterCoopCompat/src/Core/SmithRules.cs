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
using TaleWorlds.CampaignSystem.CraftingSystem;
using TaleWorlds.Core;

namespace ForgeMasterCoopCompat
{
    /// <summary>
    /// The server's side of the mod's stamina and experience settings. In the game's own tabs (smelting, refining, weapons) Coop's server does
    /// the work, counts the stamina and gives the experience. It refuses a smith who has 10 or less, and it knows nothing of the mod: a player
    /// with endless stamina saw a full bar and was still held up. Here every smith gets the settings of the player he belongs to.
    /// </summary>
    internal static class SmithRules
    {
        internal sealed class Work
        {
            internal bool Endless;
            internal float Cost;
            internal int Before;
        }

        internal sealed class Lesson
        {
            internal Hero Smith;
            internal float Times;
            internal Lesson Outer;
        }

        private static readonly Dictionary<NetPeer, FmcSettings> Known = new Dictionary<NetPeer, FmcSettings>(new Coop.SamePeer());
        private static bool _tried;
        // The smith whose experience is being given, and how many times as much he gets.
        [ThreadStatic] private static Lesson _lesson;

        internal static void Clear() { Known.Clear(); }

        internal static void Learn(NetPeer peer, FmcSettings settings)
        {
            foreach (NetPeer gone in Known.Keys.Where(p => p.ConnectionState != ConnectionState.Connected).ToList()) Known.Remove(gone);
            settings.Cost = Sane(settings.Cost);
            settings.FreeBuild = Sane(settings.FreeBuild);
            settings.Order = Sane(settings.Order);
            settings.Smelt = Sane(settings.Smelt);
            settings.Refine = Sane(settings.Refine);
            FmcSettings old;
            bool news = !Known.TryGetValue(peer, out old) || old.Text() != settings.Text();
            Known[peer] = settings;
            if (!_tried)
            {
                _tried = true;
                try { Install(); } catch (Exception e) { Log.Line("ERROR: the mod's settings don't count in the game's own smithing tabs: " + e.GetBaseException()); }
            }
            if (!news) return;
            Hero player = Coop.HeroOf(peer);
            Log.Line("settings of " + (player == null ? "a player" : player.Name + "") + ": " + settings.Text() + ".");
        }

        private static float Sane(float times) { return times >= 0 && times <= 100 ? times : 1; }

        // Only now: patching compiles Coop's methods anew, and by now Coop has changed the game's methods that they call.
        private static void Install()
        {
            var harmony = new Harmony("coop.forgemastercoopcompat.server");
            try
            {
                // Before the methods that call it, so that none of them gets a copy of the old one built in.
                harmony.Patch(Need(typeof(Hero), "AddSkillXp"), new HarmonyMethod(Own("MoreExperience").method) { priority = Priority.First });
                Type coop = typeof(CraftingCampaignBehaviorInterface);
                foreach (string name in new[] { "DoSmelting", "DoRefinement", "CreateCraftedWeaponInternal" }) harmony.Patch(Need(coop, name), Own("Before"), null, null, Own("After"));
                harmony.Patch(Need(coop, "DoSmelting"), Lessons("Smelting"), null, null, Lessons("Done"));
                harmony.Patch(Need(coop, "DoRefinement"), Lessons("Refining"), null, null, Lessons("Done"));
                Type rewards = coop.Assembly.GetType("GameInterface.Services.Smithing.Handlers.CraftingCampaignBehaviorCraftingHandler", true);
                harmony.Patch(Need(rewards, "ApplyCraftingRewards"), Lessons("Making"), null, null, Lessons("Done"));
                Log.Line("server ready: the mod's stamina and experience settings count in the game's own smithing tabs too.");
            }
            catch (Exception)
            {
                harmony.UnpatchAll(harmony.Id);
                throw;
            }
        }

        private static MethodInfo Need(Type type, string name)
        {
            MethodInfo method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (method == null) throw new MissingMethodException(type.Name + "." + name);
            return method;
        }

        private static HarmonyMethod Own(string name) { return new HarmonyMethod(typeof(SmithRules).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)); }
        private static HarmonyMethod Lessons(string name) { return new HarmonyMethod(typeof(Experience).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)); }

        // ---- stamina

        private static void Before(CraftingCampaignBehavior craftingBehavior, Hero craftingHero, out Work __state)
        {
            __state = null;
            try
            {
                FmcSettings settings = For(craftingHero);
                if (settings == null) return;
                var work = new Work { Endless = Coop.IsPlayer(craftingHero) ? settings.EndlessPlayer : settings.EndlessCompanions, Cost = settings.Cost };
                if (!work.Endless && work.Cost == 1) return;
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

        // ---- experience

        /// <summary>Around Coop's three methods that give a smith experience. For an order it is the whole reward.</summary>
        private static class Experience
        {
            private static void Smelting(Hero craftingHero, out Lesson __state) { __state = Begin(craftingHero, s => s.Smelt); }
            private static void Refining(Hero craftingHero, out Lesson __state) { __state = Begin(craftingHero, s => s.Refine); }
            private static void Making(Hero craftingHero, CraftingOrder craftingOrder, out Lesson __state) { __state = Begin(craftingHero, s => craftingOrder == null ? s.FreeBuild : s.Order); }

            private static Lesson Begin(Hero smith, Func<FmcSettings, float> times)
            {
                try
                {
                    FmcSettings settings = For(smith);
                    if (settings == null || times(settings) == 1) return null;
                    return _lesson = new Lesson { Smith = smith, Times = times(settings), Outer = _lesson };
                }
                catch (Exception e) { Log.Once("lesson", "ERROR: experience settings were not used: " + e.GetBaseException()); return null; }
            }

            // A finalizer: it also runs when Coop's method fails.
            private static void Done(Lesson __state) { if (__state != null) _lesson = __state.Outer; }
        }

        private static void MoreExperience(Hero __instance, SkillObject skill, ref float xpAmount)
        {
            Lesson lesson = _lesson;
            if (lesson != null && ReferenceEquals(lesson.Smith, __instance) && skill == DefaultSkills.Crafting) xpAmount *= lesson.Times;
        }

        /// <summary>The settings of the player this smith belongs to, or null when they aren't known.</summary>
        private static FmcSettings For(Hero smith)
        {
            if (smith == null) return null;
            bool isPlayer = Coop.IsPlayer(smith);
            foreach (KeyValuePair<NetPeer, FmcSettings> known in Known)
            {
                Hero player = Coop.HeroOf(known.Key);
                // A companion belongs to the player who leads the party.
                if (player != null && (isPlayer ? player == smith : smith.PartyBelongedTo != null && smith.PartyBelongedTo.LeaderHero == player)) return known.Value;
            }
            return null;
        }
    }
}
