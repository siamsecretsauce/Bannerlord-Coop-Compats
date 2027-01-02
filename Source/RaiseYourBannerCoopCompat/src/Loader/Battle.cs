using System;
using System.Reflection;
using TaleWorlds.MountAndBlade;

namespace RaiseYourBannerCoopCompat
{
    /// <summary>Tells a co-op battle from others, and takes Raise your Banner's own battle code out of it. Needs nothing but names.</summary>
    internal static class Battle
    {
        private const string ModCode = "Raise_your_Banner.RYB_Core";

        /// <summary>Coop marks its battles before it opens them. Its own code in the battle's list counts too, in case the mark is gone.</summary>
        internal static bool IsCoop(Mission mission)
        {
            if (mission == null) return false;
            foreach (MissionBehavior behavior in mission.MissionBehaviors)
                if (behavior != null && behavior.GetType().Assembly.GetName().Name == "Missions") return true;
            return IsMarked();
        }

        private static bool IsMarked()
        {
            try
            {
                Assembly coop = Loaded("GameInterface");
                Type gate = coop == null ? null : coop.GetType("GameInterface.Services.MapEvents.BattleSpawnGate", false);
                PropertyInfo active = gate == null ? null : gate.GetProperty("IsCoopBattleActive", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                return active != null && (bool)active.GetValue(null, null);
            }
            catch (Exception) { return false; }
        }

        /// <summary>Removes the mod's battle code from this battle and returns it, or null if it isn't in it.</summary>
        internal static MissionBehavior TakeOut(Mission mission)
        {
            foreach (MissionBehavior behavior in mission.MissionBehaviors)
            {
                if (behavior == null || behavior.GetType().FullName != ModCode) continue;
                mission.RemoveMissionBehavior(behavior);
                return behavior;
            }
            return null;
        }

        internal static Assembly Loaded(string name)
        {
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies()) if (loaded.GetName().Name == name) return loaded;
            return null;
        }
    }
}
