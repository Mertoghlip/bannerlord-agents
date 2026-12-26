using TaleWorlds.Core;

namespace BannerlordAgents.Battle
{
    /// <summary>How a battle ended, in words for whoever reads it (battle-after.end-in-words). The game's own word stays inside.</summary>
    internal static class BattleEnd
    {
        internal const string Left = "it was left before it was decided";

        /// <summary>mine: said to my side, else to the army I fight. storms: the one it is said to stormed.</summary>
        internal static string Said(MissionResult r, bool mine, bool storms)
            => r == null ? null : r.PlayerVictory ? Won(mine) : r.PlayerDefeated ? Won(!mine) : r.EnemyRetreated ? mine ? "they retreated" : "you retreated"
                : r.BattleState == BattleState.DefenderPullBack ? Keep(storms) : r.BattleState == BattleState.AttackerVictory ? Won(storms) : r.BattleState == BattleState.DefenderVictory ? Won(!storms) : "it ended undecided";

        private static string Won(bool you) => you ? "you won" : "they won";

        /// <summary>The defenders of a castle have lost the walls, and enough of them got away to the keep for a fight there.</summary>
        internal static string Keep(bool storms) => storms
            ? "the walls are won, and enough of theirs got away to the keep: a fight there follows, which you don't command"
            : "the walls are lost, and enough of your men got away to the keep: a fight there follows, which you don't command";
    }
}
