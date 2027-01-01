// Heal on Kill Fix. Written from scratch; contains no code from Heal on Kill.
using System;
using System.Reflection;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyTitle("Heal on Kill Fix")]

namespace HealOnKillFix
{
    public sealed class SubModule : MBSubModuleBase
    {
        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            if (mission != null) mission.AddMissionBehavior(new HitForwarder());
        }
    }

    /// <summary>
    /// Heal on Kill heals by a share of the damage in OnRegisterBlow. The game changed that method's entity parameter from
    /// GameEntity to WeakGameEntity, so the mod's method is no longer an override and is never called. Kills use another method that
    /// still fits. This one has the current shape and hands each hit on to the mod, which applies its own settings.
    /// </summary>
    public sealed class HitForwarder : MissionLogic
    {
        private bool _looked;
        private MissionBehavior _mod;
        private MethodInfo _method;

        public override void OnRegisterBlow(Agent attacker, Agent victim, WeakGameEntity realHitEntity, Blow b, ref AttackCollisionData collisionData, in MissionWeapon attackerWeapon)
        {
            if (attacker == null || victim == null || b.InflictedDamage <= 0) return;
            if (!_looked) Look();
            // In co-op another player's troop has no controller here, and its health belongs to that player's PC.
            if (_method == null || attacker.Controller == AgentControllerType.None) return;
            Forward(attacker, victim, b, ref collisionData, attackerWeapon);
        }

        private void Forward(Agent attacker, Agent victim, Blow b, ref AttackCollisionData collisionData, MissionWeapon weapon)
        {
            try
            {
                var arguments = new object[] { attacker, victim, null, b, collisionData, weapon };
                _method.Invoke(_mod, arguments);
                collisionData = (AttackCollisionData)arguments[4];
            }
            catch (Exception e)
            {
                _method = null;
                Say("stopped after an error: " + e.GetBaseException().Message);
            }
        }

        private void Look()
        {
            _looked = true;
            foreach (MissionBehavior behavior in Mission.MissionBehaviors)
                if (behavior.GetType().FullName == "HealthOnKill.HealOnKillMissionBehavior") { _mod = behavior; break; }
            if (_mod != null) _method = Find(_mod.GetType());
        }

        /// <summary>The mod's own method, or null when there is none or the game already calls it.</summary>
        public static MethodInfo Find(Type mod)
        {
            foreach (MethodInfo method in mod.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (method.Name != "OnRegisterBlow") continue;
                ParameterInfo[] p = method.GetParameters();
                if (method.GetBaseDefinition().DeclaringType == typeof(MissionBehavior)) return null;
                if (p.Length == 6 && p[0].ParameterType == typeof(Agent) && p[1].ParameterType == typeof(Agent) && !p[2].ParameterType.IsValueType && p[3].ParameterType == typeof(Blow)
                    && p[4].ParameterType == typeof(AttackCollisionData).MakeByRefType() && p[5].ParameterType == typeof(MissionWeapon).MakeByRefType()) return method;
            }
            return null;
        }

        private static void Say(string text)
        {
            TaleWorlds.Library.InformationManager.DisplayMessage(new TaleWorlds.Library.InformationMessage("Heal on Kill Fix " + text));
        }
    }
}
