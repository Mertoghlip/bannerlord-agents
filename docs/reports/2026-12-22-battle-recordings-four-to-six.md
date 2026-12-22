# Battle recordings four to six: two castle defences won and a field battle, with every recording kept whole (Dec 22, 2026)

Three more battles recorded with module 0.34.2, which surveys the ground ([docs/BATTLE-DISCOVERY.md](../BATTLE-DISCOVERY.md) "The ground"). All were in my A game (run 20261214-0528-A), loaded at 22:10 on Dec 21 from my save `TEST A 20261210-2005 d55`. The two shorter tries of Dec 21 that were not written up are kept beside them.

From this push on, every recording is in the repository whole, gzipped. That is 0.3 to 5.6 MB each, against 5 to 40 MB unpacked. `scripts/battle-replay.py` reads a gzipped recording as it is.

## All eight recordings

| Folder | Recorded | Battle (date in the game) | Length | Result | Men lost: mine / theirs | Recorder per frame: median / 95th / worst |
|---|---|---|---|---|---|---|
| [first-recording](../battle-discovery/first-recording/) | Dec 21, 18:20 | Field battle on generated ground against Dol Guldur (Summer 6, 1089) | 1,981 s | won | 1,448 / 12,770 | 0.96 / 1.77 / 21.2 ms |
| [second-recording](../battle-discovery/second-recording/) | 19:28 | My storm of Tham Aeldir, held by Dol Guldur (Summer 18) | 337 s | won | 31 / 853 | 1.03 / 1.54 / 9.2 ms |
| [partial-recordings](../battle-discovery/partial-recordings/) (201417) | 20:14 | My defence of Tham Aeldir against Rhûn (Autumn 4, 17:00), on 0.34.0, with no ground survey | 1,196 s | I left the battle | 1,932 / 3,910 | 1.22 / 2.01 / 20.5 ms |
| [third-recording](../battle-discovery/third-recording/) | 20:59 | My defence of Tham Aeldir against Rhûn (Autumn 2, 15:00) | 1,189 s | I left the battle | 1,945 / 3,175 | 1.35 / 2.06 / 23.1 ms |
| [partial-recordings](../battle-discovery/partial-recordings/) (212749) | 21:27 | The same defence, again | 185 s | I left the battle | 2 / 4 | 1.54 / 2.24 / 7.9 ms |
| [fourth-recording](../battle-discovery/fourth-recording/) | Dec 22, 00:05 | The same defence, again, with my bow's arrows made ballista bolts | 1,698 s | won | 209 / 6,064 | 1.33 / 2.06 / 21.5 ms |
| [fifth-recording](../battle-discovery/fifth-recording/) | 00:41 | Rhûn's second storm of Tham Aeldir (Autumn 3, 21:00) | 1,672 s | won | 232 / 6,197 | 1.29 / 2.01 / 28.1 ms |
| [sixth-recording](../battle-discovery/sixth-recording/) | 01:33 | Field battle on generated ground against Dol Guldur (Autumn 7, 15:00) | 298 s | won | 172 / 1,986 | 1.39 / 2.29 / 7.4 ms |

- **"Men lost"** counts every man taken off the field over the whole battle: killed, knocked out, or gone (fled, or left in a retreat). Both sides were refilled as men fell, so a side can lose more men than it had on the field at once.
- **Every recording closed with its end line**, and none logged an error.

## Fourth: the defence of Tham Aeldir, won

| | |
|---|---|
| **When** | Autumn 2, 1089, 15:00 in the game; 00:05-00:38 on Dec 22. The same start as the third recording, from the same save. |
| **Where** | Tham Aeldir, scene `sturgia_castle_003`. |
| **My side** | Kingdom of Arnor and Gondor, defending. Aragorn, Tactics 330, 900 men on the field at a time; DefendCastle. I carried the Bow of the North, whose arrows have hit like ballista bolts since 22:10: 2,000 damage, on through every man they hit and through shields (docs/CHANGELOG.md, 22:10 entry). The fixes mod's log said "ballista arrows armed" at 00:05:04, as the battle loaded. |
| **The enemy** | Rhûn, attacking. Lûthkan Khundolar, Tactics 330, 2,700 men on the field at a time; BreachWalls. |
| **Length** | 1,698 s of battle time (28 minutes). |
| **Losses** | Mine 209 (11 killed, 198 knocked out). Rhûn's 6,064 (508 killed, 3,634 knocked out, 1,922 gone in its retreat). |
| **The end** | "player won", from the game's announcement. |

**The siege as events:**
- **The tower:** hit from 36 s, destroyed at 103 s, before it reached the walls.
- **The ram:** lost 6,000 of its 6,650 hit points in 23 s (55-78 s) and was destroyed at 138 s, before it reached the gate.
- **The outer gate:** hit from 147 s, with the ram gone, and broken at 244 s. It lost about 1,500 hit points every 9 s. The recording does not say what hit it.
- **The inner gate:** held until 1,480 s, when it opened with 984 of its 1,000 hit points. It was beaten down to 90 by 1,538 s.
- **Rhûn's tactic:** BreachWalls went to total attack at 1,091 s. At 1,541 s its stage became Retreating, and its main formation ran "on an order" at morale 97 (988 men running at first, 37% of it). No formation of Rhûn's routed.
- **The game's own transfers:** 862 of the 938 orders on my side were unit transfers between my formations, as in the third recording.

**Beside the third recording**, the same battle from the same start:

| | Third (Dec 21, 20:59) | Fourth (Dec 22, 00:05) |
|---|---|---|
| Rhûn's tower destroyed | 176 s | 103 s |
| Rhûn's ram | broke both gates by 214 s | destroyed at 138 s, before the gate |
| Outer gate broken | about 200 s | 244 s |
| Men lost, mine / Rhûn's | 1,945 / 3,175 in 20 minutes | 209 / 6,064 in 28 minutes |
| End | I left | won |

Two things changed between them: the bow, and my own play. The recorder does not note whose blow took each man, or what hit a siege object, so it cannot say how much of the difference is the bow. That is open question 9 in docs/BATTLE-DISCOVERY.md.

| | |
|---|---|
| ![start](../battle-discovery/fourth-recording/battle-20261222-000517-start.png) | ![tower destroyed](../battle-discovery/fourth-recording/battle-20261222-000517-tower-destroyed.png) |
| **Start**: my men inside the walls on the hill, Rhûn below with its siege kit. | **The tower destroyed** (103 s), short of the walls. |
| ![outer gate broken](../battle-discovery/fourth-recording/battle-20261222-000517-outer-gate-broken.png) | ![total attack](../battle-discovery/fourth-recording/battle-20261222-000517-total-attack.png) |
| **The outer gate broken** (244 s), after the ram was gone. | **Total attack** (1,091 s). |
| ![retreat](../battle-discovery/fourth-recording/battle-20261222-000517-retreat.png) | ![end](../battle-discovery/fourth-recording/battle-20261222-000517-end.png) |
| **Retreating** (1,541 s): Rhûn's formations leave on its tactic's order. | **The end** (1,698 s): 5 of Rhûn's men left on the field. |

## Fifth: Rhûn's second storm, won

| | |
|---|---|
| **When** | Autumn 3, 1089, 21:00 in the game; 00:41-01:14 on Dec 22. |
| **Sides** | As in the fourth: 900 of mine against Rhûn's 2,700 on the field at a time. |
| **Length** | 1,672 s (28 minutes). |
| **Losses** | Mine 232 (12 killed, 220 knocked out). Rhûn's 6,197 (604 killed, 3,829 knocked out, 1,764 gone in its retreat). |
| **The end** | "player won". |

- **Both gates were whole again at the start:** the outer gate at 15,000 hit points and the inner at 1,000. The game had mended them since the storm the day before.
- **The tower:** hit from 44 s, destroyed at 80 s.
- **My fire mangonels:** Rhûn's engines destroyed both, at 107 s and 497 s.
- **The ram:** hit from 92 s. It reached the outer gate at 172 s and beat it from 15,000 hit points down to 6,173 in 16 s, then was destroyed at 190 s. The outer gate held to the end.
- **The inner gate:** opened at 424 s and shut at 447 s, with no damage.
- **Rhûn's tactic:** total attack at 778 s, then Retreating at 1,334 s. Its men ran on an order, at morale 93 to 100, in waves until 1,647 s. Again no formation routed.

| | |
|---|---|
| ![start](../battle-discovery/fifth-recording/battle-20261222-004117-start.png) | ![tower destroyed](../battle-discovery/fifth-recording/battle-20261222-004117-tower-destroyed.png) |
| **Start.** | **The tower destroyed** (80 s). |
| ![ram destroyed](../battle-discovery/fifth-recording/battle-20261222-004117-ram-destroyed.png) | ![total attack](../battle-discovery/fifth-recording/battle-20261222-004117-total-attack.png) |
| **The ram destroyed** (190 s) at the outer gate, which held. | **Total attack** (778 s). |
| ![retreat](../battle-discovery/fifth-recording/battle-20261222-004117-retreat.png) | ![end](../battle-discovery/fifth-recording/battle-20261222-004117-end.png) |
| **Retreating** (1,334 s). | **The end** (1,672 s). |

## Sixth: a field battle on generated ground

| | |
|---|---|
| **When** | Autumn 7, 1089, 15:00 in the game; 01:33-01:38 on Dec 22. |
| **Where** | Generated ground, scene `scn_generated_terrain1`. |
| **Sides** | I attacked Dol Guldur's Grok: 1,960 of mine against 1,633. |
| **Length** | 298 s (5 minutes). |
| **Losses** | Mine 172 (11 killed, 161 knocked out). Dol Guldur's 1,986 (271 killed, 1,715 knocked out). |
| **The end** | "player won". |

- **The survey:**
  - 22,801 points, one every 5.6 m (151 × 151), in 37.9 ms of the game's thread spread over 125 frames.
  - 8 places marked for the game's AI: 4 of high ground and 4 openings. The castle had 24, all of the plain kind.
  - A ring of 28 wall pieces on a hill, the scene's ruin, which the survey lists as wall sections.
- **Tactics:**
  - Dol Guldur: DefensiveEngagement, then FullScaleAttack at 148 s and Charge at 223 s.
  - My side's team AI, which runs beside my orders: RangedHarrassmentOffensive at 58 s, FrontalCavalryCharge at 228 s, Charge at 264 s.
- **My orders:** 15 moves, 6 advances and 5 charges.

| | |
|---|---|
| ![start](../battle-discovery/sixth-recording/battle-20261222-013322-start.png) | ![contact](../battle-discovery/sixth-recording/battle-20261222-013322-contact.png) |
| **Start.** | **First contact.** |
| ![turning point](../battle-discovery/sixth-recording/battle-20261222-013322-turning-point.png) | ![end](../battle-discovery/sixth-recording/battle-20261222-013322-end.png) |
| **The turning point**: both sides charging, after my side's charge at 264 s. | **The end** (298 s). |

## The two short tries

In [partial-recordings/](../battle-discovery/partial-recordings/), each with its whole recording and a replay page, and no pictures:

- **20:14 on Dec 21:** a defence of Tham Aeldir against Rhûn on Autumn 4, 17:00. It was recorded on 0.34.0, before the ground survey (header version 1), and closed when I left after 20 minutes.
- **21:27 on Dec 21:** the Autumn 2 defence again. I left after 3 minutes and loaded a save.

## What they add to the discovery

- **Rhûn's storms ended by its own tactic, not by its men's morale.**
  - Both times BreachWalls went from total attack to Retreating, and its men ran on an order at morale 93 to 100. The recorder marks those as retreats, not routs.
  - In neither battle did a formation of Rhûn's rout.
  - So against the game's attacker a defence wins when the attacker's tactic gives the storm up.
- **The game mends a castle's gates between storms of one siege.** Both were whole a day after the outer gate fell.
- **Generated ground carries marked places a commander could use:** high ground and openings. The castle's map had only plain ones.
- **The recorder held as before:**
  - median 1.29 to 1.54 ms per frame;
  - the worst frames 7 to 28 ms;
  - 37 to 292 frames or ticks over budget per battle;
  - each survey 31 to 38 ms of the game's thread, spread over 100 to 125 frames;
  - no error in the five new recordings.
- **What it cannot say:** whose blow took a man, or what hit a siege object. Open question 9.

## Where it is

- **The whole recordings:** `battle-<time>.jsonl.gz` in each folder of [docs/battle-discovery/](../battle-discovery/), the first three included. The originals are in `%LOCALAPPDATA%\BannerlordAgents\data\Ah2auppicLLJ\`.
- **The replay pages:**
  - one frame every 10 s for the long battles (`-every10s.html`);
  - one every 2 s for the short ones (`-every2s.html`);
  - each with the ground and every event.
- **To replay a whole recording:** `python scripts\battle-replay.py docs\battle-discovery\fourth-recording\battle-20261222-000517.jsonl.gz --out <folder>`.
