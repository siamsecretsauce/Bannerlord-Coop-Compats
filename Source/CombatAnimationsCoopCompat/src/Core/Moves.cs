using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace CombatAnimationsCoopCompat
{
    /// <summary>
    /// Coop sends a soldier's animation to the others when the game calls it an attack, a block and so on. Artem's moves have no such type, so the
    /// others only saw someone stand still and then fall. Coop makes an exception for siege engines by looking at the name; the names of these
    /// moves are added to that exception. The names come from the mod's own file.
    /// </summary>
    internal static class Moves
    {
        internal static readonly HashSet<string> Names = new HashSet<string>(StringComparer.Ordinal);

        internal static void Patch(string assembly)
        {
            if (Settings.ShowMovesToOthers)
            {
                try
                {
                    foreach (string name in Read(ModuleFolder(assembly), true)) Names.Add(name);
                    var patcher = new Patcher("Coop", typeof(Moves));
                    if (Names.Count > 0) patcher.Add("Missions.Agents.Handlers.AgentActionHandler", "IsRangedSiegeUsage", new[] { typeof(string) }, null, "AlsoMoves", "moves that the other players can't see");
                    Log.Line(Names.Count + " moves of Artem's Cinematic Combat are also shown to the other players. (ShowMovesToOthers=1)");
                }
                catch (Exception e) { Log.Line("The other players can't see the moves, because the mod's list of them can't be read: " + e.GetBaseException().Message); }
            }
        }

        private static void AlsoMoves(string actionName, ref bool __result)
        {
            if (!__result && actionName != null && Names.Contains(actionName)) __result = true;
        }

        internal static string ModuleFolder(string assembly)
        {
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
                if (loaded.GetName().Name == assembly && !loaded.IsDynamic) return Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(loaded.Location)));
            return null;
        }

        /// <summary>The names in the mod's action lists. Those with a type are sent by Coop anyway.</summary>
        internal static List<string> Read(string module, bool withoutType)
        {
            var names = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(module, "ModuleData"), "*action_types.xml"))
            {
                var xml = new XmlDocument();
                xml.XmlResolver = null;
                xml.Load(file);
                foreach (XmlElement action in xml.GetElementsByTagName("action"))
                    if (action.HasAttribute("name") && !(withoutType && action.HasAttribute("type"))) names.Add(action.GetAttribute("name"));
            }
            return names;
        }

        // Coop sends animations as numbers. The engine numbers them in load order, so PCs with another order would show the wrong ones.
        private static bool _numbered;

        internal static void LogNumbers()
        {
            if (_numbered || Mission.Current == null) return;
            _numbered = true;
            try
            {
                int count = 0;
                uint check = 2166136261;
                foreach (string assembly in new[] { "ArtemsCinematicCombat", "CombatAnimationOverhaul", "CleaveDismemberment" })
                {
                    string module = ModuleFolder(assembly);
                    if (module == null) continue;
                    foreach (string name in Read(module, false))
                    {
                        count++;
                        unchecked { check = (check ^ (uint)ActionIndexCache.Create(name).Index) * 16777619; }
                    }
                }
                Log.Line("Check number of " + count + " animations: " + check.ToString("X8") + ". It has to be the same on every player's PC; if not, the mods are in a different order.");
            }
            catch (Exception e) { Log.Once("numbers", "The check number for the load order can't be written: " + e.GetBaseException().Message); }
        }
    }
}
