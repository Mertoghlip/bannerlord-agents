# Contract: recorder-ground

What the builder and the tester of this unit agree on: names and shapes only. What must happen is in the entries.

## Reading a map's files (`src/Common/BattleMapFiles.cs`, no game types; shared by the module and the battle room)

```csharp
namespace BannerlordAgents.Common
{
    /// One field as its files show it, inside a rectangle.
    public sealed class FieldMap
    {
        public double X0, Y0, Step;          // the walking ground's grid: point (ix, iy) lies at X0 + ix * Step, Y0 + iy * Step
        public int Nx, Ny;
        public byte[] Walk;                  // Nx * Ny, row by row (y outer): 0 nobody can stand or get there (contract battle-spots), 1 on the ground, 2 on a wall, 3 on both
        public List<double[]> Trees;         // x, y of each tree the map lists, inside the rectangle; empty when it lists none
        public bool TreesListed;             // the map lists its trees one by one
        public double WoodStep; public int WoodNx, WoodNy;
        public byte[] Wood;                  // how thickly painted trees stand, 0 to 255, on a grid from X0, Y0; null when the map paints none
        public string Fault;                 // why something could not be read; null when all was
        public double? HeightAt(double x, double y);   // from the height file; null when it can't be read
    }

    public static class MapFiles
    {
        /// sceneFolder: the folder that holds terrain.bin, navmesh.bin, flora.bin, scene.xscene. siege: tells the two levels apart; without it Walk holds only 0 and 1.
        /// Never throws: what can't be read is left empty and named in Fault.
        public static FieldMap Read(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, bool siege);
        /// The same, told what only the game knows. levels: the map's levels in force ("level_1 siege", the game's Mission.SceneLevels), because a castle's files hold every stage of its
        /// walls; without it the highest stage is read. closed: the groups of walking ground shut in this battle (under a breach's rubble, over a wall that stands); null: none.
        public static FieldMap Read(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, bool siege, string levels, ICollection<int> closed);
        /// And joined: groups the game itself joins to the ground beside them, over an open breach's rubble; in the files they lie apart. null: none.
        public static FieldMap Read(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, bool siege, string levels, ICollection<int> closed, ICollection<int> joined);

        /// True when at least 90 of 100 asked points lie within 0.5 m of the game's own height, and at least five points could be compared.
        public static bool Agrees(FieldMap map, IEnumerable<double[]> points /* x, y, the game's height */);
    }

    /// The walking ground as text and back: each run of equal points as the value's letter (a = 0, b = 1, c = 2, d = 3) and its length, "a120b45".
    public static class Runs
    {
        public static string Pack(byte[] values);
        public static byte[] Unpack(string text);
    }
}
```

## In the recording (version 4, the `ground` line)

| Field | Meaning |
|---|---|
| `source` | `files` or `survey`: which of the two the walking ground is from |
| `fault` | why the files were not used; left out when they were |
| `walk_x0`, `walk_y0`, `walk_step`, `walk_nx`, `walk_ny`, `walk_runs` | the walking ground from the files, packed by `Runs` |
| `woods` | `listed`, `painted`, `none known` |
| `trees` | x, y pairs of the listed trees, flattened, one decimal |
| `wood_step`, `wood_nx`, `wood_ny`, `wood_runs` | painted woods on their grid from `walk_x0`, `walk_y0`; the value's letter is a to p for 0 to 15 (the thickness divided by 17, rounded) |

The survey's own fields (`x0` to `water`, `places`, `objects`) stay as they are. In `objects`: a wall section once; only machines that take part; outside a siege, a wall or gate has the kind `obstacle`.

`walk` of the survey: a point is 1 when men can walk there at the ground itself or on top of what stands there.

## In the module

`src/BannerlordAgents/BattleRecord.cs`: `BattleGroundScan` gets the fields above in C# names (`Source`, `Fault`, `WalkX0` ...).

```csharp
internal static class BattleObjects
{
    /// What the survey may write down. One row for each wall section: rows of kind "wall" closer than 1 m to each other are one section, breached if one of them is.
    /// Rows whose machine takes no part (idle) are left out. Outside a siege walls and gates become obstacles.
    internal static List<BattleObjectRow> Tidy(IEnumerable<KeyValuePair<BattleObjectRow, bool>> rowsAndIdle, bool siege);
}
```

`BattleGroundSurvey.cs` and `BattleRecorder.cs` fill them from the game; no test covers that part and a reader checks it.

## In the replay tool (`scripts/battle-replay.py`)

```python
def unpack_runs(text): ...           # "a3b2" -> [0, 0, 0, 1, 1]
def woods_known(ground): ...         # "listed", "painted", "none known", or None for a recording from before (version 3 and older, or no ground)
```

The page shows woods where they are known, and otherwise the words "woods not known".

## Asked by the tester, Dec 25

1. The namespace is `BannerlordAgents.Common` (corrected above), the file `src/Common/BattleMapFiles.cs`.
2. `terrain.bin` gives the heights and the painted woods, `navmesh.bin` `Walk`, `flora.bin` the listed trees. `scene.xscene` says how to read them: the lowest and highest height, the names of the painted layers, and which level is which. Each file fails alone, and `Fault` names every one that failed. What failed stays empty: `Walk` null or empty, `Trees` an empty list, `Wood` null. A step of 0 or less, or a rectangle whose min lies above its max: `Fault` set, nothing read.
3. X0 = minX, Y0 = minY, Nx = ceil((maxX - minX) / step) + 1. Trees by the rectangle, its border included; which lie within the field's edge is the caller's matter. `HeightAt` answers for every point on the map, also outside the rectangle, else null.
4. `Agrees`: a point whose height the file can't give counts against the map. One whose game height is NaN isn't compared and doesn't count. Exactly 0.5 m is within.
5. `Tidy`: a chain (A-B 0.9 m, B-C 0.9 m) is one section whatever the order. Distance with height. The first row stays with its id and place, breached if any of the section is. Idle rows are left out before merging. Later `object` events name the row that stayed, also when the change came from another piece of the same section.
6. Outside a siege an obstacle made from a wall loses its `side`; wall rows are merged first, gates never; idle machines are left out there too; null gives an empty list.
7. On a wall: more than 2 m above the ground there. Checks take clear places only, and may read the three maps named in the entries in the game's install, passing over those that aren't there. They copy nothing. The 10,535 trees of Dec 23, 12:00 are all of that map's; 7,955 lie in the box round the field's edge. `Wood` is null for that field.
8. `Pack` takes 0 to 15 (a to p) and throws for more. Empty or null gives "" and an empty array; a run of one is "a1". Broken text ("3a", "a", "a-1") throws in both languages.
9. A castle's files hold every stage of its walls, and the stages differ a lot. A check against a recorded storm has to name the stage it was fought at; recordings before version 4 don't say it, so there it is the stage whose ground fits the soldiers best. `terrain.bin` can't be read without the lowest and highest height from `scene.xscene`; when that one is broken, both are named.
