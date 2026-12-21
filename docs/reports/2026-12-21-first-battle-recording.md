# The first battle recording (Dec 21, 2026)

The first battle recorded by the read-only battle recorder (module 0.34.0, [docs/BATTLE-DISCOVERY.md](../BATTLE-DISCOVERY.md)): a field battle I fought in my A game, giving my own orders throughout.

## The battle

| | |
|---|---|
| **When** | Summer 6, 1089, 19:00 in the game; 18:20-18:59 on Dec 21 (run 20261214-0528-A, from my save `TEST A 20261210-2005 d55` of 18:15) |
| **Where** | A field battle on generated ground, scene `scn_generated_terrain1` (the generated-battlefields mod's ground from the campaign map) |
| **My side** | Kingdom of Arnor and Gondor, defending. Aragorn general, Tactics 330, 900 men on the field at a time. |
| **The enemy** | Dol Guldur, attacking. Zulgor general, Tactics 330, 2,700 men on the field at a time. |
| **Reinforcements** | Both sides were refilled from their parties as men fell (TFAOMFixes streams them one for one). |
| **Losses** | Men taken off the field over the whole battle (killed, knocked out, fled): mine 1,448, theirs 12,770. |
| **Length** | 1,981 s of battle time (33 minutes); 38 minutes of real time. |
| **Result** | I won; the enemy's last formations retreated and were destroyed. |

- **Enemy Tactics 330:** the enemy general has the same Tactics as Aragorn, so Dol Guldur's team AI had the full attacker set: Charge, FullScaleAttack, RangedHarrassmentOffensive, FrontalCavalryCharge and CoordinatedRetreat.
- **Why 330:** most likely, at some time, TFAOMFixes' `tfaomfix.match_hero lords` copied my skills onto every lord. That is worth knowing before any comparison battle.

## Where it is

- **The full recording:** `%LOCALAPPDATA%\BannerlordAgents\data\Ah2auppicLLJ\battle-20261221-182057.jsonl`. It has 3,821 frames at 2 a second and 584 events, and is 40 MB, so it is not in the repository.
- **In the repository:** [first-recording/](../battle-discovery/first-recording/) holds:
  - the recording thinned to one frame every 10 s, every event kept: [battle-20261221-182057-every10s.jsonl](../battle-discovery/first-recording/battle-20261221-182057-every10s.jsonl), 1.4 MB;
  - its replay page: [battle-20261221-182057-every10s.html](../battle-discovery/first-recording/battle-20261221-182057-every10s.html). Open it in a browser; `#n=<frame>` opens at a frame.
- **Making the replay:** `python scripts/battle-replay.py <recording> --every 2` (one frame a second, a 20 MB page) for watching the whole battle; `--every 20 --agents 100 --trim-out <file>` for the thinned copy.

| | |
|---|---|
| ![start](../battle-discovery/first-recording/battle-20261221-182057-start.png) | ![contact](../battle-discovery/first-recording/battle-20261221-182057-contact.png) |
| **Start** (frame 49, 24.5 s): deployment over. Dol Guldur in the north on FullScaleAttack, its infantry already marching (dashed: where each Move points); my lines in the south. | **First contact** (frame 227, 113 s): my cavalry under Aragorn into the enemy general's formation, its bodyguard and its infantry. |
| ![enemy charge](../battle-discovery/first-recording/battle-20261221-182057-enemy-charge.png) | ![turning point](../battle-discovery/first-recording/battle-20261221-182057-turning-point.png) |
| **The enemy's all-out charge** (frame 1334, 700 s): every Dol Guldur formation on ChargeToTarget, coming down on my position; my cavalry in the column I had just ordered. The battle turned here. | **The collapse** (frame 3221, 1,662 s): the replay's own "turning point", the minute in which the share of men swung most. Dol Guldur retreating with 88 men on the field. |
| ![first rout](../battle-discovery/first-recording/battle-20261221-182057-first-rout.png) | ![end](../battle-discovery/first-recording/battle-20261221-182057-end.png) |
| **First "rout"** (frame 3152, 1,640 s): an ordered retreat, not a panic. | **End** (frame 3821, 1,981 s). |

## Is the recording complete?

- **Every order I gave is there.** The file has 165 order events through my controller (path `player`):
  - 6 at 0.04 s are the game's own deployment defaults, given through my controller before I touched anything: AIControlOff, Mount, FireAtWill, ArrangementLine, StandYourGround and AIControlOff.
  - The other 159 are mine, in 69 moments: 42 drag moves (each a Move, a LookAtDirection and a MoveToLineSegment), 9 follow-me, 6 advance, 4 widths, 3 fire at will, 3 hold fire, 3 line, 3 shield wall, 1 column, 2 mount, 1 dismount, 1 stand, 1 charge and 1 AI off.
- **The cross-check.** I compared every change to my formations' orders between frames (movement, target place, target, arrangement, facing, firing, form) with the order events between those frames. Every change of my own formations has one.
  - The only changes without an event were in slot 6: 46 changes, 44 of them a new target. Slot 6 is not mine to command: it is the Bodyguards mod's guard around Aragorn (`BehaviorProtectVIPAgent`), run by the game's AI all battle.
- **The AI's tactic changes are there:** 8 in all.
  - 5 are Dol Guldur's.
  - 3 are my own team's AI, which keeps choosing tactics for the one formation it still holds, the guard.
- **Formation behaviour changes:** 339, of which 336 are the enemy's.
- **The game's own unit transfers** appear as 27 orders through the enemy's master controller.
- **Over budget: 176 times.** The budget is 2 ms per frame written, 0.5 ms between frames.
  - 125 frames took over 2 ms, mostly in the first minutes with 3,600 men on the field.
  - 51 game frames between recorded ones took over 0.5 ms (worst 2.55 ms).
  - The worst, 21.2 ms, was the first frame: it includes the one-off reading of the ground's heights (49 × 49 points).
  - Median 0.96 ms per frame written, 95th 1.77 ms.
  - The cost grows with the men on the field: a median of 0.48 ms with about 500 on the field, 0.92 ms with 2,000 and 1.39 ms with 3,600.
  - It also grows with the sight rays: 0.47 ms with none, about 1 ms with 8 to 12. There were 33,899 rays in all, about 9 a frame.
  - No error was logged.

## What the enemy's AI did in response to my moves

Frame numbers (`n`) and battle times (`t`) refer to the recording.

- **What these responses are.** The game re-picks a tactic only on its 5-second timer, by weights computed from the whole battle, and each formation re-picks its behaviour on its own half-second tick. So the responses below are what followed my moves, not proof that my moves caused them.
- **My own team's AI.** Its tactic changes (DefensiveRing at 24.5 s, DefensiveEngagement at 104.9 s, Charge at 773.2 s) steered only the guard formation.

1. **Deployment, frames 0-48.** From 0.1 s, at a power ratio of 2.75 in its favour, Dol Guldur's team AI chose **FullScaleAttack**:
   - infantry Advance;
   - archers Skirmish;
   - both cavalry wings Stop, then ProtectFlank once the AI started ticking at deployment's end (24.5 s);
   - horse archers MountedSkirmish;
   - the general's formation and its bodyguard ProtectGeneral.

   While I placed my lines (n 16-62), its archers went from Skirmish to SkirmishLine (about 30 s).
2. **My cavalry raid, n 221 (115 s).** I led my cavalry myself (follow-me on t0f4). It hit the enemy general's formation (t1f8), its infantry and its bodyguard (contacts at 117-138 s).
   - Within 10 s both enemy cavalry wings went from ProtectFlank to TacticalCharge.
   - The general's formation went Charge → PullBack → General.
   - Dol Guldur lost 561 men in minute 2 and 458 in minute 3. I lost 111 and 143, my worst minutes before the end.
3. **My advance, n 462-469 (242-246 s).** I moved my infantry and ordered infantry and cavalry to advance.
   - The enemy infantry went from Advance to CautiousAdvance, and its archers back to SkirmishLine.
   - At 245.8 s (n 468) its tactic changed from FullScaleAttack to **RangedHarrassmentOffensive**, with the power ratio at 2.64. That tactic's weight grows with the ranged share, and the ranged share was growing: by 600 s its archers (1,206) outnumbered its infantry (1,067), as reinforcements arrived. On-field men rose from 2,393 at 317 s back to 2,672 at 473 s.
4. **My cavalry and horse archers repositioned, n 909-916 (478-481 s).**
   - Its infantry went to TacticalCharge.
   - Its cavalry wings flipped between TacticalCharge and Flank within seconds.
   - Its archers flipped between Skirmish and ScreenedSkirmish.
5. **My shield wall and loosing, n 1101-1117 (578-587 s).** Its archers kept swapping between SkirmishLine and ScreenedSkirmish, several times in those ten seconds.
6. **The turn, n 1282 (672.8 s).** I had just put my cavalry in column and moved it (n 1268-1272). Seven seconds later Dol Guldur's team AI switched to **Charge**, at a power ratio of 2.47, and every formation went to Charge (ChargeToTarget).
   - In minutes 11 to 13 it lost 790, 978 and 741 men, against my 141: 1,090 of its infantry and 726 of its archers between 660 s and 800 s alone.
   - It never got its strength back. With reinforcements streaming in, it kept feeding men into the fight and lost about 380-560 a minute for the next quarter of an hour.
7. **My general charge, n 2027 (1,061 s).** All six of my formations charged. At 1,134.5 s Dol Guldur's tactic went back to **FullScaleAttack**, with its power ratio down to 1.37.
8. **The collapse, n 3074 (1,600.8 s).** At a power ratio of 0.72 it chose **CoordinatedRetreat**.
   - Forty seconds later its formations "routed": 750 of t1f2's men running at morale 90.
   - That is the retreat tactic's run for the border, not panic. The recorder's `rout` event fires on any running away, ordered or not.
   - The battle ended at 1,981 s (n 3821).

## Notes for the design

- **The team AI changed tactic only 5 times in 33 minutes.** Each change came at a power-ratio level (2.75, 2.64, 2.47, 1.37, 0.72), not on a particular move of mine. Its choices followed the strength figures; the formations' behaviours did the reacting.
- **The formation AI flaps.**
  - The enemy's right cavalry (t1f2) changed behaviour 107 times: 44 between TacticalCharge and Flank, 35 within 2 s of the change before.
  - Its archers changed 71 times (23 within 2 s), its horse archers 68 times (30 within 2 s).
  - The shortest gap was 0.4-0.5 s, one formation AI tick. The ×2 bonus for the current behaviour does not stop two close scores from trading places.
- **Reinforcements change the picture.** On-field strength stayed near the cap long after the enemy had lost the battle, so its power ratio fell slowly and its retreat came late. An agent commanding it would see the same counts.
- **Sight.** The stand-in saw an enemy formation 18,000 times and found one hidden 21,793 times. Rays between formation centres over generated ground are blocked more often than seen, which needs a check: dips at the centres, rays too low, or the terrain really between them.
- **Cost.** At 2 Hz the recorder sits at about 1 ms per frame written with 2,000-3,600 men on the field. 10 Hz with rays would not fit the budget. A commander's reader would read formations at 10 Hz and the soldiers' pass spread over frames.
- **Small things to fix in the recorder or the tool:**
  - Battle times carry float noise (e.g. `2.6800000667572021`).
  - The replay's "turning point" picks the biggest one-minute swing, which here was the collapse, not the turn.
  - `rout` should tell an ordered retreat from a panic (`IsRunningAway` with or without the retreat behaviour).

## Not done yet

- **The second recording,** a battle where I let my troops follow the game's AI (or charge), for comparison.
