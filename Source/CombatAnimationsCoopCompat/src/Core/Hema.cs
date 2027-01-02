using TaleWorlds.MountAndBlade;

namespace CombatAnimationsCoopCompat
{
    /// <summary>
    /// Combat Animation Overhaul picks the next swing of every soldier itself, at random. On other players' PCs it also picked one for the copies
    /// and replaced the swing that the soldier really makes. Coop already sends these swings, so the copies are left to Coop.
    /// </summary>
    internal static class Hema
    {
        internal static void Patch()
        {
            var patcher = new Patcher("Combat Animation Overhaul", typeof(Hema));
            // The mod asks this for each soldier in each frame, and passes over a soldier without an answer.
            patcher.Add("RealisticSwings.RegresosLogic", "De", new[] { typeof(Agent) }, "NotCopies", null, "swings chosen for other players' soldiers");
            patcher.Report();
        }

        private static bool NotCopies(Agent a, ref object __result)
        {
            if (!Remote.Is(a)) return true;
            __result = null;
            return false;
        }
    }
}
