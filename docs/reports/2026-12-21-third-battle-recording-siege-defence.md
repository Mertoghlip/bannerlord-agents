# The third battle recording: defending a castle, with the ground surveyed (Dec 21, 2026)

The first recording with the recorder's survey of the ground (module 0.34.2, [docs/BATTLE-DISCOVERY.md](../BATTLE-DISCOVERY.md) "The ground"). I defended Tham Aeldir, the castle I had taken in the second recording ([2026-12-21-second-battle-recording-siege.md](2026-12-21-second-battle-recording-siege.md)), against Rhûn, and left the battle before its end.

## The battle

| | |
|---|---|
| **When** | Autumn 2, 1089, 15:00 in the game; 20:59-21:25 on Dec 21 (run 20261214-0528-A, from my save `TEST A 20261210-2005 d55` of 20:01) |
| **Where** | The storm of Tham Aeldir, scene `sturgia_castle_003`: the castle I hold, now attacked. |
| **My side** | Kingdom of Arnor and Gondor, defending. Aragorn, Tactics 330, 900 men on the field at a time. Team AI `TeamAISiegeDefender`, DefendCastle. |
| **The enemy** | Rhûn, attacking. Lûthkan Khundolar, Tactics 330, 2,700 men on the field at a time. Team AI `TeamAISiegeAttacker`, BreachWalls. |
| **Reinforcements** | Both sides were refilled as men fell. |
| **Length** | 1,189 s of battle time (20 minutes). |
| **Losses** | Men taken off the field: mine 1,945, Rhûn's 3,175. |
| **The end** | I left the battle for the main menu at 21:25:47, with 771 of mine against 2,694 on the field, and loaded a save. The recording's end line says "battle ended" because there was no result to announce. |

- **An earlier attempt with 0.34.0:** the same defence was recorded at 20:14 (`battle-20261221-201417.jsonl`; 2,292 frames, closed when I left that battle too). It is not written up.
- **The crash:** the first try with 0.34.1 aborted the game as the battle loaded. It is recorded in docs/CHANGELOG.md and docs/BATTLE-DISCOVERY.md.

## The ground, as the recorder surveyed it

- **The survey:**
  - 14,043 points, one every 4.1 m (93 × 151);
  - whole 3.3 s after the soldiers appeared;
  - 34.4 ms of the game's thread in all, spread over 103 frames, so no frame was slowed.
- **What stands on the ground:** 982 points have something more than 1.5 m tall: the castle's walls and buildings, and rocks below the hill.
- **Water:** 2,817 points are under water, along the north edge of the map.
- **Where soldiers cannot walk:** 5,566 points have no walking map: the water, the walls' faces, the rocks, and some open ground.
  - **Checked against where soldiers stood** in ten frames early in the battle (about 12-16 s):
    - 93% of the soldiers sampled stood on ground marked walkable;
    - 346 stood on something tall, and those are my men on the walls, correctly on top of the walls;
    - 7% stood on ground marked not walkable.
  - So the walking-map test has some false "not walkable" points, likely where a 4 m point falls on an edge. 1,856 points of open ground with nothing on them are marked not walkable.
- **Places marked for the game's AI:** 24, all of the plain kind (Regional). This castle's map gives the defence no high ground or choke point of its own.
- **The castle and the siege:** 87 objects:
  - 38 wall sections (one already breached from my storm);
  - 2 gates (the outer gate of 15,000 hit points and the inner of 1,000);
  - the ram;
  - 2 towers;
  - 4 ladders;
  - the engines the scene has places for, most of them never set up.

## Where it is

- **The full recording:** `%LOCALAPPDATA%\BannerlordAgents\data\Ah2auppicLLJ\battle-20261221-205950.jsonl`. It has 2,287 frames and 2,882 events, and is 29 MB.
- **In the repository:** [third-recording/](../battle-discovery/third-recording/) holds:
  - the recording thinned to one frame every 10 s, with the ground and every event: [battle-20261221-205950-every10s.jsonl](../battle-discovery/third-recording/battle-20261221-205950-every10s.jsonl);
  - its replay page: [battle-20261221-205950-every10s.html](../battle-discovery/third-recording/battle-20261221-205950-every10s.html).
- **What the pictures show:** the survey. Shaded relief with contours, water, walls and buildings in dark brown, ground with no walking map greyed, and the siege's objects where they stood at each moment.

| | |
|---|---|
| ![start](../battle-discovery/third-recording/battle-20261221-205950-start.png) | ![tower destroyed](../battle-discovery/third-recording/battle-20261221-205950-tower-destroyed.png) |
| **Start**: my men inside the walls on the hill, Rhûn below with its siege kit. | **The tower destroyed** (frame 345, 176 s): my defence knocked it from 6,645 hit points to none between 108 and 176 s, before it reached the walls. |
| ![outer gate broken](../battle-discovery/third-recording/battle-20261221-205950-outer-gate-broken.png) | ![total attack](../battle-discovery/third-recording/battle-20261221-205950-total-attack.png) |
| **The outer gate broken** (frame 394, 200 s): the ram, hitting from 172 s, broke the 15,000-hit-point gate in 28 s. The inner gate (1,000) fell by 214 s. | **Total attack** (frame 1596, 824 s): Rhûn's BreachWalls went from "assault under ranged cover" to "total attack". |
| ![end](../battle-discovery/third-recording/battle-20261221-205950-end.png) | |
| **When I left** (frame 2287, 1,189 s). | |

## Is the recording complete?

- **Every change of my formations' orders has an order event.** There were 0 changes without one.
- **My orders:** 90 events through my controller, 6 of them the siege set-up defaults at the start; mine include 17 drag moves, 12 charges, a scatter and a follow-me. The game's siege set-up defaults at the start came through both controllers, as in the second recording.
- **The siege as events:** the objects' changes are all there, 52 events. Each ram stroke shows (Hitting, AfterHit), with the gates' hit points falling and both gates' destruction; the tower's hit points fall a tenth at a time to its destruction.
- **The stages:** Rhûn's change of tactic stage at 823.9 s is there. My DefendCastle stayed ProperDefense to the end.
- **2,662 unit transfers on my side through the game's own controller,** about two a second all battle. Men went back and forth between my archer groups and formation slot 6: 1,532 from slot 6 to slot 1, 537 from slot 3 to slot 6, 428 from slot 3 to slot 1.
  - In the field battle, slot 6 was the Bodyguards mod's guard, so that mod is the likely source. This is not proven.
  - These transfers are 92% of the recording's events.
- **The recorder's cost:** a median 1.35 ms per frame written, 95th 2.06 ms, worst 23 ms (the first frame).
  - 168 frames or ticks over budget, mostly with 3,600 men on the field, as in the other battles.
  - 15,392 rays; no error.

## Notes for the design

- **The ground can be known, cheaply.** The survey costs a few tens of milliseconds over a few seconds and gives a commander what the game's AI knows:
  - the walls and water;
  - where men can stand;
  - the gates and engines and their state.

  A design can count on it in sieges. On generated ground it still needs checking.
- **The siege is a race of objects.** Here the tower died before it touched the walls, and the ram broke both gates in 42 s. For a commander on either side these events are the decisions: where to aim the archers, when to sally, when to fall back to the keep.
- **The walking map needs care.** 7% of soldiers stood on points marked not walkable. A commander's reader should test a point's neighbours too, or use the game's own path test (`IsLineToPointClear`) for a route, rather than single points.
- **Mods that move men between formations** fill the record with transfers. A design should tell the game's own transfers from a mod's, and leave the guard formation out of any commander's hands.
