using System;
using System.Collections.Generic;

namespace ArtemCoopCompat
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
                    foreach (string name in Numbers.Read(Numbers.ModuleFolder(assembly), true)) Names.Add(name);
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
    }
}
