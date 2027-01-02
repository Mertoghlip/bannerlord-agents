# Shaped formation, and a scatter that fills the walls (0.41.0)

Entries: area `battle-shaped`. I draw the front of a formation with the mouse, bends and all, and the men stand along it. In a siege scatter gives each archer a place with a free shot. Both work the same on ground nobody has looked at: there is no list of maps and nothing prepared by hand.

## 1. The parts

| Part | Files | Game types |
|---|---|---|
| the places | `src/Common/Shaped*.cs` | none |
| the men, the drawing, the menu, scatter | `src/BannerlordAgents/Battle/Shaped*.cs` | yes |

Everything named `Shaped...` in this contract is in the namespace `BannerlordAgents.Battle`, the files under `src/Common` too; `CastlePlaces` and `NavCopy` are in `BannerlordAgents.Common`. The checks are in `tests/SmokeTest`: `ShapedPlacesUnit.cs` (lines on open ground), `ShapedWallsUnit.cs` (lines on walls, stations), `ShapedScatterUnit.cs` (scatter, facing), `ShapedMenUnit.cs` (who stands where, `Keep` and `Carry`, the settings) and `ShapedOrdersUnit.cs` (the agents' order).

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
    public int Station;              // the castle's number of this shooting station; -1: none. A place is a shooting place when this is 0 or more, and only then
}
internal sealed class ShapedAsk
{
    public List<double[]> Line;      // what I drew: x, y, z of each point under the cursor, in order
    public int Men, Shooters;        // Shooters: those with something to shoot
    public double Across, Deep;      // from man to man and from rank to rank (m), as the formation has them in this spacing
    public bool Mounted;
    public double[] Look;            // which way I look, x and y, the mean over the drawing; null: on a wall only, and there the nearer edge or Edge decides. In the open whoever asks always gives one
    public string Edge;              // "inner" or "outer": said by an agent; null: the nearer edge
    public double[] From;            // where I stand as I let go, x, y, z; with the free camera the ground under it; null: not known
    public IList<ShapedPlace> Taken; // places other formations hold already; null: none
    public ShapedSide Side;          // which way the men look all along the line, settled once for the whole of it before it is shared out (ShapedLine.Settle); null: this is the whole line
    public bool Stays;               // the line lies already where it should: with an Edge it isn't laid along that edge once more
    public bool Later;               // no time now to look for places over the yard beside it: what isn't found yet is left out
}
internal sealed class ShapedResult
{
    public List<ShapedPlace> Places; // row by row, and in a row from left to right as the men see it: at least Men - NoRoom of them. No row has more places than row 0. Which kind of place is filled first says section 5, not the order in this list
    public double Length, Stands, LeftOut, Held;   // metres drawn, seen from above; Stands, LeftOut (no ground, or stairs) and Held (by the enemy) are parts of it and add up to it. With an Edge they speak of the line as it was laid along that edge, round towers too, not as it was drawn
    public int NoRoom;               // men for whom there is no ground at all, not even to wait: they get no place
    public int Waiting, OtherFloors, CanShoot;   // men who wait below; shooters on other floors of what the line passes; shooters at a place with a free line out
    public string Why;               // null, or why there are no places
}
internal sealed class ShapedCastle   // the castle's shooting stations, worked out once a battle
{
    internal static ShapedCastle Read(string folder, string levels, ICollection<int> closed, out string fault);   // from the map's files, beside the game
    internal bool Work(IShapedGround ground, Func<bool> time);   // sight lines, while time() says so; true when all are done: every place over the field, and those over the yard that somebody wants
    internal bool Ready;
    internal bool Want(IList<double[]> line);                    // the places over the yard beside this line are wanted: Work looks at them first. true: they are known already
}
internal static class ShapedLine
{
    /// castle: null in the open. Everything at once: it has no time of its own; whoever has little gives it a ShapedMemory as ground.
    internal static ShapedResult Plan(ShapedAsk ask, IShapedGround ground, ShapedCastle castle);
    /// Which way the men look all along a line, before several share it: hand what comes out to each share as ShapedAsk.Side. castle: the same here and in Plan, or null in both; else Plan settles it anew. null: there is no line.
    internal static ShapedSide Settle(ShapedAsk whole, ShapedCastle castle);
    /// The line along the edge somebody named ("inner", "outer"); Plan does this itself unless the ask says Stays.
    internal static List<double[]> Laid(List<double[]> line, string edge, ShapedCastle castle);
}
internal sealed class ShapedSide { }  // what Settle found, only to be handed on: nothing of it is to be looked into
internal sealed class ShapedMemory : IShapedGround   // the ground while a line is worked out over several turns: each question is asked once
{
    internal ShapedMemory(IShapedGround ground);
    internal void Turn(Func<bool> time);   // the next turn begins; null: as long as it takes. In each some new questions are asked, however late it is
    internal bool Short { get; }           // the time ran out in this turn. Then the next new question throws ShapedLate, out of Plan too: there is no plan yet. Turn, and Plan again
}
internal static class ShapedFiles     // Lay and At serve the game's part: files and ranks as the game counts them
{
    /// A line shared side by side: for each as much of it as it asks for (metres), with a gap between two. null for one that gets less than a man.
    internal static List<List<double[]>> Share(List<double[]> line, IList<double> asks, double gap);
}
internal static class ShapedScatter
{
    /// Places for the shooters only, all in row 0. taken: places other formations hold; null: none. toward: what the men were told to face; null: nothing.
    internal static ShapedResult Plan(double x, double y, double z, int men, int shooters, double reach, IShapedGround ground, ShapedCastle castle, IList<ShapedPlace> taken = null, ShapedToward toward = null, Func<bool> time = null);
    /// With toward and time: when time() says no before all lines to the enemy are asked for, Places is empty and Why is Later. Call again with the same toward: it knows what it has asked. time null: all at once.
    internal const string Later = "who sees the enemy is still being looked at";
}
internal sealed class ShapedToward   // told to face the enemy, or a direction: one of the two is null
{
    internal ShapedToward(IList<double[]> foes, double[] way);   // foes: x, y of each enemy who stands at that moment, and z when it is known; way: x, y
}
internal static class ShapedOrder   { internal static int[] Who(IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots, ShapedCastle castle = null); }   // for each man the number of his place, -1 for none. castle: its ways on foot say where the men come up; without it that is told from where they stand
internal static class ShapedSeats    // on walls: each man his own place
{
    /// has: for each man the number of the place he has, -1 for none. men: x, y, z of each; shoots: he has something to shoot. Gives the same list with what changes in one look.
    internal static int[] Keep(IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots, IList<int> has);
    /// The same while the ground of some places is gone (their numbers): nobody is sent there, and whoever has one gets another.
    internal static int[] KeepOn(ICollection<int> gone, IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots, IList<int> has);
    /// The line laid anew. had: for each man his number in the old places, -1 for none. Gives his number in the new ones: the same station, or a place without one less than 1 m from
    /// his old one and less than 1.5 m higher or lower; else -1.
    internal static int[] Carry(IList<ShapedPlace> old, IList<ShapedPlace> places, IList<int> had);
}
```

## 2. The drawn line

- **Its height.** Each point has the height of what lies under the cursor. When that jumps by more than 2 m from the point before, and there is ground to stand on at the height before, the line stays on that: a line along a wall walk goes on inside a tower instead of climbing its roof. Else it takes the new height. A stair or a ramp drawn over carries it to the other floor. A piece shorter than 6 m on another height without a stair to it is left out.
- **A roof.** Where the cursor hits a roof nobody can get onto, the floor under it is meant, up to 6 m down; for scatter too. Where nobody gets to on foot nobody gets a place: none on the roof, none elsewhere without a word, and `Why` says so (battle-shaped.roof, section 10.1). Somebody gets there from the yard, from the field, or because the map marks an archer's place there; where the yard is only guessed by its size (several courts, no gate and no mark in any), nobody is refused.
- **The front.** One place every `Across` metres along the line. Where nobody can stand, on a stair, and where enemies hold the ground, places are left out and the line goes on behind; `LeftOut` and `Held` say how much.
- **Where they look, in the open** (battle-shaped.faces, look-mean). The way I look decides the side of the line, once for the whole of it, before it is shared out: every formation along it keeps that side, also when its share is laid anew, until its men are told to look elsewhere (battle-shaped.one-look). When the line runs straight along my look, they look to the right of it. Each man then stands square to the line at his own place, on that side. So in an arc round a breach everybody faces the breach. Which way round it was drawn doesn't count. The side is the one to which the squares of all its pieces, weighed by length, lean with my look. When they lean nowhere (a ring of more than about 300 degrees: the sum is less than 0.2 of the length) my place decides (battle-shaped.closed-ring): if I stand inside the ring as I let go, the men look out; if I stand outside, they look in; when my place isn't known, they look out.
- **Where they look, on a wall** (battle-shaped.nearer-edge). The nearer edge decides, not my look. Nearer to the inner edge: stations over the yard are filled first, with men who look into the castle, and only those without a place there go to the outer edge and look out. Nearer to the outer edge: the outer stations first, as in section 3; the inner ones are not used. Where the two are equally near (less than half a metre apart, measured to the ground's real edges), my look decides. An opening in a floor for a stair is no edge of it; a yard between two walls is one, however narrow (battle-shaped.stair-opening). `CanShoot` counts a free line to the ground on the side a man looks to.
- **Pieces.** A line may run from the yard onto a wall, or from one edge to the other. Each piece of at least 3 m goes by its own ground: open pieces by my look, pieces on a wall by their nearer edge. A shorter one goes with its longer neighbour. What counts is where the line was drawn, not that the walk gets wider beside it: where a line along one edge runs into a tower or onto a wider walk, that piece keeps the edge of the one beside it, as long as it lies no more than half a metre nearer to the other edge than that one does, and at least a metre from it. Drawn nearer to the other edge than that, the piece goes by it. Where that holds for both, on a narrow walk, the longer of the two says which (battle-shaped.walk-widens). On a wall with the same kind of ground on both sides each longer piece looks over one edge, the nearer one in the mean; where both are as near, my look decides, for archers and infantry alike (battle-shaped.one-side). From the far side of a walk one can see out as well, but along a line nobody is placed there (battle-shaped.at-the-edge).
- **Ranks.** More men than the front has places: further ranks `Deep` metres behind, along the same bends, each only where men can stand. From the fourth rank on the ranks end where fewer than a third of the front's number still find room; the others wait. Two men are never closer than 0.9 of `Across` or `Deep`, whichever is less, on the same floor, those who wait neither.
  - A rank that isn't full stands about the middle of the places it has, and every place that exists in it is filled before the next rank begins. In a ring or an arc no rank goes past its centre. Behind a bend the ranks keep to the middle, no man more than about twice the usual gap from the next, and go wider only as long as that brings in more men (battle-shaped.stay-together).
  - Each file ends at the first thing a man can't cross: nobody stands behind a ditch, a pond, a fence or a wall (battle-shaped.first-obstacle). Two questions tell of it: `Stand`, asked at least every 0.4 m on the way back, for walls, fences and barricades are cut out of the walking ground, sometimes by less than a step; and `Free`, once from man to man 0.8 m above the feet, for big rocks and a few plank walls are not (battle-shaped.solid-things). `Free` is asked 600 times for one line at most; behind that the files go by `Stand` alone, and nobody loses his place (battle-shaped.solid-most). To every place behind the front there is a way on foot from the man before it.
  - Stairs are left out only where the castle's own files know them. **What counts as a stair:** walking ground that is built (more than 0.5 m above or below the bare ground there, or where no bare ground is known) and rises by more than 0.7 m within 1.6 m, that is as steep as 24 degrees and more. Its first and last steps belong to it too, up to 2 m on along the way, seen from above, as long as the ground beside them goes on both up and down by more than 0.1 m; the level ground before and behind it is free to stand on (battle-shaped.what-is-stair, stair-steep, stair-ends). Where the ground goes on under a stair, the stair's own height counts from its foot up; ground less than 2 m under it is free of men as well (battle-shaped.under-a-stair). In the open, ground that carries a man is ground, however steep (battle-shaped.no-slope-is-stair).
  - A piece of the line drawn twice, because the mouse went back, counts once.
- **No room.** Whoever finds no ground to wait on near the line gets ground farther back that can be reached on foot, up to 100 m beyond the ranks, never level with the front or before it: at least as far back as a second rank. Where there is none he gets no place, and `NoRoom` counts him. Behind a line whose ends bend back the ground between them fills first, then the ground farther out behind the whole line counts too; a closed ring has no such ground (battle-shaped.behind-a-bend). While I draw, the line of text says how many that are; the agents get a number of its own, `no_room`, and the words say it (battle-shaped.no-room, told-numbers). A line isn't laid anew because of them. Nobody shares a place.
- **Places others hold** (`Taken`). My men get the stretches of the line that are left, each room for at least two of them side by side, and stand there in their own spacing; the further ranks come only when these are full. Where another formation stands along the whole line, mine don't go in between, also when its men stand two metres apart: they wait (battle-shaped.taken-line).
- **Fewer men** than places: they stand evenly from end to end. On a wall the line is cut into as many equal pieces as there are archers, and each piece gets one: the best view in it, and between views about alike the place nearer its middle. Nobody is put where less than half the best view is seen (battle-shaped.fewer).
- **Archers on a wall** (shooters, and a drop of at least 2.5 m within 4 m of the line on the side of the field): the stations within 1.5 m of the line are filled first, the one that adds most view first, then, the best view first, free stations on the other floors of a tower or a covered walk the line really passes, its top included, by the stairs (`OtherFloors`), and those straight before one of the line's points: at most 15 m out seen from above, at most 4 m lower or higher, and at most 60 m on foot from the line (a bastion, a lower walk before the wall); then one row close behind the shooters on the line; foot soldiers of the same formation, who have nothing to shoot, may stand there up to three deep, as many as there are of them (battle-shaped.foot-behind). The others wait (`Waits`) on the ground inside, near the way up; where there is none, in ranks behind. The line always comes first. Infantry keep to the line.
- **A stretch of wall without a station** gets ranks like open ground, also in a line that runs over open ground and a wall, but archers no more than two deep and foot soldiers no more than four, so that the walk stays free (battle-shaped.too-many); `CanShoot` counts nobody there. A line along the middle of a wide walk fills the stations straight before it.
- **Riders** have their own `Across` and `Deep`, and stand only on open ground.

- **A ring round a breach** needs no rule of its own: an arc whose ends touch the wall on both sides. A line's end that lies less than 1.5 m from ground nobody can stand on goes on up to it, for each distance below that, so that nobody slips past.

## 3. Shooting stations

- A station is a place where a man can stand and has a free line to the field outside: a gap in the teeth, a window or slit, a tower's top, an opening above a gate. They are looked for on every floor that can be reached on foot from the castle's inside. A floor is what is built above the bare ground, or bare ground right at a steep drop, a hill fort's edge; a slope or a raised yard is none (battle-shaped.not-a-hillside).
- **The field** (battle-shaped.field) is the open ground the attackers come from: each piece of at least 100 m2 that lies before a gate, or on which a ladder, a tower or the ram stands or is set up. A gate looks the way the map turns it; its ground is taken straight before it. Only where a map shows neither, the largest open ground counts, and any at least a quarter as large (battle-shaped.field-unknown).
- `View` is the share of the field he sees, out to 80 m, past his own men, who count as bodies of 0.45 m to each side; what he takes from those already placed is taken off. What others see too doesn't count against him (battle-shaped.best-view). It is asked for in the 75 degrees to each side of straight over the wall, and four equal walls give equal views whichever way they look.
- Told nothing, he looks to the middle of what he sees.
- A slit (he sees out in three directions at most, and the wall is shut beside his best line) gets one man, right behind it. As long as men are left no slit with a free line stays empty; one whose man sees little, or takes more from another's view than he sees himself, is filled last (battle-shaped.slit). A man farther back in the room who sees out only through that opening gets no place for it.
- **Inside** is ground whose group number in the map's file ends in 1; every castle map of the campaign has it, at each wall level. Without that mark no yard is known: no way down from any wall, and whoever waits stays on the walk. With it, whoever waits for a line on a wall goes, in this order, to a yard with room within 75 m on foot from the line's nearest point, the nearest first; then behind the ranks on the walk; then, only when neither has room, to a yard farther off, the nearest first. Only who finds nothing even there counts in `NoRoom`. Nobody is sent out through an open gate to wait on the field (battle-shaped.wait-reach).
- The ground is read within 130 m of every gate and wall section, and within 60 m of each place the map marks for an archer (battle-shaped.ground-read). The field beyond that counts all the same for what a place sees. Where the ground inside falls apart, the yard is the court to which most gates and marks belong; among equals the largest (battle-shaped.which-yard).
- What a place sees is counted against all the open ground outside within its reach, wherever the gate lies. A place that sees only a gate's ground may have a view of 0.
- There are two kinds: over the field, and over the yard (a free line to the castle's own ground below, at least 2.5 m down, out to 80 m). Scatter uses only the first. `Work` looks for all of the first kind. Those over the yard are looked for only beside a line somebody draws there, for a castle has more edges inside than walls: `ShapedLine.Plan` does it by itself for the line it is asked for, unless the ask says there is no time now (`Later`); then the line is laid once more when they are known.

## 4. Scatter in a siege

- Two scattered men stand at least 0.7 m apart (battle-shaped.scatter-apart).
- For every formation in a siege that is told to scatter on or within 6 m of a wall walk or a tower's floor (measured straight, height included, and only to one that is reached on foot from there: at the foot of an 8 m wall scatter stays the game's), whoever commands it, in both armies; stormers only once they are inside. Everywhere else scatter stays the game's.
- Archers get stations along the walls and floors, no farther than `scatter_reach` metres on foot from the order's point (from one that lies on a stair, counted from there, up and down alike; from one in the yard beside a wall, counted from the place on the walk that is meant, the nearest within 6 m, and not from the point in the yard), the most view first. Within 20 m of a gate those come first that see the gateway or the ground 15 m before it (battle-shaped.at-gate, gate-ground).
- A nearer station comes first when the view is alike: ten metres on foot count as much as 1 in 100 of the field (battle-shaped.way-counts). A station from which a man adds less than 1.5 in 100 of the field gets nobody, unless it sees a gate's ground or, after an order to face something, what they were told to face (battle-shaped.least-view).
- Men with nothing to shoot, and archers for whom no station is left, get the game's own places.
- Told to stop, scattered men who have reached their places (seven in ten of them) stay there; on the way there they stop where they are. An agent's `"do": "stop"` does the same: the point of the scatter stays where it was ordered, also when I had scattered them by hand.
- The map's marked spots are stations like any other. No station is given to two men, also not of two formations.

## 5. The men

- A formation under this order has the game's `Move` order to the middle of its front, the shield wall or the line, and as many files as its front has places. Its men stay in their files and ranks. Only the table with a place for each file and rank is filled by us instead of the game (`IFormation.BatchUnitPositions`), and where a man looks (`Formation.GetDirectionOfUnit`). So the game's own ways hold: who falls is followed by the man behind him, with a shield or without (battle-shaped.files-close), who comes into the formation joins a rank, shields go by rank.
- **On walls**, where the places are shooting places, each man has his own place instead (`ShapedSeats.Keep`), in a scatter too: who falls is followed by one man, the nearest who can shoot and has no such place, and nobody else moves. Whoever has nothing left to shoot changes places with one who has. My own character takes no place, on the ground neither.
- **`Keep`, in this order,** looked at every half second:
  1. Free shooting places, the best view first: the nearest man with something to shoot who has none. The whole way counts double for one who stands more than 1.5 m higher or lower than the place (battle-shaped.other-floor-double, floor-apart); one who stands behind the shooters on another walk comes only when nobody else is there (battle-shaped.who-waits-comes). Another walk is one with another `Floor`, also at the same height, or the same `Floor` more than 1.5 m higher or lower (floor-apart), because a tower's floors share one number.
  2. At a shooting place a man with nothing left to shoot: he and the nearest who can shoot and has none change places.
  3. Whoever has no place yet: the nearest free place behind the shooters or in a rank on open ground, else one to wait at, and a shooting place only when nothing else is left (battle-shaped.comes-behind). By then all who can shoot had their turn in 1. A man with something to shoot gets no place in the front of a rank while one with nothing to shoot stands behind that line: that one steps up, and the newcomer goes behind (battle-shaped.shields-in-front).
  4. Gaps in the ranks without shooting places, on open ground and on a stretch of wall alike, each on its own floor, the foremost first, whether a man fell there or stepped up from there: the nearest who stands in a rank farther back on that floor comes; the place he leaves is filled in the same way in the next look (battle-shaped.gap-closes). Into the front the nearest with nothing to shoot comes, though an archer stands nearer; an archer only when no such man stands behind (battle-shaped.shields-in-front). Two men never change places for it.
  5. Free places behind the shooters, and gaps in ranks nobody stands behind: the nearest of those who wait comes up.

  A newcomer for whom the line has no free place waits behind the last rank until it is laid anew; on a wall he stays where he stands, so that the walk stays free. Who finds no ground at all stays where he stands, and goes behind the last rank only when he is in the way of a place; where there is no ground there either he stays, and goes as soon as some is free. Neither is ever sent to the order's point or into the front, and each keeps the point he has (battle-shaped.no-place-yet). They count among no places, neither as reached nor as filled.

  A place in a rank on open ground is one with `Station` -1, `Floor` 0 and not `Waits`. On a wall it is one with `Station` -1 and not `Waits` whose front, the nearest place of row 0 on the same `Floor`, has no station either; else it lies behind the shooters.

  Before a man is sent to a place on a wall, also when he follows one who fell, it is asked once whether one can still stand there; where the wall under it is gone nobody is sent any more (battle-shaped.ground-gone).

  In 1, 2, 4 and 5 together no more than 6 men leave a place they have in one look; two who change places count once (battle-shaped.at-a-time). A man who had none doesn't count.
- **Archers among foot soldiers** go to the front only where the places are shooting places. On the ground a shield wall has shields in front.
  In both `ShapedOrder.Who` and `Keep`: archers never get a place in the second or third row behind shooters while there is any other, a place to wait at counting too (battle-shaped.foot-behind), and men with nothing to shoot get a shooting place only when nothing else is left (battle-shaped.comes-behind).
- **Row 0** is the first rank, row 1 the second and so on; within a row by `Along`, from left to right as the men see it. That holds for a line's rows, not for scatter.
- **Who goes where:** men with something to shoot go to stations before others. On the ground men with nothing to shoot get the front, archers the ranks behind them (battle-shaped.shields-in-front). On a wall whoever is nearest to the way in goes to the farthest place, so that nobody has to pass men who stand already: with a stair at a walk's end, in its middle (then on each side) and round a court or a corner (battle-shaped.first-goes-farthest). Men who are on the walk already keep their order along it; those who trail behind in the yard come last. Two rules go before it: archers' places come first, so an archer who comes later goes past men without bows, and whoever has a place keeps it, also when somebody who joins or follows one who fell has to pass. With a castle, men within about 2 m of each other aren't told apart.
- **Shields** (battle-shaped.shields-infantry, shields-archers). In shield wall spacing infantry hold them as in the game's shield wall, by their place in the drawn shape: the first rank before them, in the ranks behind it the outermost man on each side to his side, all others over their heads, each turned to the line's front at his own place. A man with a bow or crossbow and something left to shoot holds none, until his formation is told to hold its fire; without arrows he counts as infantry. In line spacing as in the game's line.
- **Speed** as in the game's shield wall or line.
- **Laid anew** by itself, when more men have come than it has places, when a line of one rank has thinned out and no enemy is close to it, when the enemy has left a stretch of it, and when the castle is looked through only after the order. Ground the formation stands on already counts as its own then, also with the enemy on it.
- **Told to face something** (battle-shaped.face-enemy, face-anew, face-line, face-direction, face-undone), as an order by itself: the enemy, or a direction. A drawn line stays, and its men turn to that side; on a wall it decides between the inner and the outer edge, and in a ring that is nearly closed whether they look in or out. Scattered men get their places anew, once: what the place sees of the enemies who stand there at that moment counts as much as its view (`ShapedToward`: the share of them it has a free line to, asked line by line as they stand at that moment, over several pictures, and until all are asked everybody stays where he is, battle-shaped.face-lines; those farther than 120 m from it count as not seen, battle-shaped.face-within, and those nearer than 7.5 m neither, for right under the wall its parapet hides them, but for a man who sees the ground at a gate, who can hit those right under him; for a direction, what it sees in the 75 degrees about it), whoever has a place that is still one keeps it, and each looks at the nearest enemy he sees. Scatter given anew, or a march elsewhere, goes back to the view alone. Told again to face the enemy they choose anew by where he stands then, also when an agent gives its order again word for word; the answer is `given` then, not `as before` (battle-shaped.face-again).
- **Told to stop** without a shape: once seven in ten of the formation have their places the line stands, and the others still walk up; before that all stop where they are, and the line is over (battle-shaped.ends, stop-on-the-way). What the order says of shooting, riding and facing is carried out (battle-shaped.other-words).
- **It ends** with any other order of movement or of shape, with the end of the battle, and when the formation has no men left. Drawing again puts the new line in the place of the old.

- **How often:** the men are looked after every half second. A line is laid anew at the earliest 2 seconds after the last time when men are without a place, and 4 seconds when it only brings something; a scatter 5 seconds after, when it has got more archers than it was worked out for. Ground the enemy held counts as left when at least 2 m of it are free again.

**Numbers that are the build's own business.** They say how finely the ground is looked at or keep the work small, and no check should lean on them. When one of them turns out to decide what men do, it gets an entry.
- Of more than 50 enemies every so manieth stands for the rest (`ShapedToward`).
- The field is asked for in 24 directions, at 15, 30, 50 and 80 m; a man looks 75 degrees to each side. Eye 1.6 m, breast 1.2 m, a man in the way 1.75 m high.
- Stations lie at least 0.8 m apart, at slits 0.7 m, and no farther than 1.3 m from the floor's edge, at a slit 1.7 m. Two places whose men would look out through the same opening count as one slit. A floor has at least 3 m2. No wall is left out for its size; only the middle of a built platform of more than 30,000 m2 is no floor (battle-shaped.floor-most). A gate's ground is asked for from stations within 40 m of the gate, measured on the map without the height (battle-shaped.gate-near).
- A line is followed in steps of 0.4 m. Few archers are first spread over pieces of 4 m, so that they still hold all of it. A tower's other floors belong to a line up to 12 m from it, a wall's outer edge up to 8 m from its inner one. Over the teeth of a wall the walk up to 2 m beside is meant.
- Who stands within 3 m of the line already keeps his order in it (`ShapedOrder`).

## 6. My hand

- **My look** is that of the camera, taken at each half metre I draw, and its mean counts. That is my character's look when I steer him, and the free camera's while that is on. The arrows of the preview follow it, at most a few pictures later.
- With the order menu open **F8** opens "Shaped formation"; in it **F1** is shield wall, **F2** line, F9 back. The one used last is chosen. Shield wall stays under Form.
- While it is chosen, holding the left button and moving draws. A click alone (less than 1.5 m) lays a straight line there, square to my look and as wide as the chosen formations are now. F1 or F2 while the chosen formations stand along a line already: the same line in the other spacing. The game's own drag rests as long, and so do its other meanings of the click (attack what lies under the cursor, use a machine).
- A small flag shows each place; in a siege its colour says how much of the field is seen from there. Arrows show where the men will look. Men on other floors are told apart. A line of text says how many have a place and where: `31 on the wall, 12 in the tower, 9 wait below`.
- A line too large for one picture is worked out over several, at most 4 ms in each for all of mine together; until it is whole the last flags stand (battle-shaped.flags-bit-by-bit). While my hand rests it is worked out anew once a second (flags-fresh). Whoever else waits, an agent's order for instance, gets every other picture.
- F1 or F2 while I draw: only the line under my hand and its flags change. The drawing goes on, and formations that stand along another line stay as they are (battle-shaped.spacing-while-drawing).
- Letting go gives the order: the very plan the flags showed when nothing has changed since, else the line is worked out to its end first, with everything as it is at that moment (battle-shaped.let-go-as-shown). An error of ours in the menu or while I draw is only noted there; in the battle's next turn the men go back to the game's own ways (battle-shaped.own-turn). Leaving the page (Escape, F9, and on foot the right button) while drawing gives nothing, and what lies under the cursor when the button goes up isn't attacked either. Where the mouse shows, before the fight and with the free camera, the right button turns the camera, and no points are taken meanwhile.
- **Several formations** share the line side by side in the game's own order, each as much of it as it has men.

## 7. The agents

`{"formation": "...", "do": "shape", "along": [...], "shape": "shield wall" or "line", "width": <m>, "face": ..., "then": ...}`, for my lieutenant and for the enemy's agent.

1. **`along`**: one to twelve places in order, by name, as a spot, or `[ahead, beside]`; one place may stand without the list. One alone must have a length: a wall or a stretch of wall means its whole walk, a tower the outer edge of its floor, a gate the walk above it. `width` takes only so many metres about the middle. Between two names on one wall the line follows the walk along its front edge. Bare metres inside a castle mean the ground (battle-siege.metres-inside).
2. **`shape`**: left out, the one of the two the formation has now, else `line`.
3. **A name in `face`** is looked up as every name is, in the field and in a castle, for the order `shape` and for questions (the other orders take no name there: `enemy`, `ahead`, `back` or a direction, and a name is refused with `the facing can't be read`): one that nobody knows is refused by that name, and so is a formation of the other side that whoever asks can't see, as before the fight (battle-shaped.face-known). `"face": 5` or `"shape": ["line"]` is refused in words, not passed over.
   **An end without ground:** only that stretch of the line is left out and `left_out` tells it; the order is refused only when nothing of it can be stood on. In a castle an end given in metres goes to the nearest ground within 15 m, and that is told; where there is none, that stretch is left out too. An end off the field is refused (battle-shaped.end-without-ground). A word that can't be read is refused by itself; the rest of the order is carried out.
   `thin`: the gap between two men is more than twice the usual one (battle-shaped.thin-from).
   **Beside scatter,** `"face": "enemy"` or a direction chooses the places by it, once, as my own order of facing does; left out, the view alone counts.
   **Which way they look:** `"edge": "inner"` or `"outer"` on a wall lays the line along that edge: with "outer" the men stand at the outer parapet, also when the places named lie at the inner edge (battle-shaped.edge-said); left out, the edge that looks to what `face` says, and without `face` the outer one. In the open `face` decides: a direction, `enemy`, or the name of a place or a side they shall look at; without it towards the nearest enemy.
4. **The same `along` and `shape` for several formations in one answer:** they share the line side by side, in the order in which the orders stand. On my side my bodyguards are one of them when my words name them (place 9 of my team, `BattleSeat.Has`), and like every order to them the line is mine again right after (battle-shaped.guards-line). The enemy's agent has only the places 0 to 7.
5. **What comes back**, with the order's result and in the formation's row: `men`, `places`, `can_shoot` (men with something to shoot at a place with a free line out), `waiting`, `wait_at` (a place's name, or `behind`), `no_room` (for whom there is no ground at all, not even to wait; they stay where they stand and don't count as waiting), `other_floors`, `length`, `held_by` and `left_out` (m), `thin`. `places` is for how many there is room in this spacing, other floors with it, also when the formation has fewer men; in the open it is its front, as many ranks deep as its men make. In the fight also `free_shots`, how many have a free shot at that moment by the game's own count (state 3 of `Agent.GetLastTargetVisibilityState`). No reckoned "free at the same moment" is told to anybody. Men are still being placed while the mission has a `DeploymentMissionController` and `IsDeploymentFinished` is false; the enemy is hidden from my side only when I am the attacker then, and mine from the enemy's agent in any case. While they are, `held_by` is not told (null), and a formation of the enemy that whoever orders or asks hasn't been told of is no name for a place or a facing: the order and the question (`AskLine` too) are refused by that name, for my lieutenant when I attack and place my men. A name he has without a place (the enemy's agent, before the fight): an order is taken and the name looked up when the fight begins, a question is refused (battle-shaped.face-known, battle-lieutenant.hidden-enemy). `face` may say `enemy` before the fight: that is settled when it begins.
   **Where another formation holds every place of a line:** by my own hand mine wait behind it (battle-shaped.taken-line); for an agent the order is refused by name, with the reason. In one answer the places of the first one count for the second.
6. **Arrived** when seven in ten of the places are taken; those who wait don't count. `there` counts places taken. With a `then` it ends then, as `go` does. Allowed in a written order's step.
7. **Before the fight** it is carried out when the fight begins. By my own hand it works while I place my men, too.
8. **My line is my hand's order:** the lieutenant's part is told of it as of any order of mine. When the lieutenant's orders end, a line it gave stands on as if I had drawn it.
9. **Asked without moving anybody:** `BattleHands.AskLine(order)` gives the numbers of point 5 and the places for the flags; null as long as the castle isn't looked through yet.
10. **The same line for several** in one answer means: given within three seconds of the battle. A formation that gets a line on which another one stands already gets the places that are left: from the first man to the last the line is the other one's own, however few they are. Free shooting places between archers on a wall may still be taken. If nothing is left, an agent's order is refused with who stands there, and so is a question (battle-shaped.taken-line, between-archers).

## 8. Stones and arrow barrels

Everywhere and by itself, no order needed, for every formation that stands at its place: mine by hand, my lieutenant's, and the enemy's while its agent leads. A formation stands at its place when its order is to go somewhere or to stop, not to charge, follow, advance, give way, flee or work at something. For stones its place is where it was sent, not where its men are at that moment: only men whose own place, by the order that holds, lies within 25 m of the pile count as near to it. One that marches past a pile, or away from it, sends nobody there (battle-shaped.stones-passing). Looked at once a second.

```csharp
internal sealed class SupplyMan
{
    public double X, Y, Z;
    public bool Bow;        // he has a bow or a crossbow
    public int Arrows;      // what he has left for it
    public bool Busy;       // at a machine, on his way to one, running away, or my own character
    public bool Enemy;      // an enemy stands within 15 m of him
    public bool Leaves;     // his own place lies farther than 25 m from the pile: he counts among the men, but not as near
}
internal sealed class SupplyBarrel
{
    public double X, Y, Z;
    public int Free;        // places at it that nobody is at or on his way to
    public bool Enemy;      // an enemy stands within 15 m of it
}
internal static class ShapedSupply   // src/Common/ShapedSupply.cs, no game types
{
    /// Who sets out now: pairs of a man's and a barrel's number. men: all of the formation, those away at a barrel too, as Busy: one in ten is reckoned from all with a bow or crossbow. away: how many of this formation are at a barrel or on their way already. way: metres on foot from man to barrel, NaN when there is none.
    internal static List<int[]> Barrels(IList<SupplyMan> men, IList<SupplyBarrel> barrels, int away, Func<int, int, double> way);
    /// The number of the formation that sends men to a pile with so many places, -1 for none. formations: for each that stands at its place, its men who aren't busy.
    internal static int Stones(IList<IList<SupplyMan>> formations, double x, double y, double z, int places);
}
```

- **Stones** (battle-shaped.stones, stones-near, stones-who). Only the garrison's piles, only with stones left and attackers in the area under the pile, and only when nobody is at it or on his way. The formation whose nearest man stands nearest, straight and at most 25 m off, and which has at least as many free men as the pile has places. Which of its men go the game chooses, the nearest. The game lets them go when nobody is below any more or the stones are gone; then they come back like anybody who joins. Who throws gives his place in the line up meanwhile. A pile that a formation was ordered to is that order's. A formation that was taken off a pile, or nobody of which gets there within 10 seconds, isn't sent there again for 20 seconds (stones-taken-off, stones-arrive). When a formation under the game's AI stands nearest, the pile is left to the game (stones-game-first).
- **Barrels** (battle-shaped.barrels and the entries beside it). Whoever has a bow or crossbow and no arrow left, isn't busy, and has no enemy within 15 m; a barrel with a free place, no enemy within 15 m, and at most 40 m on foot. The nearest pairs first, one man to a free place. A way on foot costs the game's time: they are asked for one after the other, the nearest barrel in a straight line first, and no more than the choice needs, a few in one look; a look that needs more goes on in the next frame. Away at the same time at most one in ten of the formation's men with a bow or crossbow, rounded down, and always at least one, those who are away counted among the men (barrels-few). Men whose arrows the game fills up itself never go: every side the battle's `AmmoSupplyLogic` serves, which is each garrison (barrels-garrison).
- He fills up from a spot beside the barrel, 0.8 to 1.2 m from its middle, on walking ground at most 1.2 m higher or lower and with nothing solid between; the ways on foot are asked for to that spot. A barrel without one is left out (barrels-beside). Where a man finds no way, nobody within 3 m of him asks for that barrel for 20 seconds (barrels-no-way).
- He keeps his place in the line (barrels-place). He comes back with full quivers; at a new order to his formation, when an enemy comes within 15 m of him, or after 30 seconds he comes back at once, and nobody of his formation tries that barrel again for 20 seconds, while he may go to another at once (barrels-back, barrels-longest, barrels-again).
- Nobody is told of it; the log counts at a battle's end how many stones' throwers and how many quivers it was.
- **The game's side**, `src/BannerlordAgents/Battle/BattleSupplies.cs`. What a check needs of it:

```csharp
internal sealed class BattleSupplies : MissionLogic
{
    internal static void Attach(Mission mission);        // as SubModule does it for each battle. It adds nothing without MissionCombatantsLogic in the mission, with battle_supplies off (it is on without a file or a line), or when reaching into the game failed (Fault)
    internal static BattleSupplies Now { get; }          // this battle's; null when there is none
    internal bool Off { get; }                           // an error has ended stones and barrels for this battle
    internal IList<KeyValuePair<Agent, ArrowBarrel>> Away { get; }          // who is at a barrel or on his way, and which
    internal IList<KeyValuePair<Formation, StonePile>> Throwing { get; }    // the formations put to a pile by this, not by an order
    internal Action Trouble;                             // for checks alone: called at the start of each look; what it throws is an error of ours
    public override void OnMissionTick(float dt);        // everything happens in here
}
```

  So it can be checked with the game's own types: an error ends only these two; a side served by `AmmoSupplyLogic` never sends anybody to a barrel; a pile that a formation was put to by an order is in nobody's `Throwing`, and that formation stays there.

## 9. When something fails

- `battle.txt`: `battle_shaped = on|off`, `battle_scatter = on|off`, `scatter_reach = 80` (20 to 200), `battle_supplies = on|off` for stones and barrels. The other settings of this area are fixed in the code; their entries say what they are.
- A line whose turn to be laid anew was put off, because the picture's time was used up, is laid in one of the next pictures, one formation in each, also when others have used the time by then (battle-shaped.put-off).
- The way along the walls between two named places is looked for over several pictures, and so are the edge of a wall or a tower named alone and the ground near metres on a wall, also for a `then` and for the steps of a written order. Until they are known the order waits, the formation goes on with what it does, and a question gets its answer later (battle-shaped.way-in-steps).
- One line asks the ground no more than 8,000 times (battle-shaped.looks-most); the front is filled first, then rank by rank, then those who wait, and whoever has no place by then counts in `NoRoom`.
- An error in stones or barrels ends only these two for the battle, and one line on the screen says so (battle-shaped.supplies-switch).
- Any other error in ours ends ours for this battle, stones and barrels excepted: every formation goes back to the game's own places at once, its own drag and scatter work as if ours weren't there, and one line on the screen says so.
- Work in a frame: at most 2 ms for ours together, stones and barrels with it, however many formations scatter at once; while I draw, 4 ms. A scatter that is still being worked out stands as the game's own until it is ready.

## 10. The proof without the game

Over the files of all castle maps at each wall level, and over the fields, villages and hideouts:
1. every place can be stood on, and is reached on foot from where the men come from;
2. no two men closer than section 2 says;
3. none where the enemy holds the ground;
4. on stairs and narrow ways nobody has to pass a man who stands already;
5. never fewer men free at the same moment than with the game's own line or scatter, for the same men at the same point;
6. every man has a place, and an infantry front has no gap wider than twice `Across` but where the ground has one.
Maps where one of these fails are named, with the reason.
