using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using XorberaxCoopCompat.Net;

namespace XorberaxCoopCompat
{
    /// <summary>A scholar's lecture at one town on one day.</summary>
    internal sealed class Offer
    {
        internal static readonly string[] Levels = { "Novice", "Intermediate", "Advanced", "Expert" };
        internal string Skill;
        internal int Level, Cost, Xp, Hours;

        /// <summary>Sent with the request, so a player never pays for another lecture than the one on their screen.</summary>
        internal string Code { get { return Skill + ":" + Level + ":" + Cost; } }

        /// <summary>
        /// The mod draws a random number per day and player. Here the number comes from the day, so the server and all players see the
        /// same lectures without sending them. The chances are the mod's own.
        /// </summary>
        internal static Offer At(Rules rules, string town, int day)
        {
            List<string> skills = Skills.All.Select(s => s.StringId).OrderBy(s => s, StringComparer.Ordinal).ToList();
            if (skills.Count == 0) return null;
            int draw = 1 + Hash("day " + day) % 99;
            int seed = Hash(town) / 2 + draw;
            if (seed % draw > 100 * rules.Number("ScholarAppearanceProbability")) return null;
            int level = seed % Levels.Length;
            string name = Levels[level];
            return new Offer
            {
                Skill = skills[seed % skills.Count], Level = level, Cost = rules.Int(name + "ScholarCostPerAttendee"),
                Xp = rules.Int(name + "ScholarExperienceGain"), Hours = rules.Int(name + "LectureDurationInHours")
            };
        }

        // Not GetHashCode: that gives other numbers on the server than on a player's PC.
        private static int Hash(string text)
        {
            uint hash = 2166136261;
            foreach (char c in text) hash = unchecked((hash ^ c) * 16777619);
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    internal static class Lectures
    {
        internal static Result Start(Ledger ledger, Rules rules, Hero hero, Settlement town, string code, List<string> ids)
        {
            int today = Clock.Today;
            Offer offer = Offer.At(rules, town.StringId, today);
            if (offer == null) return Result.No("There is no lecture here today.");
            if (offer.Code != code) return Result.No("The lecture has changed. Please look at it again.");
            int attended;
            if (ledger.Lectures.TryGetValue(Key(hero, town), out attended) && attended == today) return Result.No("You've already attended this scholar's lecture today.");
            List<string> people = (ids ?? new List<string>()).Distinct().ToList();
            if (people.Count == 0 || people.Count > 200) return Result.No("Nobody was chosen for the lecture.");
            if (people.Any(id => Member(hero.PartyBelongedTo, id) == null)) return Result.No("Somebody you chose is no longer in your party.");
            long cost = (long)offer.Cost * people.Count;
            if (cost > hero.Gold) return Result.No("You cannot afford to attend this lecture.");
            int paid = Money.Take(hero, (int)cost, town);
            if (paid < cost)
            {
                if (paid > 0) Money.Give(hero, paid, town);
                return Result.No("The payment failed.");
            }
            ledger.Activities.Add(new Activity
            {
                Hero = hero.StringId, Town = town.StringId, Kind = Ask.Lecture, Start = Clock.Now, Hours = offer.Hours, Skill = offer.Skill, Xp = offer.Xp, Day = today, People = people
            });
            return Result.Done("You paid " + Money.Text(paid) + " for the lecture.");
        }

        /// <summary>Gives the experience if the lecture is over. A quarter of an hour is allowed for clocks that differ a little.</summary>
        internal static bool TryFinish(Ledger ledger, Hero hero, Activity lecture, out string line)
        {
            line = null;
            if (Clock.Now - lecture.Start < lecture.Hours * Clock.Hour - Clock.Hour / 4) return false;
            ledger.Activities.Remove(lecture);
            ledger.Lectures[new KeyValuePair<string, string>(lecture.Hero, lecture.Town)] = lecture.Day;
            SkillObject skill = Skills.All.FirstOrDefault(s => s.StringId == lecture.Skill);
            if (skill == null) { line = "The lecture is over, but its skill no longer exists."; return true; }
            int count = 0;
            foreach (string id in lecture.People)
            {
                Hero person = Member(hero.PartyBelongedTo, id);
                if (person == null || !person.IsAlive) continue;
                person.AddSkillXp(skill, lecture.Xp);
                count++;
            }
            line = "The lecture about " + skill.Name + " is over. " + count + (count == 1 ? " person" : " people") + " learned from it.";
            return true;
        }

        internal static void Forget(Ledger ledger)
        {
            foreach (KeyValuePair<string, string> old in ledger.Lectures.Where(l => l.Value < Clock.Today).Select(l => l.Key).ToList()) ledger.Lectures.Remove(old);
        }

        private static KeyValuePair<string, string> Key(Hero hero, Settlement town) { return new KeyValuePair<string, string>(hero.StringId, town.StringId); }

        private static Hero Member(MobileParty party, string id)
        {
            if (party == null) return null;
            for (int i = 0; i < party.MemberRoster.Count; i++)
            {
                CharacterObject who = party.MemberRoster.GetCharacterAtIndex(i);
                if (who != null && who.IsHero && who.HeroObject.StringId == id) return who.HeroObject;
            }
            return null;
        }
    }
}
