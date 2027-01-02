namespace CombatAnimationsCoopCompat
{
    /// <summary>
    /// ArtemCore's calendar notes down what happens to "the player". A Coop server has no such player, so the calendar fails when a battle on
    /// the map ends, in the middle of the game's own clean-up of that battle. On the server it no longer listens to events. It is still there,
    /// so what the world's save already holds of it stays in the save.
    /// </summary>
    internal static class Calendar
    {
        internal static void Patch()
        {
            var patcher = new Patcher("ArtemCore on the server", typeof(Calendar));
            patcher.Add("ArtemCore.ArtemCalendarBehavior", "RegisterEvents", null, "Skip", null, "the calendar that fails without a player");
            patcher.Report();
        }

        private static bool Skip() { return false; }
    }
}
