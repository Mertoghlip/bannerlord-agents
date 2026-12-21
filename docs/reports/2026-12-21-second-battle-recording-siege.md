# The second battle recording: a siege (Dec 21, 2026)

The second battle recorded by the read-only battle recorder (module 0.34.0, [docs/BATTLE-DISCOVERY.md](../BATTLE-DISCOVERY.md)): I stormed a castle with my own orders. It complements the field battle of the first recording ([2026-12-21-first-battle-recording.md](2026-12-21-first-battle-recording.md)).

## The battle

| | |
|---|---|
| **When** | Summer 18, 1089, 00:00 in the game; 19:28-19:36 on Dec 21 (run 20261214-0528-A) |
| **Where** | The storm of Tham Aeldir, a Dol Guldur castle. Scene `sturgia_castle_003`, a hand-made siege scene; sieges are never on generated ground. |
| **My side** | Kingdom of Arnor and Gondor, attacking. Aragorn general, Tactics 330, 2,148 men. Team AI `TeamAISiegeAttacker`, its only tactic BreachWalls. |
| **The enemy** | Dol Guldur's garrison, defending: 853 men, no lord and so no general. Team AI `TeamAISiegeDefender`, its only tactic DefendCastle. |
| **Length** | 337 s of battle time (5.6 minutes); 8 minutes of real time. |
| **Result** | Won. I lost 31 men, the garrison all 853 (the campaign counts 877 with its wounded). |

## Where it is

- **The full recording:** `%LOCALAPPDATA%\BannerlordAgents\data\Ah2auppicLLJ\battle-20261221-192817.jsonl`. It has 657 frames at 2 a second, 155 events and is 8 MB.
- **In the repository:** [second-recording/](../battle-discovery/second-recording/) holds:
  - the recording thinned to one frame every 2 s, every event kept: [battle-20261221-192817-every2s.jsonl](../battle-discovery/second-recording/battle-20261221-192817-every2s.jsonl);
  - its replay page: [battle-20261221-192817-every2s.html](../battle-discovery/second-recording/battle-20261221-192817-every2s.html).
- **What the pictures cannot show:** the walls and the gate. The recorder samples only the terrain's heights, so the castle shows as the high ground it stands on.

| | |
|---|---|
| ![start](../battle-discovery/second-recording/battle-20261221-192817-start.png) | ![contact](../battle-discovery/second-recording/battle-20261221-192817-contact.png) |
| **Start** (frame 58, 29 s): deployment over. The garrison on the castle's hill (two infantry groups holding key points, four archer groups on the walls); my infantry and archers below. | **First contact** (frame 336, 168 s): my infantry against the garrison's infantry at the walls. |
| ![inside the castle](../battle-discovery/second-recording/battle-20261221-192817-inside-the-castle.png) | ![turning point](../battle-discovery/second-recording/battle-20261221-192817-turning-point.png) |
| **Inside the castle** (211 s): the defence has just made a new group (t0f4) to kill the attackers inside, out of its key-point infantry, and sends it at my infantry. | **The end of the garrison** (frame 609, 304 s): the replay's "turning point", the minute in which the share of men swung most. |
| ![end](../battle-discovery/second-recording/battle-20261221-192817-end.png) | |
| **End** (frame 657, 337 s). | |

## Is the recording complete?

- **Every order I gave is there:** 85 order events through my controller after the start, in 36 moments.
  - 18 drag moves: each a Move, a LookAtDirection and a MoveToLineSegment, 13 of them with a width.
  - One order to push the **battering ram** (`FollowEntity`, target `BatteringRam`): the siege-object path, `SetOrderWithOrderableObject`.
  - 3 follow-me; 3 charge (the last for all seven formations); 2 advance, each on a named enemy formation.
  - 4 line, 4 shield wall.
  - AI off for all six of my formations at 7.6 s.
- **The game's own siege set-up, at 0.05 s, gave both sides the same defaults:**
  - AIControlOff, Mount, FireAtWill, ArrangementLine, StandYourGround and AIControlOn;
  - five unit transfers.

  The garrison's came through its own controller; mine through my controller for the orders and the game's own controller for the transfers.
- **The cross-check.** Every change of my formations' orders between frames has an order event, except 7, all in the last seconds: Charge became Stop on all seven formations. That is the game's own substitution once no enemy is left (`MovementOrder` turns a Charge with no enemies into a Stop), exactly as the reading found.
- **The AI's choices.**
  - Each team AI chose its one tactic at 0.1 s and never changed it.
  - 17 behaviour changes in all: 10 of the garrison's, 7 the initial suggestions for my formations.
  - The garrison's AI made 10 unit transfers through its own controller during the battle, besides the 5 at the start.
- **The recorder's cost:** a median 1.03 ms per frame written, 95th 1.54 ms, worst 9.17 ms (the first frame, with the ground's heights).
  - 16 frames or ticks over budget; 5,548 rays; no error.
- **The end line says "battle ended", not "won".** The game had not filled in the battle's result for this siege by the time the recorder ended. The campaign's battle list says won. The recorder should take the result when the game announces it.

## What the garrison's AI did in response to my moves

Frame numbers (`n`) and battle times (`t`) refer to the recording.

In a siege the team AI never switches tactic, so its reactions show only in the formations' behaviours and in how it moves men between formations.

1. **Its set-up, at 0.1 s** (DefendCastle):
   - both infantry groups (t0f0, t0f2) DefendCastleKeyPosition;
   - all four archer groups ShootFromCastleWalls.

   My team AI's BreachWalls suggested AssaultWalls for my infantry and SparseSkirmish for my archers. Those formations were mine (`ai` false), so the suggestion was only recorded, never carried out.
2. **My placement, n 15-114 (7.6-58 s).** I took my formations off the AI, then:
   - placed my archers in front of the walls;
   - sent the second infantry group to the battering ram (n 34);
   - put two infantry groups in shield wall;
   - had the guard follow me.

   The garrison did not react; its behaviours stayed as set.
3. **The archery duel, 30-180 s.** Before any contact my archers took 58, 50, 44, 69 and 63 men a half-minute off the walls: about 280 in all. I lost none.
4. **My advance, n 306 (156 s).** My first infantry advanced on the garrison's first infantry group (t0f0). Contact came at 171 s.
   - The garrison's AI then started moving men between its formations (orders through its own controller): from the first infantry group to the second at 179.6 s, from the archers of t0f5 into t0f3 at 186.6 s, and from t0f1 into t0f6 at 194.8 s. It was thickening the points under attack.
5. **Inside the castle, n 411 (210 s).** The garrison made a new group (t0f4) out of its first infantry group, with the behaviour **EliminateEnemyInsideCastle**, and sent it at my men who had broken in.
6. **My second group in, n 453-468 (232-239 s).** It charged and formed, then followed me in. My second advance at 249 s went at the garrison's archers (t0f1).
   - At 256.6 s the garrison's second infantry group left its key position to charge (DefendCastleKeyPosition → Charge) and went back 1.6 s later.
   - At 259.7 s the squad inside went back to holding a key point too.
7. **My general charge, n 528 (270 s).** All seven of my formations charged.
   - The garrison lost 164 and 112 men in the next two half-minutes.
   - Its last transfers (306 and 310 s) moved men from the second key-point group (t0f2) into the squad (t0f4).
   - The last defender fell at 337 s.

## Notes for the design

- **In a siege the AI's choices are not tactics.** They are its tactic's internal state, its behaviours and its unit transfers.
  - `TacticDefendCastle.CurrentTacticState` is public: ProperDefense, DesperateDefense, RetreatToKeep or SallyOut. The recorder should record it, and the siege attacker's `_tacticState`, by field.
  - The transfers are visible as orders through the game's own controller, and should be named as such in a replay.
- **The siege objects are reachable.** The battering ram order came through the same event, with the object's type. The recorder does not yet record the siege engines' state (built, moving, destroyed), the gate or the walls. That is what a commander of either side would need.
- **The garrison had no general.** A garrison with no lord has no general and no Tactics skill. Its tactic is the fixed DefendCastle whatever the skill, so in sieges the skill matters only through captains.
- **Cost:** about 1 ms per frame written with 3,000 men on the field, like the field battle.
- **The recorder's end result** must come from the game's announcement of the result, not from what the mission holds when it ends.
