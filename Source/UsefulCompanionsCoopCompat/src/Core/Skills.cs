using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.Core;

namespace UsefulCompanionsCoopCompat
{
    /// <summary>
    /// "Focus on different skills": gives back focus and attribute points that a companion's skills don't need yet. As in the mod, an
    /// attribute point above the first carries 10 skill levels and a focus point 30.
    /// </summary>
    internal sealed class SkillReset
    {
        private const int PerAttribute = 10, PerFocus = 30;

        private readonly Hero _hero;
        private readonly List<KeyValuePair<SkillObject, int>> _focus = new List<KeyValuePair<SkillObject, int>>();
        private readonly List<KeyValuePair<CharacterAttribute, int>> _attributes = new List<KeyValuePair<CharacterAttribute, int>>();

        internal int Focus { get { return _focus.Sum(f => f.Value); } }
        internal int Attributes { get { return _attributes.Sum(a => a.Value); } }
        internal bool Possible { get { return Focus + Attributes > 0; } }

        /// <summary>Only looks, so a player's PC can use it for the companion's answer.</summary>
        internal SkillReset(Hero hero)
        {
            _hero = hero;
            if (hero == null || hero.HeroDeveloper == null) return;
            foreach (CharacterAttribute attribute in TaleWorlds.CampaignSystem.Extensions.Attributes.All)
            {
                int points = hero.GetAttributeValue(attribute), spare = points - 1;
                bool any = false;
                // Skills of more than one attribute, as War Sails has them, are left alone.
                foreach (SkillObject skill in TaleWorlds.CampaignSystem.Extensions.Skills.All.Where(s => s.Attributes != null && s.Attributes.Length == 1 && s.Attributes[0] == attribute))
                {
                    any = true;
                    int focus = hero.HeroDeveloper.GetFocus(skill);
                    int unused = (points - 1) * PerAttribute + focus * PerFocus - hero.GetSkillValue(skill);
                    int back = Math.Max(0, Math.Min(focus, unused / PerFocus));
                    if (back > 0) _focus.Add(new KeyValuePair<SkillObject, int>(skill, back));
                    int levels = unused - back * PerFocus;
                    spare = Math.Min(spare, levels > PerAttribute ? levels / PerAttribute : 0);
                }
                if (any && spare > 0) _attributes.Add(new KeyValuePair<CharacterAttribute, int>(attribute, spare));
            }
        }

        /// <summary>Server only.</summary>
        internal void Apply()
        {
            foreach (KeyValuePair<SkillObject, int> focus in _focus)
            {
                _hero.HeroDeveloper.RemoveFocus(focus.Key, focus.Value);
                _hero.HeroDeveloper.UnspentFocusPoints += focus.Value;
            }
            foreach (KeyValuePair<CharacterAttribute, int> attribute in _attributes)
            {
                _hero.HeroDeveloper.RemoveAttribute(attribute.Key, attribute.Value);
                _hero.HeroDeveloper.UnspentAttributePoints += attribute.Value;
            }
        }
    }
}
