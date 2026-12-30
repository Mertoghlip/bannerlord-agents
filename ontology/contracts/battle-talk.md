# Contract: battle-talk (and what passes between the game and the battle room)

What the builders and the tester agree on: names and shapes only. What must happen is in the entries. **Since 0.39.0 the contract battle-first-battle changes and adds to this one;** where the two differ, that one counts: a castle's sides, places behind a wall, new fields of a formation and a moment, no numbers for clear shots, when losses wake the agent, metres inside a castle. **Since 0.45.0 the contract battle-word adds to it** (`plan_folder` in place of `plan_file`, `word` and `word_passed` in a wake, `against_word` in an answer), **and battle-report** (`report.json`).

Two programs work together. The **module** (`src/BannerlordAgents/Battle/`, in the game) sees the field and gives orders. The **battle room** (`src/BannerlordAgents.BattleRoom/`, a program beside the game) writes the agent's messages, draws the pictures and asks the model. They pass files in one folder.

## The folder

`%LOCALAPPDATA%\BannerlordAgents\battle\`

| File | Written by | What |
|---|---|---|
| `room.json` | battle room, every second | `{"at": "<wall clock, ISO>", "version": "...", "busy": false}`: it is alive |
| `<battle>\wake-001.json` ... | module | one wake; numbers count up from 1 in a battle |
| `<battle>\answer-001.json` ... | battle room | the answer to the wake of that number. When none comes: `{"n": 4, "ok": false, "why": "...", "last": true}`; `last` only when no further answer comes in this battle either |
| `<battle>\look-<id>.json` | battle room | a question for the field as it is now, asked while the agent writes its answer: `{"id": "a1", "what": "field"}` or `{"id": "a1", "what": "formation", "name": "infantry"}`; for spots `"what": "spots"` (contract battle-spots) |
| `<battle>\look-<id>.out.json` | module | the answer to it: `{"id": "a1", "moment": {...}, "men": [[x, y, facing, mounted], ...]}`; `men` only for one of the agent's own formations: the map's metres, facing in radians counter-clockwise from the map's x, mounted 0 or 1 |
| `<battle>\over.json` | module | the battle is over: `{"t": ..., "result": "...", "recording": "<path or null>", "retreat": "<what became of the retreat of its whole army, or null>", "moment": {...}}` |
| `memory\...` | battle room | its folder with orders and notes (contract battle-after) |
| `log.txt` | both, own lines | what happened, for reading by hand |

`<battle>` is `yyyyMMdd-HHmmss` of the battle's opening. Every file is written whole under another name and then renamed, so that nobody reads half of one.

## Places and directions

The module turns the map's coordinates into the army's own before anything is written, and back when an order comes in.
- `[ahead, beside]` in metres. `[0, 0]` is the middle of its army as the game first set it down (its ordinary formations, by their men); ahead leads from there to the middle of mine; beside is positive to the right. The frame is fixed for the battle.
- In a siege, ahead leads from the stormers to the castle, for either side, and `[0, 0]` is the middle of the stormers.
- A facing is `[ahead, beside]` too, as a direction, or one of the words `"enemy"`, `"ahead"`, `"back"`.

`frame` in a wake says how to get back to the map: `{"x": .., "y": .., "ax": .., "ay": ..}`: origin and the unit vector of ahead. Beside is `(ay, -ax)`.

## A wake

```json
{"n": 2, "battle": "20261225-091500", "kind": "field", "t": 0.0, "asks": "plan",
 "why": ["the field is loaded and both armies stand on it"],
 "about": {"kind": "field battle", "siege": false, "side": "defender", "realm": "Rhûn", "place": null, "date": "Autumn 13, 1089, 18:00",
           "lords": [{"name": "Zaya", "men": 310}], "their_lords": [{"name": "Aragorn", "men": 900}], "own_men": 966, "their_men": 2357,
           "plan_file": "<path of the realm agent's plan, or null>", "their_orders": ["Zaya: guard Umbar"], "terrain": "plain", "walls": null,
           "campaign": "Ah2auppicLLJ", "hours": 2192540.4, "load": "20261225-010700-706", "undone": []},
 "frame": {"x": 0, "y": 0, "ax": 1, "ay": 0},
 "ground": {"scene": "scn_generated_terrain1", "folder": "<path or null>", "levels": "<the map's levels in force>", "points": [[x, y, the game's height], ...], "closed": [group, ...], "joined": [group, ...], "edge": [x, y, ...], "zone": [x, y, ...], "siege": false, "things": [ ... ]},
 "moment": { ... },
 "last": ["infantry: go to [120, 0]: given", "cavalry: charge their archers: not given, they are gone"],
 "changes": ["infantry lost 120 men (780 left)", "their cavalry 2 is gone"]}
```

- `kind`: `opening` (the battle opens; no `ground`, no `moment`), `field` (both armies stand there), `fight` (the fight begins), `event`.
- `asks`: `nothing` (opening), `plan`, `orders`.
- `their_orders`: what the realm's agent had its lords doing, a line each; it comes with `field` when `opening` didn't have it yet. `campaign`, `hours` (the campaign's hour), `load` (which load of a save this is) and `undone` (battles that don't stand in the save now played) are for the memory (contract battle-after).
- `at` of a formation is the middle of its front rank, as in the game's own orders; its block reaches `depth` back from there.
- `about` comes with `opening` and `field`. `ground` comes with `field` and, where a thing's state changed, with later wakes. Its coordinates are the map's own, for drawing.
- In a siege a formation of either side also has `"where"`: `inside` (the castle, its walls too) or `outside`, and `"z"`: the height of the ground its men stand on, because the wall and the yard below it have the same metres.
- `things`: a castle's and a siege's: `{"name": "outer gate", "kind": "gate", "side": "gate", "state": "shut", "x": .., "y": .., "z": .., "facing": [x, y], "width": 4.0, "hp": 0.8, "crew": "archers"}`. Kinds: `gate` (`shut`, `open`, `destroyed`), `wall` (`whole`, `breached`), `ladder` (`on the ground`, `on the move`, `standing`, `destroyed`), `tower` (`on its way`, `at the wall`, `ramp down`, `destroyed`), `ram` (`on its way`, `at the gate`, `destroyed`), `engine` (state null when it works, `out of use`, `destroyed`; one of its own that has an order says it; `shots`: stones or bolts left, only of its own), `stones` (a pile to throw from), `post` (a marked place for archers), `place` (the yard, and places that code found). The place of a gate or wall is where it is held from inside; `"behind the <gate or wall>"` is the place where men wait behind it. Engines of mine are called `their ...`. A `place` found in the map's files also has `says` (between what and what, its height), `deep` (m of room behind a front), `plug_men` (the most men who can close it in a shield wall) and `line` (men in one rank, on a stretch of wall). Shapes: `"says": "between field and yard, height 3"`, `"deep": 6.5`, `"plug_men": 48`, `"line": 17`; of a formation `"clear_shot": 62`, `"friend_in_way": 20`, whole numbers of a hundred.

## A moment

```json
{"t": 81.5, "to_come": 0,
 "own": [ {"name": "infantry", "slot": 0, "kind": "infantry", "men": 780, "had": 905, "fallen": 100, "fled": 25, "at": [12.0, -4.0], "map": [512.1, 640.3],
           "facing": [1.0, 0.0], "width": 90.0, "depth": 8.0, "shape": "line", "speed": 1.2, "heading": [1.0, 0.0], "order": "go to [40, 0]", "morale": 71,
           "running": 12, "shooting": true, "arrows": 0, "shields": 612, "spears": 200, "javelins": 40, "mounted": 0, "captain": "Zaya", "contact": ["their infantry"]} ],
 "theirs": [ {"name": "their infantry", "slot": 0, "kind": "infantry", "men": 1200, "at": [..], "map": [..], "facing": [..], "width": .., "depth": .., "shape": "shield wall", "speed": .., "heading": [..]} ],
 "general": {"name": "Zaya", "at": [..], "map": [..]}}
```

- A number that couldn't be had is -1. `theirs` has only the fields shown.
- `clear_shot`, `friend_in_way`: of a formation's men who can shoot and have a target, how many of a hundred have a clear shot by the engine's own last look, and how many have a man of their own side in the way. Left out when nobody of it aims.
- Before the fight begins `theirs` has no `at`, `map`, `facing`, `width`, `depth`, `shape`, `speed`, `heading`.
- Kinds: `infantry`, `archers`, `cavalry`, `horse archers`.
- Shapes: `line`, `shield wall`, `loose`, `circle`, `square`, `wedge`, `column`, `scattered`.

## An answer

```json
{"n": 2, "ok": true, "seconds": 21.3, "answer": { ... }}
{"n": 2, "ok": false, "why": "nothing came for 45 s"}
```

`answer` is what the agent wrote, one JSON object:

```json
{"wake": 2,
 "men": [ {"from": "infantry", "to": "left wing", "men": 300, "kind": ["shield"], "best": true},
          {"from": "archers 2", "to": "archers"} ],
 "place": [ {"formation": "left wing", "at": [0, -80], "face": "ahead", "width": 60, "shape": "shield wall"} ],
 "orders": [ {"formation": "infantry", "do": "go", "at": [60, 0], "face": "enemy", "width": 120, "shape": "line", "shoot": true,
              "then": {"do": "advance", "target": "their infantry"}, "why": "three to eight words"} ],
 "note": "for itself; kept in the conversation and the recording"}
```

In a siege it may also hold `"engines": [{"engine": "catapult 1", "aim": "their infantry"}, {"engine": "ballista 1", "aim": [40, 10], "hold": true}, {"engine": "catapult 2", "free": true}]`: `aim` is one of my formations, a thing, a named place or metres on open ground; `hold` true aims, or with no `aim` waits, without shooting; `free` leaves the choice to the game again.

It may also hold `"write": [{"name": "...", "definition": {...}}]`: written orders of its own, new or changed (contract battle-runner), which can be used from then on.

All parts may be left out. In `men`: `to` is one of its formations or a new name; without `men` all go; `kind` holds any of `shield`, `spear`, `javelins`, `bow`, `mounted`, `foot`; `best`: true for the best trained first, false for the least trained, left out for the rear ranks first.

`do` and what goes with it:

| `do` | needs | may have |
|---|---|---|
| `go` | `at` | |
| `charge`, `advance`, `fall back` | | `target`: one of mine by its name |
| `follow` | `whom`: `general` or the name of one of its formations (its captain) | |
| `stop`, `retreat` | | |
| `storm`, `hold side`, `take back` | `side`: `left`, `gate`, `right` | |
| `shoot from` | `at`: the name of a post or place | |
| `strike` | `thing` | |
| `work`, `leave` | `thing` | `alone`: true keeps the machine from calling others |
| `rules` | `order`: the name of a written order | `settings`: numbers |

With every `do`: `at`, where it is needed, is `[ahead, beside]` or a name from `things` or of a formation with `"ahead of"`, `"behind"`, `"left of"`, `"right of"` and a distance: `{"behind": "infantry", "by": 40}`; `face`, `width` (metres, or `"fit"` at a place that has a width), `shape`, `shoot` (true or false), `ride` (`mount`, `dismount`, `free`), `then`, `why`.

## In the module, without game types (so that tests run without a battle)

Namespace `BannerlordAgents.Battle`, folder `src/BannerlordAgents/Battle/`.

```csharp
/// Reads an answer. Never throws.
internal static class BattleAnswers
{
    internal static BattleAnswer Read(string json);            // the inner "answer" object as text
}
internal sealed class BattleAnswer
{
    public List<BattleMove> Men; public List<BattlePlacing> Place; public List<BattleOrder> Orders;
    public List<BattleEngineOrder> Engines;                    // Engine, At (a BattleSpot or null), Hold, Free; never null
    public List<KeyValuePair<string, string>> Write;           // written orders: the name, the definition as text; never null
    public List<string> Faults;                                // one line for each thing that could not be read; the rest still counts
    public bool Leads;                                         // it has at least one order, placing or move of men
}
internal sealed class BattleOrder
{
    public string Formation, Do, Target, Whom, Side, Thing, Rules, Shape, Ride, Why;
    public BattleSpot At; public BattleFacing Face; public double? Width; public bool Fit; public bool? Shoot; public bool Alone;
    public Dictionary<string, double> Settings; public BattleOrder Then;
    public string Said { get; }                                // in words, as "last" shows it: "infantry: go to [60, 0]"
}

/// Whether an order can be given now. Null when it can, else why not, in words for the agent.
internal static class BattleCheck
{
    internal static string Order(BattleOrder order, BattleMoment now, BattleGround ground);
    internal static string Move(BattleMove move, BattleMoment now, int freeFormations);
    internal static string Placing(BattlePlacing place, BattleMoment now);
    internal static string Engine(BattleEngineOrder order, BattleMoment now, BattleGround ground);
}

/// When the agent is woken.
internal sealed class BattleDesk
{
    internal BattleDesk(double leastGap, double quietMost, double silence, double lostShare);
    /// About twice a second in the fight. things: what else happened since the last call ("order ended: ...", "a ladder stands on the left side").
    /// Gives the reasons for a wake that should go out now, or null.
    internal List<string> Look(BattleMoment now, IEnumerable<string> things);
    internal void Sent(double t);                              // a wake went out
    internal void Answered(double t);                          // its answer came, readable or not
    internal bool Waiting { get; }                             // a wake is unanswered
    internal bool Silent(double t);                            // it has been for too long
    internal void Emptied(string name);                        // the agent itself moved this formation's last men out: its end is no cause for a wake
    /// The changes on the field between two moments, in words, for "changes".
    internal static List<string> Changes(BattleMoment before, BattleMoment now);
}

/// Names of formations: kept until a formation is gone, and never given twice in a battle.
internal sealed class BattleNames
{
    internal string Own(int slot, string kind);                // the name of the formation in this slot; a new one when the slot was empty before
    internal string Theirs(int team, int slot, string kind);   // "their ..."
    internal void Gone(int slot); internal void GoneTheirs(int team, int slot);
    internal bool Call(int slot, string name);                 // the agent's own name; false when that name was used before in this battle
    internal int? Slot(string name);
}
```

The plain classes, all internal, with public fields:

- `BattleMoment`: `double T; int ToCome; List<BattleFormation> Own, Theirs; BattleGeneral General` (null when he has fallen)
- `BattleFormation`: `string Name, Kind, Shape, Order, Captain; int Slot, Men; int? Had, Fallen, Fled, Morale, Running, Arrows, Shields, Spears, Javelins, Mounted; double[] At, Map, Facing, Heading; double? Width, Depth, Speed; bool? Shooting; List<string> Contact`
- `BattleGeneral`: `string Name; double[] At, Map`
- `BattleGround`: `string Scene, Folder; double[] Edge, Zone; bool Siege; double X, Y, Ax, Ay` (the frame); `List<BattleThing> Things`
- `BattleThing`: `string Name, Kind, Side, State, Crew; double X, Y, Z; double? Width, Hp; double[] Facing`
- `BattleMove`: `string From, To; int? Men; List<string> Kind; bool? Best`
- `BattlePlacing`: `string Formation, Shape; BattleSpot At; BattleFacing Face; double? Width; bool Fit`
- `BattleSpot`: `double[] Point; string Name; string Of, Where` ("ahead of", "behind", "left of", "right of"); `double By`
- `BattleFacing`: `double[] Dir` (a unit vector); `string Word`

What an answer leaves out is null. `Men`, `Place`, `Orders` and `Faults` of an answer are never null; `BattleMove.Kind` and `BattleOrder.Settings` are null when left out.

- Names are compared without regard to capitals and to spaces at the ends.
- In `Look`, `now.T` is the battle's own time.

### What the four classes do with odd cases

- `Read`: text that is no JSON object gives an answer with nothing in it and one fault. An order without a formation, without a `do`, with an unknown `do`, or without what its `do` needs is left out with a fault that names the formation and what is wrong. Unknown fields are passed over without a fault. A number given as text counts as that number. `then` is read by the same rules, without a formation; a faulty `then` is dropped with a fault, and the order before it still counts. At most five orders in one chain of `then`.
- `BattleCheck.Order`: names it doesn't know, a formation or target without men, a place outside the field's edge, a width under 1 or over 1,000, and a side or thing the castle doesn't have each give a reason that names the thing. The order's `Then` is not looked at.
- `BattleCheck.Move`: moving men from a formation to itself, more formations than are free, a `from` without men, and a new name that was used before in this battle (`BattleMoment` can't know that, so the names say it: `BattleNames.Call`) are no moves.
- `BattleCheck.Engine`: refused outside a siege; an engine that isn't there, is no engine, is mine (`their ...`), out of use or destroyed; an aim nobody knows, a formation without men, one of its own formations or engines, something destroyed, a point outside the edge. `free`, and `hold` without an aim, are allowed for any working engine of its own. `"behind the outer gate"` is a place when there is a gate or wall of that name, also without an entry of its own in `Things`.
- `BattleDesk.Look` gives null while a wake is unanswered and until the least gap since the last one went out is over; what happened meanwhile is kept and given with the next. Reasons come in the order in which they happened. The first `Look` of a battle gives the fight's beginning.
- First contact: the first time any `Contact` of its own formations is not empty.
- `Silent` is true once a wake has been unanswered for longer than the silence limit, until `Answered`.
- `Changes` speaks of: formations gone and new on both sides, men lost since (its own: fallen and fled; mine: fewer men), men who joined its own, contact begun or ended, places (a formation that moved more than 25 m, with its new place), shape, and men still to come. No line for what is unchanged.

### Asked by the tester, Dec 25

1. The field's edge: `BattleGround` carries the frame, and the check turns the place into the map's. An edge that is null or has fewer than three points stops nothing. A placing isn't checked against the edge.
2. A formation gone is a cause for a wake, whether it is missing from the list or stands there with 0 men, unless `Emptied` was called for its name.
3. Heavily hit: (fallen + fled) / had at or above the share, own formations only, once for each name, never when one of these numbers is -1.
4. Reasons that weren't sent are given again at every `Look` until `Sent`, new ones at the end.
5. Exactly at the least gap a wake may go out, and exactly at the longest quiet time (counted from the last `Sent`) one is due. `Silent` only beyond its limit. `Waiting` stays true until `Answered`.
6. Several things in one look: free among themselves, but after everything from earlier looks.
7. `Men` of -1 is not gone and no reason to refuse; `Changes` says nothing that would need a -1.
8. Small faults: an unknown shape, `ride` or facing, a width or setting that is no number: a fault, that part is dropped, the order counts. In a move of men an unusable number or kind drops the move. "shoot from" needs a named place. One object where a list is expected is a list of one. Two orders for one formation both stay, in their order.
9. Checks of an order: `target` is one of `Theirs`; following itself is refused; a written order's name isn't checked here; a thing's state isn't looked at; `fit` only at a named place that has a width; widths of 1 and 1,000 are allowed.
10. Checks of a move: more men asked for than there are is allowed, and all go. A `to` that is a formation with men needs no free one.
11. Changes: with `before` null, nothing. More than 25 m counts, exactly 25 doesn't. A formation whose men were moved away isn't told as having lost them. Without `At` in one of the two moments nothing is said about places.
12. Names: "infantry", then "infantry 2", counted over the battle, also after the first is gone; mine "their infantry", counted over all teams. A slot keeps its name when its kind changes. After `Call` the old name is used up and leads nowhere. Calling a slot by the name it has is true; an empty name, "general" and names beginning with "their " are refused. `Slot` knows only its own formations, and gives null once one is gone.
13. Readings the tester settled, and they stand: a move of men into or from one of mine is refused; a placing beside a formation that is gone is refused; a direction of [0, 0] can't be read; `things` in `Look` may be null; a name the agent used for something else is taken for the next of that kind; an army that never had a general on the field wakes nobody by it; a side is refused on an open field even where a castle stands as scenery. The orders in `then` carry no formation's name.
14. Sieges: an engine order without `aim`, `hold` or `free`, or whose `aim` can't be read, is left out with a fault; a `hold` or `free` that is neither true nor false is a fault and counts as not said. Engine orders and written orders alone don't make the agent lead. In a field battle a castle's things aren't there, even as scenery: only things of the kind `place` can be named. "shoot from" works only at a post or a place. With both `aim` and `free`, `free` counts. Of two orders for one engine the later one stands. `{"behind": "outer gate", "by": 10}` is no place: beside, before and behind go with formations.
