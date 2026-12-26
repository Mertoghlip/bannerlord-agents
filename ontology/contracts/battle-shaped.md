# Shaped formation, and a scatter that fills the walls (0.41.0)

Entries: area `battle-shaped`. I draw the front of a formation with the mouse, bends and all, and the men stand along it. In a siege scatter gives each archer a place with a free shot. Both work the same on ground nobody has looked at: there is no list of maps and nothing prepared by hand.

## 1. The parts

| Part | Files | Game types |
|---|---|---|
| the places | `src/Common/Shaped*.cs` | none |
| the men, the drawing, the menu, scatter | `src/BannerlordAgents/Battle/Shaped*.cs` | yes |

The places are worked out from what `IShapedGround` answers. In the game the scene answers; in the checks the maps' own files do. The same code runs in both.

```csharp
internal interface IShapedGround
{
    /// A man can stand at x, y no more than 1.2 m above or below this height; z: the ground's own.
    bool Stand(double x, double y, double near, out double z);
    /// Nothing solid between the two points; men don't count.
    bool Free(double ax, double ay, double az, double bx, double by, double bz);
    /// Enemies stand within 3 m of it, on its height.
    bool Held(double x, double y, double z);
}
internal sealed class ShapedPlace
{
    public double X, Y, Z, Fx, Fy;   // Fx, Fy: where he looks, a unit vector
    public int Row;                  // 0: the front, or a shooter; 1 and more: behind it
    public double View;              // 0 to 1: the share of the field he adds; 0 where nobody asks for it
    public bool Waits;               // he has no place at the front and waits here
    public double Along;             // metres along the line, or along the walls from the order's point
    public int Floor;                // floors of one tower or walk that hang together have one number
}
internal sealed class ShapedAsk
{
    public List<double[]> Line;      // what I drew: x, y, z of each point under the cursor, in order
    public int Men, Shooters;        // Shooters: those with something to shoot
    public double Across, Deep;      // from man to man and from rank to rank (m), as the formation has them in this spacing
    public bool Mounted;
}
internal sealed class ShapedResult
{
    public List<ShapedPlace> Places; // in the order in which they are filled; never more than Men
    public double Length, Stands, LeftOut, Held;   // metres drawn, to stand on, with no ground or stairs, held by the enemy
    public int Waiting;
    public string Why;               // null, or why there are no places
}
internal sealed class ShapedCastle   // the castle's shooting stations, worked out once a battle
{
    internal static ShapedCastle Read(string folder, string levels, ICollection<int> closed, out string fault);   // from the map's files, beside the game
    internal bool Work(IShapedGround ground, Func<bool> time);   // sight lines, while time() says so; true when all are done
    internal bool Ready;
}
internal static class ShapedLine    { internal static ShapedResult Plan(ShapedAsk ask, IShapedGround ground, ShapedCastle castle); }     // castle: null in the open
internal static class ShapedScatter { internal static ShapedResult Plan(double x, double y, double z, int men, int shooters, double reach, IShapedGround ground, ShapedCastle castle); }
internal static class ShapedOrder   { internal static int[] Who(IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots); }   // for each man the number of his place, -1 for none
```

## 2. The drawn line

- **Its height.** Each point has the height of what lies under the cursor. When that jumps by more than 2 m from the point before, and there is ground to stand on at the height before, the line stays on that: a line along a wall walk goes on inside a tower instead of climbing its roof. Else it takes the new height. A stair or a ramp drawn over carries it to the other floor.
- **The front.** One place every `Across` metres along the line. Where nobody can stand, on a stair, and where enemies hold the ground, places are left out and the line goes on behind; `LeftOut` and `Held` say how much.
- **Where they look.** On a wall out to the field. In the open to the left of the way drawn (from left to right: away from me), square to the line at their place.
- **Ranks.** More men than the front has places: further ranks `Deep` metres behind, along the same bends, each only where men can stand. Two men are never closer than 0.9 of `Across` or `Deep`, whichever is less, on the same floor.
- **Fewer men** than places: they stand evenly from end to end.
- **Archers on a wall** (shooters, and a drop of at least 2.5 m within 4 m of the line on the side of the field): the stations within 1.5 m of the line are filled first, the one that adds most view first, then one row close behind the shooters. The others wait (`Waits`) on the ground inside, near the way up; where there is none, in ranks behind.
- **Riders** have their own `Across` and `Deep`, and stand only on open ground.

## 3. Shooting stations

- A station is a place where a man can stand and has a free line to the field outside: a gap in the teeth, a window or slit, a tower's top, an opening above a gate. They are looked for on every floor that can be reached on foot from the castle's inside.
- `View` is the share of the field he sees, out to 80 m, that others at stations filled before him don't see already in his way: his own men count as bodies of 0.45 m to each side.
- A station from which one sees only the yard is none for scatter.

## 4. Scatter in a siege

- For every formation in a siege that is told to scatter on or within 6 m of a wall walk or a tower's floor, whoever commands it, in both armies; stormers only once they are inside. Everywhere else scatter stays the game's.
- Archers get stations along the walls and floors, no farther than `scatter_reach` metres on foot from the order's point, the most view first. Within 20 m of a gate those come first that see the gateway or the ground 15 m before it.
- Men with nothing to shoot, and archers for whom no station is left, get the game's own places.
- The map's marked spots are stations like any other. No station is given to two men, also not of two formations.

## 5. The men

- A formation under this order has the game's `Move` order to the middle of its front, the shield wall or the line, and its width. Its men stay in it. Only where each man stands and looks is answered by us (`Formation.GetOrderPositionOfUnit`, `GetDirectionOfUnit`).
- **Who goes where:** men with something to shoot go to stations. Whoever is nearest to the way in goes to the farthest place, so that nobody has to pass men who stand already.
- When a man falls or leaves, one who waits takes his place, the best one first. Men who come into the formation wait, or take a free place.
- **It ends** with any other order of movement, of shape or of facing, with the end of the battle, and when the formation has no men left. Drawing again puts the new line in the place of the old.

## 6. My hand

- With the order menu open **F8** opens "Shaped formation"; in it **F1** is shield wall, **F2** line, F9 back. The one used last is chosen. Shield wall stays under Form.
- While it is chosen, holding the left button and moving draws. The game's own drag rests as long, and so do its other meanings of the click (attack what lies under the cursor, use a machine).
- A small flag shows each place; in a siege its colour says how much of the field is seen from there. Arrows show where the men will look. A line of text says how many men have a place.
- Letting go gives the order. The right button or closing the menu while drawing gives nothing.
- **Several formations** share the line side by side in the game's own order, each as much of it as it has men.

## 7. The agents

`{"do": "shape", "along": [<places by name, or [ahead, beside], in order>], "shape": "shield wall" or "line"}`. Two points or more. The places come out as if I had drawn there. A named stretch of wall stands for its whole length. For my lieutenant and for the enemy's agent.

## 8. When something fails

- `battle.txt`: `battle_shaped = on|off`, `battle_scatter = on|off`, `scatter_reach = 80` (20 to 200).
- Any error in ours ends ours for this battle: every formation goes back to the game's own places at once, its own drag and scatter work as if ours weren't there, and one line on the screen says so.
- Work in a frame: at most 2 ms for ours together; while I draw, 4 ms.

## 9. The proof without the game

Over the files of all castle maps at each wall level, and over the fields, villages and hideouts:
1. every place can be stood on, and is reached on foot from where the men come from;
2. no two men closer than section 2 says;
3. none where the enemy holds the ground;
4. on stairs and narrow ways nobody has to pass a man who stands already;
5. never fewer men free at the same moment than with the game's own line or scatter, for the same men at the same point;
6. every man has a place, and an infantry front has no gap wider than twice `Across` but where the ground has one.
Maps where one of these fails are named, with the reason.
