# Contract: recorder-strikers

What the builder and the tester of this unit agree on: names and shapes only. What must happen is in the entries.

## In the recording

- The header's `version` is 3.
- A formation's row in a frame has `by`: striker name to the number of its men that striker killed or knocked out since the frame before. Left out when there are none.
- Striker names:
  - a formation's id as frames write it, such as `t1f0`; `t1fx` for a striker of team 1 in no formation;
  - `me`: whoever is the player's soldier at that moment, as the game's own kill count has it; a shot of mine that lands after I fall is still mine;
  - `engines:attacker` and `engines:defender`, by the side that fired;
  - `unknown`: the game named nobody, or the fallen man himself (a fall, drowning), or a horse with no rider left.

## In the module (`src/BannerlordAgents/BattleRecord.cs`, no game types, so that tests run without a battle)

```csharp
internal static class BattleStrikers
{
    // known: the game named someone; me: he is the player in person; engine: the blow was a siege engine's shot;
    // side: "attacker" or "defender", the striker's; formation: his formation's id
    internal static string Name(bool known, bool me, bool engine, string side, string formation);
}

// one battle's losses by striker, between one frame and the next
internal sealed class BattleStrikerCount
{
    internal void Fell(string formation, string striker);        // one man of this formation killed or knocked out
    internal Dictionary<string, int> Take(string formation);     // since the last Take, then forgotten; null for none
}

// BattleFormationRow gets:
public Dictionary<string, int> By;
```

- `Name` gives `unknown` when `known` is false, whatever else it is told, and when neither `me` nor `engine` is true and `formation` is null or empty. It never gives null or an empty name. The caller passes `t1fx` for a man in no formation.

Men who fall after the last frame and before the battle closes are written in one last frame that holds only such losses, so that nobody is missing. It takes the numbers the recorder already has and asks the game nothing. Its `teams` is an empty list, and its rows have no men and no position. The replay counts its losses and otherwise passes over it: the start, first contact, turning point, first rout and end are the frames they would be without it.

`BattleRecorder.cs` fills them from the game's own calls. That part needs a battle, so no test covers it and a reader checks it.

## In the replay tool (`scripts/battle-replay.py`)

```python
def strikers_named(header): ...                               # True when this recording names strikers
def losses_by_striker(header, frames, upto=None): ...         # {"attacker": {striker: men}, "defender": {...}}
```

- `header` and `frames` are as `load()` returns them.
- The outer key is the side that lost the men. Both sides are always there, empty when nobody fell.
- `upto` is a frame's `n`: count the frames up to and including it. `None` counts the whole battle.
- For a recording that doesn't name strikers, both sides are there and both are empty: its men are not `unknown`, since nobody asked the game.
- **Leaving frames out loses no one.** With `--every N`, in the page and in the file from `--trim-out`, a kept frame carries the losses of the frames left out before it: each formation's `killed`, `wounded`, `fled` and `by`. A formation that has only such losses and no men left gets a row as the recorder writes one. So the whole battle's numbers are the same however much it is thinned.
- The page shows the numbers in an element with the id `strikers`. For a recording that doesn't name them, that element holds the sentence "This recording doesn't name strikers."
