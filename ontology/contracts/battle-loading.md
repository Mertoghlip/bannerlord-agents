# Contract: battle-loading (the wait, who leads, and the files between the two programs)

What the builders and the tester agree on: names and shapes only. What must happen is in the entries. All of it is in `src/BannerlordAgents/Battle/`, namespace `BannerlordAgents.Battle`, without game types.

```csharp
/// Who leads the enemy's army, and whether the loading picture still waits. Nothing here throws.
internal sealed class BattleLead
{
    internal BattleLead(double longestWait, double mostInAll, double forMen, int errorsMost, int lostMost = 2);
    internal bool Leads { get; }          // the agent leads; false in the beginning
    internal bool Out { get; }            // it is out for the rest of this battle
    internal bool Decided { get; }
    internal string Why { get; }          // why the army went back last
    internal string WaitOver { get; }     // why the loading stopped waiting; null while it still may
    internal bool Takes { get; }          // may an answer that comes now be carried out?
    internal void Carried();              // at least one order, place or move of men of an answer was carried out
    // each gives true when the army has to be handed back now
    internal bool Silent(); internal bool RoomGone(); internal bool Error(string what); internal bool MyKey(); internal bool Decide(bool fullRetreat = false);   // fullRetreat: contract battle-retreat, section 3
    internal bool Lost(string why);       // an answer never came, or nothing in it could be read; true at the lostMost-th in a row, if the agent led
    internal void Heard();                // an answer that could be read came, also one that orders nothing: the count of lost ones begins anew
    internal bool Back(string why, bool forGood);
    /// Seconds by the clock on the wall. menThere: both armies stand on the field; waited: since then (before that: since the picture first asked); inAll: since the battle opened;
    /// ready: the plan is there and the men are set down. Once it has said no it says no for the rest of the battle.
    internal bool KeepLoading(bool menThere, double waited, double inAll, bool ready, bool roomGone, bool endedByMe);
}

/// The files between the game and the battle room. Nothing here throws.
internal sealed class BattlePost
{
    internal BattlePost(string folder, double roomFresh);
    internal bool RoomAlive(DateTime utcNow);                             // room.json was written within the last roomFresh seconds (by the file's own time)
    internal static string Name(string what, int n);                      // "wake", 2 -> "wake-002.json"
    internal bool Write(string battle, string name, string text);         // whole or not at all; false when it can't be written now
    internal BattleReply Answer(string battle, int n, DateTime utcNow);   // null while there is none, and after it was given out once
}
internal sealed class BattleReply { public int N; public bool Ok; public string Why; public double Seconds; public BattleAnswer Answer; }   // Answer: null unless Ok
```

- An error, my key and the end of the battle hand back also what the agent doesn't lead yet (men set down, a formation half made); `true` only says that it led.
- An error also ends the loading's wait for good.
- Lost answers: one changes nothing. At the `lostMost`-th in a row the army goes back, and at every further one if the agent leads again by then; its next answer that is carried out makes it lead again.
- Errors: the army goes back at each one. After the `errorsMost`-th the agent is out for the battle. My key puts it out at once. After the others its next answer that is carried out makes it lead again.
- An answer's file that can't be read is tried again; after 3 seconds it counts as an answer that can't be read (`Ok` false, `Why` says so).
- `Ok` true with an `answer` that is no object: `Answer` holds a fault and nothing to do, as `BattleAnswers.Read` gives it.

```csharp
internal enum BattleKind { Field, Storm, Ambush, Hideout, Sea, LordsHall }

/// The settings of a battle (battle.txt). Read never throws; what it doesn't understand is named in Problem and leaves its default.
internal sealed class BattleOptions
{
    public bool Agent, Wait, Place, Orders, Form, Sieges, Engines, WaitUnplaced, AnyEnemy, Trial;
    public double WaitSeconds, LeastGap, QuietMost, Silence, LostShare, RoomFresh;
    public string Room;
    internal string Problem;
    internal static BattleOptions Read(IEnumerable<string> lines);
    internal string Written();                          // the whole file with every setting, which Read reads back as it is
    internal string StaysOut(BattleKind kind);          // why the agent, and the trial too, stays out of a battle of this kind; null when it may join
}
```

- At first everything is as the table in docs/BATTLE-AGENT.md says: `Agent`, `Trial`, `Sieges`, `WaitUnplaced` and `AnyEnemy` off, the rest on.
- `StaysOut`: switched off means out of everything. A field battle, also at a village or a siege camp and a sally from a gate: it may join. A storm, whoever storms: only with `Sieges`. An ambush out of a besieged place, a hideout, a battle at sea, the lords' hall: never.

## Where nobody is set down (ticket B31; battle-placing.none-told, order-first, unused-told, as-i-can)

`BattleWake.SetsDown` (`bool?`, JSON `sets_down`): `false` in the wake of the kind `field` when no place can be carried out: I place nobody in this battle (the game's placing phase is over as the armies stand there), or nothing waits for the answer, or `battle_place` is off. Else it is left out, and every text is as it was.

With `sets_down` false:
- `why`: `the field is loaded and both armies stand on it; nobody is set down in this battle, and the fight begins once you have answered`. Where nothing waits for the answer: `... and nothing waits for your answer`.
- Neither the words nor the picture have the zone.
- At the message's end, in place of `Asked: the plan. ...`: `Asked: the plan. Nobody is set down in this battle: your men begin from where they stand now, and "place" can't be used. "men" and "orders" are carried out when the fight begins. Answer with one JSON object and nothing outside it, "wake": 2.`

Each place in an answer that sets nobody down is named with the next message, one line each:
- with an order for the same formation in that answer: `archers: not set down at [42, -300], <why>; its order counts`
- without one: `archers: not set down at [42, -300], <why>; it marches there instead`
- with `battle_place` off: `archers: not set down at [42, -300], placing is switched off`. It doesn't march there either. This takes the place of `placing is switched off: your places were left out`.
- where the game's own AI leads because the attacker stood idle, and this answer neither attacks nor retreats: `archers: not set down at [42, -300], nothing of that answer was carried out`, whatever else would have become of it

`<why>`: `nobody is set down in this battle`, or, where men could have been set down and the answer came too late, `the fight had begun`. The place stands in whole metres, a name as the answer had it.

## In the game (a reader checks it)

- The program missing, or not there within a minute though it was started: nothing waits, and the game's AI leads. The program that was there and gives no sign of life any more: the loading stops waiting; in a fight the army goes back at once. It is started again, and is then woken with the whole picture.
- In a fight nobody is woken while the program is gone.
- `StaysOut` is asked twice: as the battle opens, by what the campaign knows, before anything is started; and again once the armies stand there, by what the battle itself says, before anything of the castle's part runs.
