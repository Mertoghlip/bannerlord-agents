# Contract: recorder-counts

What the builder and the tester of this unit agree on: names and shapes only. What must happen is in the entries.

## In the recording

- The header's `version` is 4.
- **Not known** is the number -1. From version 4 on, the fields below are always written, also when they are 0; nowhere does a missing one stand for 0.
- Every frame has `to_come`: `{"attacker": n, "defender": n}`, the men of that side still to come.
- A frame has `count` only when a count ended since the frame before, finished or not:

```json
"count": {"from": 12.5, "to": 12.62, "known": true,
          "f": {"t0f0": {"arrows": 0, "archers": 0, "dry": 0, "shields": 212, "spears": 80, "javelins": 41, "throwers": 25, "mounted": 0, "steps": [0,10,60,90,70,20,5,1]}}}
```

  - `from`, `to`: battle time in seconds at which it began and ended.
  - `arrows`: arrows and bolts left, added up; `archers`: men with a bow or crossbow; `dry`: those of them with nothing left to shoot.
  - `shields`, `spears`, `mounted`: men. `javelins`: thrown weapons left, added up; `throwers`: men who have at least one.
  - `steps`: men on each of the game's eight steps of training, step 0 first.
  - `f` has a row for each formation that had at least one man counted. Its id is the frame's own (`t1f8` for a general's formation).
  - A count that was dropped has `"known": false` and no `f`.

## In the module (no game types, so that tests run without a battle)

`src/BannerlordAgents/BattleRecord.cs`:

```csharp
/// One man as the count finds him.
internal struct BattleKit
{
    public bool Bow, Shield, Spear, Mounted;   // Bow: a bow or a crossbow, whether or not anything is left to shoot
    public int Arrows, Javelins;               // left
    public int Step;                           // 0 to 7
}

internal sealed class BattleKitRow
{
    public int Arrows, Archers, Dry, Shields, Spears, Javelins, Throwers, Mounted;
    public int[] Steps;                        // eight
}

internal sealed class BattleCountRow
{
    public double From, To;
    public bool Known;
    public Dictionary<string, BattleKitRow> F; // null when not known
}

/// The counting, spread over the game's frames. T is a man; the count asks nothing of him itself.
internal sealed class BattleKitCount<T>
{
    internal BattleKitCount(double everySeconds);

    /// Once in every game frame in which no snapshot is written.
    /// t: battle time. men: gives all men on the field now; asked once, when a count begins.
    /// read: a man's formation id and what he has; null when he is gone or in no formation, and he is then left out.
    /// timeLeft: false once this frame's time is used up; asked after every man, so at least one man is counted in a frame.
    internal void Tick(double t, Func<IReadOnlyList<T>> men, Func<T, KeyValuePair<string, BattleKit>?> read, Func<bool> timeLeft);

    /// The count that ended last, finished or dropped, and not yet taken; else null. Taking forgets it.
    internal BattleCountRow Take();

    /// The battle ends at t: a count still running is dropped. Then Take gives it.
    internal void End(double t);
}
```

- A count begins in the first `Tick` in which `men()` has at least one man, and after that in the first `Tick` whose `t` is at least `everySeconds` after the beginning of the one before.
- A man whose `read` throws is left out like one who is gone.
- If a finished count was not taken before the next one ended, `Take` gives the newer.

`BattleFrame` gets `public Dictionary<string, int> ToCome;` and `public BattleCountRow Count;`. `Json.Line` writes both as above; `Count` is left out when null.

`BattleRecorder.cs` fills them from the game's own numbers. That part needs a battle, so no test covers it and a reader checks it. A weapon's kind is the game's own sorting of it (`ItemObject.ItemType`).

## In the replay tool (`scripts/battle-replay.py`)

```python
def counts_noted(header): ...                    # True when this recording notes these numbers (version 4 or later)
def count_at(frames, n): ...                     # the latest frame's "count" up to and including the frame whose n is given; None when there is none yet
def to_come_at(frames, n): ...                   # {"attacker": n, "defender": n} of the frame whose n is given; -1 where not known; None in a recording without them
```

- `frames` is as `load()` returns them.
- **Thinning:** `thin(frames, every)` puts into each kept frame that has no `count` of its own the latest one from the frames left out since the kept frame before it. So `count_at` gives the same for a kept frame before and after thinning.
- **On the page:** an element with the id `counts` shows them for the moment shown, with the time the count began. Not known is shown as "not known". For a recording without these numbers it holds the sentence "This recording doesn't count men still to come, arrows and shields."

## Asked by the tester, Dec 25

1. The battle's end: a last frame is written also when only a count is left over, with empty `teams` and `f`, `to_come` -1 on both sides, and the `count`. The replay passes over it as over one of losses only, and thinning still keeps the last real snapshot.
2. The class follows this contract; the recorder hands it an empty list until both sides have men. With an empty field when a later count is due, the count begins and ends at once: known, with an empty `f`.
3. A count makes its own copy of the men when it begins.
4. When `read` threw for every man, the count is not known; when only for some, it stays known. When `men()` throws, it is not known either, no error leaves `Tick`, and the next count is due after the usual time.
5. A finished count ends in the very `Tick` that counts its last man, a dropped one in the `Tick` that finds the next one due, or at `End`. The new one begins in that same `Tick` and counts at least one man there.
6. The page: each formation of the latest count by its id, its numbers after it, all eight steps with their zeros, times in battle seconds. Before the first count, and after a dropped one, "not known" with the time that count began and no older numbers. A formation on the field without a row gets "not known" or nothing, never zeros.
7. Older checks that want version 3 exactly become "3 or later".
8. A new `BattleFrame` starts with -1 for both sides. In the replay a side missing from `to_come` is -1; None only when the frame has no `to_come` at all.
9. recorder.count-every and recorder.count-time are constants beside the code, not in settings.txt.
