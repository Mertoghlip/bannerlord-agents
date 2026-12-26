# Contract: battle-my-sieges (my lieutenant in sieges)

Names and shapes only. What must happen is in the entries of `battle-my-sieges`; what holds in every battle is in `battle-lieutenant` and its contract. The order language stays the one of `battle-talk`: what is new here is how `storm`, `hold side` and `take back` are carried out on my side, and what written orders and `tell` can ask about a castle.

## 1. The sides

The sides are `left`, `middle` and `right`, as the stormers see them. `gate` is understood too and means the side the outer gate is on, whichever that is.

`BattleMoment.Sides`: a list, read anew at each look; null in a field battle. A side the castle lacks isn't in it.

```csharp
/// One way into the castle, as it is at this moment. No game types.
internal sealed class BattleCastleSide
{
    public string Name;              // "left", "middle", "right"
    public bool HasGate, Breach, Open, Threatened;
    public string Place, Behind;     // the names of where it is held and of where men wait behind it; null when there is none
    public string Gate;              // the first gate still shut, counted from outside; null when none is
    public string Machine;           // the tower or ram of this side that still works; null when there is none, or when it has done its work
    public bool Arrived;             // that machine stands at the wall or gate
    public string Ladder;            // a ladder of this side that isn't destroyed; null when there is none
    public double[] Foot;            // where men wait for that ladder, in the army's own metres; null without one
    public int Defenders, Stormers;  // as the game counts them at this side's place
    public bool Lost { get; }        // Open, Stormers >= Held and Defenders < Held
    internal const int Held = 15;
}
```

`Threatened`: a breach, or a machine or ladder of that side that still works. `BattleMoment.Works`: `Dictionary<string, bool>`, for each machine, gate and engine by its name whether it still works; null in the field.

## 2. What expressions can ask

In written orders and in `tell`. `side` is a side's name; in an expression the words `left`, `middle`, `right` and `gate` stand for themselves.

| Function | What |
|---|---|
| `open(side)`, `breach(side)`, `threatened(side)`, `lost(side)` | true or false |
| `wall(side)`, `behind(side)` | the place where it is held, and the one behind it: something for `at` |
| `foot(side)` | where men wait for its ladder: something for `at` |
| `gate(side)`, `machine(side)`, `ladder(side)` | a thing's name, for `thing`; none when there is none |
| `arrived(side)` | its machine stands at the wall or gate |
| `defenders_at(side)`, `stormers_at(side)` | numbers |
| `inside(f)` | whether formation `f` is inside the castle, its walls included |
| `works(thing)` | whether that machine, gate or engine still works; in `tell` its name stands in quotation marks |

| Name | What |
|---|---|
| `side` | the order's side, `gate` already turned into the side it is on; only in written orders |
| `lost_side` | the side that is lost, the first by left, middle, right; none when none is |

**Not known** is none, and a comparison with none is never true:
- `open`, `breach`, `threatened`, `lost` and `arrived` are always true or false: false for a side the castle lacks, for a word that is no side, and in the field.
- `defenders_at` and `stormers_at` are none for such a side, and when the game has no count. `wall`, `behind`, `foot`, `gate`, `machine` and `ladder` are none when there is no such place or thing. "Behind the wall" is only a place when the map has one of its own there.
- `inside(f)` is none for a formation that is gone, and in the field. `works(thing)` is none for a name this castle doesn't know; of something destroyed or out of use it is false.
- `lost_side` is none while no side is lost.

A written order's `needs` may hold `side` as well.

```csharp
/// The functions and names above, for BattleWritten (what is allowed) and for the scopes of BattleRunner and BattleWatch (what they give). No game types.
internal static class BattleSiegeSides
{
    internal static readonly Dictionary<string, int> Functions;      // name, number of values
    internal static readonly HashSet<string> Words;                  // left, middle, right, gate, lost_side
    internal static bool Get(string name, BattleMoment now, out object value);               // false: not one of these
    internal static bool Call(string fn, object[] a, BattleMoment now, out object value);    // the same
    internal static BattleCastleSide By(BattleMoment now, string side);                       // "gate" too; null when there is none
}
```

## 3. The orders

```csharp
internal static class BattleSiegeOrders
{
    /// "storm by a side", "hold a side", "take a side back", "wait for a way in", "go where a side is lost"; null for none.
    internal static BattleWritten Ours(string name);
    internal static IEnumerable<string> Names { get; }
    /// The written order that carries out storm, hold side or take back on my side; null for any other order.
    internal static BattleOrder Instead(BattleOrder o);
}
```

`Instead` gives an order with `Do` `rules`, the name, `Side`, and everything else as it was (`Then`, shape, width, facing, shooting, `Why`); `Said` stays that of the first one. `BattleWritten.Ours` finds these names too. The agent of the enemy may use them by name; its own `storm` stays the game's ready way.

| Written order | Needs | Settings | Ends |
|---|---|---|---|
| storm by a side | `side` | `few` (5): so many of theirs at the place count as nobody | when the place is won, or no way in is left |
| hold a side | `side` | `quiet` (30 s): so long without a threat before they step back again | never |
| take a side back | `side` | `gather` (20 s at most behind it) | when no stormer is left there |
| wait for a way in | `at`, `side` | `men` (0): so many of mine must be up there first | when that is so |
| go where a side is lost | `at` | `gather` | never: when the side is held again they return to `at` |

After an order that ended, `then` goes on as always. So "up the left, then open the gate" is `storm` with `then` `work`, and "wait until the breach is ours, then in" is `wait for a way in` with `then` `storm`.

In the steps an order may have `"help": true`: while it stands, the formation's men also push ladders off, throw stones and shut an open gate of the side they are at. `BattleOrder.Help`, only from written orders of ours.

## 4. Men and machines

| What happens | Men at a ram, tower or engine | Men at ladders to push, stones, gates | The machine's own calling |
|---|---|---|---|
| my hand takes the formation back | stay | back into their ranks | on again, if it was stopped for this formation |
| its order ends or another comes | stay while the new order is for the same machine, else as the game does it | back into their ranks | on again |
| stop, an error, the battle decided | stay | back into their ranks | on again for every machine |

- `work` with `alone` stops the machine's calling and sends the given formation. Men of formations that aren't given stay where they are, and the line about the order says so.
- `leave` calls off only men of given formations.
- Engine orders (`engines` in an answer) go through as for the enemy's agent. An engine a man of mine works himself (me) isn't aimed by code. Its order ends with `free`, with stop, with an error and when the battle is decided.

## 5. Whose change it was

A formation whose order becomes a charge without our doing stays the lieutenant's when, since the last look, the machine it went along with has arrived, or the gate it struck has fallen. The step's order is then given anew if the step still stands. Any other change by the game or a mod is as in the field.

## 6. What is told

New kinds beside `refused`, `broken`, `asked` and `stopped`:

| Kind | When | Words |
|---|---|---|
| `arrived` | an order that sent men to a place, or a storm, has brought them there | `First is on the left wall: 82 men, 14 fell on the way.` |
| `stuck` | they get no nearer for `stuck` seconds and fight nobody, or no way leads there any more | `First can't get to the left wall: the ladder is destroyed. 74 men, 22 fell.` |

Once for each order, only in a siege, only for orders the lieutenant gave. An order given again by a written order's `again`, or a step that goes to the same place, isn't a new one. "On the way" counts from when the order was given.

Whether men have arrived is counted by men and not by the formation's block, which is drawn out long where men find no ground: the formation carries how many of its men stand at the ordered place and how many of them at its height. When the place holds fewer men than the formation has, the line says how many found room: `First is on the left wall: 20 of 168 men, there is no room for more.`

## 7. Settings (battle.txt)

| Line | Values | From the start |
|---|---|---|
| `battle_lieutenant_sieges` | `off`, `marks`, `talk`, `orders` | `orders` |

`BattleOptions.LevelIn(kind)` for a siege of either kind gives the lower of `battle_lieutenant` and this one. In the lords' hall it orders nothing.
