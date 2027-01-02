# Known faults in the tooling

## The freeze (Dec 6, 2026)

From run 20261205-1200-C2 on, every remaining test run uses the same tooling: module 0.28.1, war room 0.23.5, the same order library and the same instructions for each arm. The setup before each run stays the same too: the own-tool library index restored (md5 `0f4d18f7db8e`), the enemy-edge file moved aside, and the rivals left to the game's AI. Keeping it fixed makes the runs comparable with each other.

A fault found during these runs is not fixed in code. It goes in this file instead, with the run, the day, an example from the records and how often it happens. The final report lists these faults as next steps.

Each fault gets these sections:
- **What happens**
- **Example**
- **Why** (the cause in the code)
- **How often**
- **Earlier fixes**, when some were made
- **Fix to make**
- **How to check the fix**

The counts come from the runs' `events.jsonl` notices (`%LOCALAPPDATA%\BannerlordAgents\runs\<run>\`), the hourly world records (`live\<campaign>\<load>\frames\`), the war room's call logs and the agent's conversations.

**Two sets of tools (Dec 7).** The freeze still holds for the playerless test runs: they keep the frozen tools (git tag `frozen-0.28.1`, the builds kept in `C:\BannerlordArchive\agents-tooling\frozen-0.28.1`), so the series compares like with like. The games I play against the agents get a second set, module 0.29.0 and war room 0.24.0, with every fault below fixed; each entry says so in its first line, with what the fix left out where it left something. Module 0.29.1, the same night, added entry 68 and put harass's danger on the march clock; module 0.29.2 (Dec 7) adds only the undo of the playerless switch, no fault fix. So at the end the play set is module 0.29.2 and war room 0.24.0. Left out, each said in its entry: 56 only partly; 64's short names (Claude Code refuses them before the war room sees them, so the instructions give the whole names); 40's one lift for every order on a siege; 28's look at the hourly copy's own cost; and raid, which still weighs danger the old way until I choose its window, 3 or 6 hours (entry 47). `scripts\tooling.ps1` switches between the two sets; `arm.ps1` picks the right one by arm, and `autopilot.ps1` always puts in the frozen one (docs/RUNS.md, "Two sets of tools"). Faults found in later playerless runs still go in this file; faults found in my games are fixed in the play version.

**The freeze lifted (Dec 10).** The 200-day series ended on Dec 8. From Dec 10 every run, the playerless ones included, uses the fixed set: `arm.ps1`, `autopilot.ps1` and `overnight.ps1` take `-Tools fixed|frozen`, fixed by default, and `-Tools frozen` repeats a series run on the frozen set. The entries below stay as the record of the frozen tools: where one says the playerless test runs keep the frozen tools, it means the series' runs.

Faults fixed before the freeze are in `docs/CHANGELOG.md`. For example, the 41 faults found in run 20261125-2341-C2 were fixed in module 0.25.0. This file lists the faults still open in the frozen tools.

## How these faults were found

- I found entries 1 and 2 on Dec 6 while looking at why lords sat sheltered in Gwígar, days 67 to 72 of run 20261205-1200-C2.
- Later on Dec 6 I went over the whole of that run again, in four parts:
  - the module's own logs, alarms and errors;
  - what the agent saw and how the war room behaved, from its conversations and call logs;
  - whether each order did what its text says, checked against the hourly world records;
  - whether the facts and forecasts the agent was given were true, checked against the same records and the battle results.
- Every finding was traced to the code that causes it. I checked the main ones in the code myself.
- The counts run to about day 190 of 200. The run finished on day 200, at 19:38 on Dec 5, after 7.6 hours. Where earlier runs are counted, they are 20261130-2001-C2 and 20261130-0840-C2.
- I found entry 37 on Dec 6 when doctrine run 20261205-2232-C2 stopped at day 77 during its memory restart.
- "Checked and found working", at the end, lists what was looked at and found right, so the faults can be read against it.
- On Dec 7 I went over doctrine run 20261205-2232-C2 and facts-only run 20261206-0712-C2 the same way, in the same four parts, to day 200. The summary's last two columns count the earlier faults in those runs; "–" means not counted. Entries 38 to 67 are new. A few counts that rest on the module's step trace stop early, where that log hit its size cap (entry 59).
- Where two of my checks disagreed (whether entry 51 is a real leak), I settled it from the world records.
- On Dec 23 the records of 12 series runs and the code were gone over again. That reopened entries 1 and 2, corrected entry 73 and added entries 74 to 76. Entry 77 came the same day, from doctrine run 20261223-0606-C2. Entry 78 came that evening, from my A game. The counts in them come from that check; the causes were read in the code of module 0.34.2.
- I found entry 68 just after the fixes: moving harass to the march clock for module 0.29.1 showed an in-and-out loop in a smoke check, and the same loop was already in the doctrine run's records (day 150, Irongap).

## Summary

Weight:
- **High:** the fault cost battles, lords or a decision, or misled the agent at a key moment.
- **Medium:** it wasted lords' time or the agent's attention, or made answers late.
- **Low:** wording, false alarms or cost.

| # | Fault | Weight | Facts run 20261205-1200-C2 | Doctrine run 20261205-2232-C2 | Facts run 20261206-0712-C2 |
|---|---|---|---|---|---|
| | **Orders in the field** | | | | |
| 1 | Guards go in and out of a castle without leaving it | High | 38% of come-outs back inside within 12 hours | 41% | 37% |
| 2 | A guard's chase flees from the enemy he chases | High | 291 chases broken off; in at least 72 the target itself tipped it | 575 broken off; the target tipped at least 109 | 530; at least 86 |
| 3 | The storm guard and the lift rule time a relief differently | Low | Checked: no harm in this run | No harm: 16 of 16 storms won | No harm: 12 of 12 storms won |
| 4 | Guards strike enemies beyond their reach and chase ones they can't catch | High | 65% of 2,460 strikes never fought; about 460 lord-days lost | 63% of 4,274 strikes; about 760 lord-days | 66% of 4,812; about 890 lord-days |
| 5 | A strike begun and broken off in the same hour | Low | 105 of 300 "out of his area" break-offs | 166 of 494 | 147 of 627 |
| 6 | A strike counts partners who are off chasing other enemies | Medium | 40% of strikes; 2 parties lost alone | 44%; none lost alone | 42%; 1 lost alone |
| 7 | Resting and garrison lords ride out to relieve fights | Medium | 41 rides by lords at a median 22% of their ranks | 15 rides (14 by garrison lords) | 62 rides (56 by garrison lords) |
| 8 | A guard who leads an army never weighs an enemy | Medium | Alenon's army of 1,750 stood blind for 16 days | 205 guard hours held by army leaders | 65 |
| 9 | "The siege was broken" while the siege still stands | High | 5 of 7 such notices false; lords dropped mid-siege | 2 of 4 false | 9 of 9 false; a second way found |
| 10 | Food trips begun from days away; "done feeding" when time ran out | Low | 19 trips from 48+ hours away | 55 trips | 29 trips |
| 38 | A relief ride takes a lord out of shelter into the army he sheltered from | High | – | 29 rides from shelter; Legolas taken, Rúni's 290 men lost | 13 rides from shelter |
| 39 | Harass turns back before it reaches its place | Medium | Not used | 11 of 18 orders | Not used |
| 40 | A siege lifted by its bar is begun again by the same siege's late lords | Medium | – | 1 siege: 3 camps in 18 hours | 3 sieges |
| 41 | The general safety rule lets a lord out on his way to shelter, then sends him back | Medium | – | 245 re-shelters; 1,344 lord-hours | 48; 259 lord-hours |
| 42 | A gift's "then" is dropped, and the agent believes a gift ends the giver's order | Medium | – | 30 of 30 dropped; about 54 passages | 19 of 19; about 47 passages |
| 43 | A join order to a lord who leads no army is accepted, then fails | Low | 0 | 11 lords; about 250 lord-hours | 0 |
| 44 | Food trips counted as failed after the game fed the lord | Low | – | 64 of 82 trips | 64 of 83 |
| 45 | A move to a looted village is given again every hour | Low | 66 | 174 | 62 |
| 68 | Harassers go in and out of a castle every few hours | Medium | Not used | Irongap, day 150: 4 lords in and out for about 20 hours, 16 lines | Not used |
| | **What the agent is told** | | | | |
| 11 | A battle's measured rates take in the hour a relief joined | High | A winning battle at Stranding forecast as a loss; a false lesson written | 2 of 93 rates off; no verdict flipped | 1 of 79; none flipped |
| 12 | battle_odds shows enemies seen days ago as "near it, in about 1 hours" | High | 77 of 78 holding questions held a false claim; the agent learned to distrust the tool | 99 of 100 holding answers false | 75 of 77; the agent never doubted them |
| 13 | Fight lengths forecast too long; relief notices overstate the need | Medium | A third of relief rides came after the fight ended | 35% of rides too late; Garthness fell 2 days before the forecast | 39% of rides too late |
| 14 | An enemy town besieged far from our lands counts as out of sight | Medium | The 15-day siege of Stranding with no garrison figures | None | None |
| 15 | The 40-party list cuts enemy lords before caravans, and the tools read the cut list | Medium | Enemy lords cut in 52% of hours | 61% of hours | 33% of hours |
| 16 | battle_odds refuses one of our besieged holdings named alone | Low | 8 of 196 calls | 4 of 232 | 2 of 143 |
| 46 | Battle forecasts leave out enemy lords fighting a battle close by | High | – | 17 of 163 answers; one "every way you win" became the loss of 9 lords | 9 of 98 |
| 47 | "Could reach him within N hours" counts enemies at the guard's own pace | High | – | 24% of such notices; Rhûn's host "hours" away when 1–3 days | 18% |
| 48 | The files flag "taken prisoner" for any line with the word "prisoner" | Medium | – | 26 of 27 flags false; one false belief | 9 of 9 false |
| 49 | A vote wake comes before the files list the vote's options | Medium | – | 2 blind wakes; 3 votes too late | 1; 2 |
| 50 | "Won battles on record" counts every run of the campaign | Low | Every such line | 109 lines | 58 lines |
| 51 | An out-of-sight party's page gives its live name and leader | Low | – | 0 | 8 books (one party) |
| 52 | The engagement tool treats a target already fighting our lords as a fresh fight | Low | – | 4 of 56 | 1 of 58 |
| | **The war room and the agent's wakes** | | | | |
| 17 | Lords with no order don't wake the agent | High | 113 stretches never put to the agent, the worst about 38 hours | 221 never put, the worst 73 hours | 86, the worst 61 hours |
| 18 | Lords called into an army are put to the agent as having no order | Low | 62 of 388 lords asked about; 34 orders refused | 19 of 148; 38 refused | 25 of 103; 8 refused |
| 19 | A wake that comes during a handover is answered about a day late | Medium | 12 of 19 handovers | 17 of 29 | 9 of 17 |
| 20 | A failed review is not tried again | Medium | 2 reviews missed for about 45 hours each | 1 review and 1 wake not retried | None |
| 21 | After each game launch, reviews are told orders take 16 hours | Medium | 12 reviews; the agent planned around it | 15 reviews | 19; the agent planned around it |
| 22 | Fresh-book requests time out; the rest of the call uses older data | Medium | 97 requests withdrawn | 130 | 94 |
| 23 | The same notice is repeated once per lord | Low | 7.1% of all text sent to the agent | 12.7% | 12.7% |
| 24 | The chronicler costs a fifth of the run and is hardly read | Low | $28.72 of $143.85; one page read | $28.56 of $178.98; none read | $31.36 of $135.85; one read |
| 53 | The handover point counts the instructions, so the doctrine agent hands over almost twice as often | Medium | 19 handovers | 29 handovers | 17 handovers |
| 54 | Lords named as partners in another's order count as ordered for 12 hours | Medium | – | 8 lords for 49 hours; 7 money orders | 5 money orders |
| 55 | After a restart, the answer to the last wake before the save is refused | Medium | 0 | 7 orders refused; 4 sieges never ordered again | 0 |
| 56 | A new conversation's opening runs at the normal map pace, and wakes wait | Medium | – | 4 wakes waited 56 in-game hours | No alarm |
| 57 | Warnings about the agent's own caution 0 wake it | Low | – | 1 wake | 9 wakes |
| | **The module's helper, checks, alarms and counters** | | | | |
| 25 | The module's helper stalls 10–18 s on each poke's look-up pages | Low | Orders up to 18 s late | 6 alarms; up to 12 s (mostly saves) | 1 alarm; up to 13 s (mostly saves) |
| 26 | The fog check raises false alarms | Low | 199 alarms, none a real leak | 356 alarms, none a real leak | 262; one real leak (entry 51) |
| 27 | "Order stuck" fires when a lord comes out of a battle | Low | 11 of 19 alarms | 15 of 42 (13 more: entry 58) | 7 of 16 |
| 28 | The slow-call alarm limit sits at the hourly copy's own median | Low | 2,043 alarms | 1,869 | 1,523 |
| 29 | The session summary's counters mislead | Low | Every run | Every run | Every run |
| 58 | "Order stuck" fires for lords going into a besieged holding | Low | 3 of 19 alarms | 13 of 42 | 0 |
| 59 | The module's detailed log stops at its 200 MB cap | Low | – | Blind from day 176 | Blind days 96–114 |
| 60 | A tool check is answered "could not be read" while its file is still being written | Low | – | 0 | 1 |
| | **The test-run scripts** | | | | |
| 37 | The memory restart can stop the whole run: the game is started again before its old process has gone | Medium | 1 restart; it went through | The run stopped at day 77; carried on by hand | 2 restarts; both went through |
| 61 | A memory restart can save and quit during a handover; the hand restart killed the opening review | Medium | 0 of 1 | 1 of 1 | 0 of 2 |
| 62 | Memory restarts fire on the daily save's own memory peak | Low | 1 of 1 | 1 of 1 | 2 of 2 |
| 30–36, 63–67 | Small wording faults (table below) | Low | | | |

Entries 69 to 78 came after these three runs, so they are not in the table. Entries 1 and 2, marked fixed in the play version on Dec 6, are open again since Dec 23.

---

# Orders in the field

## 1. Guards go in and out of a castle without ever leaving it

**Open again (Dec 23).** I marked it fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6), but the share of come-outs back inside within 12 hours hardly moved: 37% before the fixes, 34% after, in a check of the records of 12 series runs. The fix ended one cause and left another; see "Since the fix" below.

**What happens.** Guard lords sheltering together in one holding come out, take one step outside, find themselves too weak and go back in within an hour or two. They do this over and over while a single enemy lord they would beat together waits nearby.

**Example.** Run 20261205-1200-C2, Gwígar, days 67 to 72 (Summer 4 to Summer 9, 1088).
- Four lords sheltered there, strength 3,781 together:
  - Tíli, Lashonek and Alvar, one guard group ordered to guard Westoft;
  - Alenon, under his own order to guard Gwígar.
- For most of those days the only danger was one Rhûn lord, Chagun, at about 2,080. He spent the time riding around a village just outside.
- The lords came out 16 times in 124 hours, and each time they were back inside within one or two hours. One such return: "Strength 2,076 could reach Tíli within 10 hours, against your side's 972; sheltering in Gwígar."
- The agent was told that Lashonek had stayed inside for four days, and gave no order about it.

**Why.** The check that lets a lord out and the check that sends him back count different sides.
- **Inside**, a guard counts every guard lord in the same holding (module 0.25.5, `World.Friends`). The come-out check therefore sees all four, and Chagun looks small.
- **One step outside**, lords still inside count for nobody unless they follow him. Lords under a different order never count for each other in the field, because their orders aim at different places. So the lord counts alone, or with a partner who came out at the same hour.
- The lords also come out each on his own clock, so the group is never outside at the same time.

**How often.** Share of come-outs that were back inside within 12 hours:

| Run | Back inside within 12 hours |
|---|---|
| 20261125-2341-C2 (before the Nov 26 fixes) | 41% |
| 20261127-0430-C1 | 35% |
| 20261130-0840-C2 | 29% |
| 20261130-2001-C2 | 42% |
| 20261205-1200-C2 (to day 72) | 41% |

Recounted over the whole run on Dec 6, a slightly different way (every come-out followed by a shelter within 12 hours, to day 189):
- 20261205-1200-C2: 38%; 46% to day 72 and 34% after.
- 20261130-2001-C2: 45%.
- 20261130-0840-C2: 34%.

**Earlier fixes.** Each covered a narrower case:
- **0.13.14 (Oct 30):** followers count inside the same holding, but only while both are inside.
- **0.25.0 (Nov 26):** the danger range a lord went in with is kept while he is inside.
- **0.25.5 (Nov 27):** guard partners inside a holding count each other. This ended stays of weeks (stays of five days or more fell from 207 to 53), and it also made this in-and-out loop: before it the lords stayed in; since it they come out and go straight back.

I judged those fixes by the long stays alone and did not count the quick returns again.

**Fix to make.** Count the same side for coming out as for staying out:
- either guards sharing a holding come out together and count together outside for their first hours,
- or the come-out check counts only the lords who would come out with him.

**Since the fix (Dec 23).** The two sides still differ, now between coming out and striking (module 0.34.2, the same in the series' 0.31.4):
- **Coming out and riding the loop** weigh the danger against the group: `strength_out()` and `side_strength(me)` count the guards who came out with him (`defend.json` lines 66, 147 and 150).
- **On a strike**, the shelter rule weighs it against `fight_side(foe)` (`defend.json` line 125; `Runner.StrikeSide`, `Runner.cs:2981`). That counts only the lords aimed at the very same enemy, those marching with him, and those riding his loop within 6 of him, which often leaves him alone.
- So a guard comes out because the group is strong enough, goes at an enemy, is counted without the group and is sent back in.

**Fix to make now.** Weigh the danger against the same side in the come-out rule, on the loop and in the strike. This goes with entry 2, whose fix brought in `fight_side`.

**How to check the fix.** The share of come-outs back inside within 12 hours, beside the long stays.

## 2. A guard on a chase flees from the very enemy he is chasing

**Open again (Dec 23), in part.** I marked it fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6). The enemy he chases no longer counts as a danger, and strikes that reach a fight rose from about 31% to 39% (the records of 12 series runs). But the danger is now weighed against `fight_side(foe)`, often the lord alone, while he came out counting his group, so the two fixes contradict each other and guards still go back in: see "Since the fix" in entry 1.

**What happens.** A guard decides to attack an enemy at good odds. During the chase, the guard order's own danger check counts that same enemy as a threat and counts the guard alone, so he breaks off and shelters.

**Example.** Run 20261205-1200-C2.
- About day 69, the decision to attack: "Alenon goes at Chagun: about 4 hours to reach it and 9 of fighting; the enemies who could be in it by its middle or end are 38% of your side."
- An hour later: "Strength 2,076 could reach Alenon within 10 hours while he chased Chagun; sheltering in Gwígar."
- 2,076 was Chagun himself.
- The same on day 40: "Strength 1,596 could reach Finduilas within 10 hours while he chased Vrâkmug". 1,596 was Vrâkmug.

**Why.** The two steps weigh the fight differently.
- **The decision to strike** (`fight_odds`) counts the friends who can be at the fight.
- **The chase step of `defend`** (`Library/defend.json`, state `strike`) shelters on `threat_near(me, pace * hs) >= side_strength(me) * shelter_at`:
  - `threat_near` leaves no one out, so the enemy being chased counts;
  - in the field, `side_strength` is the lord alone unless others march with him.

The general safety rule (`Runner.Safety`) has long left out the order's target, and since 0.25.0 the enemy a step waits for. This check is the order's own, so neither exclusion applies to it.

**How often.** Chases broken off to shelter:

| Run | Chases broken off |
|---|---|
| 20261125-2341-C2 | 523 |
| 20261127-0430-C1 | 1,006 |
| 20261130-0840-C2 | 522 (484 to day 189) |
| 20261130-2001-C2 | 742 (679 to day 189) |
| 20261205-1200-C2 (to day 189) | 291 |

Of the 288 in this run where both the danger and the target's strength are known:
- in at least 72 (25%), the danger without the chased enemy would have stayed under the shelter bar, so the target itself sent the guard in;
- in 9, the danger was no bigger than the target alone.

This is a lower bound, because it counts the guard's side as his own strength only.

**Fix to make.** In the chase step, leave out the enemy being chased (and those already in the strike's own weighing) and count the same side the strike was decided with. Entry 6 is a fault in that side itself, so fix the two together.

**How to check the fix.** The number of chases broken off where the danger was the target itself, before and after.

## 3. The storm guard times a relief to the walls, the lift rule to the camp (checked: no harm in this run)

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The two rules that watch our sieges time an enemy relief differently.
- The rule that lifts a siege (`World.ReliefComing`, changed in 0.28.1) takes the sooner of the relief's time to the gate and its time to the nearest lord in our camp.
- The storm guard, which decides whether a storm may go ahead, still times each relief to the gate (`World.cs:1650`, inside `StormReckon`).

**Example.** Imnagath, Spring 1088 (day 40): six enemy lords worth 2,156 could reach our camp within the 92-hour storm, but the gate only after it, so the storm guard left them out. That was the largest such case.

**Why.** 0.28.1 changed only the lift rule (`World.cs:826-833`, `846`).

**How often.** I checked all 22 "storm is clear" decisions.
- In 13 of them, 1 to 6 enemy lords could reach the camp within the storm but the gate only after it. They were worth 111 to 2,156 strength, each under about 3% of the relief the guard was already counting (7,264 to 36,092).
- None of it mattered:
  - All 18 storms the kingdom fought were won.
  - The three big battles at our camps (Gwígar day 59, Felegoth day 125, Stranding day 180) were all won.
- The reverse, a storm held back that should have gone ahead, cannot happen while relievers come one by one.
- The guard's storm lengths match the real storms: Erebor 176 hours forecast against 164 real, Caras Laerolin 165 against 181, Irongap 147 against 145.

**Fix to make.** Time the storm guard's relievers by the sooner of gate and camp, so both rules agree.

**How to check the fix.** No "storm is clear" decision while an enemy lord could reach the camp within the storm.

## 4. Guards strike enemies beyond their reach and chase ones they cannot catch

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The guard order says it strikes enemies within `reach_hours` of his own march, 10 hours by default. It picks targets by straight-line distance. It then states and weighs the march by road to where the target stands now, but never checks that against the reach, and never asks whether the target is faster. Many strikes are stated at 15 to 30 hours, and the guard gives up after 6 hours with no closer.

**Example.**
- Day 4: "Simir goes at Mirkwood Stalkers: about 24 hours to reach it…".
  - Six hours later: "Simir gave up the chase of Mirkwood Stalkers: no closer in 6 hours."
  - That night he went at them again: "about 15 hours".
- Day 102: "Haldir goes at Corsairs of Umbar: about 23 hours to reach it", then "gave up the chase… no closer in 6 hours".

**Why.**
- `Library/defend.json:75` and `:77` pick the target within a straight line of `pace * reach_hours` (`Runner.cs:2818`, `2916`; `World.cs:239`).
- The time the strike states and weighs, `t0 = hours_to(foe)` (`defend.json:98`; `World.cs:450-459`), is the road march to where the target is now.
- The decision step (`defend.json:104-109`) never compares `t0` with `reach_hours`, and nothing weighs whether the target moves away faster.

**How often.**
- In this run, 869 of 2,460 strikes (35%) led to a fight with the target. By the time stated:
  - up to 5 hours: 49%;
  - 5 to 10 hours: 43%;
  - over 10 hours: 20%.
- 526 strikes ended "gave up the chase", 518 of them without a fight. When the target was a lord, it was faster than the guard in 81% of these.
- Strikes stated at over 10 hours: 38% here, 44% in 20261130-2001-C2, 39% in 20261130-0840-C2. It is long-standing.

**Effect.** 11,140 lord-hours went on strikes that never fought, 5,416 of them on strikes beyond reach. That is about 460 lord-days away from the guard's loop and holding, and about 1,000 extra notice lines for the agent.

**Fix to make.**
- Require `t0 <= reach_hours` before striking.
- Refuse a target moving away at least as fast as the guard, or weigh an intercept time.
- Better still, pick targets by march time instead of straight line.

**How to check the fix.** Strikes stated beyond `reach_hours` fall to 0, and the share of strikes that fight rises from 35%.

## 5. A strike begun and broken off in the same hour

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The rules that choose a target check only how far the target is from the holding or the guard's current stop. The chase step also checks how far the guard himself is. So a guard already outside his area starts a strike and breaks it off at once. The target is skipped for 6 hours, then picked again.

**Example.** Day 9, both in the same hour:
- "Gaín goes at Mirkwood Stalkers: about 6 hours to reach it…"
- "Gaín broke off the chase of Mirkwood Stalkers: it would lead out of his area. Back to the loop around Mazôglod."

Gaín stood about 84 map units from Mazôglod.

**Why.** `defend.json:75` and `:77` test only the target's distance. `defend.json:115` breaks off when the guard is beyond `pace * reach_hours * 1.5` of both the holding and the stop.

**How often.**
- 105 of 300 "out of his area" break-offs came within an hour of the strike, 40 of them in the same hour.
- The same lord and target repeated in 28 pairs; Tyaska went at the same deserter band 13 times.
- Earlier runs: 81 of 233 and 96 of 257.

**Fix to make.** Give the target rules the same own-distance test as line 115, or have the guard ride back into his area before weighing anyone.

**How to check the fix.** No out-of-area break-off within an hour of a strike.

## 6. A strike counts partners who are off chasing other enemies

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A guard's "goes at" weighing counts every lord whose order guards the same holding and who could join in time, even if that partner is chasing a different enemy. The guard then fights alone. It is the same kind of fault as the Nov 25 finding "the rules are right, the inputs are wrong".

**Example.**
- Day 164: "Silivren goes at Thrulza … 72% of your side".
  - That is 1,490 against Silivren 593 + Táli 728 + Ulf 749, one guard group for Glad Thaw.
  - But Táli and Ulf had gone at Gundabad Orc Raiders 1 and 3 hours earlier.
  - Silivren fought alone, 563 against 1,470, and lost his whole party of 362 men.
- Day 10: "Ráni goes at Olghûr … 74%". He fought alone, 352 against 1,074, and lost all 143 men.

**Why.**
- `side_strength` (`Runner.cs:2821-2828`) counts the order's objectives.
- The objectives include the order's own place (`Runner.cs:2003-2013`).
- So `World.cs:613-618` counts any lord holding an order for the same place.

**How often.**
- 318 of 805 checkable strikes at enemy lords (40%) counted partners.
- Of the 103 of those that fought, 14 fought alone: 13 won anyway, 1 lost.
- Of all 933 strikes that fought their target, 926 were won. Of the 4 lost while outnumbered, 2 trace to partners counted this way.

**Fix to make.** For a strike, count only partners whose current target is the same enemy, or who march with the guard.

**How to check the fix.** Replay Silivren's hour: the enemy should come to about 250% of his side, not 72%.

## 7. Resting and garrison lords ride out to relieve fights

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- The rest order says the lord "stays until" healed and full. The garrison order says he "goes inside… and stays there".
- The rule that sends lords to relieve a fight takes them out anyway.
- Resting lords even go to fights their side "should win alone".

**Example.**
- Day 114: Amarië was resting in Mount Gram with 92 of 647 men. "Amarië rides with all haste to relieve Ulf… 773, against 367. Your lords there should win alone; he goes so they win it bigger".
- Day 120: Feren was pulled out of rest at Dale with 57 of 672 men.

**Why.**
- `Runner.cs:1576-1580` puts `rest` on the list of orders free to ride.
- `Runner.cs:1587-1597` makes no exception for rest or garrison, and sets no floor for a weak or wounded lord.
- The relief rule runs before the order's own rules (`Runner.cs:691`).

**How often.**
- 41 rides by resting lords, 40 of them below half their ranks (median 22%). 21 reached the fight; 20 arrived after it ended.
- 9 rides by garrison lords ordered to stay inside, 8 of them from inside the holding: Lek three times from Lasgalor, Górli and Náth from Erebor.

**In the later runs.** The doctrine run had 1 ride by a resting lord and 14 by garrison lords (10 from inside, 10 under half their ranks). The facts run gave 105 garrison orders, and its garrison lords rode out 56 times (49 from inside, 41 under half their ranks).

**Fix to make.** Take rest off the free list, and have rest and garrison refuse relief rides. At the least, nobody under half his ranks rides.

**How to check the fix.** No relief rides by lords on rest or garrison orders.

## 8. A guard who leads an army never weighs an enemy, and fights the game's army logic

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The rule side (a guard leading an army weighs enemies again) and the order side (the army's own move taken at a hold; the alarm at most once a day per order). The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- The order language counts an army's own leader as "in an army", so every strike and siege rule of the guard order is switched off for him.
- When the order holds him at a stop, the game's army logic moves him, and the module gives the hold again, over and over.
- The alarm for this was meant to fire once per order, but it fired every day.

**Example.**
- On day 124 the agent ordered "Alenon defend Glad Thaw, with Skraa". Alenon led an army of about 1,750 until about day 141.
- From day 125 to day 141 the order was given again 152 times ("last changed by the game's army logic (…Army.SendLeaderPartyToReachablePointAroundPosition)").
- An alarm fired every day for 16 days: "Something keeps turning Alenon from the order ("Alenon holds position")…".
- In those 16 days he never weighed a single enemy. Once the army ended on day 142, he weighed 9 times and struck 11 times within hours.

**Why.**
- `Runner.cs:2481`: `in_army` is true whenever the lord has an army leader, his own army included. `leads_army`, the next line, already tells the two apart.
- `defend.json:56`, `59`, `62`, `73`, `75` and `77` all require `not in_army`.
- `defend.json:38` holds him at the stop, and `Orders.cs:1714-1722` gives the order again each time the game moves him.
- The daily alarm: `Orders.cs:916-917` clears the once-only flag whenever the guard order changes its move (alarm at `Orders.cs:1716-1723`).

**How often.**
- Orders given again because of the army logic: 158 here, 120 in 20261130-2001-C2, 11 in 20261130-0840-C2.
- Alarms: 17, against 7 and 0.
- 679 guard hours were held by army leaders: Alenon 458, Górli 117.

**Fix to make.**
- Make `in_army` mean "marching in another lord's army".
- For an army leader, accept the army's own move at a hold, or disband the army first.
- Fire the alarm at most once per order per day.

**How to check the fix.** Guards leading armies weigh enemies, and orders given again because of the army logic are near 0.

## 9. "The siege of X was broken" while the siege still stands

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The besiege order ends for a lord at the siege if he is not counted as besieging and stands more than 3 map units from the holding. Siege camps sit 3 to 5.5 units out. So the lord is handed to the game's AI in the middle of the siege, and the agent is told the siege broke.

**Example.** Day 76:
- Oropherion's order, held 34 hours, ended with "The siege of Caras Laerolin was broken."
- The siege, Dáin's camp, stood for 13 more hours. Oropherion was 4.5 units out, fighting at the camp.
- The agent: "I couldn't find why his order dropped. It has now happened twice while he was in battle."
- It wrote a wrong lesson into its notes: "An army leader's order can drop while he fights … re-give it."

**Why.** `Library/besiege.json:42`: `hours_in_state > 6 and not besieging and not within(at, 3)`. 3 is closer than the camps stand. "Besieging" also reads false for these lords, either because they are fighting at the camp or because they are not its leader; I haven't confirmed which.

**How often.** 5 of the 7 "siege was broken" notices came while the siege still stood an hour later:
- Imnagath, day 42: 47 more hours.
- Gwígar, day 54: 3 or more days.
- Caras Laerolin, day 73, twice: 3 or more days.
- Caras Laerolin, day 76: 13 more hours.

**In the later runs.** Doctrine run: 2 of 4 such notices false. Facts run 20261206-0712-C2: 9 of 9.

There is a second way to the same false notice. A lord away on a side trip (a relief ride while he waits for his group, or a food trip) is gone longer than the siege step's 6-hour grace, since going back to the same state keeps its clock running. Examples: Imnagath, day 21 of the doctrine run (53 away after a 28-hour food trip); Glad Thaw, day 153 of the facts run (four lords 9 to 11 away after a relief ride; the siege stood 254 more hours). The fix below (ask whether the realm still has a camp there) covers both ways.

**Fix to make.** Test whether the realm still has a camp at the place, instead of the lord's own state within 3 units.

**How to check the fix.** No "siege was broken" notice while the siege still stands an hour later.

## 10. Food trips begun from days away, and "done feeding" said when time ran out

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A guard sets off to feed his holding from far away even when it has plenty of food. A trip cut off by the 72-hour limit still reports that the holding was fed.

**Example.** Day 94:
- "Glad Thaw has 7.6 days of food and is 171 hours from Alenon, who goes to feed it."
- 73 hours later: "…done feeding Glad Thaw: it now lasts 6.5 days of siege."
- He never got there.

**Why.** `defend.json:69-71`: the trigger grows with `hours_to(at) / 24`, so a distant lord qualifies even when the holding is well stocked. `defend.json:151`: the 72-hour cut-off uses the same "done feeding" line.

**How often.**
- Of 206 trips, 59 began 24 or more hours away and 19 began 48 or more away.
- 8 trips ended on the 72-hour limit and still said "done feeding".
- 20 of 197 left the holding with no more food than before.

**Fix to make.** Don't start a trip that cannot arrive within the limit, and say so when the limit ends one.

**How to check the fix.** No "done feeding" line from a trip ended by the limit.


## 38. A relief ride takes a lord out of shelter into the army he sheltered from

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A lord sheltering from a big army is sent to relieve a fight nearby. While he rides, the safety check does not run, and the army he sheltered from catches him on the way.

**Example.**
- Doctrine run 20261205-2232-C2, day 43 (Spring 1, 1088), Lasgalor: "Legolas is sheltering in Lasgalor from Lorgath and 5 more with it (strength 22,322 together against Legolas's 554…".
- Three hours later: "Legolas rides with all haste to relieve Ratagost, fighting Mogdar 5 north of Lasgalor (there in about 2 hours…): your side there, with the 37 of your lords riding to it, 27,102, against 23,275…".
- Two hours after that his party was destroyed by Lorgath and he was taken. The fight itself was 224 men against 241; 38 lords were sent to it, arriving over 0 to 10 hours.
- Rúni, a garrison lord sheltering in Lasgalor from the same army, rode out too, and lost all 290 men to Lorgath 13 hours later.

**Why.**
- `Runner.cs:691`: the relief step runs first, and the safety check never runs while a lord rides.
- `Runner.cs:1658`: starting a ride clears his shelter.
- The relief plan (`ReliefPlans`, `Runner.cs:1391` on) weighs only the fight and who could join it, never the danger along the rider's way, and it adds up every rider who arrives before the end, whenever he arrives.

**How often.** Rides begun while the lord was sheltering: 29 in the doctrine run (14 from a danger over five times his strength), 13 in facts run 20261206-0712-C2 (3). Riders attacked by another enemy on the way: 23 (5 beaten) and 9 (4 beaten); only the Lorgath case was a force the safety rule would have fled.

**Effect.** Legolas taken and his party lost; Rúni's 290 men lost.

**Fix to make.** Before sending a sheltering lord, weigh the danger along his way as the safety rule does, and don't send him while the danger he sheltered from is over his caution bar.

**How to check the fix.** No ride starts from shelter while that danger is over the bar; a replay of day 43 sends neither Legolas nor Rúni.

## 39. Harass turns back before it reaches its place

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Harass starts its turn-back clock in the order's first hour, while the lord is still riding there. Its group count takes only the lords already near the place, so a group on the road counts as the one lord. After `withdraw_hours` (12) he turns home without having arrived.

**Example.**
- Doctrine run, days 98–100, Hollin Gate: two waves of five lords, all starting 42 to 60 away, all turned home after 12 to 13 hours. None came within 12 of the place.
- "Enemy strength 1,962 could reach Hollin Gate within 8 hours, against 822 of Gaín's harassing group there: he goes back to his post at Caradhras."
- Dale, day 97: "against 0 of Aragorn's harassing group there", with Aragorn's 2,586 strength 24.6 from Dale.

**Why.**
- `harass.json:38-39` goes straight from roaming into the round of checks.
- `harass.json:55` starts the clock (`gath`) with no test that the lord is in the area, and `:53` turns him home.
- The "0": `within()` measures to the nearer of a holding's centre and gate (`Runner.cs:2774`, `World.cs:95`), while the group count measures to the centre (`Runner.cs:2520-2524`, `3012`). A lord between the two counts in neither.

**How often.** Doctrine run: 11 of 18 harass orders turned back without ever coming within 12 of the place. The facts runs did not use harass.

**Effect.** The harassing of Hollin Gate never happened in two tries, and Aragorn's army turned back from Dale.

**Fix to make.** Start the clock only once the lord is within the area, or count the group by who can reach the place within `reach_hours`; use one distance for both measures.

**How to check the fix.** No "goes back to his post" from a lord never within the radius; replay Hollin Gate, day 99.

## 40. A siege lifted by its bar is begun again by the same siege's late lords

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The siege is not begun while the relief already meets the withdraw bar; one lift holding every order on that siege was not added. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Each lord's wait for his group ends on his own clock and moves him to besiege without looking at the relief. The lift bar is weighed only once the camp has stood 2 hours. So each late lord sets up a new camp under the same relief, and lifts it again.

**Example.**
- Doctrine run, day 195, Garthness (16 besiege orders, wait 12 hours, lift at 1.3): "Geir lifts the siege of Garthness by your bar: the relief … is 263% of your side's 6,439". In the same hour: "Kisha waited 12 hours near Garthness; 0 of 1 lords came. Besieging now." Five hours later Kisha lifted at 263%; then Orvar began and lifted at 294%. Three camps in 18 hours.
- Facts run, day 19, Lasgalor: Oryon lifted at 117%; in the same hour "Alenon … Besieging now"; Alenon lifted at 192% four hours later.

**Why.** `besiege.json:33-37`: the wait ends in besieging with no look at the relief. `besiege.json:45`: the lift bar waits until the camp has stood 2 hours.

**How often.** Doctrine run: 1 siege (17 lift notices). Facts run: 3 (Lasgalor days 19 and 46, Glad Thaw day 78).

**Effect.** No camp was beaten, but lords marched in under a relief 2.2 to 2.9 times their side and stood there 2 to 4 hours each time, and the agent got a stream of notices.

**Fix to make.** Don't begin a siege while the relief already meets the order's own lift bar, or have one lift end or hold every order on that siege.

**How to check the fix.** No "Besieging now" within 12 hours of a lift at the same place while the relief is still over the bar.

## 41. The general safety rule lets a lord out on his way to shelter, then sends him back

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** This is the safety rule every order carries, not the guard order's own shelter (entry 1). A lord heading for a far refuge is let out after 2 hours once the danger is out of range, though he is still outside the walls. His order then sends him back toward the danger, and he shelters again.

**Example.**
- Doctrine run, days 192–196: Oropherion (strength 240), on a watch order with Westoft 32 away, was told 23 times over about 110 hours "Oropherion is sheltering in Westoft from Rhûn Raiders and 1 more with it (strength 539 together against 240)". He turned 42 times between Westoft and his post and never reached either.
- Days 128–130: Vitomira, on a guard order, sheltered 10 times in Westoft, was let out every 3 to 5 hours, and was never inside.

**Why.** `Runner.cs:1936-1946`: release needs only 2 hours and no danger found within one and a half times the range he sheltered at. It does not ask whether he got inside, and has no margin like the guard order's own come-out (`defend.json:142`: 0.6 of the bar, 6 hours).

**How often.** Releases outside the walls followed by a new shelter within 3 hours: doctrine run 245 of 653 (1,344 lord-hours, 43 lords); facts run 48 of 215 (259 lord-hours, 23 lords).

**Effect.** Lost lord-hours, watch orders that never reach their post, and repeated shelter notices to the agent.

**Fix to make.** Keep the shelter until the lord is inside, or until the danger could not reach where his order sends him next; add a margin like the guard order's.

**How to check the fix.** Re-shelters within 3 hours of a release outside the walls fall to near 0.

## 42. A gift's "then" is dropped, and the agent believes a gift ends the giver's order

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** A gift's "then" is given at once or refused with its reason in the gift's own receipt, and the instructions' line now says a gift leaves the giver's order as it is. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The gift order never reads its "then", and its receipt says only that the gift was made. The gift never touches the giver's order, but nothing says so, and the rule "One order per lord. A new order for a lord replaces the old one." leads the agent to believe it does.

**Example.**
- Facts run, day 14: "I'm weighing whether a gift would replace Dáin's current order, since each lord can only hold one". It sent a gift with a then of defend; no defend was given. Its lesson: "A gift replaces the giver's order: give it a 'then'."
- Doctrine run, day 11: "A gift from a lord on an order replaces his order: never use a lord on a vital order as the giver."

**Why.** `GiftOrder` (`Orders.cs:1168` on, reached from `Orders.cs:291`) never reads "then". The rule is in the instructions (warroom-system.md, line 92 in the facts set).

**How often.** The "then" was dropped on 30 of 30 gifts that had one (doctrine run) and 19 of 19 (facts run); in 3 of them the "then" was the lord's only order. Passages weighing which giver "won't lose his order": about 54 and 47.

**Effect.** Three lords left without the order meant for them, and much of the agent's thinking spent on a false rule.

**Fix to make.** Carry out or refuse a gift's "then", and say in the gift's text that the giver keeps his order.

**How to check the fix.** Every receipt for a gift with a "then" shows the "then" started or refused; no such lesson in the notes.

## 43. A join order to a lord who leads no army is accepted, then fails

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A join gets 3 hours' grace in case the army is formed in the same answer, but nothing checks that one is being formed.

**Example.** Doctrine run, day 23: 11 lords "marches to join Aragorn's army", all accepted. Aragorn led no army, and no gather order was given. 3.4 hours later all 11 ended "Aragorn leads no army, so the lord could not join". Ten then had no order for 20 hours, Alenon for 73.

**Why.** `Orders.cs:1418-1425`. Same family as entry 36.

**How often.** 11 in the doctrine run (one answer); none in either facts run.

**Effect.** About 250 lord-hours.

**Fix to make.** Refuse the join at once unless the same answer forms that army.

**How to check the fix.** No "could not join" ending within 4 hours of the order.

## 44. Food trips are counted as failed after the game fed the lord

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The game's own buying feeds a lord as he reaches a village. Our purchase then finds nothing more is needed, records "could buy no food", counts the trip as failed and bars that market for 72 hours.

**Example.** Doctrine run, day 19: "Faldira … 2 days of food left; Bagmosh sells food, about 13 hours away", then "could buy no food at Bagmosh", with 15 days of food at the gate.

**Why.**
- `Runner.cs:2235`: its comment notes the game buys for lords at villages.
- `Supply.cs:204-207` works out what is still wanted; `Orders.cs:1629` writes the text.
- `Runner.cs:2218` and `2225` count the trip failed and bar the market for 72 hours (`:2175`).

**How often.** Trips that bought nothing: 64 of 82 (doctrine run), 64 of 83 (facts run). The lord's food rose on the trip anyway in 42 of 57 and 47 of 63 of those traced.

**Effect.** False records, and later trips sent to farther markets.

**Fix to make.** Judge a trip by the lord's food before and after, whoever bought it; bar a market only when his food did not rise.

**How to check the fix.** "could buy no food" appears only when his food did not rise.

## 45. A move to a looted village is given again every hour

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A looted village cannot be entered. The lord stands at its edge, the order never counts him arrived, and "goes to <village>" is given again each hour until another rule moves him. Most "order fought" alarms come from this.

**Example.** Doctrine run, day 116: Ratagost's move was given again three times, "last changed by … EncounterManager.StartSettlementEncounter", then "Something keeps turning Ratagost from the order ("Ratagost goes to Rad-snar")". The world record shows Rad-snar looted.

**Why.** Arrival counts only when the lord is inside (`Orders.cs:1666-1682`, through `At()`, `Orders.cs:2268`).

**How often.** Moves given again after a settlement encounter: 66 (run 20261205-1200-C2), 174 (doctrine run; 169 at looted villages), 62 (facts run; 57). They account for 13 of the doctrine run's 16 "order fought" alarms and 6 of the facts run's 8.

**Effect.** Low: lord-hours at a gate, and alarm noise.

**Fix to make.** Count a village stop as reached at its edge, or leave looted villages out of the loop.

**How to check the fix.** No settlement-encounter re-gives at looted villages.

## 68. Harassers go in and out of a castle every few hours

**Fixed in the play version (module 0.29.1, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Harassers who shelter from a strong force come out again 3 to 4 hours later, find the danger still there, and go back in, over and over, while the force stays by the place they harass. The order's own give-up (withdraw_at for withdraw_hours) never fires, since each come-out starts its clock again.

**Example.** Doctrine run 20261205-2232-C2, day 150, at Irongap (Dol Guldur's castle). A swarm of 15 to 20 Dol Guldur lords of 200 to 650 each roamed 10 to 30 from Garthness all day. Four harassers of about 900 to 1,000 each went in and out:
- Mazgûth fell back, turned back, fell back, turned back, sheltered in Garthness and came out (hours 2195974 to 2195996);
- Balakhôr sheltered and came out twice; Girda fell back and turned back; Iridi sheltered and came out.
- 16 lines to the agent in about 20 hours: "Strength 2,490 could reach Mazgûth near Irongap within 8 hours, against your side's 894 … he falls back toward Garthness", then "Mazgûth turns back toward Irongap: the danger near him has passed." 3.5 hours later.

**Why.**
- The danger window (the hours to the nearest castle or town and 2) was worked out again every hour while he sheltered or fell back (`harass.json`, the shelter and fallback states' `tally_at` rules), so at the walls it shrank to 2 hours and the swarm fell outside it.
- He came back after 3 hours once the danger was under 0.8 of the bar: no margin like the guard order's (0.6 of the bar, 6 hours).
- Inside a castle his side counted the harassers and guards sheltering with him; he came out alone.
- The old danger rule's extra term (every enemy lord within join_hours counts, wherever) hid the first cause most of the time, which is why it showed only with a swarm just beyond join_hours of the castle. Moving harass to the march clock (entry 47) took that term away and made the loop show in a smoke check.

**How often.** Harass was used only in the doctrine run (18 orders); this is its one swarm, about 20 hours of four lords' time.

**Fix made (module 0.29.1).** The window he went in with stands while he shelters or falls back; he comes back no sooner than 6 hours after, at 6 tenths of the bar, once both the danger that could reach him within half as long again and the danger that could reach the place within the window have passed, against the side he will have outside; harassers and guards sheltering in one castle or town come out together (as guards since 0.29.0); a lord who shelters from inside his area counts as in position, and one who never reached it gives up after twice withdraw_hours; every danger test of harass is by the march clock.

**How to check the fix.** The share of harass come-outs followed by a shelter or fall-back within 12 hours, and withdraw reached while a strong force stays by the place. The smoke test plays a small Irongap scene with the frozen harass and the new one (`Harass0291.cs`): the frozen one goes away and back 3 times in 16 hours; the new one goes away once and goes back to its post when withdraw's 12 hours are up, or comes back once, 7 hours after it went, when the swarm leaves.

---

# What the agent is told

## 11. A battle's measured rates take in the hour a relief joined

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** For a battle under way, the tool measures how hard each side has hit over the last 12 hours. It compares each hour's real losses with what the game's rules expect from the sides as they stood at the start of that hour. When a big relief joins during an hour, its blows are counted against the small side that was there before, so that side looks far stronger than it is. Storm hours also stay in the measure after the battle has moved outside the walls.

**Example.** Stranding, day 175 (call 184029-wake-21300).
- A relief joined between two hours: the defenders went from 958 to 12,434 men, and from 5 to 61 parties.
- The 12-hour window also held 9 storm hours against about 200 defenders.
- The tool said: "their blows landed 165% … they win in about 36 hours … First hour: you lose about 200 men".
- In fact the kingdom lost about 120 men an hour. Later calls, as the window moved on, measured 104%, 87%, 90% and 87%.
- Aragorn won on day 180 and took Stranding: 8,932 men lost, all 15,336 defenders down.
- From the false reading the agent wrote a lessons page: "their blows landed at 165%… about 19 lords and 8k men likely lost, Aragorn among them… Keep withdraw_on_relief at 1.0-1.2… treat 'win in every run' near DG's heart as unreliable."

**Why.**
- `Forecast.cs:539-557`: each hour's expected losses come from the side sizes at the start of that hour, even when joiners arrived during it.
- The 0.27.0 guard on storm hours covers only the other direction and the fallback path (lines 556 and 562-564).
- The rates reach the agent through `LiveMap.cs:192`.

**How often.**
- 6 of 87 forecasts for battles under way showed a rate of 140% or more; 5 of these had a relief joining inside the window.
- 4 of 83 first-hour loss forecasts were off by more than double, all with this pattern (days 56, 118, 149 and 175).
- One verdict was flipped.

**Effect.** A wrong verdict at the run's largest battle, and lasting wrong rules in the agent's notes for the rest of the run. The notes are wiped at the start of each run, so they don't carry over into the next.

**Fix to make.** Leave out of the measure any hour in which a side's men rose, and any storm hour once the battle is no longer a storm. Or restart the measure when the kind of battle changes or a big joiner arrives.

**How to check the fix.** Replay hour 2196598 of this battle: the enemy's rate should come to about 85-105%. Across a run, no rate of 140% or more while a relief joined inside the window.

## 12. battle_odds shows enemies seen days ago as "near it, in about 1 hours"

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- For a strike, a storm, a field fight or a battle under way, the tool lists every enemy lord seen in the last 3 days who could join.
- For a lord out of sight, it counts his march from the moment he was last seen. After a day or two he "could already be there", so he is printed as "near it, in about 1 hours", with no age.
- So the same lords show up an hour from every place the agent asks about, and the worst-case rows have them all join in the first hour.

**Example.** Day 82:
- Strike at Glad Thaw: "Nazgûl, the Shadow of the Northmen [lord_1_48_2] (94 men, near it, in about 1 hours), Urzara [lord_D4_1] (372 men, near it, in about 2 hours)".
- Two minutes later, strike at Westoft: Nazgûl again at 1 hour, and "Lorgath [lord_D3_1] (418 men, near it, in about 1 hours)".
- The world record for that hour puts them far off, most of them 2–3 days' march:

| Lord | From Glad Thaw | From Westoft |
|---|---|---|
| Nazgûl | 105 | 45 |
| Urzara | 113 | 138 |
| Lorgath | – | 147 |

- The agent: "They show as an hour from Westoft, but the same lords showed as an hour from Glad Thaw too, so I take those positions as stale guesses."
- It carried this through later handovers: "battle_odds counts enemies unseen up to 3 days as near: scenario 4/5 can be stale-pessimistic."

**Why.**
- `BattleTools.cs:1017-1048` (`DefendingComers`) takes the last-seen list up to 72 hours (line 1031). It is used for strikes (line 399), storms (307), field fights (469) and battles under way (877).
- Each lord is timed through `BattleFacts.cs:98-111` into `MarchClock.Reach`, which starts the march at the sighting (`MarchClock.cs:150`).
- `BattleTools.cs:702` labels him "near it" and rounds the hours up to at least 1.

**How often.**
- 127 of 221 battle_odds and engagement answers list an enemy "near it, in about 1 hours".
- I checked all 78 answers asked about a holding against the world records. Of their 293 claims of 1 to 2 hours, 259 were more than 15 units away, most of them 30 to 200. 77 of the 78 answers held at least one false claim.
- Of all joiners listed, 54% were out of sight, a median 22 hours since seen.

**In the later runs.** 99 of 100 holding answers held such a claim in the doctrine run, 75 of 77 in the facts run; the line was in 160 of 272 and 106 of 194 answers. The doctrine agent called them "phantoms". The facts-only agent never doubted them and passed them on as fact (day 85: "Rhâzgar and Dûlmash could join him within an hour"; the world records put them 95 and 63 away).

**Effect.** The worst cases are wrong in most strike and storm questions. The agent learned to discount them altogether, so it could miss a real swarm, and it hesitated over reliefs.

**Fix to make.** For a lord out of sight, say "last seen N hours ago at X; could be here within H hours", in a row of its own, or time him from where he was seen.

**How to check the fix.** The false share of 1-2 hour claims near 0, and the agent's notes no longer call battle_odds stale.

## 13. Fight lengths are forecast too long, and relief notices overstate the need

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The cause was found: the measured rates counted the rounds between hourly copies as the copies stood (a 1.02-hour gap counted three rounds where the game fought two), the first round of a run ahead started a round late, and the rules took the other side's morale at 100. Replayed over the three runs' frames, the clock's forecast length went from a median 0.70 of the real length to 0.95; riders are now told the length with the riders coming in, and no rider goes who would arrive after it. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- The battle clock overstates how long fights last. A lord riding to relieve a fight is told he will be in time, and the fight is over before he arrives.
- The relief notice's reason, "your lords there would not win alone", really means "your side there is under 1.5 times the enemy", not a forecast of losing.

**Example.** Day 133: Iridi's fight was said to have 22 hours left and ended in 16. The riders needed 16.

**Why.**
- Not found for the length. Both sides are scaled alike, so the winner still comes out right. The estimate is built in `Runner.cs:1416-1421` (`EndsIn`) and `Runner.cs:1491-1505`. The likely place to look is the number of rounds per in-game hour under the map-pace patch.
- The 1.5 bar is at `ToolDef.cs:593`; the notice text at `Runner.cs:1453` and `1676`.

**How often.** Two counts made different ways agree.
- Over 243 relief rides, the time actually left was a median 0.71 of the forecast. In 58 (24%), the fight ended before the rider arrived; 52 of those were won anyway and 4 lost.
- Of 486 relief rides, 164 arrived after the fight ended. In the 150 where the end could be read, the forecast was a median 16 hours against 8 actual, and our side was winning in 136.
- About 1,360 lord-hours went on rides to fights that ended first.
- First-hour losses were 1.19 times the forecast for our side and 1.16 times for theirs, in 22 clean forecasts.

**In the later runs.** Relief rides that reached a fight already over, by the world records: 35% in the doctrine run (about 2,060 lord-hours) and 39% in the facts run (about 1,410); 24% and 30% by the narrower measure above. It misled one decision: at Garthness on Autumn 16, 1089 (doctrine run), battle_odds said "they win in about 4.2 days", and the agent planned to relieve it about Autumn 19. It fell on Autumn 18 around 15:00, 56 hours after the forecast of about 100.

**Fix to make.** Calibrate the battle's pace against the world records, and word the reason as "under 1.5 times the enemy".

**How to check the fix.** The median of actual over forecast time left is about 1.0, and fewer than 10% of rides arrive after the end.

## 14. An enemy town besieged far from our lands counts as out of sight

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Enemy holdings get their garrison figures, and storm odds, only if they lie within 60 of one of the realm's own holdings. One the realm besieges further away is treated as out of sight, though the game's own sight rule counts it as seen (`Vision.cs:73`).

**Example.** Aragorn besieged Stranding with 31 lords from day 165 to day 180. It lay 64.3 from the nearest holding of ours.
- look_up: "its garrison is not in your sight; under siege by Aragorn."
- battle_odds: "not a castle or town of yours, nor an enemy one near your lands; reckoned as a battle in the open".

**Why.** `Views.cs:330-354` (the 60 limit, then the nearest 20); `Facts.cs:435-448` reads garrisons only from that list; `BattleTools.cs:251-253` and `445`.

**How often.** 1 of 25 sieges. It was the run's largest operation, and the gap lasted all 15 days.

**Effect.** The agent sent 10 more lords and set its withdraw setting to 2.0 with no garrison figures and no storm odds.

**Fix to make.** Always include any holding the realm besieges or can see into.

**How to check the fix.** During a distant siege, look_up shows the garrison and battle_odds reckons the storm.

## 15. The 40-party list cuts enemy lords before enemy caravans, and the tools read the cut list

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- The realm now sees 110 to 150 parties, and the list of what it sees holds 40.
- The cap should cut bandits and outsiders first. But enemy caravans, villagers and patrols rank the same as enemy lords, nearest first. They are also listed as "strength 0", because their strength is never measured.
- So enemy lords further from our holdings are cut while nearer caravans keep their places.
- The sightings page drops the rest without saying so. battle_odds and the other tools read only the cut list, so a lord who was cut is "unknown" to them.

**Example.**
- Day 168, during the decision over the Stranding relief: battle_odds with `theirs = lord_D2_4` answered "your realm has seen no enemy by that id". The world record shows him in sight, at strength 564, and cut.
- Erebor under siege, days 107-109: five enemy lords within 21-25 of the town were in sight but cut: Thrazgul 826, Mugzun 546, Kaznia 494, Skraat 336 and Snagduf 302.

**Why.**
- `Views.cs:236-237` takes in every enemy party.
- `Views.cs:961` (`SeenRank`) ranks every enemy that is not a bandit the same. The cut is at `Views.cs:241-249`.
- `Capture.cs:336` measures strength only for lords and bandits.
- `Shelf.cs:1032-1059` gives no "and N more".
- `LiveMap.cs:157` writes only the cut list, which `BattleTools.cs:209`, `242` and `1025` read.
- Lists built from the cut list: `Views.News.cs:447` and `520`, `Theatre.cs:231`, `Views.Borders.cs:95`.

**How often.**
- 449 of 452 pokes hit the cap, with a median 73 parties hidden. In the earlier runs: 396 of 401 (median 38) and 514 of 516 (median 51).
- In 52% of hours at least one enemy lord in sight was cut: a median 8 lords and 3,420 strength.
- Meanwhile a median 7 strength-0 caravans, villagers or patrols were listed.

**Effect.** Some battle questions were refused, and the enemies who could join a fight were missing from forecasts. Most cut lords were 30-100 from our holdings, but 36 lord-hours of cuts were within 25 of a besieged holding of ours.

**Fix to make.**
- Rank caravans, villagers and patrols below lords.
- Write every party seen to the files the tools read, and cap only the printed list.
- Add "and N more further off".
- Measure caravan strength, or print it as not measured.

**How to check the fix.** No enemy lord is cut while strength-0 parties are listed, and battle_odds on a cut lord's id answers.

## 16. battle_odds refuses one of our besieged holdings named alone

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** With `at` set to one of our own besieged holdings and `theirs` left out, the tool answers "Name the enemies in theirs, or a castle or town in at." The agent had named one. It then asked again or went without odds.

**Example.** Erebor under siege, days 87 to 139 (five times).

**Why.** `BattleTools.cs:335` and `445`; the strike case at `273-274` also needs `theirs`.

**How often.** 8 of 196 calls: Torech Emel day 51, Dale day 91, Sirannon day 106, and Erebor five times.

**Fix to make.** Fill in `theirs` from the siege camp at `at`.

**How to check the fix.** The same 8 inputs return odds.


## 46. Battle forecasts leave out enemy lords fighting a battle close by

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** battle_odds drops every enemy lord whose state is "fighting", even when his battle is a few units away and about to end, and says nothing about them. Only our own lords get a "left out, since they cannot come" line.

**Example.**
- Doctrine run, day 146 (Spring 19, 1089), call 044205-review-21720: the battle under way of Galden, Lómi and Dakhila against Kazrag. "Best for you: 5E: you win in about 18 hours… Worst for you: 4A: you win in about 18 hours…".
- The world record at that hour shows two battles 0.1 to 7 away, each about to end: 10 Dol Guldur parties (1,280 men) against Forim, who had 1 man left, and 14 (3,194 men) against Idrún, who had 14.
- Within 10 hours 26 of their lords had joined Galden's fight. The kingdom lost all 3,764 men of its 9 lords to 30 Dol Guldur lords.

**Why.**
- `BattleTools.cs:1033`, in `DefendingComers` (1017-1049), skips them. It serves battles under way (877), field fights (469), storms (307) and strikes (399).
- The "marching in" list (863-867) needs a heading toward the battle.
- The "left out" line (911) is only for our own lords.

**How often.** Enemy lords fighting within 10 were left out of 17 of 163 answers in the doctrine run (median 1,291 men, at most 4,479) and 9 of 98 in the facts run (median 719). 36 such lords (7,386 men) then joined the forecast battle in the doctrine run, 3 (655 men) in the facts run. One verdict was wrong: the case above.

**Effect.** It turned a losing fight into "every way you win".

**Fix to make.** Count lords in a nearby battle as joiners, arriving when their own battle's forecast ends plus their march; at the least, print "fighting close by: N lords, M men, D away".

**How to check the fix.** Replaying hour 2195875 adds about 4,400 enemy men to scenario 4 and says "they win"; across a run, no joiner who was "fighting" at the forecast's hour is missing from it.

## 47. "Could reach him within N hours" counts enemies at the guard's own pace

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6),** in defend, and in harass since module 0.29.1 (Dec 6): moving harass to the march clock first showed an in-and-out loop already in the records, now fixed with it (entry 68). Raid still weighs danger the old way (every enemy lord within join_hours counts, beside the distance its lord rides in avoid_hours) until I choose its window in hours, 3 or 6. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The guard order's shelter rule and its notices count every enemy within the distance the guard himself would ride in N hours, in a straight line. A slow army two or three days away, or one sitting in a siege camp, is reported as able to reach him within hours. The setting `danger_hours` promises "at its own pace by the march clock".

**Example.**
- Doctrine run, day 155 (Summer 8, 1089): "Strength 38,799 could reach Aragorn within 9.59 hours". Yurzal's Rhûn host was 28.2 away, standing in its siege camp at Dale, and had not moved in 12 hours.
- Day 153: "Strength 36,508 could reach Galenor within 5.32 hours", with the host 14.7 away marching at 0.85 an hour (about 18 hours).
- Facts run, day 10: "Strength 31,142 … within 8.93 hours", with Lorgath 28.6 away at about 0.87 an hour.

**Why.**
- `defend.json:66-68` and `120-122` use `threat_near(me, pace * hs)`: `pace` is the lord's own speed (`Runner.cs:2478`, `World.cs:168`), and `threat_near` counts a straight-line radius (`World.cs:273`, `283-304`).
- The "would (not) hold it against the strength N near it" lines (`defend.json:61`, `65`, `141`) use the same radius ("48,191 near it" at Dale on day 150).
- The setting's promise is at `ToolDef.cs:576`.

**How often.** In 249 of 1,042 such notices (doctrine run, 24%) and 147 of 840 (facts run, 18%), most of the counted strength could not arrive within 1.25 times the stated hours. In the doctrine run's days 150–190 there were 56 notices about the Rhûn host; 54 of them were at least half again too short (median 2.7 times). Counting only what could really arrive, the shelter bar would not have been met in 102 of 119 and 54 of 69 notices that give our side's strength.

**Effect.** The agent was told the host was hours from lords it was 1 to 3 days from, and guards hid from a host that could not catch them.

**Fix to make.** Use the march clock's reach, each enemy at its own pace, in these rules and their text; or word the notice "within the distance he rides in N hours".

**How to check the fix.** No shelter notice counts a party whose own-pace time is over 1.25 times the stated hours; in a replay of day 155 of the doctrine run, Aragorn's notice does not count the host.

## 48. The files flag "taken prisoner" for any line with the word "prisoner"

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The files' changes list labels a lord "taken prisoner" whenever his order or line contains "prisoner": a sell order ("sell his loot and prisoners"), a captured partner named in his order, or a lord who just took prisoners. The flag goes to the top of the changes.

**Example.** Doctrine run, day 20: "himrion: Himrion: taken prisoner (was raiding)". His page said "Your order: sell Rivendell … to sell his loot and prisoners". The agent: "Himrion was taken prisoner while raiding, and the shelf label confirms it". He was never taken.

**Why.** `Shelf.cs:510` (`StateOf`) tests the text for "prisoner". It is applied to the order and the lord's line (`Shelf.cs:583`) and flagged at the top weight (`Shelf.cs:613`).

**How often.** Of the flags the agent read: 26 of 27 false (doctrine run), 9 of 9 (facts run).

**Effect.** One false belief, one batch the agent doubted (day 177: "it may be a mislabel for the lord taking a prisoner"), and noise at the top of the changes.

**Fix to make.** Test whether the lord himself is a captive, not his text.

**How to check the fix.** No "taken prisoner" flag without a capture of that lord.

## 49. A vote wake comes before the files list the vote's options

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The vote notice is raised mid-hour and names no options, while the votes page is built from the last hourly copy, which still says "none". Votes last 12 in-game hours, and the closing warning promises that "a vote in your next answer still counts", which the order delay often breaks.

**Example.**
- Facts run, day 31 (call 082402-wake-21938): the page said "Open votes and offers: - none". The agent guessed the options, and was refused: "the vote v5 has no option 'Bit Gror'; its options: 1 Bard II, 2 Val, 3 Ask."
- The next wake said "a vote in your next answer still counts"; the vote was then refused twice: "no vote v5 is open".
- The doctrine agent once abstained: "The page that lists the options hadn't caught up with the vote yet".

**Why.** `Diplomacy.cs:195-203` (the notice), `Shelf.cs:998-1006` (the page, from the hourly copy), `Diplomacy.cs:31` (12 hours), `Diplomacy.cs:307-312` (the promise).

**How often.** Blind vote wakes: 2 (doctrine run), 1 (facts run). Votes refused as already closed: 3 and 2. The agent's votes that counted: 3 of 19 and 3 of 12.

**Effect.** The agent had almost no say in its realm's votes.

**Fix to make.** Put the options, the clans' support and the costs in the vote notice, or rebuild the votes page at the wake; base "still counts" on the measured delay.

**How to check the fix.** No "has no option" refusals, and no "no vote open" after a wake said the vote still counts.

## 50. "Won battles on record" counts every run of the campaign

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The line on what a win would bring in averages loot and ransom over every battle the kingdom has won in every run since October on this campaign, because the test runs, restarted from the same save, share one campaign file.

**Example.** Day 1 of the doctrine run: "by your realm's 26812 won battles on record"; day 1 of the facts run: 28,814. The file holds 115,310 rows.

**Why.** `PurseView.cs:10-13` and `32-67` read the whole of `data\Ah2auppicLLJ\takings.jsonl` at load, with no run or hour filter. It reaches the agent through `LiveMap.cs:164` and `BattleTools.cs:945-955`.

**How often.** Every such line: 109 (doctrine run), 58 (facts run).

**Effect.** Small on decisions, but figures from other runs and older tooling reach runs that should stand alone.

**Fix to make.** Keep only this run's rows, or set the file aside in the run setup.

**How to check the fix.** On day 1 of a run, the line says there are too few battles to reckon it.

## 51. An out-of-sight party's page gives its live name and leader

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A look-up page for a party not in view takes its name and leader from the live game, though its men and strength come from the remembered sighting.

**Example.** Facts run, day 117: the realm last saw "Salurian's Party" (508 men, no leader) at Winter 10, 17:00. On Winter 12, out of sight, Bagai took it over and it was renamed. The page then said "Bagai [lord_6_3] (Rhun): 508 men, strength 1,358; last seen 38 hours ago…". The world records confirm both hours.

**Why.** The page (`Facts.cs:384-392`) asks for the party's name and tag. `World.Name` (`Tools/World.cs:1835-1845`) and `World.Tag` (`:1848-1853`) prefer the live party over the sighting. `KnownStrength` (`:198-204`) also follows a live army through `Lead(Party(id))`.

**How often.** 8 books in the facts run, all about this one party. The fog check fires only when the new leader is unknown to the realm, so a takeover by a known lord passes unseen and the real count may be higher.

**Effect.** Small: one new leader shown to the agent.

**Fix to make.** For a party not in view, take its name, leader, men and strength from the remembered sighting only.

**How to check the fix.** An out-of-sight party's name and tag always equal its sighting's.

## 52. The engagement tool treats a target already fighting our lords as a fresh fight

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The engagement forecast against an enemy already in battle with our lords starts a new fight when our first lord arrives, instead of joining the one under way.

**Example.** Doctrine run, day 41: against Vrâkmug, who was fighting Svedorn's 10 lords: "The fight begins when Dagnir gets there". The agent: "its numbers are misleading."

**Why.** `EngagementTool.cs:150` never checks the target's current battle.

**How often.** 4 of 56 engagements (doctrine run), 1 of 58 (facts run).

**Fix to make.** Say the target is in a battle, and point to battle_odds.

**How to check the fix.** No engagement forecast for a target in battle without that line.

---

# The war room and the agent's wakes

## 17. Lords with no order don't wake the agent

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- My rule is that the war room never orders lords itself: lords with no order wake the agent, and the agent decides.
- The first half held; no lord was ordered by the war room. The second half did not.
- The no-order question is asked only after the answer to some other wake, from the list built for that wake. A lord who loses his order waits under the game's AI until then, and nothing wakes the agent for him. He can lose it because the order ended, his army broke up or he was freed.

**Example.**
- Gárjan's army of 10 parties broke up on day 38 (Winter 17, 1087, 03:00).
- Lek, Imák, Ask, Svana, Isvan, Valkava, Lashonek, Alvar and others then had no order until Winter 18, 17:00, about 38 hours.
- A wake posted on Winter 17 at 11:00 was answered on Winter 18 at 17:00. None of these lords was put to the agent in between.

**Why.**
- `Room.Lords.cs:116-125` and `Room.Continuous.cs:459-463`: the question runs only after a wake's answer.
- An "order ended" or "army broke up" line about a lord waits for the next wake (`WakeRules.cs:178`, "self_rides_next").

**How often.**
- 870 stretches without an order, about 27,600 lord-hours. These leave out lords marching in someone's army.
- 419 stretches lasted 12 hours or more:
  - 178 were asked about during the stretch;
  - 128 more were listed in a review's digest;
  - 113 were never put to the agent, 2,289 lord-hours in all. 28 of those lasted 24 hours or more, the worst about 38.
- Lords who were asked about waited a median 11 hours.
- Not counted for earlier runs.

**In the later runs.** Worse in the doctrine run: of 377 stretches of 12 hours or more, 221 were never put to the agent (4,540 lord-hours; 29 over a day; the worst 73 hours). Facts run: 86 of 157 (2,080 lord-hours; the worst 61 hours). This count is a little stricter than the one above: it gives 138, not 113, for run 20261205-1200-C2.

131 of the doctrine run's 221 begin in the hour a won siege ended its besiegers' orders. At Felegoth on day 78 the review digest counted 26 of 29 such lords as marching in armies, because the game's AI had called them into its own. See also entry 54.

**Fix to make.** Make "a lord lost his order and has no next one" a wake of its own, or have the war room check the no-order page on a timer while the clock runs.

**How to check the fix.** No stretch of 12 hours or more without a no-order question or a review that lists the lord.

## 18. Lords called into an army are put to the agent as having no order

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Since module 0.25.0, a lord called to another lord's army and still marching to it is described as "called to X's army, marching to join it". The war room recognises only the older wording, "following" or "joining", so it counts him as led by the game's AI. He is put to the agent in lords questions and in reviews, and any order for him is refused.

**Example.** Day 80:
- Lords question: "Flói [lord_E6_1]: 277 men… called to Oropherion's army, marching to join it, 45.5 from it (about 16 hours)."
- Just before, a refusal: "Flói is called to Oropherion's army and will join it: release him from it … or order Oropherion."
- The day-79 review counted him as the one lord "led by the game's AI".

**Why.** `Shelf.cs:1549-1550`: the pattern matches only "following" or "joining", but the module writes "called to…" (`Views.cs:1152`). So `Shelf.cs:571` lists him as a lord with no order, which `Room.Lords.cs` reads.

**How often.**
- 62 of the 388 lords listed in 124 lords questions; 7 questions listed only such lords.
- 34 orders were refused for this reason.
- The previous run had 29 such lines in 56 questions.

**Fix to make.** Recognise "called to … army, marching to join it" as marching to an army.

**How to check the fix.** No "called to" lines in lords questions.

## 19. A wake that comes during a handover is answered about a day late

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- When a conversation grows long, the war room hands over to a new one. The handover takes about 30 seconds, and the game runs 4 to 5 in-game hours meanwhile, so a wake usually comes in.
- The new conversation then opens on that wake, with the review digest, the handover page and the shelf, which takes 67 to 293 seconds.
- The planned quiet opening, a review with no wake waiting, happens only when no wake came in.

**Example.**
- Day 72: the handover ran 14:55:09–14:55:36. A wake, "A relief is coming to Caras Laerolin: 36 enemy lords…", was written at 14:55:13 and answered at 15:00:06, 42 in-game hours after the wake.
- Day 124: a vote-closing wake was answered 29.5 in-game hours late.

**Why.** `Room.Continuous.cs:1379-1388` (`HandoverThenOpen`) opens with a review only if no wake is waiting; otherwise the wake path (`397`, `414`, `420`) adds the whole opening.

**How often.** 12 of 19 handovers. Those wakes were answered a median 22 in-game hours later (13 to 42), against a median 2.8 hours for the 423 other wakes.

**In the later runs.** 17 of 29 handovers in the doctrine run (a median 25 in-game hours late, against 4.1 for other wakes), 9 of 17 in the facts run (21 hours). The doctrine run had more because it hands over more often (entry 53). Wakes that come while the new conversation is still opening wait too: entry 56.

**Fix to make.** Any one of these:
- hold the map from the handover's start until the new conversation's first answer;
- answer the waiting wake briefly first, then sit the opening;
- start the new conversation before ending the old one.

**How to check the fix.** Wakes that open a conversation are answered within about 3 hours.

## 20. A failed review is not tried again

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- Twice, Claude Code died a few seconds into a review. Its error output began with a line of "=" signs, and only that first line was kept.
- The war room logged "no answer", did not try again, and acted as if the prompt never reached the conversation.
- In the transcript, the review is followed by a made-up "No response requested." turn, then the next wake.
- The next try waits 5 wall minutes, about 45 in-game hours.

**Example.**
- Day 79 (call 150615-review-21063) and day 129 (165841-review-21185).
- The agent at the next wake: "I missed the last review, so I need to get orders out to Thalion, Mary, Arindor, and Vidar".

**Why.**
- `Claude.cs:316` keeps only the first error line.
- `Room.Continuous.cs:569` retries only stalled or runaway calls.
- `:1287` undoes the record of what was sent.
- `:1187` sets the 5-minute wait.

**How often.** 2 of 245 reviews. "No response requested." also appears in 7 conversations of earlier runs.

**In the later runs.** Doctrine run: one review (day 34; the next came 44 in-game hours later) and one wake (day 189, with the news that Felegoth fell and Arien was taken; a review 12 s later carried the same lines). Wakes are not retried either. Facts run: none; three chronicler calls failed the same way and were retried.

**Effect.** Two reviews were missed for about 45 in-game hours each, and the lords without orders in their digests were not asked about again.

**Fix to make.**
- Save the error output in the call folder.
- Retry at once.
- Tell the agent in the next message that the review got no answer.
- Still ask about the digest's lords.

**How to check the fix.** No "No response requested." in transcripts; every failed call has an error file and a retry.

## 21. After each game launch, reviews are told orders take 16 hours

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Reviews are told how long their orders take to land. After each game launch, the first five reviews get an old default instead of this run's measure.

**Example.**
- Days 1-4: seven reviews were told "Review answers: about 16 hours (30 for one in ten)". After that the figure was 5 (13).
- After the memory restart on day 122, five reviews were told 16 (30), where the measure was 4 (11) before and 5 (13) after.
- The agent wrote "TIMING: review orders land about 16h late (30h one time in ten)" into its plan, reasoned with it ("though the orders take about 16 hours to land"), and carried it through a handover.

**Why.** `AgentChannel.cs:720-742` keeps the measure for one launch only. Until five review answers are measured, it uses 16/30, the figure from run 20261125-2341-C2.

**How often.** 12 reviews.

**In the later runs.** 15 reviews in the doctrine run and 19 in the facts run. Right after the facts run's day-114 restart, when orders were landing in 6 to 11 hours, the agent planned with it: "this answer itself takes about 16 hours to land".

**Fix to make.** Keep the measure across launches, or start from the run's last figure, and label an unmeasured default as such.

**How to check the fix.** The first reviews after a restart show the figure from before it.

## 22. Fresh-book requests time out, and the rest of the call answers from older data

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- Before answering a question, the war room asks the game for a fresh question book and waits 8 seconds.
- If the book is late, that question and the rest of the call are answered from the book the call began with. A review that misses builds its files from the last wake's book.
- Some requests queued behind a council briefing being written. In the rest, the module built the whole book, then threw it away because the request had been withdrawn.

**Example.**
- Day 123, opening review: "from your files as built from the game's hour of Winter 17, 1088, 15:00, 21 in-game hours before this review's hour".
- The agent's plan: "The files often lag the game by 8-20h".

**Why.**
- `Room.Continuous.cs:646` sets the 8-second wait; lines `663-665` and `686` fall back for the rest of the call; `733` and `1248` cover the review.
- Writes queue in order (`Writes.cs:41-46`).
- The module checks for a withdrawal only before and after building (`Brain.cs:595` and `627`).

**How often.**
- 97 requests were withdrawn, against 34 and 160 in the earlier runs.
- 36 queued behind a briefing; 61 were built and thrown away, a median 5 s and at most 13.8 s of the helper's time each.
- 35 of 326 look-up answers were 12 or more in-game hours old, and 36 of 252 review digests 6 or more hours old. All are labelled "As of", so the agent knew.

**Fix to make.**
- Put book requests ahead of briefing writes.
- Answer from a briefing's book when its hour is fresh.
- Check for a withdrawal between steps.
- Let the war room keep waiting once the module has started a book.

**How to check the fix.** The withdrawn count, and the war room's "did not answer within 8 s" lines.

## 23. The same notice is repeated once per lord

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Each lord at a siege holds his own besiege order, and each order raises the same message. The wake lists every copy.

**Example.**
- Day 72: 16 copies of "A relief is coming to Caras Laerolin: 30 enemy lords and armies…".
- Day 117: 9 copies of "Decide on the storm of Felegoth: a storm begun now would last about 146 hours…".

**Why.** `besiege.json`'s messages fire once per order, and `Room.Files.cs:189-200` passes every line through.

**How often.** 181 of 815 messages; 156,000 characters, 7.1% of all text sent to the agent.

**In the later runs.** Worse: 12.7% of all text in both runs, nearly all in wakes. The worst: day 77 of the doctrine run, one wake with 27 copies of "A relief is coming to Felegoth".

**Fix to make.** Merge lines that differ only in the lord ("… for 9 lords of the siege"), or raise one message per siege camp.

**How to check the fix.** The share of repeated lines in wakes is near 0.

## 24. The chronicler costs a fifth of the run and is hardly read

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The chronicler writes up every in-game day with a full call. The agent almost never reads its pages.

**Example.** In the whole run the agent read one chronicler day page. It never read the war-so-far, turning points or our-orders pages.

**Why.** `Room.Files.cs:350-379` and `425-487` write every day. A new conversation's opening (`Room.Files.cs:203-207`) doesn't include these pages.

**How often.** 160 chronicler calls cost $28.72 of $143.85 to day 189 (20%). The previous run spent $30.58 on 174.

**Fix to make.** Turn the chronicler off for test runs or run it weekly, unless its pages are wanted for the write-up. Or put the war so far into each new conversation, so it gets used.

**How to check the fix.** The chronicler's share of the cost, and how many of its pages the agent reads.


## 53. The handover point counts the instructions, so the doctrine agent hands over almost twice as often

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The handover is at 175,000 tokens of growth past the conversation's first call (`compact_growth_tokens`), which keeps the facts-only agent at about the same count and should bring the doctrine agent from 29 to about 23. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Both arms hand a conversation over at 250,000 tokens of whole context, fixed instructions included. The doctrine set is twice the size, and the doctrine agent writes more per review, so its conversations start with less room and fill it faster.

**Example.**
- System prompt: 100,448 characters in the doctrine run against 50,336 in the facts run.
- Median first call: 108.6k tokens against 73.1k. Growth per wake: +1,820 against +1,159; per review: +9,379 against +6,540.
- Room per conversation: about 142k against 177k. Median calls per conversation: 23.5 against 43.5.

**Why.** `Config.cs:90` (`CompactAtTokens` 250,000) and `Room.Continuous.cs:1363-1370` (`QuietHandoverDue`) measure the whole context.

**How often.** 29 handovers in the doctrine run, against 19 and 17 in the two frozen facts runs. All were quiet-moment handovers.

**Effect.** Openings cost $32.86 against $14.66, and 17 wakes were answered about a day late against 9 (entry 19). No plan or fact was lost. It handicaps the doctrine arm in the comparison.

**Fix to make.** Hand over on growth since the conversation's first call, or at the prompt's size plus a fixed allowance; fix entry 19 with it.

**How to check the fix.** Median calls per conversation within about 20% between the arms.

## 54. Lords named as partners in another's order count as ordered for 12 hours

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The no-order check counts every lord in an order's `lords` list as ordered. The module gives the order only to its own lord; the named lords are his partners. The 12-hour grace then hides them from the no-order question, and the review digest says they were left out because "you ordered" them. Gift and wages orders mark their giver as ordered the same way. The hint "a group order may cover several: name them in its lords" invites the mistake.

**Example.** Doctrine run, day 10: Nár was ordered to besiege Caradhras with 8 lords named (call 225433-wake-21384); only Nár got an order. The digest: "(11 more you ordered after these files were built, or in the last 12 in-game hours, are left out…)". The 8 had no order for 49 in-game hours. The agent found it alone: "Those lords were suppressed from the no-order alert because they'd been listed as ordered within the last 12 hours".

**Why.** `Room.Lords.cs:77-91` (`OrderedIn`); the grace at `Room.Lords.cs:45` and `111-114`; the hint at `:145` and `:340`; the partners at `Orders.cs:549-570`.

**How often.** Through partner lists: once (8 lords) in the doctrine run. Through money orders to lords with no order: 7 (doctrine run) and 5 (facts run).

**Fix to make.** Count only the order's own lord, and lords that gather or my_army call into an army; ignore gift and wages orders; reword the hint.

**How to check the fix.** No lord hidden as "you ordered" without an order issued to him.

## 55. After a restart, the answer to the last wake before the save is refused

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A wake posted seconds before the restart's save is answered after the reload. The answer is refused as "from before the game was loaded again", though the same message tells the agent the game was loaded where the conversation left off. The new war room also opened on that poke from the closed game.

**Example.** Doctrine run, day 78: wake #21550 was posted 8 s before the save. The answer (7 orders), written at 01:57:44, got 7 receipts "it answers poke #21550, from before the game was loaded again; the situation has changed, so nothing in it was carried out". The agent gave the gift and two wage orders again; the four besiege orders (Zorika, Balakhôr, Forim, Oryon) were never given again.

**Why.** `AgentChannel.cs:1026-1032` refuses an answer not on the "taken at load" list, which is filled only from files present when the session starts (`AgentChannel.cs:1303-1319`). The rule that would take it (`CarryOn.TakesAtLoad`, `CarryOn.cs:295-301`) is never asked about answers that come later.

**How often.** 7 orders in the doctrine run. None in the facts runs: their late answers were written before the reload and were taken at load.

**Fix to make.** Apply the take-at-load test by poke number (no newer than the save's newest poke), whatever the file's time; at start, don't open on a poke from a game session that has gone.

**How to check the fix.** "answers from before a load" stays 0 after a restart where the answer comes after the reload.

## 56. A new conversation's opening runs at the normal map pace, and wakes wait

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** Partly: a wake waiting as a conversation begins is answered first, briefly, and the opening review follows; wakes that come during a quiet-moment opening review still wait for it, as for any review. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** After a handover, the new conversation's opening review can take minutes while the map keeps its normal pace. Wakes that arrive meanwhile wait for it. Entry 19 counts only wakes that arrive during the handover itself.

**Example.** Doctrine run, days 186–188: pokes #21829 to #21832 (a vote, three sieges, a closing vote and a holding change) went unanswered from 06:27 to 06:34. Alarm: "No answer from the agent for 5 minutes, since poke #21829". Then: "Strategy review (a new conversation): 22 orders in 388 s". The first of those wakes waited 56 in-game hours.

**Why.** The opening runs in `HandoverThenOpen` (`Room.Continuous.cs:1379-1388`) with the map at its normal pace (`MapPace.cs:20`).

**How often.** One alarm in the doctrine run, whose openings took 81 to 397 s. The facts run's took 79 to 315 s, with no alarm.

**Fix to make.** As entry 19: start the new conversation before ending the old one, or hold the map while a new conversation opens.

**How to check the fix.** No agent_silent alarm, and no wake waits more than about 12 in-game hours across a handover.

## 57. Warnings about the agent's own caution 0 wake it

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Each order given with caution 0 raises a warning that goes to the agent, sometimes as a wake with nothing else in it.

**Why.** `Runner.cs:283-284`.

**How often.** Facts run: 451 warnings, 57 sent, 9 wakes with nothing else ($0.45). Doctrine run: 79, 7 and 1.

**Fix to make.** Put it in the order's receipt, not in a wake.

**How to check the fix.** No wake whose only news is a caution warning.

---

# The module's helper, checks, alarms and counters

## 25. The module's helper stalls 10–18 seconds on each poke's look-up pages

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** A poke's look-up pages are built in steps (16 pages a step), so the urgent lane waits for one step at most; the round's whole work is the same. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A poke's look-up pages are built whole, in one step of 7 to 17 seconds, and nothing else runs meanwhile. The fresh question book builds the same pages in small steps. This breaks the project's rule never to make one reporting step long.

**Example.** Day 10, 12:19:40: "Our background helper has been on one piece of work for 10 s (reports)." That report round took 18,088 ms, 17,332 of them on look-ups.

**Why.**
- `Brain.cs:1026` and `1039` call `Facts.Lookups` whole; the fresh book uses the stepped `Facts.LookupsSteps` (`Facts.cs:304`).
- `Brain.cs:399` runs a whole poke as one step, and `Background.cs:224-231` cannot interrupt a step.
- The alarm is at `Watchdog.cs:269-277`.

**How often.** 18 alarms, against 0 and 66 in the earlier runs. Orders waited up to 17.9 s before being applied (99% within 6.3 s; 30 over 5 s). Answer files waited up to 9.8 s before being read.

**Correction (Dec 7).** Most of the long waits above were the game saving, not the helper: a save blocks the game's thread (`Autopilot.cs:389`). This run's 17.9 s was an answer read during the memory restart's pause. Of the answers with an order waiting over 5 s, a save or that pause fell inside the wait in 7 of 10 (this run), 4 of 6 (doctrine run 20261205-2232-C2) and 6 of 9 (facts run 20261206-0712-C2). The in-game time that passed during a wait was at most 1.3 hours, not 2 to 3. The helper's long look-up steps are real: up to 13.0 s and 10.5 s in the later runs, with 6 and 1 alarms.

**Effect.** Some orders landed up to about 18 seconds late, 2 to 3 in-game hours at half pace.

**Fix to make.** Build the poke's pages in steps, or skip them when a fresh book of the same hour will be asked for anyway.

**How to check the fix.** No helper_stuck alarms, and no report round over about 2 s.

## 26. The fog check raises false alarms

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- The check meant to catch facts the realm could not know raised many SERIOUS alarms, and nothing hidden reached the agent.
- The question book is built in steps from what the realm remembers. The list of ids the realm knows is taken later, after the next hour's look has forgotten parties last seen 72 hours ago. So parties at that edge get flagged.
- The ids of remembered trails are never in the known list.

**Example.** Day 6: "Deserters [deserters_36174] (Deserters): 6 men, strength 13; last seen 71 hours ago, fighting."

**Why.**
- The pages are built at `Brain.cs:616`; the known list is taken at `Brain.cs:625`.
- The hourly look runs in between, in the urgent lane (`Brain.cs:332`; `Background.cs:75`, `211-217`), and forgets at `Brain.cs:72` and `793-794`.
- `Known` (`Brain.cs:195-242`) lacks trail ids.
- Counting is at `Audit.cs:84` and `86-87`.

**How often.**
- 199 alarms (session 1's summary: "SERIOUS fog_leak x132") over 242 flagged lines.
- 236 of the flagged lines say "last seen 70–72 hours ago". For 241 of the 242, the world records confirm the realm saw the party at the stated hour.
- One flagged line reached the agent (Sorgard of Woses, day 17), and it was true and fairly known.
- The earlier runs flagged 95 and 169 books, almost all of the same kind.

**In the later runs.** 356 alarms in the doctrine run and 262 in the facts run, almost all at the 70–72-hour edge. Two more causes of false flags: receipts that quote back ids the agent itself wrote (a watch naming Naltûr; a gift to our own Svana, whose party has another id), since `Known` takes our own lords only from party rows (`Brain.cs:203-208`) and leaves out ids the agent named; and parties destroyed while a book was built in steps (`Brain.cs:258-262`). One flag in the facts run was a real leak: entry 51.

**Effect.** None on play, but a real leak would be buried in the noise. In my own game the alarm showed me the flagged line itself, and on Dec 30, 2026 that was part of a rival's plan. Since 0.45.0 the screen only says that the check found something; the line stands in the log.

**Fix to make.** Take the known list from the same copy of the memory the pages are built from, add trail ids, and count flagged books apart from flagged lines.

**How to check the fix.** Flagged lines aged 70–72 hours fall to about 0.

**Again, by another cause (open; my own game, Dec 27 and 28, modules 0.41.0 and 0.42.0).** Ids in a letter from another ruler are not on the known list. In letter l342 (Spring 16, 1090) Dol Guldur's ruler sent the Orcs the ids of the lords in the camp at Dol Guldur, for a strike they had agreed on; the Orcs' question book quotes the letter, and the check flagged 26 ids in it. 8 books in two launches, each time after a load: the ids an agent has named are only held in memory (`AgentChannel.cs:599`) and start empty then. Nothing hidden reached the agent. Fix to make: count the ids in letters a realm has received as known.

## 27. "Order stuck" fires when a lord comes out of a battle

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The progress check skips a lord's hours in battle but keeps its clock running. When he comes out of a battle of 6 hours or more, he is at once reported as "not got any closer for 6 in-game hours".

**Example.** Feren was in a battle from Winter 15, 16:00 to Winter 16, 02:00. Then, on day 121: "Feren has not got any closer to Dale for 6 in-game hours (Hold, 13.7 away)."

**Why.** `Orders.cs:1590` skips the battle hours but leaves the clocks; `Orders.cs:1759-1786` (`Progress`) then counts them.

**How often.** 11 of the run's 19 alarms came within 10 hours after a battle.

**In the later runs.** Doctrine run: 15 of 42 alarms within 10 hours of a battle. 13 more were lords sent into a holding under siege (entry 58). 10 came in one second for a group inside the newly taken Torech Emel on day 54: a real 7-hour stall whose cause I did not find. Facts run: 7 of 16; the other 9 were chases of bandits who stayed ahead.

**Fix to make.** Move the clocks forward while the lord is in battle or besieged.

**How to check the fix.** No order_stuck alarm within an hour of a lord leaving a battle.

## 28. The slow-call alarm limit sits at the hourly copy's own median

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The hourly copy's alarm is for spikes over 150 ms, with a daily median and slowest logged; the copy's own cost was not looked into. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.**
- The hourly copy of the world now costs about 34 ms per in-game hour. Its alarm limit is 33 ms, set when it cost 10–18 ms, so about 43% of hours raise the alarm.
- The real outliers, about 20 spikes of 190–620 ms, are lost among them.
- The copy's cost is also far above the project's aim of well under 1 ms per in-game hour.

**Example.** "One call of ours on the game's thread took 37.0 ms (hourly copy)."

**Why.** The limit is set at `BridgeBehavior.cs:244` (CHANGELOG line 1159); the alarm is at `Diag.cs:350-359`.

**How often.** 2,043 alarms, against 1,846 and 2,021 in the earlier runs.

**Fix to make.** Raise the limit, or alarm on the day's slowest calls, and alarm separately on spikes over 150 ms. Look at the copy's cost on its own.

**How to check the fix.** Slow-call alarms number in the tens, not thousands.

## 29. The session summary's counters mislead

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** Several counters in the summary at the end of each game session read as faults but are not:
- **"Second answers to one poke"** (235 in session 1, 363 over the run): all are planned follow-up files, lords questions and reviews. None is a real repeat.
- **"Answers to a poke already replaced"** (226): 196 are the same follow-ups.
- **"1,605 orders (1,670 applied, 58 refused)"**: "applied" includes about 158 receipts for queued next orders, which are never counted as orders.
- **"167 leaks"** in the fog check counts flagged lines. The alarm's "x132" counts something else (see entry 26).
- **"Freezes… longest 52 s"** is the save loading, at 12:00:09 and 16:41:25, not play.

**Example.** Session 1's summary (bridge.log, 16:39:56 on Dec 5) carries all five.

**Why.** `AgentChannel.cs:1006-1012`, `1064` and `1360-1362`; `Diag.cs:687-695`; `Watchdog.cs:245-248`.

**How often.** In every run.

**Fix to make.**
- Count follow-up files by kind.
- Count next orders as orders.
- Write the fog count as "flagged lines (in N reports)".
- Leave load screens out of the freeze count.

**How to check the fix.** In the summary, second answers are near 0, and applied plus refused equals orders.


## 58. "Order stuck" fires for lords going into a besieged holding

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A lord sent into one of our holdings that comes under siege cannot get in, and the progress check reports him "not got any closer … for 6 in-game hours", as if stuck on the map.

**Example.** Doctrine run, day 169: "Thálfi has not got any closer to Felegoth for 6 in-game hours (GoToSettlement Felegoth, 5.3 away)…", 1.5 minutes after Felegoth's siege began. The same happened at Dale, Goblin Town and Caras Laerolin.

**Why.** The progress check (`Orders.cs:1759-1786`) has no case for a target under siege; `Orders.cs:1590` skips only the lord's own battle.

**How often.** 3 of 19 alarms (run 20261205-1200-C2), 13 of 42 (doctrine run), 0 (facts run 20261206-0712-C2).

**Fix to make.** Skip the alarm, or word it "cannot get into X: it is besieged".

**How to check the fix.** No order_stuck alarm for a lord going into a besieged holding.

## 59. The module's detailed log stops at its 200 MB cap

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The trace file stops taking ordinary lines when it reaches 200 MB; after that only alarms are written.

**Example.** The doctrine run's second session lost ordinary lines from 06:04:57 (about day 176), and the facts run's first session from 10:37:15 (about day 96).

**Why.** `Diag.cs:118`, `408-411`.

**How often.** 2 of the 5 sessions in the later runs.

**Effect.** Audits are blind there. Some counts in this file stop early for that reason, and the facts run's first restart save is not in the trace.

**Fix to make.** Roll over to a second file instead of stopping.

**How to check the fix.** Every session's trace runs to its end.

## 60. A tool check is answered "could not be read" while its file is still being written

**Fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6).** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** A tool-check request is read before the "still being written" skip, and the check gives up on the first failed read.

**Example.** Facts run, day 30: errors.log shows an IOException on `toolcheck-request-162023446-9.json` ("being used by another process", `AgentChannel.cs:1242`); the agent got "The request could not be read."

**Why.** `AgentChannel.cs:948-951` reads tool-check requests before the skip at `:953`; `AnswerToolCheck` (`:1237-1255`) gives up at once.

**How often.** 1 in the facts run; once in an earlier run's conversation.

**Fix to make.** Leave the file for the next scan, as unreadable answers are.

**How to check the fix.** No such errors.log entry.

---

# The test-run scripts

## 37. The memory restart can stop the whole run

**Fixed (Dec 7) in the run scripts, which the playerless runs use too.** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** When the game holds more than 20,000 MB, the autopilot saves as TEST AUTO, quits the game and starts it again. It starts it again the moment the game's own process is gone, without waiting for every game process to close. If another of the game's processes is still closing at that moment, the start is refused as "the game is already running", the autopilot ends with code 2 ("could not set up"), and `overnight.ps1` stops the chain. The run is left at "running" with nothing playing it.

**Example.** Doctrine run 20261205-2232-C2, day 77 (Summer 14, 1088), autopilot\script.log: "01:53:48 MEMORY: the game holds 20267 MB (limit 20000): saving as TEST AUTO C2 and restarting (1 so far)", "01:54:24 Game closed.", "01:54:24 STOPPED: The game is already running.", "autopilot.ps1 ends with code 2." A minute later no game process was left. The save was good: `overnight.ps1 -Arms C2 -Days 200 -Resume` at 01:55 carried the run on from TEST AUTO C2. The run lost only the wall time until then; the in-game days are not touched.

**Why.** `scripts/autopilot.ps1`: `Quit-Game` (lines 239-254) waits only for `Game-Alive`, the one process id the autopilot started (line 196). `Start-Game` (line 169) refuses to start while `Game-Process` (line 158) finds any process with a game name. The memory restart (lines 685-700) calls `Quit-Game` then `Begin-Run` straight away, so the two checks look at different things a moment apart.

**How often.** 1 of 2 memory restarts in the frozen runs (the one in facts-only run 20261205-1200-C2 at day 122 went through).

**In the later runs.** The facts run's two memory restarts both went through: each waited for the review in progress, then saved. In the doctrine run the stop cost more than wall time: entries 55 and 61.

**Fix to make.** In `Quit-Game`, after the game's own process is gone, wait (up to a minute) until `Game-Process` finds nothing; in the restart, try the start again a few times before giving up.

**How to check the fix.** Force a memory restart (a low limit) ten times in a row: every one restarts and the run carries on.


## 61. A memory restart can save and quit during a handover

**Fixed (Dec 7): the war room part in the play version (war room 0.24.0), the scripts part in the run scripts, which the playerless runs use too.** The war room holds its busy mark over the whole handover and opening at all three places; the autopilot looks for 15 s and waits while a poke waits for its answer or an answer to be read; overnight.ps1 waits for a war room in a call before restarting them. The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The autopilot looks once for a war room in a call. Between a quiet handover and the new conversation's opening nothing marks the war room busy, so the restart saved and quit in between. When the run was carried on by hand, `overnight.ps1 -Resume` restarted every war room and killed the opening review, whose cost was never logged.

**Example.** Doctrine run, day 77: "01:53:46 Handover written (510 words, 39 s)"; "01:53:48 MEMORY: the game holds 20267 MB…"; "01:53:55 save TEST AUTO C2 -> saved", with no line saying a war room was in a call; "01:53:57 A new conversation: review #21549…"; then "01:55:13 agents: Stopped 3 process(es)."

**Why.**
- The quiet handover path runs the handover and the opening outside the busy hold (`Room.Continuous.cs:1363-1365`, `1379-1388`; other call sites `:491` and `:1361`). The busy mark covers each call alone (`Room.Guard.cs:214-219`), so the gap between them is unmarked. The ordinary review is held (`ReviewIfDue`, `:1192`).
- The autopilot checks once (`autopilot.ps1:686`).
- `-Resume` restarts the war rooms whatever they are doing (`overnight.ps1:79`).

**How often.** 1 of 1 restart in the doctrine run; 0 of 3 in the facts runs, where each restart found a review marked busy.

**Effect.** One opening review lost; the next answer came after the reload and was refused (entry 55).

**Fix to make.** Hold the busy mark over the whole handover and opening at all three call sites; in the autopilot, look again over about 15 s and wait while a poke newer than the last answer exists; on `-Resume`, don't restart a war room that is in a call.

**How to check the fix.** Force a memory restart just after a quiet handover: the autopilot says the war room is in a call and waits.

## 62. Memory restarts fire on the daily save's own memory peak

**Fixed (Dec 7) in the run scripts, which the playerless runs use too.** The playerless test runs keep the frozen tools, so the fault stays in their records.

**What happens.** The run's daily TEST AUTO save adds 1.2 to 1.6 GB for a few seconds. The save starts with no job, so the status shows nothing busy, and the memory check reads the peak.

**Example.** Doctrine run: the save ran from 01:53:42.8 to 01:53:48.2; the memory check at 01:53:48 read 20,267 MB; 44 s earlier the game held 18,714 MB.

**Why.** The daily save has no job (`Autopilot.cs:668`), so the status's busy field (`Autopilot.cs:779`) stays empty while `autopilot.ps1:680` reads the memory.

**How often.** All 4 memory restarts in the frozen runs began within 5 s of a daily save.

**Effect.** Restarts came a few minutes early, with two saves within seconds; no harm seen.

**Fix to make.** Mark the status busy during any save, or need two readings over the limit a minute apart.

**How to check the fix.** No MEMORY line within 15 s of a "saved TEST AUTO".

## 69. A war room stopped mid-answer leaves its Claude Code answering, and the lieutenant's conversation forks

**Seen in my A game (Dec 18), not in a C2 run.** The tools are frozen, so it stays here until the freeze ends.

**What happens.** Restarting the war rooms while one is answering stops `WarRoom.exe` but not its `claude.exe`, which carries on and writes its answer into the same session. A war room started in its place resumes that session and answers too, so the transcript forks. The war room keeps the answer it saw as its checkpoint, but Claude Code builds the conversation from the newest leaf, which is the other branch's answer. After a load takes the conversation back to that checkpoint, every call fails with "No message found with message.uuid of ..." (`--resume-session-at` on a message not on the newest chain). The war room logs it as "Claude Code reported an error: ?" and the player reads "(I could not answer that ...)".

**Example.** On Dec 18 the lieutenant's war room started at 01:38:01 (game closed) and answered #324 again, which was already answered at 07:42 Dec 17 and set aside unread by the 23:44 load. It was restarted at 01:38:09 and answered #324 a second time. Leaf `b37e7707` (first process, 01:39:07) and checkpoint `c3c4248e` (second process, 01:38:54) are both in session `c44cb480`. My #325 at 12:44 failed three times. Both answers' orders were set aside unread (`orders\stale`: 23:44:22 and 11:43:57), so #324 was never carried out.

**Why.** `agents.ps1 stop`/`restart` and `arm.ps1` stop the war room process alone. A war room also answers at its start a message whose answer a load set aside, even with the game closed. The fork point (`Talk.ForkAt` from the checkpoint's `cp_uuid`, `Room.Continuous.cs:257`) is not checked against the transcript's newest chain before the call. A failed fork keeps `ForkFrom`/`ForkAt` (`LieutenantRoom.Continuous.cs:338` clears them only on success), so it fails every time.

**Mended by hand (12:49).** With the lieutenant's war room stopped, `c3c4248e-7b0c-4a86-a422-6d1d7a8a2e87` was replaced by `b37e7707-98e5-4de7-88e8-710b9dcefd01` in `lieutenant\memory\Ah2auppicLLJ\conversation.json` (ForkAt) and in `checkpoints.jsonl` (its last line). Backups: `*.bak-20261218-1249-before-fork-fix`.

**Fix to make.** Stop a war room's Claude Code with it (a job object, or kill the process tree). Skip answering at start while the game is closed. Check a fork point against the newest chain, and fall back to the newest leaf's answer of the same message, or to a handover.

**How to check the fix.** Restart the war rooms during an answer: no second `claude.exe` writes to the session, and a load followed by a message answers.

## 70. A paused C2 run's own save is saved over by the next C2 run

**Seen Dec 18, when carrying on run 20261217-0759-C2.** It is a fault in how a run is paused, not in the game's tools, so it is noted here and not fixed while the freeze lasts.

**What happens.** A run paused with `stop.txt` keeps its state only in `TEST AUTO <arm>`, the one rolling save every run of that arm writes. The next run of that arm saves over it, so `-Resume` would load the other run's game. The paused run can then carry on only from its newest kept save (`TEST KEPT <arm> <run> d<N>`, every 5 days), and the days after it are played again.

**Example.** 0759-C2 was paused at 14:02 on Dec 17 in `TEST AUTO C2` (day 165; the last day line is day 164). Doctrine run 0141-C2 saved over `TEST AUTO C2` from 01:41 on Dec 18. 0759-C2 was carried on at 15:47 on Dec 18 (loaded 15:49:56) from `TEST KEPT C2 20261217-0759-C2 d160` (13:48 on Dec 17, Summer 13, 1089, 20:00) with `overnight.ps1 -Resume -ResumeFrom`, so days 160 to 164 were played again. The kingdom's conversation went back to its checkpoint of Summer 13, 07:00 (session `b57dc886`, message `2a475d5d`, on the transcript's newest chain), before that conversation's 13:49 handover.

**Why.** The autopilot's daily save and its save at `stop.txt` both go to `TEST AUTO <arm>`, whatever the run. Pausing a run left its state there, and nothing copied it aside before the next run of that arm.

**Fix to make.** At `stop.txt`, save under the run's own name too (`TEST PAUSED <arm> <run> d<N>`), and have `-Resume` take the newest save of the run named in `current.txt`, not `TEST AUTO <arm>`. Until then, copy `TEST AUTO <arm>.sav` aside by hand when pausing.

**How to check the fix.** Pause a C2 run, run another C2 to its first daily save, then carry on the first: it loads at the day it paused.

## 71. A run's tally is not cut back when the game goes back to an earlier save

**Seen Dec 18, at the end of run 20261217-0759-C2.** It is a fault in the run's records, not in the game's tools, so it is noted here and not fixed while the freeze lasts.

**What happens.** The run keeps its tally (lord battles won and lost, holdings gained and lost, lords taken and captured) across loads. When a run carries on from a save older than its last day, the days after that save are counted twice: once from the first pass, once from the replay. The day lines are right (a replayed day's later line wins) and the event record keeps both passes.

**Example.** 0759-C2 went back from day 165 to its day-160 save (entry 70). Its day-200 tally says lord battles 271-64, castles +8 / -7, 553 enemy lords taken and 96 of ours captured. The first pass's events after the day-160 save (13:48:09 to 14:02:50 on Dec 17) hold 6 lord battles won and 1 lost, 10 lords taken, 2 captured, and Westoft's capture on day 165, which the replay made again. Without them: about 265-63, castles +7 / -7, 543 and 94.

**Why.** The tally is added to as events come and is not cut back to the loaded save's hour, as the chronicle and the memory are.

**Fix to make.** At a load, cut the tally and the event record back to the save's hour, as `History` does for the chronicle (or rebuild the tally from the events of the save's history). A crash restart from the newest daily save has the same fault for the hours after that save.

**How to check the fix.** Carry a run on from a kept save five days back: the tally at the next day line equals the first pass's at that day, give or take that day's new battles.

## 72. A memory restart that waits past the run's last day ends the chain with code 2

**Seen Dec 21, at the end of run 20261220-1730-C2.** It is a fault in the autopilot, not in the game's tools, so it is noted here and not fixed while the freeze lasts. The run itself finished as it should.

**What happens.** A memory restart waits for the agents to be quiet before it saves. If the run reaches its last day in that wait, the run finishes (its `TEST END` save is made and run.json says finished), and then the restart goes on anyway: it saves `TEST AUTO <arm>`, quits, starts the game again and loads that save. The load finds no run to carry on, so the autopilot stops with code 2 ("Loading TEST AUTO C2 did not carry the run on"), leaves the game open with the keepers off, and `overnight.ps1` reports the arm as "could not set up" and stops the chain.

**Example.** 1730-C2's tenth memory restart since its carry-on began at 03:24:00 on Dec 21 (20,817 MB). The kingdom's war room was answering wakes and a review until 03:29:50. The run finished at day 200 at 03:30:02 (`TEST END C2 20261220-1730-C2`, 03:30). The restart saved `TEST AUTO C2` at 03:30:17, quit at 03:30:21, started the game again at 03:30:36, loaded the save at 03:32:10 (Winter 11, 1089, 16:00, "no run readied") and stopped with code 2. I closed the game with the autopilot's quit at 03:32:45.

**Why.** The restart's steps check the game's memory and the agents' quiet, not whether the run has finished since the restart began.

**Fix to make.** Before the restart's save, and again before its load, read the run's status (status.json's `run.status`); when it says finished, end as a finished run does (quit, code 0) instead of restarting.

**How to check the fix.** Set `run_days` one day past a test save, lower the memory limit so a restart begins in the last hours, and keep a war room busy through the day's end: the run ends with code 0 and the game closes.

**Again:** Dec 28, at the end of run 20261227-1336-C2. The restart began at 06:33:46 (20,820 MB), the run finished at 06:34:30, the restart saved, started the game again and stopped with code 2 at 06:36:58 (Winter 11, 1089, 18:00). The run is whole; I closed the game with the autopilot's quit at 06:38:50.

## 73. A wake or a fresh book is lost when the chances list meets an enemy group of no strength

**Seen twice: Dec 21 in run 20261221-0452-C2 (doctrine), day 104, and Dec 22 in run 20261222-1730-C2 (facts-only), day 180.** Corrected Dec 23: I first wrote that only the doctrine runs could meet it. The module builds the chances list for every realm's agent (`Brain.cs` lines 778, 925 and 1367), and `chances_page = off` only keeps the page out of the files, so the facts-only runs can meet it too.

**What happens.** Building the kingdom's wake failed with "Index was out of range" in `Views.ChanceLines` (Views.Lists.cs line 70, `near[0]`), so that wake was never written. The next wake (#32930) was written 28 seconds later, about four in-game hours on, with the news of the hours between.

**Example.** 09:24:14 on Dec 21 (day 104, Autumn 20, 1088), session `20261221-045105`, errors.log: `the poke of new_kingdom, #1`, `ArgumentOutOfRangeException` at `Views.ChanceLines` from `Brain.PokeSteps`. The run's events hold it as its only `error`; the four earlier doctrine runs on the same tools have none.

**Second case.** 23:52:48 on Dec 22 (day 180, Autumn 12, 1089), session `20261222-233905`, errors.log: `the write 'fresh book of new_kingdom', step 2, #1`, the same exception at the same line, from `Brain.BookSteps`. This time a fresh book was lost, not a wake: after 30 seconds the war room gave up waiting, and the rest of that review was answered from the book it began with.

**Why.** A group is skipped when our lords near it fall short of `ChanceMargin` times its strength. A group of strength 0 (a party whose men are all wounded, or one emptied that hour) needs 1.5 x 0 = 0, so an empty list of our lords passes the test, and the line then reads the nearest of them, `near[0]`, from that empty list.

**Fix to make.** Skip groups of no strength, and leave the group out when `near` is empty, before `near[0]` is read.

**How to check the fix.** A made-up view in the smoke test with an enemy party of strength 0 and none of ours within 13 hours: the chances list leaves it out and the wake is written.

**Again:** 21:18:38 on Dec 24, session `20261224-191610` (run 20261224-1643-C2), errors.log: `the write 'fresh book of new_kingdom', step 2, #1`, the same error at the same line.

**Again:** 01:42:06 on Dec 28, session `20261228-012703` (run 20261227-1336-C2, about day 57), errors.log: `the write 'fresh book of new_kingdom', step 2, #1`, the same error at the same line. The only error of that run.

## 74. A siege order says "broken" with no siege, and drops lords who are camped or given it again

**Found Dec 23 in the records of 12 series runs.** A fix for the games I play is under way. The series copy keeps the fault, so it is part of how the series runs are read.

**What happens.** Three faults in the same order (`besiege`):
- **"The siege of X was broken" when no camp ever stood.** The order says so after 6 hours in its siege step without a camp, even if none had been set up.
- **A new order for a lord in the camp pulls him out**, and the siege can end with him.
- **The same order given again after a lift changes nothing.** The lord takes the new numbers but stays where the order had stopped, in "withdraw" or "out", so he does not march back.

**How often.**
- 14 of 28 "broken" notices came within about an hour before the camp went up.
- 10 of our 120 lifted sieges were lifted by a new order for a camped lord.
- 50 lord-orders in 9 runs were given again after a lift and stayed in "withdraw" or "out", a median of 26 hours.

**Why.**
- `besiege.json` line 45: `hours_in_state > 6 and not besieging and not our_siege(at)` ends the order as broken; nothing asks whether a camp had stood. Entry 9 is the same notice while a siege still stands.
- `Orders.cs:428` sees that the lord already holds a siege order for this place and keeps it running. `Runner.GivenAgain` (`Runner.cs:624`) then takes the new numbers, partners and next order but leaves the order's step as it was, whatever that step is.

**Fix to make.**
- Say "broken" only once a camp has stood; before that, say that the camp has not gone up yet.
- Tell the agent, before it takes effect, when a new order would pull a lord out of a standing camp.
- When the same order is given again in "withdraw" or "out", start the siege again from its march.

**How to check the fix.** "Broken" notices with no camp before them: none. A siege order given again after a lift: the lord is on the march within the hour.

## 75. A group sent to attack turns aside because its caution rule misses part of the group

**Found Dec 23 in the records of 12 series runs.** Open in module 0.34.2 and in the series copy.

**What happens.** Several lords are sent at one enemy together. On the way, one of them meets a danger the group could face, is weighed without the others and turns aside, so the rest arrive short of him.

**How often.** In groups of 3 or more on `engage`, 169 of 1,403 orders turned aside at the default caution or lower, against 7 of 794 at caution 0.

**Why.** The general safety rule (`Runner.Safety`, `Runner.cs:2076`) weighs the danger against the lords who could join a fight where he stands now, within `join_hours`, not against the group he is to fight with. `World.Friends` (`World.cs:721`) also leaves out a lord who is inside a castle or town at that hour, even one of the same group about to ride out.

**Fix to make.** On an attack given to a group, count the group's lords who are still on their way to the same target, those inside a holding included, by when each could be there.

**How to check the fix.** The share of group attacks that turn aside at the default caution comes down toward the share at caution 0, with no more lords lost on the way.

## 76. Some orders never reach their next order, and nothing says so

**Found Dec 23 in the records of 12 series runs.** Open in module 0.34.2 and in the series copy. Entry 42 was the same fault for gifts.

**What happens.** An order can carry a next order ("then"). In two cases it never starts, and the agent is not told:
- **"Go to" a village of ours or an ally's never finishes**, so what should follow never starts.
- **`disband`, `boost`, `add` and `release` drop their next order**, and their answers do not mention it.

**How often.** 0 of 340 "go to" orders to a village finished. 65 next orders have been dropped by the four army orders since Dec 15.

**Why.**
- `goto.json`: for a place of ours or an ally's the order ends on `inside(at)`, which never came true at a village. An unfriendly place ends within 6 of it.
- `Orders.ArmyChange` and `Orders.BoostOrder` carry the order out and answer without reading `Then`.

**Fix to make.** End a "go to" a village once the lord is close to it. Start the next order after the four army orders, or refuse it with the reason in the answer.

**How to check the fix.** A "go to" a village with a next order: it finishes and the next one starts. The four army orders with a next order: it starts, or the answer says why not.

## 77. A new watch in an answer read right after a load is refused

**Found Dec 23 in doctrine run 20261223-0606-C2.** Open in module 0.34.2 and in the series copy.

**What happens.** An answer written while the game restarts is read as soon as the save is loaded. Its orders wait for the clock and are carried out. Its watches are checked at once, before the first hour of the realm has been copied, and each is refused: "no hour of your realm has been copied yet, so its names cannot be checked".

**How often.** 6 watches at 5 loads of this run (11:24 two, 12:53, 13:23, 14:32, 14:58); 25 in the kingdom's receipts.log over all its runs.

**What it cost.** Little here. The refusal is written in receipts.log, and the agent set 5 of the 6 again within about a minute and a half. The sixth was a change to a watch already kept, which it ended 4 minutes later.

**Why.** `Watches.cs:82` refuses when there is no copy of the realm yet. Orders in the same answer wait instead.

**Fix to make.** Let the watches of an answer wait for the first copied hour, as its orders wait for the clock.

**How to check the fix.** Restart while an answer with a new watch is being written: after the load the watch is kept.

## 78. "Save and exit" leaves the save without its orders file, so a load carries nothing on

**Found Dec 23 in my A game** (session 20261223-165456, module 0.34.2, the save of 18:00:42). No other session has the error in its errors.log.

**What happens.** The game had already ended the campaign when the save's closing step ran ("campaign ended" 18:00:44.67, the error 18:00:45.30). The step stopped with a NullReferenceException, so everything after it was skipped: the orders file, the wage caps taken back, the garrison plans, the run's own record of the save and the history note. The save itself is whole.

**What it cost.** The save was not loaded yet, so nothing is lost so far. Loaded as it stands, it would carry on nothing:
- The orders file and the garrison plans beside it are from the save 35 seconds earlier, 2 in-game hours older (hour 2196936.11 against 2196938.06). A load takes them only when their hour is the save's own, within 0.05 (`CarryOn.Read`, `GarrisonKeeper.cs:673`).
- So 246 orders, 58 wage caps, 4 watches and the garrison plans would be gone.
- The history note is missing too (`History.Of` has the same limit), so the agents' conversations would be cut at the wrong place.

The save's files are to be repaired, with the game closed and copies made first, before it is loaded.

**Why.** It is not a matter of timing; it happens at every "save and exit".
- The game's map screen listens to the same "save is over" event (`MapScreen.OnSaveOver`, `_exitOnSaveOver`), is called before the module, and ends the campaign inside its own call.
- By the module's turn `Bridge.Stop` has run: `Running` is false and `History` is null. `Orders.TakeBackAfterSave` (`Orders.cs:2013` of the 0.34.2 build) then fails on the lords' parties, and `BridgeBehavior.OnSaveOver` runs its eight steps under one guard, so the rest is dropped.

**Fix to make.** Take down what the files need as the save begins, and write them from that. A guard for each step is not enough: with the campaign gone, the orders file, the garrison plans and the history note would still be skipped. In work on a branch from `battle-discovery`.

**How to check the fix.** Give an order, then "save and exit" under a new name: the orders file is there with the save's own hour, and a load carries the order on.

---

## 79. The first siege after a change of the mod list loads for minutes (open; nothing to be done for now, Dec 26)

**What happens.** The game keeps its finished graphics programs in `C:\ProgramData\Mount and Blade II Bannerlord\Shaders\CoreShaders\D3D11`. When it starts with another mod list than the time before, it throws them away and makes them anew, a few at the start and thousands as a big siege opens. The game's thread then stands still for up to two minutes at a time.

**Example.** Ashúrz on Dec 25 took 4 min 37 s to load (8,454 programs made in that start), the first try at Dale on Dec 26 stood still for minutes (7,860). The second try at Dale, after a start with the same list, opened in 21 seconds (228 programs in the whole start).

**How sure.** The logs of 20 starts are still there (Dec 23 to 26). 16 of them had the same list as the start before and reached the main menu 26 to 34 seconds after our module had loaded; the 3 with another list took 91 to 108. The first has no start before it to compare with. No exception. What else changed at those three starts: the version of our own module and of TFAOMFixes, and a few settings of other mods; a change of those alone never came, so they aren't ruled out by themselves. The game's own log doesn't say that it throws the programs away.

**When it comes.** At each switch between my own game (with ProceduralScenes and TAOMProceduralScenes) and a run of the series (without them), in both directions. A run of the series is hardly touched, since nobody fights a battle on the screen; it only starts about a minute later.

**What to expect meanwhile.** The first big siege after a switch pays once. The programs it made stay for later sieges and later starts, as long as the mod list stays the same; a fresh start alone doesn't help. A copy of the finished programs of my own list, with the list beside it, is kept in `C:\BannerlordArchive\shaders\20261226-2055-own-with-ProceduralScenes`; nothing uses it.

## 80. An answer whose "do" or "why" is a list instead of text stops the agent's later answers from being read (open; never seen)

**What happens.** The module reads `why` and a next order's `do` as text (`AgentChannel.cs`: 356 and 1325 in the series' frozen 0.31.4). If an answer holds a list there, reading that file throws. The file stays in the agent's `orders` folder, so the module stops at it at every look, and no later answer of that agent is read. The game and the other agents go on, and nothing says so to me.

**How often.** Never so far: the campaign agents' chat looked through 22,579 answers, and no log of a game session that is still there holds the sign. Found by reading the code (ticket C19).

**The sign.** `background job 'agent orders folder'` together with "Can not convert" in the session's errors.log or story.log, while the agent's receipts stop.

**What to do in a run of the series,** without touching the frozen tools: move that one file from `<agent's folder>\warroom\orders` into `orders\done`, write it into the run's folder as a note and into the change log, and tell the command center. That answer's orders are lost, and the later ones are read. Nobody writes the answer anew by hand (series.no-help).

## 81. My e-mail address and account number stand in the raw records (open: to be taken out before any raw record leaves this computer)

**Where.** In every agent call's `raw.jsonl` (Claude Code's own first lines name the account) and in every conversation file (`transcript.jsonl`, `<session id>.jsonl`: a line `session-owner`). So they are in the records folder (`logs\warroom-*\calls`), in the archive, in each run's `bundle.zip`, in the agents' memory folders and in the backup.

**Where not.** A run's own files: `run.json`, `setup.json`, `modset.json`, `days.jsonl`, `events.jsonl`. Looked at in doctrine run 10 (20261225-1702-C2), Dec 27.

**Before publishing.** Copy the records, take the account's fields and the `session-owner` lines out of the copy, search the copy for the address, the account number and the names, and give out only the copy. The records here stay as they are.

## 82. The check after a load warns of lords my recruiting tours have just sent out (open: a false alarm, no harm)

- **What it says:** "After loading, 4 lords we once held have the game's AI switched off: Halmod of Eye Cult, Reingarda, Sulhana, Zimrazîn. A save may have caught them. [...] tell me." (my own game on 0.41.0, session 20261227-111654, 12:08:05). The series' runs on 0.31.4 say the same at about half their loads, with 1 to 49 names.
- **What it is:** TFAOMFixes (`LordRecruiting.cs`) sends weak computer lords round to recruit, with the game's AI off while they ride, and hands every one back before a save. After a load the first tours begin with the clock's first hour. `Orders.CheckPastHandbacks` looks just after that, and leaves out only our own orders and Party AI Controls' ones, not the tours. The daily look (`DailySweep`) does leave them out (`OnRecruitingTour`).
- **Seen:** at the load itself no lord had his AI off (one party without a lord). At the day's look, 12:26:51, 97 lords were on tours, Halmod and Sulhana among them, the other two were free again, and nobody was held by anything unknown. In three runs of the series the same: of 57 lords warned of, 42 were on a tour at the next daily look, 15 free, none held by something else.
- **Mending:** the same question in `CheckPastHandbacks`: `&& !OnRecruitingTour(p)`. Not in the frozen series.

## 83. A crash in a battle on the screen, from my own change for more than 2,040 soldiers (repaired Dec 27; several castle defences on Dec 28 ended without it; seen once)

- **What happened:** my own game (0.41.0, session 20261227-180615) crashed on Dec 27 at 23:07:06, a second after I had won the defence of Sirannon. The win wasn't saved; the last save was from 22:51:05, just before the battle.
- **The sign:** access violation in the game's own code at `TaleWorlds.Native.dll+0x6cdeef`, on helper threads. The picture stands still about a minute first, because the main thread waits for them at `+0x1f3344`; that place alone says nothing about the cause.
- **What it is:** TFAOMFixes moves the engine's lists of soldiers so that more than 2,040 fit. One place, `+0x6cded1`, still reads the old address: it writes it divided by 8, and the generator of the table looks for whole addresses only.
- **When it comes:** only in a battle on the screen, only while that list holds 2,040 men or fewer (it held 2,038), and only if a soldier runs a rare branch of the engine. The table has been in use since early November, and this is the only crash there that I know of.
- **What it isn't:** neither the agents nor the memory (about 3.8 GB were left).
- **The runs of the series** load the same table, but nobody fights a battle on the screen in them. If a run ever stops at `+0x6cdeef`, it is this.
- **Mending:** the tables of the soldier limit, version 7, hold one more edit for that place (1,582 instead of 1,581). In my game since Dec 27, 23:22. The evidence is in my notes on the soldier limit.

## 84. A battle stands still when a spider rider is told to get off (repaired Dec 28, tested outside the game only; seen once)

- **What happened:** my own game (0.41.0, session 20261227-232222) on Dec 28, in battle 20261228-010000 against Muzrak, with 4,062 soldiers. From about 01:01:24 on the engine failed again and again, 426 times by 01:01:40. It had slowed down a lot, so I closed the game at 01:01:43, with three won battles not saved.
- **The sign:** lines "BAD MEMORY ACCESS - the engine at +0x6372d6 was reading a null-ish address (0x3)" in TFAOMFixes' `boot_log.txt`, called from `+0x605703`, `+0x5eef10`, `+0x5f4052`. TFAOMFixes catches the fault, so the game doesn't crash by itself.
- **What it isn't:** not the crash of entry 83 (another place in the engine), and not a lack of memory (about 7 GB could still be claimed at the first fault).
- **What it is:** `+0x6372d6` looks up the move for getting on or off an animal. There is one for horse, camel, elephant, chariot and warg, but none for the spider, because the pack's file with the spider entries is never loaded. The engine then reads its own "not found" marker as data (address 3 is the marker -1, plus 4) and breaks off the battle's step, in every frame anew. So the battle stands still.
- **What set it off:** the enemy's battle agent ordered three formations to dismount, and the order took hold as the deployment ended at 01:01:22. There were 11 spiders in the battle. In the battle before, 71 riders got off without trouble, and there was no spider. That it was a spider's rider is inferred, not proven.
- **The soldier tables v7** (entry 83) have nothing to do with it: they change one read in another routine.
- **The runs of the series** can't meet it, because nobody fights a battle on the screen in them.
- **Mending:** TFAOMFixes 1b83776, for my own set of mods only: riders on mounts the game has no getting-off move for stay mounted when told to dismount, and nobody can climb onto such a mount. It goes into the game the next time I play. Then `boot_log.txt` should say "mount guard: on - getting off guarded at 4 of 4 doors".
- **Records:** `C:\BannerlordArchive\crash-dumps-20261227`.

## 85. After each load, orders wait 11 to 23 seconds while the realms' histories are read again (repaired Dec 28, tested outside the game only; my own game)

**What happens.** In the first hour the clock runs after a load, the background helper reads the chronicles of all four realms again, one after the other, as part of that hour's job. No order gets its next move until it is done. The clock runs on meanwhile, so with the game running fast the lords stand still for hours of the game.

**Example.** Dec 28, 18:19:54: I sent out the lords at Glad Thaw through the lieutenant and ran the clock fast. The clock ran from 01:00 to 08:00 of Summer 9 in about 23 seconds, and the lords with new orders stood on "hold" all that time. I wrote "I think some are holding for no reason". They moved as soon as the clock ran again, at 18:20:50; the orders were in force all along.

**How often.** At all three loads of the day that were looked at: 22.6 s (14:06), 11.4 s (16:02) and 18.3 s (18:19). The hour's own order work took 1.2 s of the last.

**Why.** The history of my realm is read past 717,121 lines of other lines of history, which took 7 to 14 s alone; Dol Guldur's past 140,099, the Orcs' past 103,378, Rhun's past 6,565 (`Chronicle.cs:153` writes the line "loaded"). The files grow with every session.

**Also seen, cause not looked into:** at 18:23:28 (Summer 12, 21:00), far from any load, one hour's order work took 18.0 s by itself, right after one of 5.4 s. (Looked into the same evening: another fault, entry 86.)

**Effect.** Nothing is lost, but orders given right after a load start hours late when the clock runs fast.

**Fix to make.** Read the chronicles before the clock can run or apart from the hour's job, and don't go through the other histories at every load.

**Until then:** after a load, let the clock run at normal speed for about half a minute before running it fast.

**Mending (Dec 28).** The helper reads the histories in pieces of about 20 ms from the load on, after the orders and before the reports, and only the stretches of the sessions the save lived through ([MEMORY.md](MEMORY.md), "How a load reads the chronicles"). The reports wait until each history is whole. On copies of my four files, on the helper's cores: my realm's 4.3 s became 0.1 s, and 0.3 s the first time, when the places of the sessions aren't noted yet; the lines and the agents' files are the same as before for 17 saves. With 456 MB of other saves' lines added it takes as long as before.

**Not seen in a game yet.** To look at: the `chronicle` `loaded` lines of the trace after a load (`wall_ms`, `longest_piece_ms`), and that the first hours' `orders_total_ms` are like the later ones'.

## 86. An hour's order work takes seconds when lords keep away from an enemy near the shore (repaired Dec 28, tested outside the game only; my own game)

**What happens.** A lord who can reach no refuge looks for the way out in 24 directions, 12 points each, and asks for each point how soon every enemy near him could be there. A search for a way to a point in the water goes through all the ground there is to reach before it says there is none: about 1.4 ms on the helper's cores with the game closed, twice that beside it. The other orders of the hour wait.

**Example.** Dec 28, 18:23:10 and 18:23:28 (Summer 12, 20:00 and 21:00): 5.4 s and 18.0 s. Ulfeytel, Gralza and Bard II kept away from 5 to 9 enemies outside Hrossdal, an hour later from 37; so did Valkava. The three together took 13.7 s, Valkava 4.1 s, with some 3,300 and 1,000 searches in vain.

**Why so many.** A direction should end at the first point the lord can't reach himself. But a point within 5 of the end of his own march counts as reached, water too (`World.PlannedWayTo`), and then every enemy is asked about it.

**How often.** On Dec 28, 24 hours in seven sessions, six of them of the runs of the series on 0.31.4, had more than 3 s of order work, these two among them. Rebuilt from the records with stand-ins for the enemies, whose places those records don't hold:
- the same cause at about the same size: 09:08:05 (5.9 s), 09:08:11 (5.1), 12:19:59 (3.5), 12:20:11 (4.7), and 10:49:17 (2.6);
- the same cause, but it explains only a part: 09:07:55 (8.1), 09:09:32 (4.3), 12:19:37 (6.2), 12:21:19 (4.4), 12:23:00 (4.9);
- likely, not shown: 10:22:38 (4.0).

**Two without a known cause.** 13:08:12 (session 20261228-124946, Autumn 8, 1089, 05:00, 4.1 s): the rebuilt hour doesn't show it. 10:43:44 (session 20261228-103935, Winter 5, 1088, 13:00, 3.1 s): not rebuilt. To find it, compare the times of the `tool` `step` lines within that hour in `trace.jsonl`: the gap stands before the lord whose turn took long, or after one who only goes on keeping away and writes no line.

**Mending.** `Ways.Way` asks first whether the end is closed ground and then says "no way" at once, which is what the search always ended with: 60,000 ways on the game's own map are the same, and no lord chooses otherwise. The hour rebuilt from the records went from 9 to 12 s to 0.1 s.

**Left as it is.** That a point in the water can count as reachable for the fleeing lord himself. Mending it could send him another way than today.

## 87. The end of a test run takes the waiting answers of my own game's rivals (mended for control runs Dec 29, open for the others; my own game; seen once)

**What happens.** When I close my own game just after a save, its rivals' last answers come while it closes. They lie in the rivals' orders folders until the next load, which takes them, since they answer wakes from before the save (`CarryOn.TakesByPoke`). If a test run plays in between and reaches its end, `autopilot.ps1` (`Keep-LeftOrders`) moves them into that run's records: it empties the orders folder of every agent in the settings, also of those that are off in the run. The next load of my game then doesn't find them, and the rivals believe they have given orders that never came.

**Example.** Dec 28: my save of 19:14:19, eight answers from 19:14:34 to 19:16:13 with 88 orders and one vote (the Orcs' to wakes 21224 and 21225, Dol Guldur's to 15511 and 15512, Rhun's to 566 and 568). Facts-only run 10 ended at 22:55 and moved them to `runs\20261228-0645-C2\orders-left`.

**How often.** Once. No earlier run of the series has a rival's answer in its records.

**Put right that time.** Copies with their old times back in the rivals' `warroom\orders`; the originals stay in the run's records with a note.

**To mend.** The scripts that set my game aside for a run (`back-to-run.ps1`, `start-next.ps1`) should set the rivals' waiting answers aside too, and `to-mine.ps1` bring them back, as they already do with the kingdom's. Since Dec 29 the scripts of the control runs do it (`start-controls.ps1` sets them aside, `to-mine.ps1` brings them back); `back-to-run.ps1` and `start-next.ps1` don't yet. Before a run started with those two: look into the three rivals' orders folders.

## 88. No list and no page of a place names the lords who stay there without troops (open; found Dec 29 in the twenty runs)

**What happens.** A lord of the realm who has just been freed, or lost his party, stays in a town or castle without troops. If the place falls, the game takes him prisoner. The agent's page of the place names the lords inside only if they lead a party, the page of lords with no order leaves the others out, and no order can move them. Only a look-up by the lord's own name says where he is (KNOWN-FAULTS 67). So the agent weighs a relief, or gives a place up, without knowing who is lost with it.

**How often.** In the twenty runs of the series 126 of the kingdom's 1,493 lost lords were taken as a place fell without standing in any battle, at least one in every run; eight at once in Goblin Town (facts-only 1, day 25), seven in Dale (doctrine 3, day 168).

**What the agent wrote.** Doctrine 10, after Dale fell on day 190: "8 of our lords who were sitting inside the town without parties were taken with it [...] I never checked who was inside."

**Where.** `HeroesWithoutParty` is read only in `TestSetup.cs`; `Capture.cs` keeps a lord without a party for his own page alone.

**Not looked into.** Whether each of the 126 had no troops: the record doesn't say it, only that no battle names him.

## 89. A question about the ground of a battle is lost when its file is read at the moment it is written (open; found Dec 29 in my own game; seen once)

**What happens.** The battle room asks the game for a look at the ground by putting a file `look-a<n>.json` into the battle's folder; the game looks there twenty times a second. If it opens the file while that is still in another program's hands, the read fails. The name is by then already on the list of the questions seen, so the file is never opened again. The commander waits its time out and is told that the question was not answered.

**Example.** Dec 29, 20:33:43, the siege on Summer 17, 1091, 12:00: the enemy commander's question a19 (the formation infantry 3). `errors.log`: "the battle agent: reading the battle room's answers (handled), #1", an IOException on `look-a19.json`. Its eighteen earlier questions in that battle were answered; its next orders came at 20:34:06.

**How often.** 3 of the 391 questions of all battles so far went unanswered; the other two are of Dec 25, and I haven't looked into their cause.

**Where.** `BattleChannel.Read` (`BattleChannel.cs:236-240`): `_asked.Add(name)` comes before `File.ReadAllText(path)`.

**To mend.** Put the name on the list only once the file has been read, or take it off again when the read fails; the next look, 50 ms later, then finds it.

## 90. After a load, lords on a recruiting tour are reported as frozen (open; a false alarm; found Dec 29 in my own game)

**What happens.** At each load the module looks whether lords it once handed back still have the game's AI switched off, and raises the serious alarm `load_frozen` if so. It leaves out the lords held by an order of its own or by Party AI Controls, but not those on TFAOMFixes' recruiting tour, which switches the game's AI off on purpose. The daily sweep knows that tour.

**Example.** Dec 29, 20:16:47: Lilizha, Mary and Ushka. The sweep of 20:17:28 has all three among the 128 lords on tour, and by 20:17:31 the AI was back on for Lilizha, not by the module.

**Where.** `Orders.CheckPastHandbacks` (`Orders.cs:2466-2482`); `DailySweep` below it tells the tour apart.

**Not looked into.** Whether earlier alarms of the kind were the same, as the 47 lords on day 174 of a run whose cause the change log leaves open.

## 91. The siege report says "the camp storms now" while the storm is held (repaired Dec 30, tested outside the game only; my own game)

**What happens.** At a siege of ours the report's line ends "Your storm rule: ...; by it the camp storms now", for days, and no storm comes. My lieutenant told me on Spring 20, 1091 that the camp at Nanduhirion storms now.

**Example.** Nanduhirion, Spring 14 to 20, 1091: the storm guard held the storm (enemy strength 70,447 could reach the camp), and the agent was told so once.

**Cause.** The line was made from the order's numbers alone (`Runner.StormRuleFor`), without this hour's weighing. So it knew of no hold: not the storm guard's, not the question about whole realms, not the first hour after a load. With storm 0 it gave chances for a storm that couldn't come. The same in a relief's warning ("The camp may storm now.") and in the storm's clock.

**Repair.** The line takes the rule the game goes by (`Runner.StormRuleGiven`), which knows by what the storm is held, why, and what would end it. Rules besiege.held-said and besiege.held-why.

**Not changed.** When a camp storms. A camp I lead myself still reads as if the game's commander decided on its storm.

## 92. A guard order given inside a besieged castle or town sends its lord out of the gate (repaired Dec 30, tested outside the game only; my own game)

**What happens.** A lord who stands a siege is given a guard of that very holding, and an hour later he is outside, on his way to another castle.

**Example.** Autumn 5, 1091 (session 20261229-200819, hours 2200560 and 2200561): Orvar, Nali and Tyaska in Dale, Asta and Eryndor in Westoft. My lieutenant gave them their guard anew on my words. Westoft fell on Autumn 9.

**Cause.** The order began with an hour's ride to the first stop of the loop that isn't besieged, and looked at the siege only after it, when he was no longer inside. The same blind hour took a guard out of his shelter when his order was given with other numbers. A recruiting tour rode on to its next stop out of a besieged place, also when the siege began while he was there.

**Repair.** The guard looks before he rides, in the hour after the order; the tour stays until the siege is over. Rules guard.looks-first, guard.inside-already, recruit.in-a-siege, orders.out-of-a-siege, orders.stays-with-him.

**Looked at and right already.** Garrison, supply, rest, sell, goto, hold and relieve at the besieged place, and a guard taken up again at a load.

## 93. Warnings from my own orders reached neither my lieutenant nor me (repaired Dec 30, tested outside the game only; my own game)

**What happens.** An order that runs says what matters to it: a relief is coming, a storm is held back, a decision is asked for. When many orders spoke in the same hours, most of it was dropped without a word. My lieutenant then answered me from what was left.

**Example.** The camp at Nanduhirion, 1091. Spring 14: the storm guard held the storm, and the camp asked twice for a decision on it. Summer 6, 04:00: 42 enemy lords, strength 19,156, were coming against our 18,225. Both times these lines were among those that got lost, behind dozens of others from 35 lords. The camp was attacked on Summer 6 at 12:00 and destroyed on Summer 9; 35 lords and 7,570 men were lost.

**Cause.** `Lieutenant.Heard` kept the first six pieces of each bundle, whatever they said, and on fast-forward one bundle covers many hours. Of what was kept, a message carried the last twelve lines. Lines from orders also stood among the receipts and pushed those out. I was shown none of it, by my own wish of Nov 8 that the window shouldn't list what the game does with each order; a danger to an army was never meant by that.

**Repair.** Nothing is dropped any more: news is sorted by what it says, drawn together, the gravest first, and counted as told only when my lieutenant has answered (`OrderNews.cs`, unit order-news). Orders name the kind of their news themselves (`Trigger.News`). A check reads every sentence of the order library, so that a new one can't come in unsorted. Rules lieutenant.news-*.

**Not changed.** News alone still wakes nobody. Seeing to a front by itself is the next step, a front in my lieutenant's hands.

## 94. A later save of a game I had left is taken for this one (my lieutenant: repaired Dec 30, tested outside the game only; the realms' agents: open; never seen in play)

**What happens.** From one save I play on twice. The second time I load a save of the first game whose date is later than all the agent's conversation knows. The conversation is carried on as if nothing had happened, though it holds what was said and ordered in the other game.

**How often.** Not once so far: none of the 77 changes of load on record is one. It was found by reading the code, while the memory of a handed-over front was checked over a load.

**Cause.** Both conversations take a save for a later point of the same game when its date is no earlier than the last hour they know. Which game the save came through is written in its history, but wasn't asked.

**Repair, my lieutenant.** The save's history is asked now (`Talk.HeldBy`): if it didn't come through this conversation, the conversation goes back to where the two games parted, and is told so. The same holds for the conversation of a front.

**Open, the realms' agents.** `Room.Continuous.cs`, `samePoint`, has the old condition. It needs the same question, and its own checks.

## 95. The ranking tool stops at a run whose kingdom has no town or castle left (open; the twenty runs aren't touched)

**What happens.** `tools/run-ranking/measures.py` ends with an error for controls 7 and 10 (`20261230-0819-C0`, `20261230-1224-C0`).

**Cause.** A kingdom without a town or castle has an empty page of borders. `records.py`, `border()`, reads the enemies' strength from that page's first line.

**How often.** Two of the ten control runs. No run of the series ended with fewer than 19 towns and castles, so the ranking of the twenty is as it was.

**Fix to make.** An empty page means no borders and nothing held. The enemies' strength then comes from the last page that still named them, and the day of that page is told beside it. The doc's own counting does it this way already.

## 96. The enemy's commander read an empty form instead of its realm's plan (repaired Dec 30 for 0.45.0, tested outside the game only; my own game)

**What happens.** As a battle opens, the agent that commands the army I fight gets the plan of its realm's agent. It got "(not set yet)" under every heading: the notes' empty form, 102 bytes.

**Example.** The first battle at the bridge, Dec 30, 2026. It was so in all three realms that have an agent.

**Cause.** `BattleAgent.About` handed over `notes.md`. An agent that works from files writes its plan on pages (`plan/the-plan` and others, in `pages.json`), and its notes stay as they were made.

**How often.** In every battle since the first one with a commander, for every realm whose agent works from files.

**Repair.** The battle room reads the pages of the plan out of that agent's folder (`BattlePlan`), each under its name and date, with the names beside the ids. The notes are read only when no page holds a plan. An empty form counts as no plan, and then the commander reads that its realm's agent has written none.

**How to check it.** The first message of a battle (`talk\001-message.txt` in its folder) has the plan as the realm's agent wrote it, or the sentence that there is none.

## 97. An answer that names the same field twice ends the war room (open in the frozen war room 0.27.1; my own game handles it since Dec 26)

**What happens.** An agent writes one field twice in an answer, for example `"review_in"`. The war room's program ends with an error, and that agent commands nothing until its war room is started again.

**Example.** Run `20261231-0241-C2`, the first try with Haiku, at 03:05:48 on Dec 31, 2026 (day 10). Nobody noticed until the game restarted at 03:30. From day 10 to day 19 the kingdom had no agent. I set the run aside and don't count it.

**Cause.** `Room.Extract` catches a `JsonException`, the error of an answer that isn't valid JSON. A doubled field throws an `ArgumentException` instead ("An item with the same key has already been added"), and nothing catches that.

**How often.** Twice, both with Haiku: the run above, and run `20270101-1446-C2` on day 1 (Jan 1, 2027, 14:51:26). Never in Haiku runs 1 and 2, and never in the runs on Opus 5.5.

**What I did for the runs.** The frozen tools stay as they are. A guard beside them starts the war room again within about ten seconds and writes each time down (`rooms-<tag>.jsonl`). In run `20270101-1446-C2` it took 8.2 seconds and cost the agent one answer. The number of these restarts is named beside each run's result.

**Repair.** In my own game `Room.ReadWhole` reads such an answer since Dec 26. The same gap is still open in `Shelf.TrackReads` and in the agents' main loops.

**How to check it.** Give the war room an answer with a doubled field: the program stays on, and the log says what it made of the answer.

## 98. A held start of the battle room keeps both commanders silent (open; found Jan 1, 2027 in my own game; seen once)

**What happens.** A battle begins, and neither the enemy's commander nor my lieutenant says or orders anything. The game's own AI leads the enemy's army. The log says "it is still thinking", which isn't true: the commander hasn't been asked yet.

**Example.** Battle `20270101-192235` against Rhun. Windows held the start of both battle rooms from 19:22 until 19:35:46, about 13 minutes, most of it while the battle was loading. In the battle itself 433 seconds passed without the agents.

**Cause.** `BattleChannel.Room()` starts the battle room with `Process.Start` through the Windows shell, on the same thread that writes the messages to it. The program ran within a second, but the call came back only 13 minutes later. Until then no message was written: the first three all carry the time 19:35:46. The freeze probe shows both threads waiting in `ShellExecuteOnSTAThread`. Why Windows held the call is unknown.

**How often.** Once. In the 81 battle folders from Dec 25 to that evening, the first message came within 5 seconds of the folder everywhere else. The battle rooms end after 20 minutes without a battle, so each later battle brings a new start, and with it the risk.

**Fix to make.** Start the room on a thread of its own, so that the messages are written meanwhile. A start under way counts as tried and isn't made twice. The log says that the start is held up.

**How to check the fix.** With a start that is held on purpose, the first message is written at once and the battle room answers it.

# Small wording faults

| # | Fault | Example | How often (run 20261205-1200-C2) | Later runs (doctrine / facts) | Cause | Fix |
|---|---|---|---|---|---|---|
| 30 | "Too little gold" shows gold above the floor | Day 34: "he has too little gold: 3,075, and the game keeps a lord from recruiting below 3,050" (the test also counts one recruit's price) | 11 of about 190 "no gold" endings | 7 of 73 / 0 of 14 | `RecruitTour.cs:273-276`, `477-488` | Name the recruit's price |
| 31 | The road distance is shorter than the straight one | Day 168: "Kazrag, strength 564, 6.2 (2.0 by road) away" | 20% of distance pairs in notices (5% in the previous run); 530 of 3,093 in tool answers | 34% / 31% of notice pairs | `Roads.cs:15-25`, `47-48`: the straight line is measured to the centre, the road to the gate | Measure both to the same point |
| 32 | "No siege of it is known" inside a relief warning about "your side… at the siege" | Caras Laerolin day 77, Gwígar day 112 | 17 notices | 9 / 33 | `besiege.json:53-54`, `World.cs:909-912` | Hold the warning until a camp exists |
| 33 | Order pages send the agent to files that aren't there | "read tools/<name>.json in your channel"; "File does not exist" (camp_strike day 20, boost day 133) | 2 failed reads | 2 / 5 | `Shelf.cs:1134` | Give the right folder; drop the line for orders with no file |
| 34 | A new conversation is told "the handover below", and there is none | Every new conversation; the agent reads notes/handover.md instead | 18 of 18 | 28 of 30 / 17 of 18 | `Room.Continuous.cs:1488`, used by `Room.Files.cs:203-207` | Point to notes/handover |
| 35 | A watch refusal gives the wrong end date | Day 178: "no watch of that name (it ended Summer 12, 1089 …)", though a watch of that name was set again on Summer 18 | 1 | 0 / 0 | `Room.Messages.cs:91`, `132` | Forget the date when the name is used again |
| 36 | A join order for the ruler is accepted, then fails | Day 52: Aragorn, the ruler, cannot join another lord's army | 1 | 2 / 0 | `Orders.cs:1363`, `1435` | Refuse it when given |
| 63 | Look-ups list lords in a storm at 23 to 123 hours, with no word why | Doctrine run day 39: the agent, "I'm puzzled that Aragorn and the others are listed about 97 hours from Lasgalor while they're supposedly in the storm" | – | 2 noticed / 0 | Likely `Facts.cs:452-453`: it lists by `World.HoursFor` (`World.cs:450-459`), which starts a fighting lord's march after his battle | "In the storm until about X, then N h" |
| 64 | Tools called by their short names get "No such tool available" | Calls to "open", "look_up", "check_tool" | – | 8 / 8 | Not traced | Accept the short names, or explain the right ones |
| 65 | A watch condition with "\|" is refused, though the watches page joins conditions with " \| " | "unexpected '\|' in "besieged(hg) \| besieged(te) \| besieged(em)"" | – | 0 / 2 | `Watches.cs:325` | Join them with " or " on the page |
| 66 | "fort" is a built-in name, so a watch named or using it as a name is refused | Watch refusals | – | 3 / 1 | The language's built-in names | Say so in the refusal |
| 67 | A captured lord of ours is called "not a lord of yours" | Náli, doctrine run day 102 | – | 1 / 0 | Not traced | Say he is a prisoner |

**All twelve were fixed in the play version (module 0.29.0, war room 0.24.0, Dec 6); the playerless test runs keep the frozen tools, so they stay in their records.** Two differed from the table: for 64, Claude Code refuses an unknown tool name before the war room sees the call, so short names cannot be taken, and the instructions now give the questions' whole names (mcp__routes__open and so on); for 67, Náli was not a prisoner at that look-up but freshly ransomed with no party yet, and the look-ups had no page for such a lord: he now gets one, and the order door names who or where holds a prisoner.

---

# Checked and found working

**The memory restart on day 122 (16:39).** This was planned: the game held 20 GB. The game waited for the war room's review in progress to answer, then saved and reloaded. All 71 orders in force were carried on, and the self-checks passed 13 of 13. The agent was told "LOADED AGAIN". No orders were lost.

**Refused orders (99).** Every one reached the agent with its full reason, and the reasons were right:
- 12 besiege orders came 28 s after Felegoth fell to us.
- 14 were for lords captured while a long call ran.
- The gold and wage refusals had true numbers.
- A few were the agent's own mistakes.

**"No gold" and "wage cap" endings.** Real: the lords were at the game's own limits, and the gold sits with the clan leaders.

**Other order handling.** No lord ever held two orders. The tool states "no target", "stalled" and "storm join held" behaved as written.

**Late answers (65).** Expected: the map runs during calls.

**The two report.txt swap errors.** Handled by the fallback.

**Numbers given to the agent:**
- enemy strengths in relief warnings: 632 of 632 exact;
- our lords' strengths in shelter notices: 167 of 175 exact, 7 more within 10%;
- review digest totals: 60 of 60 and 80 of 80;
- battle_odds' "standing now": 83 of 95 exact.

**Forecasts that came true:**
- battle_odds' "every way you win": 40 of 40 won;
- strikes against their target: 926 of 933 won;
- relief rides where our side was stronger: 431 of 444 won.

**Our lords' arrival times.** 48 of 55 within 2 hours.

**"Could be there in N hours" for enemies.** Sound as lower bounds: 1 of 78 came more than 25% sooner.

**Compass directions** were right in 452 of 457 cases, and **holding changes** in 28 of 28.

**Handovers.** Each new conversation's handover page matched the one just written, and only 2 of 221 orders were given again.

**Fog.** No real hidden fact reached the agent.

**Orders that behaved as written:** camp_strike, besiege apart from entry 9 (138 places taken), storm lengths, engage, hunt, relieve, gather, join, sell, supply, recruit.

**Not used in this run, so not checked:** harass, raid, screen, shadow, watch, reserve, patrol.

## In the later runs (doctrine run 20261205-2232-C2 and facts run 20261206-0712-C2)

**Restarts.** Orders carried on: 74 of 74 (doctrine run), 77 of 77 and 77 of 77 (facts run); self-checks 13 of 13 at all three loads. The facts run's two restarts each waited for the review in progress (35 s and 27 s), and its late answer was taken at load. Lost by the doctrine run's stop: entries 37, 55 and 61.

**Orders and refusals.** No lord held two orders at once. Refusal reasons were true, apart from entry 55, and all refused orders (143 and 59) reached the agent with their reasons.

**What the agent was told about Yurzal's Rhûn host (doctrine run)** was true and complete, apart from entry 47:
- it was listed every hour it was in sight (days 151–189), never cut by the 40-party list;
- its men and strength in the review lines matched the world records exactly;
- the siege notices were true;
- the Dale storm forecast said about 57 hours, against 68 real.

**Forecasts that came true:**
- battle_odds' "every way you win": 48 matched, 6 lost (5 lone-lord fights, 1 is entry 46) in the doctrine run; 35 and 1 (Girda alone) in the facts run;
- relief rides where our side was stronger: 645 of 645 and 455 of 463 won;
- guard strikes that fought their target: 464 won and 3 lost, 447 and 12.

**Numbers given to the agent.** Enemy strengths in relief warnings: 959 exact plus 80 within 10% of 1,039 (doctrine run), 1,045 plus 54 of 1,099 (facts run). Garrison and militia in look-ups: 160 of 160 and 91 of 91 exact.

**Arrival times.** Our lords joined battles under way within 2 hours of the stated time in 58 of 68 and 72 of 73 cases; relief riders in 430 of 484 and 347 of 359.

**Sieges and storms.** No camp of ours was beaten by a relief in either run, so the Caras Laerolin question did not come back; the lift rule fired 72 and 19 times. Storms: 16 of 16 and 12 of 12 won or taken.

**Handovers.** Every new conversation read its handover page; 3 of 331 and 14 of 275 orders at openings repeated one already in force.

**Orders that behaved as written**, apart from the entries named: harass (39), watch (41), screen, shadow, reserve, siege_ambush, camp_strike and camp_strike_spot, muster_at, relieve, garrison, rest, goto, gather, hunt, sell, supply, join (36, 43). Not used in either run: raid, patrol. The agent wrote no new tools in either run.

**Fog.** No real leak apart from entry 51.

**The rest.** All 5 freezes were load screens, and the session summaries' counters matched the runs' records.
