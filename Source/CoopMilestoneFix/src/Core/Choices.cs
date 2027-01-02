using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;

namespace CoopMilestoneFix
{
    /// <summary>
    /// Looks at a player's choices just before Coop does. Nothing is applied here: this only puts the right stage and, if need be,
    /// repaired choices in front of Coop's own check, which then decides and applies as always.
    /// </summary>
    internal static class Choices
    {
        private sealed class Attempt
        {
            internal EducationCampaignBehavior Behavior;
            internal string Text;
        }

        internal static void Install()
        {
            new Harmony("DedicatedServer.CoopMilestoneFix").Patch(Education.Update,
                new HarmonyMethod(typeof(Choices), "Before") { priority = Priority.Last }, new HarmonyMethod(typeof(Choices), "After"));
        }

        private static void Before(object __instance, Hero child, short target, ref List<string> chosenOptions, string senderControllerId, out object __state)
        {
            __state = null;
            try
            {
                List<string> repaired = chosenOptions;
                __state = Prepare(__instance, child, target, ref repaired, senderControllerId);
                chosenOptions = repaired;
            }
            catch (Exception e) { Log.Once("before " + e.GetBaseException().Message, "ERROR, Coop decides alone: " + e.GetBaseException()); }
        }

        private static void After(bool __result, object __state)
        {
            var attempt = __state as Attempt;
            if (attempt == null) return;
            try
            {
                Log.Line(attempt.Text + (__result ? " Applied." : " Coop refused it all the same and asks again when the player reconnects."));
                if (!__result) Education.Use(attempt.Behavior, null, null);   // the next try starts afresh
            }
            catch (Exception e) { Log.Once("after " + e.GetBaseException().Message, "ERROR: " + e.GetBaseException()); }
        }

        /// <summary>Null if Coop needs no help, or has to refuse this.</summary>
        private static Attempt Prepare(object service, Hero child, short target, ref List<string> chosen, string sender)
        {
            EducationCampaignBehavior behavior = Campaign.Current == null ? null : Campaign.Current.GetCampaignBehavior<EducationCampaignBehavior>();
            if (behavior == null || child == null || sender == null) return null;
            if (!Education.Exists(target)) return null;
            int age = Education.Age(target);
            if (Education.Asked(service, child, age) != sender) return null;   // not asked for, or somebody else was asked

            // The game keeps the last stage it built. After a refusal that one may be older than what the parents have learned since.
            Education.Use(behavior, null, null);
            object best = Education.CoopsStage(behavior, child, target);
            if (best == null) return null;
            int most = Fitting(best, chosen);
            if (most == All) return null;

            string what = "stage at " + age + " of " + child.StringId + ": ";
            foreach (string name in Education.NamesOf(target))
            {
                object stage = Education.Build(behavior, child, target, name);
                int fitting = Fitting(stage, chosen);
                if (fitting == All)
                {
                    Education.Use(behavior, child, stage);
                    return new Attempt { Behavior = behavior, Text = what + "Coop would have refused the choices " + Join(chosen) + ", but they fit the stage as a PC builds it that calls it " + name + "." };
                }
                if (fitting > most) { most = fitting; best = stage; }
            }

            List<string> differences;
            List<string> path = Repair(best, chosen, out differences);
            if (path == null)
            {
                Log.Once("unrepairable " + what, what + "the choices " + Join(chosen) + " don't fit and can't be repaired.");
                return null;
            }
            Education.Use(behavior, child, best);
            var attempt = new Attempt
            {
                Behavior = behavior,
                Text = what + "the choices " + Join(chosen) + " don't fit, repaired to " + Join(path) + ". " + string.Join(" ", differences.ToArray())
                    + " Father: " + Education.AttributesOf(child.Father) + ". Mother: " + Education.AttributesOf(child.Mother) + "."
            };
            chosen = path;
            return attempt;
        }

        private const int All = int.MaxValue;

        /// <summary>How many pages from the first on fit this stage, or All. The same rule as Coop's.</summary>
        private static int Fitting(object stage, List<string> chosen)
        {
            if (chosen == null) return 0;
            int pages = Education.Pages(stage);
            var before = new List<string>();
            while (before.Count < pages && before.Count < chosen.Count)
            {
                string option = chosen[before.Count];
                if (!Education.Offers(stage, before).Contains(option)) return before.Count;
                before.Add(option);
            }
            return chosen.Count == pages ? All : before.Count;
        }

        /// <summary>On each page the player's choice if it is offered, or else the first that is.</summary>
        private static List<string> Repair(object stage, List<string> chosen, out List<string> differences)
        {
            differences = new List<string>();
            var path = new List<string>();
            int pages = Education.Pages(stage), sent = chosen == null ? 0 : chosen.Count;
            if (sent != pages) differences.Add("It has " + pages + " pages, " + sent + " choices came.");
            while (path.Count < pages)
            {
                string[] offers = Education.Offers(stage, path);
                if (offers.Length == 0) return null;
                string wanted = path.Count < sent ? chosen[path.Count] : null;
                if (!offers.Contains(wanted)) differences.Add("Page " + (path.Count + 1) + ": chosen " + Short(wanted) + ", offered " + string.Join(" ", offers) + ".");
                path.Add(offers.Contains(wanted) ? wanted : offers[0]);
            }
            return path;
        }

        private static string Join(List<string> options) { return options == null ? "(none)" : "[" + string.Join(" ", options.Take(8).Select(Short).ToArray()) + (options.Count > 8 ? " ..." : "") + "]"; }

        // What a player sends goes into the log, so only a little of it and no control characters.
        private static string Short(string option)
        {
            if (option == null) return "nothing";
            string text = new string(option.Take(20).Select(c => char.IsControl(c) ? '?' : c).ToArray());
            return text.Length == 0 ? "nothing" : text;
        }
    }
}
