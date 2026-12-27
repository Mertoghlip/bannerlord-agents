# Contract: battle-lines (my lieutenant and the shaped formation)

Names and shapes only. What must happen is in the entries `battle-lieutenant.gives-lines`, `.can-shoot`, `.line-told`, `.line-told-again`, `.line-arrived`, `.line-asked`, `.line-named`, `.line-stands` and `battle-shaped.told-numbers`. The order itself, its places and its numbers in a formation's row are in [battle-shaped](battle-shaped.md), section 7; the lines about men sent to a place in [battle-my-sieges](battle-my-sieges.md), section 6; my group numbers in [battle-stops](battle-stops.md), section 3.

## 1. The numbers

In a formation's row, only while it stands along a line: `Men`, `Places` (for how many the line has room in this spacing, those on other floors with them, also when the formation has fewer), `CanShoot`, `Waiting`, `WaitAt`, `NoRoom` (for whom there is no ground at all, not even to wait), `OtherFloors`, `Length`, `HeldBy`, `LeftOut`, `Thin`, `FreeShots`, and `There` (places taken). A man has a place when he neither waits nor finds no ground: `Men` less `Waiting` and `NoRoom`. While men are still being placed `HeldBy` is null: it is told as not known, like any number that is missing, and says nothing of the enemy.

## 2. What I read of a line that was given

```csharp
/// No game types.
internal sealed class BattleLines
{
    internal const double Changed = 0.2;
    /// line: for a formation the line my lieutenant's order gave it; null when it has none. The same key again is the same line.
    internal List<MyTold> Look(BattleMoment now, Func<string, BattleLine> line);
    internal static string Words(string who, string line, BattleLineTold t);     // the line below
    internal static string Along(IEnumerable<BattleSpot> along, double? length); // "along the left wall and the gate"; "along a line of 40 m" when a point is in it
}
internal sealed class BattleLine { public string Key; public List<BattleSpot> Along; }
```

- Kind `line`, in a siege and in the field, once for a line as soon as `Places` is known; again when `Places` has changed by a fifth or more since it was told last (a fifth of what was told last; exactly a fifth counts). Not for the enemy's agent. The same for men who are ordered once and are mine again right after (my guards, a formation given back in the same answer): their line and its places are told, and in a siege whether they reach it, also when it is shared with others afterwards or laid anew, until somebody orders them.
- `archers 3 along the left wall: 82 of 108 men have a place, 64 of them can shoot from there, 9 of them on other floors, 26 wait at the yard. The enemy holds 12 of its 60 m.`
- Everybody has one: `all 60 men have a place`. Nobody can shoot from there though they have arrows: `none of them can shoot from there`. No arrows, or not known: that part is left out. `WaitAt` is `behind`: `wait behind it`; not known: `wait`. `Thin`: `They stand far apart.` at the end. No place at all: `nobody finds a place`.

## 3. When it is reached

`BattleArrivals` with a formation whose row has `Places`: the place told is `along ...`, and what is counted are places.

| Kind | Words |
|---|---|
| `arrived` | `archers 3: along the left wall, 78 of 82 places are taken, 26 wait at the yard, 3 fell on the way.` |
| `partly` | `archers 3: only 34 of 82 places along the left wall are taken, nobody more comes, 14 fell on the way.` |
| `stuck` | `archers 3 can't get to its line along the left wall: they get no nearer. 108 men, 22 fell.` |

When fewer men want a place than the line has places, they are counted: the smaller of `Places` and `Men` less `Waiting` and `NoRoom`: `52 of 60 places are taken`. Men for whom there is no ground at all, not even to wait, are said right after those who wait, here and in section 2: `, 6 find no ground there`.

## 4. The question

The battle room's fifth tool, for both agents: `check_line`.

| Field | Meaning |
|---|---|
| `formation` | one of its own, as the message names it; needed |
| `along` | as in the order; needed |
| `shape` | `shield wall` or `line`; left out: as in the order |
| `width`, `face`, `edge` | as in the order |

It counts as one of the questions for spots (`spots_most`), before the fight too. One that can't be asked costs nothing, nor does one that goes wrong or that the game doesn't answer in time (`battle-spots.own-trouble`). The answer is in words, never with a picture.

A number that is missing in the answer is told as not known, never as none: `archers 3 along left wall: it has room for 82 men. Not known: how many men it has, how many could shoot from there, ...`. That nobody would have a place is said only when it is known. What the enemy holds of the line is told without its length, too.

`look-<id>.json`: `{"id": "a4", "what": "line", "order": {"formation": "archers 3", "do": "shape", "along": ["left wall"], "shape": "line"}}`.

`look-<id>.out.json`: `{"id": "a4", "why": null, "name": "line 1", "formation": "archers 3", "men": 108, "places": 82, "can_shoot": 64, "waiting": 26, "wait_at": "yard", "no_room": 0, "other_floors": 9, "length": 60, "held_by": 0, "left_out": 4, "thin": false}`. `why`: why it can't be told; then the numbers are left out. `name` only on my side.

```csharp
internal sealed class BattleLineTold
{
    public string Id, Why, Name, Formation, WaitAt;
    public int? Men, Places, CanShoot, Waiting, NoRoom, OtherFloors, Arrows;
    public double? Length, HeldBy, LeftOut;
    public bool? Thin;
    [JsonIgnore] public List<double[]> Stands;   // x, y, z on the map, in the order in which they are filled
    [JsonIgnore] public double[] At, Face;       // the middle of its front, and which way it looks there
}
```

`BattleAsker.Line`: `Func<BattleOrder, BattleLineTold>`, asked in each frame until it gives something; null: not ready yet. After six seconds nobody waits for it any more.

In a message, the formation's row says of its line under `at its place`: `71 of 75 places taken, 60 can shoot from there, 22 have a free shot now, 5 wait at yard, the enemy holds 12 m of it`; what isn't known is left out.

On my side it is marked by its name like a spot (`mark`), with at most as many small flags as may stand at once, spread evenly over its places.
