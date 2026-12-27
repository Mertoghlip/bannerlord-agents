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
    public double? Width;            // of the place (m)
    public string Gate;              // the first gate still shut, counted from outside; null when none is
    public string Machine;           // the tower or ram of this side that still works; null when there is none, or when it has done its work
    public bool Arrived;             // a tower or ram of this side that isn't destroyed has arrived; stays true when its work is done
    public string Ladder;            // a ladder of this side that isn't destroyed; null when there is none
    public double[] Foot;            // that ladder's foot, less than 20 m from it so that it is raised, in the army's own metres; null without one
    public int Defenders, Stormers;  // men of either army at this side's place; -1 when not known
    public int StormersIn;           // of these stormers, those on the place itself or inside; -1 when not known: then all of them count as there
    public bool Lost { get; }        // Open, Stormers >= Held and Defenders < Held
    internal const int Held = 15;
}
```

`Defenders` and `Stormers` are counted by our code at each look: men within `Near` (15 m) of the place and at most `High` (3 m) above or below it. Stormers outside a gate that is still shut don't count at a place behind it. The game's own counts are up to five seconds old and take in men at the wall's foot and in the yard below. In the constants of `BattleCastleSide`: `Near`, `High`, `Held`.

`StormersIn` (0.41.0): a stormer is still outside when he stands more than `Before` (3 m) in front of the place, on the side of the field, and not on the castle's own ground as the game's walking map has it. All others at the place are in.

`Open` on the gate's side: a breach, or neither gate still shut. (The game asks only gates that name their side, and on some maps the inner one names none.)

`Threatened`: open, or a ladder of that side is in use or stands, or its tower or ram has come close to the wall (as the game tells its own defenders). A ladder on the ground and a tower far off are no threat yet. `BattleMoment.Works`: `Dictionary<string, bool>`, for each machine, gate and engine by its name whether it still works; null in the field.

## 2. What expressions can ask

In written orders and in `tell`. `side` is a side's name; in an expression the words `left`, `middle`, `right` and `gate` stand for themselves.

| Function | What |
|---|---|
| `open(side)`, `breach(side)`, `threatened(side)`, `lost(side)` | true or false |
| `wall(side)`, `behind(side)` | the place where it is held, and the one behind it: something for `at` |
| `foot(side)` | the foot of its ladder, near enough for it to be raised: something for `at` |
| `gate(side)`, `machine(side)`, `ladder(side)` | a thing's name, for `thing`; none when there is none |
| `arrived(side)` | its tower or ram has arrived, also when its work is done |
| `defenders_at(side)`, `stormers_at(side)` | numbers |
| `stormers_in(side)` | how many of these stormers stand on the place itself or inside; when that isn't known, all of them (0.41.0) |
| `room(side)` | the place's width in metres |
| `fit(side)` | the word `fit` when the place has a width, else none: for `width` |
| `inside(f)` | whether formation `f` is inside the castle, its walls included |
| `works(thing)` | whether that machine, gate or engine still works; false too when its work is done. Only in `tell`, where its name stands in quotation marks |

| Name | What |
|---|---|
| `side` | the order's side, `gate` already turned into the side it is on; only in written orders |
| `there` | how many men of this formation stand at the place it was sent to, on the place's own height; only in written orders. `BattleFormation.There`; none when not known |
| `lost_side` | the side that is lost, the first by left, middle, right; none when none is |

**Not known** is none, and a comparison with none is never true:
- `open`, `breach`, `threatened`, `lost` and `arrived` are always true or false: false for a side the castle lacks, for a word that is no side, and in the field.
- `defenders_at`, `stormers_at` and `stormers_in` are none for such a side, and when the game has no count. `wall`, `behind`, `foot`, `room`, `fit`, `gate`, `machine` and `ladder` are none when there is no such place or thing. "Behind the wall" is only a place when the map has one of its own there.
- `inside(f)` is none for a formation that is gone, and in the field. `works(thing)` is none for a name this castle doesn't know; of something destroyed or out of use it is false.
- `lost_side` is none while no side is lost.

A written order's `needs` may hold `side` as well.

```csharp
/// The functions and names above, for BattleWritten (what is allowed) and for the scopes of BattleRunner and BattleWatch (what they give). No game types.
internal static class BattleSiegeSides
{
    internal static readonly Dictionary<string, int> Functions;      // name, number of values
    internal static readonly HashSet<string> Words;                  // left, middle, right, gate, lost_side
    internal static readonly HashSet<string> OrderWords;             // side, there: only in written orders
    internal static bool Get(string name, BattleMoment now, BattleOrder order, BattleFormation me, out object value);   // false: not one of these; order and me null in "tell"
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
    /// Why one of the five can't start here; null when it can, and for every other order.
    /// storms: whether the army that gets the order storms; null: not known, and not asked.
    internal static string No(BattleOrder o, BattleMoment now, bool? storms = null);
    /// Whether these words, with which one of the five ended, say that no way is left.
    internal static bool NoWay(string ended);
    /// Whether they say that a storm was won or a side taken back: not of one that ended because nobody was there, and not of the waiting.
    internal static bool Won(string ended);
}
```

`Instead` gives an order with `Do` `rules`, the name, `Side`, and everything else as it was (`Then`, shape, width, facing, shooting, `Why`); the steps set shape, width and facing themselves where they need them, and there theirs count; `Said` stays that of the first one (`BattleOrder.Called`: when it is set, it is the order's words). `BattleWritten.Ours` finds these names too. The agent of the enemy may use them by name; its own `storm` stays the game's ready way.

| Written order | Needs | Settings | Ends |
|---|---|---|---|
| storm by a side | `side` | `few` (5): so many of theirs at the place count as nobody | when the place is won, or no way in is left |
| hold a side | `side` | `quiet` (30 s) | never |
| take a side back | `side` | `gather` (20 s), `few` (5): so many stormers still outside count as nobody | when it is clear |
| wait for a way in | `at`, `side` | `up` (0): so many stormers must be up there first | when that is so, or no way in is left |
| go where a side is lost | `at`; `side` if it shall wait for that one alone | `gather` (20 s), `quiet` (30 s), `few` (5) | never |

Clear, for a garrison (0.41.0): `stormers_in(side) == 0` and `stormers_at(side) <= few`. Taking back still starts as soon as one stormer is there.

After an order that ended, `then` goes on as always, except when no way is left: then its next order isn't given, and the line says so. So "up the left, then open the gate" is `storm` with `then` `work`, and "wait until the breach is ours, then in" is `wait for a way in` with `then` `storm`.

### What comes out

1. **Storm, which way:** an open side counts first, always; then a working machine; then a ladder; then the gate. With a machine: `work` with that machine. At a ladder: `go` to `foot(side)`. At a gate that is shut: `strike` with `gate(side)`. In: `go` to `wall(side)`, and `charge` once stormers have reached the place and more than `few` of theirs hold it. A charge goes on until the place has been clear for three seconds, so that nobody runs to and fro between charge and ranks. Only a storm charges: defenders who take a side back go to its place in ranks, because a charge isn't given while few of theirs are inside.
2. A side that shuts again before they are in: they go back to the way that is left.
3. **Won** needs two things for at least five seconds: at most `few` defenders at the place, and men of this formation standing there (five, or all it has when it has fewer). The side needn't be open any more. Without a count it is never won. A place that was empty from the start isn't won before they stand in it.
4. How it ends: won, its last step has sent them to the place, and the caller lets them hold that place, also those who aren't up yet. The same holds wherever an order ends or is broken off (stop, an error, `work` at a gate given from there): when at least five of its men, or all, already stand at the castle's place its step sent it to, the formation stays with that place, and else it stands where it is. No way left: they hold their ground where they are. The words begin with `no way` then, and only then.
5. **Hold:** without a place of its own behind the wall they stand at the wall's place itself from the start. `quiet` counts from the first look at which the side is neither open nor threatened and no stormer is at its place, and begins anew after each threat. From an open breach they never step back.
6. **Take back:** no stormer there when it starts: it ends at once and nobody marches. They go at it when they have arrived behind it or `gather` is over, whichever comes first, and without a place behind it at once: `go` to `wall(side)` in ranks, never a charge, and with `help` from when men of theirs stand there (five, or all). It ends when that is so and the side has been clear for five seconds. When the stormers leave before any of ours is up, it isn't ours yet, and they go on up.
7. **Reserve:** with `side` it goes only when that side is lost, without one at the first that is. A side the castle lacks refuses the order. It goes at a lost side as in point 6. On its way to one it finishes that one, also when a second is lost meanwhile. It goes back to `at` when the side has been clear for five seconds and at least `Held` others hold the place, or when nothing has threatened the side for `quiet` seconds; both also while it is still on its way there. Others: the defenders counted there less all the men of the reserve, so that those of its own who found no room are never taken for others.
8. **Waiting** ends with `no way` when the side has nothing left by which men could get in.
9. A side the castle lacks refuses the order at the start, with the side's name. In a field battle all five are refused. `storm by a side` and `wait for a way in` are for those who storm, the other three for those who hold the castle.

10. A step's order that the game refuses, ends or breaks off while its reason still holds is given again after a few seconds: `work` until the machine has arrived, `strike`, and a `go` that is `done` although nobody stands at its place (`there` is 0 or not known). A `go` that has arrived isn't given again. Only gathering behind a side goes on to the next step instead, and the reserve isn't sent to a side again that it may leave already.

In the steps an order may have `"help": true`: while it stands, the formation's men also push ladders off, throw stones and shut an open gate of the side they are at. `BattleOrder.Help`, only from written orders of ours: `BattleWritten.Read(json, out faults, ours)` takes `help` only when `ours` is true.

## 4. Men and machines

| What happens | Men at a ram, tower or engine | Men at ladders to push, stones, gates | The machine's own calling |
|---|---|---|---|
| my hand takes the formation back, it is wiped out, or something else changes its order | stay | back into their ranks | on again, if it was stopped by `alone` for this formation |
| its order ends or another comes | stay while the new order is for the same machine, else as the game does it | back into their ranks | on again after `alone`, unless the new order is for the same machine |
| stop, an error, the battle decided | stay | back into their ranks | on again for every machine |

- `work` with `alone` stops the machine's calling and sends the given formation. Men of formations that aren't given stay where they are. It is bound to that formation: when its order ends in any way, the machine calls again.
- `leave` is an order about the machine: it calls off the men of given formations, and the machine calls nobody until a `work` names it again, I send any formation to it by hand, or until stop, an error or the end of the battle. What becomes of the formation doesn't matter: not its next order, not its `then`, not an order of mine that has nothing to do with the machine.
- `work` at a gate from inside needs one man of the formation inside, not the formation. `work` at a ladder of my own ends when it stands.
- An engine or machine that men I don't command are working takes no `engines`, no `alone` and no `leave`: refused with the reason. In another lord's army it takes them only while men of mine work it. An engine that others' men take over later chooses for itself again, and I am told.
- Engine orders (`engines` in an answer) go through as for the enemy's agent. An engine a man of mine works himself (me) isn't aimed by code. Its order ends with `free`, with stop, with an error and when the battle is decided.
- Where this section says "an error": machines call again and `leave` ends for all only when all orders end (`battle-lieutenant.our-error-all`); else only for the failed order's own machine (`battle-lieutenant.our-error`).

## 5. Whose change it was

A formation whose order becomes a charge without our doing stays the lieutenant's when, since the last look, the machine it went along with has arrived, or the gate it struck has fallen. The step's order is then given anew if the step still stands. Any other change by the game or a mod is as in the field.

## 6. What is told

New kinds beside `refused`, `broken`, `asked` and `stopped`:

| Kind | When | Words |
|---|---|---|
| `arrived` | `BattleFormation.Arrived` has become true (contract battle-first-battle, 3: the same for both agents) | `infantry: at the left wall, 80 of 100 men, 14 fell on the way.` |
| `arrived` | a storm is won, or a side taken back (`Won`) | `infantry holds the left wall: 30 of 80 men, 4 fell on the way.` |
| `partly` | `BattleFormation.NoMore`: they haven't arrived, but at least five stand there and for ten seconds nobody more has come (the same for both agents) | `infantry: only 34 of 100 men got to the left wall, nobody more comes, 14 fell on the way.` |
| `stuck` | (`NoWay` only for a storm and for taking back) fewer than `BattleGathering.Fewest` stand there, they get no nearer for `Stuck` seconds and fight nobody; or no way leads there any more (`NoWay`) | `infantry can't get to the left wall: the ladder is destroyed. 74 men, 22 fell.` |

- After `stuck`, for whichever reason, kind `after all`, once (0.41.0, `battle-my-sieges.after-all`), until the formation is ordered anew: when they have arrived, or when at least five stand there and for ten seconds nobody more has come: `infantry: 34 of 100 men got to the left wall after all, 22 fell on the way.`; along a line `archers 3: 34 of 82 places along the left wall are taken after all, ...`. For a storm and for taking back what counts is who stands at the side's place, whatever step they are on (`up`), and that they have won is told besides: `infantry holds the left wall: ...`, with `after all` when the line before hadn't come. After `stuck` a reason why no way is left is told only when `after all` had been. When no way is left the order is over, and still those who stand at the side's place are counted: some may have been up when the ladder broke. It counts only for the place of which `stuck` was told: men who hold a side and stand behind it again haven't got to the wall. When it was told of the place behind the wall, the wall itself is watched afresh, and of the place behind it isn't told again. Once for an order, also when a second `stuck` follows. A march with a next order that ends as arrived before that says it at that moment, with as many as stand there (`Reached`). `after all` and `stuck` too name a formation beside the place that has gone on since, and `after all` that there is no ground for more.
- The number counted (`There`) is always told. `100 men` stands there only when all hundred do. When they have arrived and the place has ground for fewer than the formation has: `20 of 168 men, there is no ground for more`.
- Nobody lost on the way: `nobody fell on the way`. Not known: that part is left out. "On the way" counts from when the order was given.
- Every place an order can name is told (0.41.0): `infantry: at the place it was sent to, 80 of 100 men, ...` for metres, `infantry: at its place 10 m behind archers 2, ...` for one beside a formation. That place lies where it lay when the order was given; when the other formation is more than `GoneOn` (10 m) from where it stood then: `...; archers 2 has gone on since.`, and when it has no men left: `...; archers 2 is gone since.` In a written order metres of another step are another place. A step that leads nowhere in between (a sortie, shooting) makes the same step no new one: what has been told of it isn't told again, and in between nobody counts as stuck (`Rests`). When the same step leads to another spot (more than `Nearer` away: metres worked out anew, or beside a formation that stands elsewhere now), it is measured by that one, and only its arrival counts as told. A place beside the formation itself is told as metres are.
- My guards and a formation given back are watched after their one order until they have got there, somebody orders them anew, or they are gone.
- The place told is the one of the step the men are on when it is told. Each once for an order, only in a siege, only for orders the lieutenant gave. The place of a storm and of taking back is the side's own; of holding, waiting and the reserve it is that of their first `go`, and the reserve is told of anew for each side it goes to. When the end of an order is told so, the line about its end isn't told besides. After `partly`, `arrived` can still come; after `arrived` nothing more, after `stuck` only `after all` and, for a storm, that it is won. An order given again by a written order's `again`, or a step that goes to the same place, isn't a new one.

```csharp
/// No game types.
internal sealed class BattleArrivals
{
    internal const double Stuck = 40, Nearer = 3, GoneOn = 10;
    internal void Sent(string formation, string key, string place, double[] at, BattleMoment now, string beside = null);   // the same key again is no new order; beside: the formation by which the place was given
    internal void Rests(string formation);                                                            // a written order's step leads nowhere for a while
    internal MyTold Reached(string formation, BattleMoment now);                                      // a march ended as arrived: `after all`, when stuck was told; else null
    internal void Over(string formation); internal void Clear();                                      // nothing more is told of it
    internal MyTold NoWay(string formation, string why, BattleMoment now);                            // null when arrived or stuck was told already; Won also when There isn't known
    internal MyTold Won(string formation, BattleMoment now);                                          // the same
    /// busy: at a ram or a gate they strike, so standing still isn't being stuck. waits: a storm, which has arrived only when it is won (Won).
    internal List<MyTold> Look(BattleMoment now, Func<string, bool> busy = null, Func<string, bool> waits = null, Func<string, BattleFormation> row = null, Func<string, int?> up = null);   // row: for a formation ordered once; up: a storm's men at the side's place
    internal static string Called(BattleSpot at);                                                     // what a place is called in these lines
}
```

A machine or gate I have just clicked on myself is left as my click made it, whatever our orders had there before.

## 7. Settings (battle.txt)

| Line | Values | From the start |
|---|---|---|
| `battle_lieutenant_sieges` | `off`, `marks`, `talk`, `orders` | `orders` |

`BattleOptions.LevelIn(kind)` for a siege of either kind gives the lower of `battle_lieutenant` and this one. In the lords' hall it orders nothing.

## 8. Before the siege

While I place my men (`fight` false), the parts of an answer that place are carried out at once, as in the field. Two things are a siege's own.

**Formations:** `at` may be a castle's named place, a post or a spot, when it lies inside my zone. Bare metres mean the ground.

**Engines:** the places the game offers for them stand among the ground's `things`, while engines can be placed: `{"name": "engine place 2", "kind": "engine place", "side": "left", "state": "siege tower", "says": "takes siege tower (0 left)", "x": .., "y": .., "z": ..}`. `state`: what stands there, `empty`, or `empty: ladders are used on this side`. `side` only for a ram or a tower.

In an answer, `place` may also hold `{"machine": "<engine>", "at": "engine place 2"}`. Engines: `ram`, `siege tower`, `ballista`, `fire ballista`, `catapult`, `fire catapult`, `trebuchet`, and `none`, which takes away what stands there. What stood there before goes back to those left.

`BattlePlacing.Machine`: the engine; `Formation` is null then. An entry with both is a fault. For the enemy's agent an entry with `machine` is refused.

```csharp
/// Game types: only on my side, only from OnMissionTick, while I place my men.
internal sealed class BattleMachinePlaces
{
    internal BattleMachinePlaces(Mission mission);
    internal bool Open { get; }                             // the placing is going on, and I lead the army
    internal List<BattleThing> Things();                    // empty when it isn't open
    internal string Put(string machine, string place);      // null: done; "": it is so already; else why not
}
```

Refused, with the reason in words: no such place; an engine that doesn't fit there (with what does); none of it left (with where they stand); the siege has begun, or I fight in another lord's army.

## 9. What an order has no use for (0.41.0)

Entry `battle-lieutenant.nothing-dropped`, in the field and in sieges. The rest of the order is carried out.

- What can't be read or is no part of an order is a fault of the answer (`BattleAnswers.Read(json, mine: true)`, `Faults`), told as `not understood: ...`: `infantry: an order has no part called "speed"`; `infantry: its "side" can't be read and is left out`; `infantry: "along" means nothing for "go" and is left out`, the same for `edge` with anything but `shape` and for `settings` with anything but `rules`. In a next order: `infantry, the order after it: ...`. Not for the enemy's agent.
- What can be read and has no use is told when the order is given, kind `refused`: `infantry: "side" (left) means nothing for "go", and is left out`, `infantry: "shape" (wedge), "width" (20 m) mean nothing for "storm", and are left out`. For a written order that is whatever neither its `needs` nor any of its expressions asks for (`at`, `target`, `whom`, `side`); for the five siege orders `shape` and `width`, too, because their steps set them.

```csharp
/// No game types.
internal static class BattleUnused
{
    internal static void Unread(JObject row, BattleOrder o, List<string> faults);
    internal static string Words(BattleOrder o, Func<string, BattleWritten> written);   // null: everything in it has its use
}
```
