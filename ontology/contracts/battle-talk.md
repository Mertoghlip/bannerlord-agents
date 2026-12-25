# Contract: battle-talk (and what passes between the game and the battle room)

What the builders and the tester agree on: names and shapes only. What must happen is in the entries.

Two programs work together. The **module** (`src/BannerlordAgents/Battle/`, in the game) sees the field and gives orders. The **battle room** (`src/BannerlordAgents.BattleRoom/`, a program beside the game) writes the agent's messages, draws the pictures and asks the model. They pass files in one folder.

## The folder

`%LOCALAPPDATA%\BannerlordAgents\battle\`

| File | Written by | What |
|---|---|---|
| `room.json` | battle room, every second | `{"at": "<wall clock, ISO>", "version": "...", "busy": false}`: it is alive |
| `<battle>\wake-001.json` ... | module | one wake; numbers count up from 1 in a battle |
| `<battle>\answer-001.json` ... | battle room | the answer to the wake of that number |
| `<battle>\look-<id>.json` | battle room | a question for the field as it is now, asked while the agent writes its answer: `{"id": "a1", "what": "field"}` or `{"id": "a1", "what": "formation", "name": "infantry"}` |
| `<battle>\look-<id>.out.json` | module | the answer to it: `{"id": "a1", "moment": {...}, "men": [[x, y, facing, mounted], ...]}`; `men` only for one formation |
| `<battle>\over.json` | module | the battle is over: `{"t": ..., "result": "...", "recording": "<path or null>", "moment": {...}}` |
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
           "plan_file": "<path of the realm agent's plan, or null>", "terrain": "plain", "walls": null},
 "frame": {"x": 0, "y": 0, "ax": 1, "ay": 0},
 "ground": {"scene": "scn_generated_terrain1", "folder": "<path or null>", "edge": [x, y, ...], "zone": [x, y, ...], "siege": false, "things": [ ... ]},
 "moment": { ... },
 "last": ["infantry: go to [120, 0]: given", "cavalry: charge their archers: not given, they are gone"],
 "changes": ["infantry lost 120 men (780 left)", "their cavalry 2 is gone"]}
```

- `kind`: `opening` (the battle opens; no `ground`, no `moment`), `field` (both armies stand there), `fight` (the fight begins), `event`.
- `asks`: `nothing` (opening), `plan`, `orders`.
- `about` comes with `opening` and `field`. `ground` comes with `field` and, where a thing's state changed, with later wakes. Its coordinates are the map's own, for drawing.
- `things`: a castle's and a siege's: `{"name": "outer gate", "kind": "gate", "side": "gate", "state": "shut", "x": .., "y": .., "z": .., "facing": [x, y], "width": 4.0, "hp": 0.8, "crew": "archers"}`. Kinds: `gate`, `wall` (state `whole`, `breached`), `ladder`, `tower`, `ram`, `engine`, `post` (a marked place for archers), `place` (a named place that code found).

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

`BattleMoment`, `BattleFormation`, `BattleGround`, `BattleThing` hold the fields above under C# names (`Own`, `Theirs`, `At` ...); `double[]` for pairs.

- Names are compared without regard to capitals and to spaces at the ends.
- In `Look`, `now.T` is the battle's own time.

### What the four classes do with odd cases

- `Read`: text that is no JSON object gives an answer with nothing in it and one fault. An order without a formation, without a `do`, with an unknown `do`, or without what its `do` needs is left out with a fault that names the formation and what is wrong. Unknown fields are passed over without a fault. A number given as text counts as that number. `then` is read by the same rules, without a formation; a faulty `then` is dropped with a fault, and the order before it still counts. At most five orders in one chain of `then`.
- `BattleCheck.Order`: names it doesn't know, a formation or target without men, a place outside the field's edge, a width under 1 or over 1,000, and a side or thing the castle doesn't have each give a reason that names the thing. The order's `Then` is not looked at.
- `BattleCheck.Move`: moving men from a formation to itself, more formations than are free, a `from` without men, and a new name that was used before in this battle (`BattleMoment` can't know that, so the names say it: `BattleNames.Call`) are no moves.
- `BattleDesk.Look` gives null while a wake is unanswered and until the least gap since the last one went out is over; what happened meanwhile is kept and given with the next. Reasons come in the order in which they happened. The first `Look` of a battle gives the fight's beginning.
- First contact: the first time any `Contact` of its own formations is not empty.
- `Silent` is true once a wake has been unanswered for longer than the silence limit, until `Answered`.
- `Changes` speaks of: formations gone and new on both sides, men lost since (its own: fallen and fled; mine: fewer men), men who joined its own, contact begun or ended, places (a formation that moved more than 25 m, with its new place), shape, and men still to come. No line for what is unchanged.
