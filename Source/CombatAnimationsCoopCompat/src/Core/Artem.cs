using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace CombatAnimationsCoopCompat
{
    /// <summary>
    /// Artem's Cinematic Combat moves two soldiers at once: it puts both in a pose, makes them unhittable, moves one to the other and deals the
    /// damage when the animation gets there. That works as long as this PC runs both. With a copy of another player's soldier it goes wrong:
    /// the other PC knows nothing of it and keeps fighting, and the copy can stay unhittable here. So paired moves need two soldiers of this PC,
    /// and copies are never dodged, taunted or posed by this PC. Who dies is always decided by the PC that runs the victim.
    /// </summary>
    internal static class Artem
    {
        private const string Logic = "ArtemsCinematicCombat.CinematicCombatMissionLogic", Strikes = "CinematicCombatMasterstrikeLogic", Taunts = "ArtemsCinematicCombat.CCShieldTauntTroopsData";

        internal static void Patch()
        {
            var p = new Patcher("Artem's Cinematic Combat", typeof(Artem));
            p.Add("ArtemsCinematicCombat.CCMatchedCombatData", "TryStart", null, "BothOurs", null, "matched combat with another player's soldier");
            p.Add("ArtemsCinematicCombat.CCKillmoveDataAtk", "PerformKillmove", null, "BothOurs", null, "an AI kill move with another player's soldier");
            p.Add("ArtemsCinematicCombat.CCKillmoveDataPlayer", "PerformKillmove", null, "BothOurs", null, "your kill move on another player's soldier");
            p.Add("ArtemsCinematicCombat.KillmoveValidator", "CanStartKillmove", null, null, "OnlyOurs", "the kill move button on another player's soldier");
            p.Add(Strikes, "IsAgentPairEligibleForMasterstrike", null, null, "OnlyOurPair", "an AI master strike with another player's soldier");
            p.Add(Strikes, "CinematicCombatMasterStrikePlayerLogic", null, "BothOurs", null, "your master strike on another player's soldier");
            p.Add(Strikes, "SlowMotion", null, "MaySlowDown", null, "slow motion in a shared battle");
            p.Add(Logic, "GetMercyKillExecutor", null, null, "OurExecutor", "a mercy kill by another player's soldier");
            p.Add(Logic, "CinematicCombatKockdownSystem", null, "OursToFinish", null, "a mercy kill with another player's soldier");
            p.Add(Logic, "ApplyKnockDownLogicOnHit", null, "OursToFall", null, "bleeding out of another player's soldier");
            p.Add(Logic, "CheckForCinematicAgent", new[] { typeof(Agent) }, "OursToPose", null, "poses of other players' soldiers");
            p.Add(Logic, "OnMissionTick", null, null, "Hittable", "soldiers that stay unhittable after an interrupted kill move");
            p.Add("ArtemsCinematicCombat.CCDodgeBehavior", "OnTick", null, "OursToDodge", null, "dodges made for other players' soldiers");
            p.Add(Taunts, "ShieldTauntLogicAfterStart", new[] { typeof(Agent) }, "OursToPose", null, "shield taunts made for other players' soldiers");
            p.Add(Taunts, "ShieldTauntBonus", null, "BeforeBonus", "AfterBonus", "health and morale given to other players' soldiers");
            p.Report();
            Moves.Patch("ArtemsCinematicCombat");
        }

        // ---- two soldiers ----

        private static bool BothOurs(Agent affectedAgent, Agent affectorAgent) { return Settings.PairedMovesWithOthersSoldiers || !Remote.Any(affectedAgent, affectorAgent); }

        private static void OnlyOurs(Agent affector, Agent affected, ref bool __result) { if (__result && !BothOurs(affected, affector)) __result = false; }

        private static void OnlyOurPair(Agent a, Agent b, ref bool __result) { if (__result && !BothOurs(a, b)) __result = false; }

        private static void OurExecutor(ref Agent __result) { if (__result != null && Remote.Is(__result)) __result = null; }

        private static bool OursToFinish(Agent executor, Agent affected) { return !Remote.Any(executor, affected); }

        // ---- one soldier ----

        private static bool OursToFall(Agent affectedAgent) { return !Remote.Is(affectedAgent); }

        private static bool OursToPose(Agent agent) { return !Remote.Is(agent); }

        private static readonly FieldInfo Owner = AccessTools.Field(typeof(AgentComponent), "Agent");

        private static bool OursToDodge(AgentComponent __instance) { return !Remote.Is(Owner.GetValue(__instance) as Agent); }

        // ---- time ----

        // A mission's time belongs to one PC. Slowed down, the soldiers this PC runs crawl for everybody while the others fight on.
        private static bool MaySlowDown() { return Settings.SlowMotion || !Remote.Session; }

        // ---- the taunt's bonus ----

        // The taunt heals and cheers up the whole team. Only the PC that runs a soldier knows their health, so copies get theirs back.
        private static void BeforeBonus(Agent agent, ref List<KeyValuePair<Agent, Vec2>> __state)
        {
            __state = null;
            try
            {
                if (agent == null || agent.Team == null || !Remote.Session) return;
                foreach (Agent other in agent.Team.ActiveAgents)
                {
                    if (!Remote.Is(other)) continue;
                    if (__state == null) __state = new List<KeyValuePair<Agent, Vec2>>();
                    __state.Add(new KeyValuePair<Agent, Vec2>(other, new Vec2(other.Health, other.GetMorale())));
                }
            }
            catch (Exception e) { Log.Once("bonus", "The taunt's bonus for other players' soldiers could not be held back: " + e.GetBaseException().Message); }
        }

        private static void AfterBonus(List<KeyValuePair<Agent, Vec2>> __state)
        {
            if (__state == null) return;
            try
            {
                foreach (KeyValuePair<Agent, Vec2> copy in __state)
                {
                    if (copy.Key.Health != copy.Value.x) copy.Key.Health = copy.Value.x;
                    if (copy.Key.GetMorale() != copy.Value.y) copy.Key.SetMorale(copy.Value.y);
                }
            }
            catch (Exception e) { Log.Once("bonus", "The taunt's bonus for other players' soldiers could not be taken back: " + e.GetBaseException().Message); }
        }

        // ---- nobody stays unhittable ----

        private static readonly string[] PairLists = { "killmoveAgents", "matchedCombatAgents", "masterstrikeAgents" };
        private static readonly string[] MovePoses = { "killmove", "matched", "training", "mercykill", "affected", "master_strike" };
        private static readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>();
        private static readonly HashSet<Agent> InMove = new HashSet<Agent>(), Seen = new HashSet<Agent>();
        private static readonly List<Agent> Done = new List<Agent>();
        private static Mission _mission;

        // The mod makes both soldiers of a move unhittable and forgets the victim if a hit from another PC interrupts it.
        private static void Hittable(object __instance)
        {
            try
            {
                if (!ReferenceEquals(_mission, Mission.Current)) { _mission = Mission.Current; InMove.Clear(); }
                Seen.Clear();
                foreach (string list in PairLists)
                {
                    FieldInfo field;
                    if (!Fields.TryGetValue(list, out field)) Fields[list] = field = AccessTools.Field(__instance.GetType(), list);
                    IDictionary pairs = field == null ? null : field.GetValue(__instance) as IDictionary;
                    if (pairs == null || pairs.Count == 0) continue;
                    foreach (DictionaryEntry pair in pairs)
                    {
                        if (pair.Key != null) Seen.Add((Agent)pair.Key);
                        if (pair.Value != null) Seen.Add((Agent)pair.Value);
                    }
                }
                foreach (Agent agent in Seen) InMove.Add(agent);
                if (InMove.Count == Seen.Count) return;
                Done.Clear();
                foreach (Agent agent in InMove) if (!Seen.Contains(agent) && Over(agent)) Done.Add(agent);
                foreach (Agent agent in Done)
                {
                    InMove.Remove(agent);
                    if (agent.IsActive() && agent.CurrentMortalityState == Agent.MortalityState.Invulnerable) agent.SetMortalityState(Agent.MortalityState.Mortal);
                }
            }
            catch (Exception e)
            {
                InMove.Clear();
                Log.Once("hittable", "ERROR: soldiers could stay unhittable after a kill move: " + e.GetBaseException().Message);
            }
        }

        private static bool Over(Agent agent)
        {
            if (!agent.IsActive()) return true;
            string pose = agent.GetCurrentAction(0).GetName() ?? "";
            foreach (string part in MovePoses) if (pose.Contains(part)) return false;
            return true;
        }
    }
}
