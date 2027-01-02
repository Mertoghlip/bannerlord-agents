# Contract: what my first battle against the agent changes (0.39.0)

Names and shapes only, on top of the contracts battle-talk, battle-runner, battle-spots, battle-after and recorder-counts. Where one of them says something else, this one counts. What must happen is in the entries that carry the note "From my first battle against the agent".

## 1. Files and paths

- Every path in a file between game and room is a full one: `ground.folder`, `about.plan_file`, `over.recording`. A text that begins with `..` or holds no drive or root is a fault.
- `BattleField.Full(string path)`: the full path; null for null or empty. No game types needed.
- When the map's files can't be used the battle room writes `<battle>\trouble.json`: `{"what": "map", "why": "<file and reason>"}`, once a battle; `"what": "spots"` when only the walking ground can't be read. The module says it on my screen once and in the log. The agent's message has a line under THE GROUND: `This field's files can't be used (<why>): no heights, woods or water are known, and find_spots and check_spot don't work here.` When only the walking ground is missing: `This field's walking ground can't be read (<why>): find_spots and check_spot don't work here.`

## 2. A castle's sides and things

- Sides are `left`, `middle`, `right`. In answers `gate` is understood too and means the side the outer gate is on. `side` of a thing is never `gate`. `BattleGround.GateSide`: that side; `"gate_side": "left"`.
- Names: `left wall`, `middle wall`, `right wall`. Of places found by code: `... on the left`, `... in the middle`, `... on the right`, `... far back`.
- The ram's `side` is the one it goes to.
- `"behind the <gate or wall>"` is in `things` only when it lies at least 3 m from that gate or wall. Else the name is unknown everywhere, also in orders.
- A stretch of a wall that lies less than 1 m above the ground outside or inside is no wall stretch and isn't told.
- `BattleThing.Room` (`"room": 22`): how many men have ground there in ranks, for a stretch of wall; left out where it isn't known.
- An engine of its own without an order has the state `the game chooses`. `BattleThing.CanHit` (`"can_hit": ["their archers 3"]`): the formations and things of the other side it could hit now; own engines only, empty when none. Left out while nobody works the engine: the game asks its gunner.

## 3. A formation

New fields of `BattleFormation`; left out when not known.

| Field | JSON | What |
|---|---|---|
| `double[] Centre` | `centre` | the middle of its block, `[ahead, beside]`; both sides |
| `double[] Block` | `block` | the block's width and depth (m), turned the way it faces; both sides |
| `string Nearest`, `double? Gap` | `nearest`, `gap` | the nearest formation of the other side and the ground between the two blocks; both sides |
| `int? There` | `there` | men who stand at the place its order names; null when it names none |
| `int? Room` | `room` | how many have ground at that place; null when not known |
| `bool? Arrived` | `arrived` | it has arrived there |
| `int? OnWall` | `on_wall` | in a siege: its men who stand on a wall |
| `int? MovedOn` | `moved_on` | men it has had who are in other formations now |
| `bool? Retreats` | `retreats` | its order is a retreat |
| `BattleFelled Felled` | `felled` | what brought its men down so far: `{"arrows": 110, "engines": 35, "hand": 7, "other": 0}` |

- `ClearShot` and `FriendInWay` are gone, from the class, the files and the message.
- `Speed` and `Heading` come from the men's own movement (the middle one of a sample), not from the formation's middle.
- `contact`: `Gap` at most 15 m. So a formation in contact always has a `gap` of 15 m or less, unless `nearest` is another one that is nearer still.

```csharp
/// The ground a formation's men really stand on. No game types.
internal static class BattleBlocks
{
    /// men: x, y one after the other, on the map. facing: a unit vector. Those far from all the others are left out.
    /// Gives middle x, middle y, width, depth; null without men. One man: 1 x 1 m.
    internal static double[] Of(IList<double> men, double[] facing);
    /// The men of a formation who stand at a place. men: x, y, z one after the other. place: x, y, z, where the middle of the front rank belongs.
    /// width, depth: the ground its ranks would cover. Height counts only with height = true (sieges).
    internal static int There(IList<double> men, double[] place, double[] facing, double width, double depth, bool height);
    /// there of men, with room for so many (null: for all).
    internal static bool Arrived(int there, int men, int? room);
    internal const double Within = 3, Share = 0.7;
}
```

`BattlePlaces.Middle` and `BattlePlaces.Gap` go by `Centre` and `Block` where they are known, else as before. So `distance`, `nearest_distance`, `coming`, `near`, `in_contact` do too. `width` and `depth` in expressions stay those of the planned ranks.

- `bool? NoMore` (`no_more`): too few stand there to have arrived, and nobody more comes: at least five, for ten seconds (`BattleGathering`, for each formation by itself). A formation that has once arrived at that place is never told so there again: who is missing later fell or fights. For `hold side` the place that counts is where the game sends the men at the moment, not the middle of the side.

## 4. A moment

`BattleMoment`: `int Fallen, TheirFallen, TheirToCome, ToEngines, TheirToEngines` (-1 not known; `fallen`, `their_fallen`, `their_to_come`, `to_engines`, `their_to_engines`): men of either army fallen since the battle began (one who panicked and is then struck down counts for the formation he ran from), still to come, and of the fallen those brought down by an engine. `double[] NewMenAt` (`new_men_at`): where its new men arrive; null until the first have come.

`general` is null once he has fallen or left, whatever happens to his number afterwards.

## 5. When it is woken

```csharp
internal BattleDesk(double leastGap, double quietMost, double silence, double lostShare, double armyShare = 0.15, int leastLost = 10);
```

- Counted since the last `Sent` (before the first one: since the first `Look`), from the moment given to the last `Look` before it.
- A formation: `lost / (men then + joined since)` at or above `lostShare`, and `lost` at least `leastLost`. Lost are `Fallen` and `Fled`; of a formation whose `Retreats` is true now or was true at the last wake only `Fallen`. A formation that wasn't there then has 0 men then, and all its `Had` have joined.
- The army: the same over all its formations together, those gone since included as far as their numbers were known, with `armyShare`.
- Never with a number of -1.
- Words: `infantry has lost 128 of its 383 men since the last wake`, `your army has lost 193 of its 1263 men since the last wake`.
- These reasons aren't kept: they are worked out anew at each `Look`, and stand after the others.

## 6. What has changed

New lines and endings of `Changes`:
- after a line about men lost, when `Felled` of both moments is known: `; brought down by arrows and javelins 110, engines 35, weapons in the hand 7, something else 1` (only those above 0, in this order).
- `infantry 2 has lost its captain, Dramthak`
- `archers has arrived: 150 of its 178 men stand at its place`; with less room than men: `archers has arrived: 20 of its 178 men stand at its place, there is no ground for more`. Once `Arrived` has become true.
- `archers: only 34 of its 100 men got to its place, nobody more comes`, and `; there is ground for 60` when that is fewer than it has. Once `NoMore` has become true.
- `your new men arrive at [221, -29]`: once `NewMenAt` is known.
- `BattleField.Fate`: `: of the 618 men it has had 3 fell, 122 fled and 493 had gone to other formations`; the last part only when it isn't 0.

## 7. Written orders

- `BattleWritten.Read(string json, out List<string> faults, string name = null)`: `name` is used when the definition has none.
- A setting or a remembered name may be called like a function (`near`, `distance`, ...), not like one of the names or one of its own kind already there.

## 8. Places beside a formation

- Inside a castle a place beside, before or behind a formation is allowed in every order, also in the steps of a written one, and so are points a rule works out from formations (`near`, `not_behind`, `spot`, `place` when it was given beside a formation). `BattleSpot.Of` stays set on such a point with `Point`; its height is that formation's.
- Metres that the agent itself writes mean the ground there: the yard's level first, else the formation's, else the bare ground, and never a place on a wall. Where men can't stand, the nearest ground within 15 m is taken and told. If there is none: `nobody can stand on the ground at [140, 3] or near it; a place on a wall is named, not given in metres`. A placing in metres inside a castle works the same way, without looking round.
- `BattlePlaces.Beside(where, by, of, width, depth, self)`: with `self` true (the formation goes by itself) it is `by` metres from where its front stands now, without any width or depth.

## 9. The end

`over.result` in words, for whoever reads it: `you won`, `they won`, `you retreated`, `they retreated`, `the walls are lost, and enough of your men got away to the keep: a fight there follows, which you don't command`, on the stormers' side `the walls are won, and enough of theirs got away to the keep: a fight there follows, which you don't command`, `it ended undecided`, `it was left before it was decided`. Never a word of the game's code, also not of a battle from before 0.39.0.

The page after a battle says it from my side: my lieutenant's `you` is me.

## 10. The agent's message

- A place that wasn't in an earlier message of this conversation comes once in a table NAMED PLACES FOUND SINCE, with the columns of NAMED PLACES; new column `men who have ground there`.
- `Fallen so far` names only the army of which it is known; of an unknown one nothing is said.
- YOUR FORMATIONS: without the two columns on clear shots. New: `at its place` (`150 of 178`; when fewer have ground there than it has men, `22 of 178, ground for 22`), `on the wall`, `its men stand` (`24 x 30 m about [160, -20]`; only when that lies more than 8 m from the planned ranks' middle or is more than half as wide or deep again).
- `nearest of theirs` and `nearest of yours` are the module's `nearest` and `gap` when they are there.
- Under the armies: `Fallen so far: yours 1050 (30 to engines), theirs 61 (61 to engines)` and `Still to come: yours 3017, theirs 8900`.
- With more than 12 places, archers' posts included, their names stand only in the large picture of the castle, whatever size large is set to. The first message of a battle that shows a castle has the large pictures, for my lieutenant too. In the others each is a point, and those that an order in force names are written on.
- Engines: new column `could hit now`.
- NAMED PLACES, and gates and walls in the table of the castle: new column `height, m`, on the same scale as the formations' height; in a siege only.
- When the castle marks no place to wait behind a gate or a section of wall, whole or breached: `No place to wait is marked behind: outer gate, right wall. The place of a gate or wall is in the opening or close behind it.`

**How wide a gate or a breach is** (battle-siege.opening-width, breach-least, gate-least; from Jan 2, 2027). `CastlePlace` has a field more: `public double Opening`, metres, for the kinds `gate` and `breach`: the walking ground across the narrowest line (`Width`), but at least 3.0 at a breach and 2.2 at a gate; 0 for every other kind. `width` of such a place in a wake and in `NAMED PLACES` is `Opening`. Where it is more than `Width`, rounded to a tenth, `Says` ends with `, so wide men get through in a press, and 1.7 m of it is ground for ranks`. Everything else goes by `Width` as before: `"width": "fit"`, `Deep`, `PlugFiles`, `PlugMen`, `Ends`, and the places themselves. Both numbers are compared as rounded: with 2.97 m of ground at a breach both read 3.0, and nothing is added.

**How a castle's places are asked for.** `src/Common/CastlePlaces.cs`, namespace `BannerlordAgents.Common`, no game types, from a map's own files only:

```csharp
public static class CastlePlaces
{
    public static List<CastlePlace> Find(string sceneFolder, string levels, ICollection<int> closed, IList<KeyValuePair<string, double[]>> known, IList<string> knownSides, int most, double seconds, out string fault);
}
public sealed class CastlePlace
{
    public string Name, Kind, Side, Says;    // Kind: gate, breach, stairs, passage, wall walk narrows, wall stretch. Side: left, middle, right, far
    public double X, Y, Z, Width, Opening, Deep;
    public double[] Facing, Ends;            // a unit vector; x, y, x, y of the narrowest line's two ends
    public int PlugFiles, PlugMen, Line, Room;
}
```

- `levels`: such as `level_2 siege`. `closed`: the groups of walking ground that are shut in this battle. `known` with `knownSides`: gates and wall sections by the game's names, each with x, y, z and its side; a place there takes that name; both may be null. `fault`: null when all went well. It never throws.
- **A gate** is a `game_entity` in `scene.xscene` with a script `CastleGate`, or one whose `prefab` (or `old_prefab_name`) contains `castle_gate_`. Its line is the narrowest across the walking ground from 2 m before its place to 2 m behind it, along the way the entity faces. A gate without ground there makes no place.
- **A breach** is a `game_entity` with a script `WallSegment`, whose variable `SideTag` (or a tag `wall_segment_left` or `wall_segment_right`) names the side, and which is breached: `closed` holds the number in `_onSolidWallGenericNavmeshID`, or one of `_underDebrisOutsideNavmeshID`, `_underDebrisInsideNavmeshID`, `_underDebrisGenericNavmeshID` that isn't the number of ground over the rubble as well. The ground over the rubble has the numbers in `_overDebrisOutsideNavmeshID`, `_overDebrisInsideNavmeshID`, `_overDebrisGenericNavmeshID`. Its line is the narrowest through the middle of that ground. A breach without such ground makes no place, and `fault` says `the breach on the left has no ground in the file`.
- So `Width` is never 0, and no opening is told by its least width alone.

## 11. The recording

- Header `version` 5. Every formation row has `z`; in a siege `up`, its men on a wall. Every frame has `az`: the height of each man in `a`, in the same order. `gc`: true when the game tidied its memory during the frame; such a frame isn't counted in `over_budget`.
- A count's row has `sight`: five numbers, how many of its men with something to shoot had each of the game's answers 0 to 4 about their target.
- Older recordings lack all of these, and every tool still reads them.

## 12. Settings (battle.txt)

| Line | From the start |
|---|---|
| `battle_wait_unplaced` | `on` |
| `battle_wait_least` | 200 (0 to 2000) |
| `battle_lost_share` | 0.25 |
| `battle_army_share` | 0.15 (0.05 to 0.9) |
| `battle_least_lost` | 10 (1 to 200) |

## 13. After a walk through ten sieges

- **Whoever holds a castle's place keeps it.** A formation holds a named place once at least five of its men stand there (all, when it has fewer). Whatever then ends its order, it stays there with a `go` to that place: its next order is refused, there is none, a `then` was `stop`, or it is stopped or given back while a written order runs. A `work` at a gate, a ladder, stones or an engine, a `leave` or a `stop` given from such a place doesn't give it up either: the others stay there meanwhile, and when the work is over it goes on holding it. With `work` on a ram or a tower the whole formation goes along and gives the place up (battle-siege.goes-along); when that work is over, or the machine destroyed, it holds where it stands, also when some of its men are still at the old place (not built yet: 0.39.0 still goes back when five are). Only `storm` that ends with "no way" stands where it is. With fewer men there, it stands where it is, as before.
- **In the middle of a fight for a side**, when the step is a charge or a work and names no place, the place meant is the side's own, for `storm`, `hold side` and `take back`. There the men are counted as for the side itself (`BattleCastleSide`: 15 m, 3 m up or down, not outside a shut gate).
- My own hand touches no man's place, as before.
- **`go` to a castle's named place has ended** (`then`, `done`) only when at least five of its men stand there (all, when it has fewer), besides what held before: men who queue below a wall haven't arrived.
- **My click on a ram, a tower or an engine** ends what kept it from calling a crew (`leave`, `alone`).
- **On my side** a written order whose step gives `storm`, `hold side` or `take back` is refused as a whole: `step "x": "storm" can't stand in a written order; give it as an order of its own`.
- **Arrivals:** a step or an order that names no place ends what is watched. An end with "no way" is told as `stuck` only for `storm` and `take back`; for any other order as `broken`.
- **Whose engine it is**, on my side only. An engine that men aim whom I don't command, another lord's or an allied army's, is refused: `men who aren't yours work ballista 2`. In another lord's army one that nobody works is refused too: `none of your men work ballista 2, and in another lord's army only what they work is yours`. For `leave`, and `work` with `alone`, all who work the machine count, and the same words are used. Plain `work` stays allowed. When others' men take over an engine that aims as I had it said, it chooses for itself again and I am told (`broken`): `ballista 2 chooses for itself again: men who aren't yours work ballista 2 now`.
- **A placing for which there is no room** changes nothing of the formation: shape, width, order, and whether the game's AI leads it. The words end with `; it stays as it was`.
- **`battle_wait_least`**: with fewer men than that in the enemy's army, those still to come included, no loading waits, whether I place my men or not. The agent is asked and leads as soon as it answers; places it names become marches. The trial isn't touched by it.

## 14. After the storm of Dale (0.40.0)

**A side's place** (battle-siege.side-place, led-wall-named). `BattleSiege.PlaceOf(side)` gives the name of the place where that side is held and won, for `storm`, `hold side`, `take back`, for `BattleCastleSide.Place`, and so for who stands there and who has won it. In this order:
1. the outer gate, when it is on that side;
2. the breached wall the map marks for that side;
3. the wall that the side's tower or ladders lead to (`IPrimarySiegeWeapon.TargetCastlePosition`), when that wall has a place to stand. Of several the one with the highest `SiegeWeaponPriority`. What works counts (not destroyed, not `IsDeactivated`) or has done its work (`HasCompletedAction`), else one that is destroyed. A machine or ladder that isn't set up counts for nothing;
4. the first wall or gate of that side with a place to stand; null when there is none.

- A wall without a side of its own in the map (`WallSegment.DefenseSide` not set) to which a tower or a ladder leads gets that machine's side and the next free name: `left wall`, or `left wall 2` when there is a `left wall`. It has them whether the machine is set up or not. Walls the map does give a side keep it, whoever leads there. It is listed like any wall, and `behind the left wall 2` as well when the map marks a waiting place.
- `BattleThing.LedBy` (`led_by`) of a wall: `the left tower`, `the left ladders`, `the left tower or the left ladders`; of the outer gate `the ram`; null when nothing leads there. What the game has switched off for good (`IsDisabled`, not destroyed) doesn't count: once the fight has begun only what the stormers chose is left. The page shows it in the column `what leads there`.
- When a ladder stands, or a tower's way ends, more than 30 m from the wall's mark (battle-siege.far-off), that is said with it: `the left tower, which lands 159 m from this mark, at [120, -40]`; ladders `stand`. The side's place stays at the mark.
- Two sides can have the same place. Who holds it on my side pushes ladders off and shuts gates on both.

**An engine that aims at a place** (battle-siege.empty-spot, spot-near, empty-told), for the enemy's agent and for my lieutenant. A place is a point in metres, a spot, or any named place, a wall's too. Gates and engines are no places.
- It shoots only while a man of the other side is within 10 m of the point it aims at, height counted, who isn't running away. That is looked at when the rules are read (`look_every`), so until the first look after the order it doesn't shoot. With `"hold": true` nothing changes.
- The same aim given again (same target, or a place within 1 m, and the same `hold`) is told `as before` and changes nothing: neither the count of shots nor what was told.
- `BattleSpotWait` (no game types): `Look(somebody)` gives true when whoever commands it is to be told that it waits, false that it goes on, null for nothing. Each once for one order: the first wait, and the first going on after a wait. An order that finds somebody there at once tells nothing. `Waits` is true until the first look.
- Told: `catapult 2 aims at [40, 10] and waits with its shots: nobody of theirs is within 10 m of it. It goes on by itself when somebody is`, and `catapult 2 aims at [40, 10] and shoots now: some of theirs are there`. On my side `nobody of the enemy's` and `some of the enemy's men`. The enemy's agent is woken by the first and reads the second in its next message; both reach me through my lieutenant (`broken`).
- The engine's line says `aims at [40, 10] (waits: nobody is there)` while it waits. When something stands in its way that is said instead, and after ten seconds it still gives the order up, as before.

**Ram and tower** (battle-siege.goes-along): what section 13 says is built now. `work` on a ram or tower keeps no place, whoever stands there.

**A garrison fights to the end** (battle-siege.to-the-death, no-retreat-there, told-to-the-end). Meant is the enemy's agent when it holds a castle or town that is stormed; not a battle in the open, not one in which it storms, never my lieutenant.
- `"do": "retreat"` is refused: `a garrison fights to the end: there is no "retreat" here`.
- As a next order, however deep in the chain, it is left out with all that would follow it; the order before it is given, and it is told: `<order>: the "retreat" that was to follow is left out, a garrison fights to the end: there is no "retreat" here`. That is told also when the rest is what the formation does already.
- A written order with a step that gives it can't be started: `its step "x" gives "retreat", and a garrison fights to the end: there is no "retreat" here`. One it writes there is kept for other battles, and that is told instead of `can be used`.
- `BattleGarrison` (no game types) holds these: `Not(order)`, `Not(written order)`, `Cut(order)`.
- What the agent reads for such a battle (`Room.Instructions(language, true)`) offers no `retreat` and says nothing of the keep. It says that a garrison fights to the end. My lieutenant's text is as before. What it reads in the open and in a storm of its own: contract battle-retreat, section 2.
