using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using GameInterface.Services.MapEvents;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace XorberaxCoopCompat
{
    /// <summary>
    /// The mod's battle parts on a player's PC. In a co-op battle every soldier is run by one PC and only shown on the others. A hit is worked out
    /// on the attacker's PC and carried out on the victim's. The mod doesn't know that: it killed a soldier that was only
    /// shown here, who then lived on and fought on his own PC. Now a deadly hit gets enough damage to kill, and the
    /// victim's PC does it.
    /// </summary>
    internal static class Battles
    {
        private static FieldInfo _settings, _vital;
        private static PropertyInfo _on, _share;
        private static Type _logic;

        internal static void Install(Harmony harmony, Assembly mod)
        {
            try { Deadly(harmony, mod); }
            catch (Exception e) { Log.Line("Deadly Combat is not adapted to co-op battles, better switch it off: " + e.GetBaseException().Message); }
            try { Camera(harmony, mod); }
            catch (Exception e) { Log.Line("the shoulder camera is not adapted to co-op battles, better switch it off: " + e.GetBaseException().Message); }
        }

        private static void Deadly(Harmony harmony, Assembly mod)
        {
            _logic = mod.GetType("XorberaxLegacy.Logic.DeadlyCombatMissionLogic", true);
            Type settings = mod.GetType("XorberaxLegacy.Settings.ISettings", true);
            _settings = Need(_logic.GetField("_settings", Xorberax.Any), "_settings");
            _vital = Need(_logic.GetField("VitalBodyParts", Xorberax.Any), "VitalBodyParts");
            _on = Need(settings.GetProperty("EnableDeadlyCombatMod"), "EnableDeadlyCombatMod");
            _share = Need(settings.GetProperty("PercentageOfDamageRequiredToKillUnit"), "PercentageOfDamageRequiredToKillUnit");
            MethodInfo hit = Need(_logic.GetMethod("OnRegisterBlow", Xorberax.Any), "OnRegisterBlow");
            MethodInfo blow = Need(typeof(Agent).GetMethod("RegisterBlow", Xorberax.Any), "Agent.RegisterBlow");
            // The same method that Coop patches, and before Coop looks at the hit. Never patch what calls it (Mission.RegisterBlow): done
            // before Coop's own patches, that would build Agent.RegisterBlow into the caller, and Coop would no longer see any hit.
            // Both or none: without the first, such a hit would only hurt.
            harmony.Patch(blow, new HarmonyMethod(typeof(Battles).GetMethod("BeforeBlow")) { priority = Priority.First });
            harmony.Patch(hit, new HarmonyMethod(typeof(Battles).GetMethod("BeforeDeadly")));
        }

        private static void Camera(Harmony harmony, Assembly mod)
        {
            MethodInfo hit = Need(mod.GetType("XorberaxLegacy.Logic.ShoulderCameraMissionLogic", true).GetMethod("OnAgentHit", Xorberax.Any), "OnAgentHit");
            harmony.Patch(hit, new HarmonyMethod(typeof(Battles).GetMethod("BeforeShake")));
        }

        private static T Need<T>(T member, string name) where T : class
        {
            if (member == null) throw new MissingMemberException(name);
            return member;
        }

        /// <summary>The soldier or horse is run by another player's PC. The same rule as in Coop's BattleBlowInterceptPatch.</summary>
        internal static bool Elsewhere(Agent agent)
        {
            if (agent == null || !BattleSpawnGate.IsCoopBattleActive) return false;
            if (agent.IsHuman) return agent.Controller == AgentControllerType.None;
            Func<Agent, bool?> owner = BattleSpawnGate.MountAuthorityProbe;
            bool? elsewhere = owner == null ? null : owner(agent);
            if (elsewhere != null) return elsewhere.Value;
            Agent rider = agent.RiderAgent;
            return rider != null && rider.Controller == AgentControllerType.None;
        }

        /// <summary>The mod's own rule for a hit that kills at once.</summary>
        internal static bool Kills(Agent victim, Blow b)
        {
            object settings = _settings.GetValue(null);
            if (settings == null || !(bool)_on.GetValue(settings, null)) return false;
            if (b.InflictedDamage <= (double)b.AbsorbedByArmor) return false;
            if (b.InflictedDamage < victim.HealthLimit * Convert.ToDouble(_share.GetValue(settings, null))) return false;
            if (!((IEnumerable)_vital.GetValue(null)).Cast<object>().Contains(b.VictimBodyPart)) return false;
            string id = victim.Character == null ? null : victim.Character.StringId;
            return id == null || !id.Contains("CharacterObject_") && !id.Contains("tutorial_npc") && !id.Contains("storymode_quest");
        }

        public static void BeforeBlow(Agent __instance, ref Blow __0)
        {
            try
            {
                if (__0.InflictedDamage <= 0 || !Elsewhere(__instance) || BattleSpawnGate.IsReplicatedDeath(__instance)) return;
                // The mod only works where its own battle logic was added.
                if (Mission.Current == null || !Mission.Current.MissionBehaviors.Any(m => m.GetType() == _logic)) return;
                if (Kills(__instance, __0)) __0.InflictedDamage = Math.Max(__0.InflictedDamage, (int)Math.Ceiling(__instance.HealthLimit));
            }
            catch (Exception e) { Log.Once("deadly", "a hit could not be checked for Deadly Combat: " + e.GetBaseException().Message); }
        }

        /// <summary>Killing and bleeding are left to the PC that runs the victim.</summary>
        public static bool BeforeDeadly(Agent victim)
        {
            try { return !Elsewhere(victim); }
            catch (Exception e) { Log.Once("deadly2", "Deadly Combat could not be checked: " + e.GetBaseException().Message); return true; }
        }

        /// <summary>
        /// When the killer is dead already, Coop passes on a death without a killer. The mod stumbled over that, and the victim
        /// stayed standing, without health, for the rest of the battle.
        /// </summary>
        public static bool BeforeShake(Agent affectedAgent, Agent affectorAgent)
        {
            return affectorAgent != null || affectedAgent != null && (affectedAgent.IsMainAgent || affectedAgent.RiderAgent != null && affectedAgent.RiderAgent.IsMainAgent);
        }
    }
}
