# Contract: battle-forming

Names and shapes only. In `src/BannerlordAgents/Battle/BattleForming.cs`, namespace `BannerlordAgents.Battle`, without game types.

```csharp
/// One man as a move of men looks at him.
internal struct BattleMan
{
    public bool Shield, Spear, Javelins, Bow, Mounted, Stays;   // Bow: a bow or crossbow and something left to shoot; Javelins: at least one left; Stays: the formation's captain, or the general
    public int Tier, Rank;                                      // Rank: 0 is the front rank
}
internal static class BattleForming
{
    internal static bool Fits(BattleMan m, IEnumerable<string> kinds);   // null or empty: every man
    /// The men who go, in the order in which they go.
    internal static List<T> Choose<T>(IReadOnlyList<T> men, Func<T, BattleMan> read, BattleMove move);
}
```

- `men` are all men of the formation. Who stays goes only when every man of the formation goes.
- Among equals the order is free.

Setting men down, spreading a move over frames and the names in the game need a battle: a reader checks them.
