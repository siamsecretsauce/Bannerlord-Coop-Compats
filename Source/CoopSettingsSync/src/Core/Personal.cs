using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CoopSettingsSync.Net;

namespace CoopSettingsSync
{
    /// <summary>
    /// The settings that stay each player's own, even when they are in a file in the Settings folder: cameras, messages, sounds, effects and
    /// what a PC can cope with. Read from PersonalSettings.txt in that folder, which the host can change. Everything else counts as a rule.
    /// </summary>
    internal static class Personal
    {
        internal const string FileName = "PersonalSettings.txt";

        /// <summary>Used, and written down, when the file isn't there.</summary>
        internal const string Standard =
@"Settings that stay each player's own, even if they are in one of the files in this folder.
Everything that isn't listed here is the same for everyone. Only used on the server.

One mod per line: the name of its file without .json (or its folder), a colon, then the settings as they are called in that file.
A star stands for any letters. To give everyone your value, delete a name here. A saved change counts within a few seconds.
Lines without a colon, such as these, are only text.

XorberaxLegacy: *Camera*, *PositionXOffset, *PositionYOffset, *PositionZOffset, BearingOffset, ElevationOffset, ThirdPersonFieldOfView, RevertWhenAimingReturnDelay, TemporaryShoulderSwitchDuration
HealOnKill_v1: log*, debugMessages
PerfectFireArrows_MCM: AimingEffectForPlayer, BurningEffectForPlayer
ReinforcementSystem_MCM: EnableDebugMode, ShowReinforcementPopup, PlayHornOnArrival, PlayBanditTaunt, EnableDynamicBattleMusic
AIKickNBash: EnableDebugLog
DeliriumBL_v1: LogOn, LogDetail, Camera*, PhysicsInViewOnly, MaxBodies, CorpsesFade, CorpseFadeSeconds, KeepCorpsesNoFade, CorpseKeepMax
BellumCivileSettings_v1: ShowDebugMessagesInGame, BellumCivileNotifications, EnableWarScoreMapWidget, EnableClientStateMapWidget
UsefulCompanions: disable_companion_complains
CleaveDismemberment_v1: PlayerCanBeCut, SlowMotion*, BloodBurstFX, CleaveAudioFX, StumpSpurts, ArterySpray, BrainBits, HalfCutOrgans, BakedCutFaces, CutRoughness, HelmetClothSim, TextureQuality, DetailTier, DetailDistance, PieceCullDistance, FrameBudgetMs, MaxParts, UnlimitedParts, PartSeconds, PartsStay, Distance, MarkDistance, GoreSeconds, GutsStayWithBody, MostGuts, SeaRollSeconds, VerboseLog
";

        internal static Dictionary<string, string[]> Read(string folder, Action<string> log)
        {
            string text = Standard, file = Path.Combine(folder, FileName);
            try
            {
                if (File.Exists(file)) text = File.ReadAllText(file);
                else if (Directory.Exists(folder)) File.WriteAllText(file, Standard.Replace("\r", "").Replace("\n", "\r\n"));
            }
            catch (Exception e) { log(FileName + " can't be read or written, the usual list is used: " + e.Message); }
            return Parse(text);
        }

        internal static Dictionary<string, string[]> Parse(string text)
        {
            var list = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in text.TrimStart('\uFEFF').Split('\n'))
            {
                int colon = line.IndexOf(':');
                string mod = colon < 1 ? "" : line.Substring(0, colon).Trim();
                // A name of a file has no blanks. That tells it from a sentence with a colon.
                if (mod.Length == 0 || mod.Any(char.IsWhiteSpace) || mod[0] == '#' || mod[0] == ';') continue;
                IEnumerable<string> names = line.Substring(colon + 1).Split(',').Select(n => n.Trim()).Where(n => n.Length > 0);
                string[] before;
                list[mod] = list.TryGetValue(mod, out before) ? before.Concat(names).ToArray() : names.ToArray();
            }
            return list;
        }

        internal static bool Is(Dictionary<string, string[]> list, CssGroup group, string key)
        {
            string[] names;
            return list.TryGetValue(group.Id, out names) && names.Any(n => Fits(n, 0, key, 0));
        }

        private static bool Fits(string name, int n, string key, int k)
        {
            for (; n < name.Length; n++, k++)
            {
                if (name[n] == '*')
                {
                    for (int from = k; from <= key.Length; from++) if (Fits(name, n + 1, key, from)) return true;
                    return false;
                }
                if (k >= key.Length || char.ToLowerInvariant(name[n]) != char.ToLowerInvariant(key[k])) return false;
            }
            return k == key.Length;
        }
    }
}
