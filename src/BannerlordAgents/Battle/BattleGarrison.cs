namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The agent that commands a stormed garrison fights to the end (battle-siege.to-the-death): it has no "retreat", neither as an order nor as a next one nor in a written order. Men who
    /// panic still run by themselves. No game types.
    /// </summary>
    internal static class BattleGarrison
    {
        internal const string NoRetreat = "a garrison fights to the end: there is no \"retreat\" here";

        /// <summary>Why this order can't be given; null when it can.</summary>
        internal static string Not(BattleOrder o) => BattleRetreat.Not(o, NoRetreat);

        /// <summary>The same for a written order: one of its steps gives it.</summary>
        internal static string Not(BattleWritten w) => BattleRetreat.Not(w, NoRetreat);

        /// <summary>Takes a retreat that was to follow out of the chain of next orders, with whatever would come after it. True: there was one.</summary>
        internal static bool Cut(BattleOrder o) => BattleRetreat.Cut(o, NoRetreat);
    }
}
