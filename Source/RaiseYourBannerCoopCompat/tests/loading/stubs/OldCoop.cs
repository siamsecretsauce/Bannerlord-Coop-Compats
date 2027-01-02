// Test only: stands for a version of Bannerlord Coop without the mark for copies.
using TaleWorlds.MountAndBlade;
namespace GameInterface.Services.MapEvents
{
    public static class BattleSpawnGate
    {
        private static string _battle;
        public static bool IsCoopBattleActive { get { return _battle != null; } }
        public static void BeginBattle(string battle) { _battle = battle; }
        public static void EndBattle() { _battle = null; }
    }
}
