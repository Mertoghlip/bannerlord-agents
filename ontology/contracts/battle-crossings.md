# Contract: battle-crossings (narrow ways over ground nobody can cross)

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries battle-picture.crossing and those that begin with it, and battle-spots.width-asked. Only for battles in the open: in a castle the passages of contract battle-siege stand for this.

## 1. Finding and measuring

`src/Common/FieldCrossings.cs`, namespace `BannerlordAgents.Common`, in the battle room as in the module. No game types. Nothing here throws on a field without walking ground: it gives an empty result.

```csharp
public sealed class FieldCrossing
{
    public string Name;              // "crossing 1"
    public double[] Near, Far;       // x, y on the map: its two ends. Near: the one fewer metres on foot from the start (see Near and far)
    public double[] Middle;          // on it, halfway between the ends
    public double[] Narrow;          // on it, where it is narrowest
    public double Length;            // metres along it from end to end
    public double Width;             // metres across it at its narrowest, across the way it runs
    public List<double[]> Path;      // from Near to Far, every few metres: x, y, and half the width there
    public List<string> Others;      // the names of the other crossings told that lead to the same ground
    public int OthersLeftOut;        // how many more lead there that aren't told
    public double? Round;            // metres on foot from end to end over no crossing at all; null when there is no such way
    public bool Only { get; }        // no other way at all: Others empty, OthersLeftOut 0, Round null
}

public sealed class FieldCrossings
{
    public List<FieldCrossing> Told; // the nearest to the line straight ahead of the start first, at most `most`
    public int LeftOut;              // how many more there are: all that count, however many
    public bool CutOff;              // at least a twentieth of the walking ground can't be reached on foot from the start
    public int Ways;                 // for the log: how many narrow ways were gone into, whether they count or not
    public double Took;              // for the log: seconds

    /// walk: nx * ny, row by row (y outer), 0 where nobody can stand (FieldMap.Walk). step: metres from point to point. edge: the corners of the field; what lies outside counts as ground nobody can cross.
    /// start: where the army of the one who is told stood at the start; ahead: which way it looks. A start nobody can stand on counts as the nearest point where somebody can.
    /// seconds: the longest it may take, by the clock; 0: no limit. Null, and nothing else ever gives null, when it ran out, or when more than 200 ways lead through one narrow piece: then nothing is known.
    public static FieldCrossings Find(byte[] walk, int nx, int ny, double x0, double y0, double step, IList<double[]> edge, double[] start, double[] ahead,
        double narrow = 40, double rocks = 30, double detour = 150, int most = 5, double seconds = 0);
}
```

- **Which pieces count:** walking ground narrower than `narrow` with ground nobody can cross on both sides, whose ends lie on wider ground. A single rock makes no crossing: whether there is one is asked as if blocked pieces less than `rocks` across (the longer side of the smallest upright rectangle round them) were walking ground, but for those that split a way (next point). A piece counts only if the way from one end to the other over no crossing is at least `detour` metres longer than the piece itself, or if there is none. What doesn't count is open ground for the others: so `Round` of a piece that counts is always at least `detour` longer than the piece.
- **A limit of it:** wide ground is where a disc `narrow` across can lie, and such a disc reaches some way into the mouth of a gap. So a wide gap that is short passes for open ground: one that is shorter than `narrow` less the root of `narrow`² - width². With 40 m that is 39 m wide and under 31 m long, 33 m wide and under 17 m long, 24 m wide and under 8 m long.
- **All of them are gone into.** No narrow piece is left out of this because there are many: `LeftOut`, `OthersLeftOut`, `Only` and `Round` go by every one that counts, told or not. `Round` never leads over one that isn't told.
- **What stands in a way** (battle-picture.crossing-ground, crossing-split):
  - A blocked piece less than `rocks` across that lies in a way and runs along at most half of it, a pillar or a hole, leaves one crossing. What it takes of the narrowest place is taken off `Width`: a bridge 13 m wide with a pillar of 3 m has 10.
  - One that runs along more than half of the way splits it: two crossings, each with the other in `Others`. So two bridges of 9 m with 14 m of water between them, over a river 20 m wide, are two of 9 m. A piece `rocks` across or more always splits.
  - That holds too where the two together would be wider than `narrow`, up to twice `narrow` and `rocks` in all: two bridges of 12 m with 20 m between them are two crossings, however narrow the river.
  - `Width` is never more than the ground there is across the narrowest place. Should a split not be seen (the banks are too shallow to tell), it is one crossing with the widths of both added and nothing of what lies between.
- **Two bridges side by side** are two crossings, each with the other in `Others`. One bridge is one crossing, however its banks look.
- `Near`, `Far`, `Middle` and `Narrow` are places somebody can stand on: where a pillar stands on one, the nearest such place beside it.
- **Width:** exact to a step or so, also aslant. A dead end, a bay and a corner of the field are no crossings.
- **Order and names:** by the distance of `Narrow` from the line that runs from `start` straight ahead along `ahead`, and not behind it, the nearest first: for a crossing that lies behind the army that is how far it is from `start`; numbered from 1 in that order. `Others` names only those told.
- **Near and far:** near is the end that is fewer metres on foot from `start` (from the nearest point where somebody can stand, when nobody can stand on `start` itself). When only one end can be reached on foot from there, that one is near. When neither can, or both are as far on foot, near is the one closer to `start` in a straight line.
- **Ends:** where it opens: the first point along it, from either side, at which it is at most 5 m wider than where it is narrowest, both taken as if what stands on it, a pillar or a hole, weren't there. So a pillar makes no bridge shorter. Where wide ground reaches into the mouth of a wide way, the way is followed outwards from there until it first opens: a bay in the side of that mouth ends it.

## 2. In the battle room

- `Battle.Crossings()`: `FieldCrossings`, measured once for each battle on the walking ground read in steps of 1 m, for the levels and the shut and joined groups of ground the message names, as the map itself is read; null in a storm, without a map, when it fails, and as long as it isn't over. A failure is said once in the log and never keeps a message from going out.
- **Waiting** (battle-picture.crossing-time, crossing-late): the search runs by itself. Whoever asks for the crossings waits for it until `crossing_seconds` after it began, and not at all after that. It is given up only after 600 s, against one that never ends. When a message that tells the ground goes out before it is over, it says so (section 3), and the first message after it that has the field tells them, once; the log says `the search for the crossings of <battle> isn't over after 10 s (crossing_seconds): it goes on, and what it finds is told with a later message`. That one is still owed is kept in `talk.json` (`CrossingsOwed`), so a new start of the program doesn't lose it; a conversation that begins anew is told the ground with everything in it. Words and picture of one message always have the same.
- Settings in the battle room's file: `crossing_narrow` (40; 5 to 200), `crossing_rocks` (30; 0 to 200), `crossing_detour` (150; 0 to 2000), `crossings_most` (5; 1 to 20), `crossing_seconds` (10; 1 to 60).
- **When** (battle-picture.crossing-room, crossing-time): while the battle loads, for both. The enemy's commander's room does it with the wake of the kind `field`. My lieutenant is asked nothing while the battle loads; so the module writes `field.json` into the battle's folder of its room as soon as both armies stand there, `{"frame": {...}, "ground": {...}}` with the shapes of a wake, and not in a storm. The room measures as soon as it sees that file, beside whatever else it does; a message that comes meanwhile waits for the end of it, a question for spots by a key of mine doesn't, unless it names a crossing. Without that file they are measured with the first message that has the ground.
- The log has one line for it: `the crossings of <battle>: crossing 1, 30 m long, 9 m wide at its narrowest; 41 narrow ways looked at in 0.9 s`.
- For the game: `crossings.json` in the battle's folder, written once, before the message that tells of them goes out. Also when there are none (an empty list), not when they aren't known. When the search ends late, as soon as it does.

```json
{"crossings": [{"name": "crossing 1", "near": [512.4, 300.0, 2.9], "far": [512.9, 330.1, 3.4], "middle": [512.6, 315.1, 3.2], "ahead": [0.02, 1.0], "width": 9.2, "lines": ["30 m long, 9 m wide at its narrowest", "6 men abreast in a line, 12 in a shield wall"]}]}
```

`near`, `far`, `middle`: x, y and the height at which men stand there. `ahead`: the direction from near to far.

## 3. What is read

In THE GROUND, wherever that part stands, after the line `Ground nobody can cross`, for both commanders. All places are in the reader's own metres, whole numbers:

```text
Crossings, narrow ways with ground nobody can cross on both sides:
- crossing 1: near end [140, 12], far end [170, 12], 30 m long, 9 m wide at its narrowest: 6 men abreast in a line, 12 in a shield wall. There is no other way to the ground beyond it.
- crossing 2: ...: 2 men abreast in a line, 5 in a shield wall. Crossing 3 leads there too. There is also a way round without a crossing, 640 m.
2 more crossings lie farther to the side.
Whether one is a bridge or a ford isn't known. In an order "crossing 1" can stand as a place, and so can "crossing 1, near end" and "crossing 1, far end".
```

- Men abreast: the width (as measured, not as rounded for reading) divided by 1.52 m and by 0.76 m, rounded down, at least 1. In the example it is 9.2 m.
- After the numbers one of: `There is no other way to the ground beyond it.`; else first the others (`Crossing 2 leads there too.`, `Crossings 2 and 3 lead there too.`, and with some left out `, and 2 more that aren't told here`; only left out ones: `2 crossings that aren't told here lead there too.`), then the way round when there is one.
- `1 more crossing lies farther to the side.`
- None, and nothing cut off: `Crossings: none.` None, and `CutOff`: `Crossings: none. Part of the field can't be reached on foot from where you stood at the start.` With crossings told and `CutOff`, that last sentence follows as a line of its own.
- Not known (no walking ground, or an error): `crossings` stands in the line `Not known:`. `bridges` no longer does: that line has `water` alone.
- Not known yet: not in that line, but `Crossings, narrow ways with ground nobody can cross on both sides: not known yet. They are still being looked for, and the first message after they are found tells them.`
- Found since: a part of its own after the armies and the places, headed `CROSSINGS FOUND SINCE`, with the same lines as above. When the search failed: `None: the search for them failed, so they stay not known.`
- In a storm none of this is said.

In the picture each crossing told is drawn over the hatching as the ground it is, with its name; a mark of the kind `crossing`, its `Name` and `Text` the crossing's name, at its `Middle`. A picture of a part of the field has only those whose `Middle` or a point of whose `Path` lies in it; where the `Middle` doesn't, mark and name are at the point of the `Path` in the picture that is nearest to it. The three methods of contract battle-picture have one more last parameter for it, `FieldCrossings crossings = null`; null: not known. `Picture.NotKnown` has `water` and, only when they aren't known, `crossings`; `bridges` is out of it, but for a field with the game's own survey, which stays as it was.

**Spots, by name** (battle-picture.crossing-place): `at`, `around`, `see` and `hidden_from` of a question for spots take the same three names as an order. Where the crossings aren't known: `That can't be asked: the crossings of this field aren't known, so there is none called "crossing 1".` While the search goes on: `... the crossings of this field are still being looked for, so there is none called "crossing 1" yet.` A number there isn't: `... there is nothing called "crossing 7" on this field.`, as for any other name.

**Spots** (battle-spots.width-asked): when the question names a width, `Room for all 9 men, 4 m wide` becomes `Room for all 9 men in the 4 m of width you asked for; side by side the ground there is 9 m wide`. The second half only when the walking ground is known: how far men can stand side by side through that spot, across the way the block faces, up to 200 m (`more than 200 m`). Without a width in the question the words are as they were.

## 4. In the game

```csharp
/// src/BannerlordAgents/Battle/BattleCrossings.cs, no game types
internal sealed class BattleCrossing { public string Name; public double[] Near, Far, Middle, Ahead; public double? Width; public List<string> Lines; }
internal static class BattleCrossings
{
    internal const string NearEnd = ", near end", FarEnd = ", far end";
    internal static List<BattleCrossing> Read(string json);   // never throws; what can't be read is left out
}
```

- `BattleChannel.Take(out List<BattleCrossing> l)`: once, as soon as the file is there. Both the enemy's commander's part and my lieutenant's take it before any answer.
- Each gives three places for orders, beside the spots and like them: its name (the middle; as wide as its narrowest where the order says `"width": "fit"`), and its two ends (no width of their own). Without a facing the men look the way from near to far at all three.
- `BattleMarkBook.Keep(IEnumerable<MyMark>)`: the same three as marks with `Lines`, shown only when `Show` names them. `Show(names)` gives back the names it doesn't know; when it knows none of the names given, what is marked stays as it is. `Mark(...)` of my side passes them on. An empty list takes all marks away, as before. `SpotsMost` holds for spots and crossings together.
