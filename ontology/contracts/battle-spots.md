# Contract: battle-spots (the question for spots)

Names and shapes only. What must happen is in the entries `battle-spots.*` and, for the ground, `recorder.under-a-roof` and `battle-picture.walkable`.

While the agent writes an answer it can ask for spots. The battle room (`src/BannerlordAgents.BattleRoom/Spots.cs`) finds candidates in the map's files; the module (`src/BannerlordAgents/Battle/BattleSpots.cs`) checks them in the loaded scene with real sight lines. They talk by look files (contract battle-talk).

## The agent's two tools

`find_spots`

| Field | Meaning |
|---|---|
| `around` | where to look: `[ahead, beside]`, or the name of a formation, a named place, a crossing or one of its ends, or a spot |
| `within` | metres round it, 10 to 200; left out: 60 |
| `see` | what must be seen: one to three of the same kind as `around` (a list, or one alone) |
| `hidden_from` | whom to stay hidden from: up to four of the same kind; may be left out |
| `for` | the formation of its own that shall stand there. Gives the men, their width, their bows' reach and the way |
| `men` | how many men must fit; left out: those of `for`. One of the two is needed |
| `width` | the front in metres; left out: that of `for` as it stands, else by the men |

`check_spot`: the same without `around` and `within`, and with `at`: one place, or a formation as it stands now; and `face`, a direction `[ahead, beside]`, left out: towards what must be seen.

Both answer in words only, never with a picture. A question that can't be asked is answered with the reason, and doesn't count as asked.

## Between the room and the module

The question, in `look-<id>.json`:

```json
{"id": "a3", "what": "spots", "for": "archers 2", "from": null, "see": [{"name": "their infantry"}, {"points": [[x, y, z], ...]}], "hidden": [...],
 "try": [{"at": [x, y, z], "face": [dx, dy], "width": 46, "stands": [[x, y, z], ...]}, {"of": "archers 2"}], "points": 8, "keep": true}
```

All numbers on the map, in metres. `try` empty or left out: nothing is checked, only the formations are told. `from`: the formation from which a way is looked for, when `for` is left out; null: from `for`. With neither no way is looked for. A place further than 100,000 m from the map's corner in any direction is none and is left out. `of`: the places of that formation's own men now, instead of `stands`. `points`: at how many places a formation is looked at. `keep`: the spots get names and can be used in orders.

The answer, in `look-<id>.out.json`:

```json
{"id": "a3", "moment": {...}, "for": {"men": 120, "file": 1.52, "rank": 1.56, "range": 131, "pace": 2.4, "eye": 1.7, "width": 46, "at": [x, y, z]}, "from": null, "reach": {"their archers": 125},
 "spots": [{"name": "spot 3", "at": [x, y, z], "no": null, "way": 140.2,
            "see": [{"lines": 48, "free": 41, "near": 72, "far": 118, "above": 9.1, "in_range": 41}], "hidden": [{"lines": 48, "free": 6, "in_range": 4}],
            "front": [[2.5, -0.3, 0, 1], ...]}],
 "lines": 288, "ms": 4.4, "frames": 5, "why": null}
```

- `from`: the same numbers as `for`, of the formation from which the way was looked for, when `for` was left out.
- `no`: why nobody can stand there or get there; then the rest is left out.
- `see`, `hidden`: one row for each asked, in the same order. `free`: how many of the lines meet nothing. `in_range`: how many of the free ones are no longer than the shooters' range; -1 when they have nothing to shoot. For `see` the shooters are `for`, for `hidden` the formation asked about.
- `above`: how much higher the spot lies than the target's middle, metres.
- `front`: along the way it faces, each 2.5 m up to 50: metres from the front, the ground's height against the spot's, the water's depth, whether men can stand there (1 or 0). Only with `keep`.
- `inside`: only in a siege: whether the spot lies inside the castle, its walls too.
- `why`: why nothing could be checked at all.

## In the module (no game types, so that a test can bring its own scene)

```csharp
namespace BannerlordAgents.Battle
{
    internal sealed class SpotAim { public string Name; public List<double[]> Points; }                       // one of the two
    internal sealed class SpotTry { public double[] At, Face; public double? Width; public List<double[]> Stands; public string Of; }
    internal sealed class SpotQuestion
    {
        public string For, From; public List<SpotAim> See, Hidden; public List<SpotTry> Try; public int Points = 8; public bool Keep;
        internal static SpotQuestion Read(JObject o);     // never throws; what is missing is empty
    }

    /// What the check needs of the game. Places are x, y, z on the map.
    internal interface ISpotScene
    {
        /// The ground at this place with its true height, or null when nobody can stand there.
        double[] Ground(double[] p);
        /// There is a way there for this formation; and how long it is, in metres, below 0 when that can't be told. Asked only when `for` is named, Way only with `keep`.
        bool Reach(string formation, double[] to);
        double Way(string formation, double[] to);
        /// Eyes and breasts of up to `most` of its men, spread over the formation; null when there is no such formation, or its place may not be known yet.
        List<SpotMan> Men(string formation, int most);
        /// Metres its men can shoot; 0 when they have nothing to shoot.
        double Range(string formation);
        /// Whether nothing stands between two points.
        bool Free(double[] from, double[] to);
        /// The ground's height, the water's depth there, and whether men can stand on it.
        double[] Look(double x, double y);
    }
    internal struct SpotMan { public double[] Feet, Eyes, Breast; }

    /// One question being answered, a little in each frame.
    internal sealed class SpotCheck
    {
        internal SpotCheck(SpotQuestion q, ISpotScene scene, double eye, Func<string> name);
        internal bool Step(Func<bool> time);              // true when done; at least one line a call
        internal List<SpotRow> Rows; internal Dictionary<string, double> Reach; internal int Lines; internal string Why;
    }
    internal sealed class SpotRow { public string Name, No; public double[] At; public double? Way; public bool? Inside; public List<SpotSeen> See, Hidden; public List<double[]> Front; }
    internal sealed class SpotSeen { public int Lines, Free, InRange; public double Near, Far, Above; }
}
```

Asked by the tester, Dec 25:

1. `time()` says true while there is still some left. `Step` ends when it says false or when all is done.
2. A target given as points has nobody who could shoot: in `hidden` its `in_range` is -1. So is that of `see` when `for` is left out.
3. `near` and `far` are the shortest and the longest line, height included. A stand where `Ground` gives null is left out, and fewer lines are looked at; when none is left, the row has a `no`.
4. When a formation asked about isn't there or may not be known yet, nothing is looked at: `Why` says so, and there are no rows.
5. `Reach` holds `for` and the formations in `hidden`, 0 for one with nothing to shoot. A row with a `no` uses up no name. A way that can't be told leaves `Way` null.
6. The constructor's `eye` counts for all stands; 0.3 or less is not known, then 1.7. With `of` the men bring their own eyes, at least 6 of them.
7. A spot in `BattleGround.Spots` has the kind `place`.

Eyes stand 1.7 m above the ground where no formation is named; a breast at three quarters of the eyes' height; a target given as points is looked at 1.2 m above each. A line from a stand runs from its eyes to the target's breast; for `hidden` from their eyes to the stand's breast.

`BattleGround.Spots` (a list of `BattleThing`, never written into a wake) holds the spots with names; `BattleGround.By(name)` finds them after the things. A spot has a `Width`, so "fit" can be used at it.

## In the battle room

```csharp
namespace BannerlordAgents.BattleRoom
{
    internal sealed class SpotAsk
    {
        internal static SpotAsk Read(string tool, JObject args, out string fault);
        public bool One; public JToken At; public double Within; public List<JToken> See, Hidden; public string For; public int? Men; public double? Width; public double[] Face;
    }

    /// A place found in the map's files that is worth a look in the game.
    internal sealed class Candidate { public double[] At, Face; public double Width; public int Room; public List<double[]> Stands; public double Score; public bool InReach; }

    internal static class SpotFinder
    {
        /// middle: x, y on the map. see, hidden: points x, y, z on the map, one list for each asked. Best first, no two closer than half a front (10 m at least).
        internal static List<Candidate> Find(FieldMap map, double[] middle, double within, List<List<double[]>> see, List<List<double[]>> hidden, int men, double width, double file, double rank, int most, out int looked, SpotLimits limits = null);
        /// One place measured: room, stands and all; null when nobody can stand there. field: whether a point lies on the field; null: everywhere.
        internal static Candidate At(FieldMap map, double x, double y, double? z, double[] face, int men, double width, double file, double rank, Func<double, double, bool> field = null, bool walls = false);
    }

    /// Field: the edge; nobody stands beyond it. Range: how far those who shall stand there shoot; Reach: how far each of those it hides from does; 0: nothing to shoot, then seeing counts alone.
    internal sealed class SpotLimits { public Func<double, double, bool> Field; public double Range; public List<double> Reach; public bool Walls; }
}
```

`Walls`: it is a castle. Where one floor lies more than 2 m above the bare ground, the wall's body fills what is below it and cuts a line. Two floors at one place are an arch or a passage, and a line may go through. And where not all men find room, the block may be turned up to 60 degrees away from the target when more of them do. Men have room only where they stand as the middle of the front does: up on the wall, at most 2 m higher or lower than it, or down on the ground. Where the bare ground's height isn't known, the 2 m count everywhere.

`Stands` are up to six men spread over the block, both ends and the middle of the front, and the same of the last rank, however few stand in it; the first three already lie apart. Among places with room for all, one from which something of the target is in reach (`InReach`) comes before one from which it is only seen, however exposed it is.

The answer's words are the builder's. They hold, for each spot: its name, its place, how high above the target, how far from it, how many of how many lines are free and how many of these within reach, the same for whom it hides from, how many men have room, the way and its time, and what lies in front.

## The ground men can get to (`src/Common/BattleMapFiles.cs`, contract recorder-ground)

`FieldMap.Walk` is 0 wherever men can stand but nobody can get to from the open field or the yard. New:

```csharp
public List<double> StandAt(double x, double y);    // the heights at which men can stand there and which they can get to, lowest first; empty: none
public double Shut;                                  // square metres of walking ground left out because no way leads there
```

A piece of walking ground is one with another when they share an edge (corners at one place are one corner). The largest piece counts, and any at least a tenth as large (`MapReach.LargeToo`). A breach's ground counts when the breach is open: its groups come in `joined`, a last argument of `MapFiles.Read` (a collection of group numbers, null for none).

A piece that hangs together with a joined group counts whole. A closed group never counts, also when it is in `joined`, and what is reached only through it is shut too; its own ground isn't in `Shut`.

`SpotFinder.At` without a height takes the lowest floor. When the agent names both `men` and `for`, `men` wins, and the width still comes from the formation.

For a hand-made map, `MapFaces` judges nothing itself: it holds the faces that `MapReach.Of(corners, faces, groups, joined, out shut)` lets count (`bool[]`, one for each face; `groups` a `List<int>`). So: `map.Faces = new MapFaces(corners, the faces that count)`, with `corners` x, y, z one after another (`float[]`) and `faces` lists of three or four corner numbers (`List<int[]>`).
