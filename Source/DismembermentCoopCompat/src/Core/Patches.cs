using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace DismembermentCoopCompat
{
    /// <summary>
    /// Patches on Cleave Dismemberment only, never on the game or Coop. All of them or none. A patched method is compiled anew, and the
    /// compiler copies small methods of the game into it, such as Agent.MakeVoice. Coop patches those when a player joins, and would
    /// never see a call that was copied before. So this must not run before Coop's patches are in.
    /// </summary>
    internal static class Patches
    {
        internal const string Id = "siamsecretsauce.DismembermentCoopCompat";

        internal static void Install()
        {
            var harmony = new Harmony(Id);
            foreach (string small in new[] { "RegisterBlow", "DropItem" })
                if (Harmony.GetPatchInfo(typeof(Agent).GetMethod(small)) == null) throw new InvalidOperationException("Coop hasn't patched Agent." + small + ", so this isn't the Coop version this was made for");
            try
            {
                harmony.Patch(Mod.Tick, Own("TickPrefix", Priority.First), Own("TickPostfix", Priority.Last));
                harmony.Patch(Mod.Hit, Own("HitPrefix", Priority.First), null, null, Own("Restore", Priority.Last));
                harmony.Patch(Mod.Removed, Own("RemovedPrefix", Priority.First), null, null, Own("Restore", Priority.Last));
                harmony.Patch(Mod.Decide, Own("DecidePrefix", Priority.First), null, null, Own("Restore", Priority.Last));
                harmony.Patch(Mod.EndMission, Own("EndPrefix", Priority.First));
                harmony.Patch(Mod.Aftermath, Own("AftermathPrefix", Priority.First));
                harmony.Patch(Mod.LoseHand, Own("LoseHandPrefix", Priority.First));
                harmony.Patch(Mod.LoseLeg, Own("LoseLegPrefix", Priority.First));
                harmony.Patch(Mod.HandTick, Own("CrippleTickPrefix", Priority.First));
                harmony.Patch(Mod.LegTick, Own("CrippleTickPrefix", Priority.First));
                foreach (MethodInfo method in Mod.AskForThePlayer) harmony.Patch(method, null, null, Own("AnyPlayer", Priority.Normal));
                Mod.WhenGutsSpill(Mirror.GutsSpilt);
            }
            catch (Exception)
            {
                harmony.UnpatchAll(Id);
                throw;
            }
        }

        private static HarmonyMethod Own(string name, int priority) { return new HarmonyMethod(typeof(Patches).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)) { priority = priority }; }

        private static void TickPrefix(MissionBehavior __instance)
        {
            if (Mirror.Off) return;
            try { Mirror.Before(__instance); } catch (Exception e) { Mirror.Failed("the tick", e); }
        }

        private static void TickPostfix(MissionBehavior __instance)
        {
            if (Mirror.Off) return;
            try { Mirror.After(__instance); } catch (Exception e) { Mirror.Failed("the tick", e); }
        }

        private static void EndPrefix(MissionBehavior __instance)
        {
            try { Mirror.Ended(__instance); } catch (Exception e) { Mirror.Failed("the end of the battle", e); }
        }

        /// <summary>Puts the two distances back, whatever happened.</summary>
        private static void Restore(object __instance, Vec2? __state)
        {
            if (!__state.HasValue) return;
            try { Mod.Reach(__instance, __state.Value.x, __state.Value.y); } catch (Exception e) { Mirror.Failed("the distances", e); }
        }

        private static Vec2? Stretch(object cleave, Agent man)
        {
            Vec2 before;
            if (Mirror.Off) return null;
            try { return Mirror.Stretch(cleave, man, out before) ? before : (Vec2?)null; } catch (Exception e) { Mirror.Failed("the distances", e); return null; }
        }

        private static void RemovedPrefix(object __instance, Agent __0, out Vec2? __state) { __state = Stretch(__instance, __0); }
        private static void DecidePrefix(object __instance, Agent __0, out Vec2? __state) { __state = Stretch(__instance, __0); }

        private static bool HitPrefix(object __instance, Agent __0, Agent __1, WeaponComponentData __2, bool __3, bool __4, ref Blow __5, ref AttackCollisionData __6, float __7, out Vec2? __state)
        {
            __state = null;
            if (Mirror.Off) return true;
            try
            {
                if (!Coop.InBattle) return true;
                if (Coop.IsReplicatedDeath(__0)) { ToldDeath(__instance, __0, __1, __5); return false; }
                __state = Stretch(__instance, __0);
                if (__2 != null || __5.IsMissile || !__6.IsMissile) return true;
                WeaponComponentData weapon = Coop.RoutedWeapon;
                if (weapon == null) return true;
                // A friend's arrow or axe. Coop hands it over as a blow without a weapon, because the missile flies on the friend's PC.
                Mod.NoteHit(__instance, __0, __1, weapon, __3, __4, new Blow_ { Value = AsMissile(__5) }, __6, __7);
                return false;
            }
            catch (Exception e) { Mirror.Failed("a hit", e); return true; }
        }

        private static readonly FieldInfo Record = typeof(Blow).GetField("WeaponRecord"), Missile = typeof(BlowWeaponRecord).GetField("_isMissile", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private static Blow AsMissile(Blow blow)
        {
            object record = blow.WeaponRecord;
            Missile.SetValue(record, true);
            blow.WeaponRecord = (BlowWeaponRecord)record;
            return blow;
        }

        /// <summary>
        /// A death that another PC reported. Coop plays it with a blow that holds only the body part and an empty collision, which the mod
        /// reads as a hit on the head. It is told the right part, for the way he falls. The cut itself comes as a message.
        /// </summary>
        private static void ToldDeath(object cleave, Agent man, Agent by, Blow blow)
        {
            if (by == null || blow.VictimBodyPart == BoneBodyPartType.None) return;
            AttackCollisionData hit = AttackCollisionData.GetAttackCollisionDataForDebugPurpose(false, false, false, true, false, false, false, false, false, false, false, false, CombatCollisionResult.StrikeAgent,
                -1, (int)blow.StrikeType, (int)blow.DamageType, blow.BoneIndex, blow.VictimBodyPart, -1, Agent.UsageDirection.AttackAny, -1, CombatHitResultFlags.NormalHit,
                0.5f, 0.5f, 0f, 0f, 0f, 0f, 0f, 0f, Vec3.Up, Vec3.Zero, man.Position, Vec3.Zero, Vec3.Zero, Vec3.Zero, Vec3.Up);
            if (blow.GlobalPosition.LengthSquared < 0.01f) blow.GlobalPosition = man.Position;
            Mod.NameDeath(cleave, man, by, new Blow_ { Value = blow }, hit);
        }

        /// <summary>
        /// When an arm comes off, the mod lets the dead man drop what he held. Coop no longer knows him by then, so that weapon would lie
        /// there on one PC only. The game drops a dead man's weapon by itself, and Coop shares that one.
        /// </summary>
        private static bool AftermathPrefix(object __1)
        {
            try { return !Coop.InBattle || !Mod.IsArm(__1); } catch (Exception e) { Mirror.Failed("a dropped weapon", e); return true; }
        }

        // Losing a limb alive changes his weapons, flags, courage and health. That is up to the PC that owns him.
        private static bool LoseHandPrefix(Agent __0) { return !Anothers(__0); }
        private static bool LoseLegPrefix(Agent __0) { return !Anothers(__0); }
        private static bool CrippleTickPrefix(object __instance) { return !Anothers(Mod.CrippleOf(__instance)); }

        private static bool Anothers(Agent man)
        {
            try { return man != null && Coop.IsAnothers(man); } catch (Exception e) { Mirror.Failed("a lost limb", e); return false; }
        }

        /// <summary>"The player" in the mod's rules is this PC's. In a co-op battle the owner's PC decides for everybody, so it means any player.</summary>
        internal static IEnumerable<CodeInstruction> AnyPlayer(IEnumerable<CodeInstruction> code)
        {
            MethodInfo mine = typeof(Agent).GetProperty("IsMainAgent").GetGetMethod(), any = typeof(Coop).GetMethod("IsPlayer", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (CodeInstruction line in code)
            {
                if (line.opcode == OpCodes.Callvirt && mine.Equals(line.operand)) { line.opcode = OpCodes.Call; line.operand = any; }
                yield return line;
            }
        }
    }
}
