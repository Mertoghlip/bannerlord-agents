# The battle agent: an agent that commands the enemy in battles I fight

In a battle I fight against a realm with an agent, that army's formations can be led by an agent of their own instead of the game's AI. It places its men while the loading picture waits, gives orders, and is woken when something happens. This page says what is built, how to switch it on, and what to watch. The rules it follows are the battle entries in [ontology/entries](../ontology/entries); the shapes both programs agree on are in [ontology/contracts](../ontology/contracts).

**Tried once in a battle:** my storm of Ashúrz on Dec 25, 2026, with 0.38.0. The agent led from the first seconds to the end, and the castle fell after 913 seconds. I went through that battle second by second afterwards. 39 faults came out of it, most of them ours, and 0.39.0 mends them; what they were and what each did stands on my ontology page, in the battle agent's plan. Nothing that is new in 0.39.0 has run in the game yet.

## Two programs

- **The module** (`src/BannerlordAgents/Battle/`, in the game) shows the field, holds the loading picture, sets men down, gives orders and hands the army back.
- **The battle room** (`src/BannerlordAgents.BattleRoom/`, beside the game) writes the agent's messages, draws the field from above, asks the model through Claude Code on my subscription, and keeps the agent's folder between battles.

They pass files in `%LOCALAPPDATA%\BannerlordAgents\battle\`, a folder for each battle. The game never waits for a file. The module starts the room when a battle for it opens (`BattleRoom\BattleRoom.exe` in the module's folder), and the room ends by itself after 20 minutes without work. While `battle_agent` is off nothing of either runs.

## The one rule before all others

The battle goes on whatever happens. The enemy fights under the game's AI until something the agent ordered has been carried out, and goes back to it when

- the agent hasn't answered for 60 seconds in a fight (a question it asks meanwhile begins them anew, up to two minutes), or its program is gone (its next answer takes the army again),
- our own code fails (after the third time for the rest of the battle),
- I press **Ctrl+Delete** (for the rest of the battle),
- the battle is decided.

One thing goes on without it: a **full retreat**, when every formation of the agent that has men is on "retreat" by its order. Then nothing is handed back, neither at the result nor when the agent is silent, its program is gone or our code fails; only Ctrl+Delete, or my changing sides, does that. The men run on until the last of them is off the field, and the reserve stays out.

The loading waits at most 3 minutes once both armies stand there, and never beyond 10 minutes after the battle opened. **Space** ends the wait.

## Which battles allow a retreat

| Battle | Retreat | Why |
|---|---|---|
| the agent storms a castle or town | allowed | whoever ran on its order and whoever never came in stays with the army; the storm is called off and the siege goes on |
| its own castle or town is stormed | to the death | nobody who ran stays with it |
| its army attacks me in the open: in the field, at a bridge or ford, at a village, at my siege camp from outside | allowed | the army is left on the map, see below |
| it defends in the open, or comes out of a besieged place; also a relief army beside whom a garrison fights | to the death | the game takes the whole beaten army off the map, also those who ran and those who never came in; after a sally the place falls as well |

To the death means that "retreat" is neither offered nor accepted. The agent is told at the start which kind it is in and what running and losing bring there. Once a battle in which the agent serves is declared decided, no new men of the enemy's side come in any more, in any kind of battle.

The log of a full retreat: `the enemy's whole army retreats`, `the battle is decided during the full retreat`, and `the full retreat is at its end`, with how many got off, fell, and never came in.

**A retreat in the open** is made when my victory is declared while the agent's whole army is on a retreat. The game then does what it does in the battles it works out by itself: nobody who got away is caught, and the army is set down on the map out of my reach. Whoever ran on the order or never came in stays with his lord. Ordinary men who were knocked down become prisoners, as after any battle I win; a lord who was knocked down stays with his party while it has a healthy man left. About half of the food and goods stay on the field. For 12 hours that army keeps away from me (`battle_retreat_rest`), unless its realm's agent gives a new order after it has heard of the retreat. When it can't be carried out on the map, the battle ends as one that was lost, and the log says why: `the retreat could not be carried out on the map`.

## As the attacker it attacks or it retreats

An army that attacks me has come to fight, and I needn't come to it. So its agent is told that waiting takes no field, and when it stands idle it is asked for an attack or a retreat. It stands idle when for three minutes no attack was under way with at least a quarter of its men on the field, and I have lost less than 2% of all my men in that time. An attack is contact, a charge, an advance, a storm, a strike at a gate, or a ram or tower on its way. A march to a place nearer to me only stops the clock while it lasts.

Asked so, it may wait instead, twice between two attacks and three minutes each at most, when it says what for: `"waits": {"for": "the new men", "seconds": 120}`. An answer that only marches nearer counts as one of these waits. If an answer brings neither an attack nor a retreat, it is told so and asked once more a minute later. If that answer brings neither as well, the game's AI takes the army and attacks, until an answer of the agent attacks or retreats. Code gives no order here: it only asks, and hands over. At a sally the same is asked, but there is no retreat.

The log says when it is asked, what it answered, and when the game's AI took over: `the battle agent: as the attacker ...`.

## Its realm's agent: the plan, and a word for a battle

The commander isn't the agent that leads the realm on the campaign map. It hears of that one in two ways, both with its first message. The rules are the ontology's entries `battle-word` and `battle-talk.plan-...`; names and wording stand in [battle-word.md](../ontology/contracts/battle-word.md).

**The plan** is what the realm's agent has really written: all pages of its plan, the main one first, with their dates. The battle room reads them in that agent's memory folder; the game only says where it lies. Ids get their names beside them. More than 8,000 characters are cut at the end of a line, and pages that find no room are named. When there is no plan, or it can't be read, the commander reads that.

**The word** is what the realm's agent tells it for battles against me: free text and, if it likes, losses at which to retreat, or "at all costs". It stands in any answer of the realm's agent, under `battle_word`, and is for the whole realm, for one lord whenever he leads the army, or for one place. A place can be a spot on the map, for a bridge has no name of its own.

- It counts from the moment the answer is read, also while the clock stands still. Nothing ever waits for one.
- Of several that fit only one counts: the leading lord's, else the place's (for a battle no more than 6 from it on the map), else the realm's. The commander reads that one alone, or that none was given.
- It is looked for three times: as the battle opens, when the field is there, and when the fight begins. A change is told with the next message. What stands as the fight begins holds to the end.
- It binds the commander like an order. When it goes against it, it says why in `against_word`.
- **Losses** are the fallen, the wounded among them, and those who panic and run off the field with no heart left. Who leaves it on an order to retreat isn't lost. A share is one of all men of its side, those still to come included. When they are reached the commander is woken once, and from then on each message says since when they are passed. No order comes of it: what to do is the commander's to decide.
- **At all costs** there is no "retreat": it is refused with that reason in all its forms, and an attacker who stands idle is asked for an attack alone.
- Where the battle itself allows no retreat, losses in a word don't hold, and the commander is told so.

The realm's agent reads what became of each word as it does for an order, and has a page of those in force (`plan/battle-words`). They are kept beside each save: a load brings back exactly those that stood then.

None of it shows on my screen, and my lieutenant hears nothing of it. The log has one line as the fight begins (`the battle agent: the word that holds is ...`, or `no word holds`) and one when the losses are reached. Nothing of this part has run in the game yet.

## Switching it on

`scripts\battle.ps1 trial`, `agent`, `sieges`, `siege-trial` or `off` sets what the next battle does; without a word it shows what is set. An ordinary PowerShell window refuses scripts; `powershell -ExecutionPolicy Bypass -File scripts\battle.ps1 trial`, typed in the repository's folder, works in every one. By hand: the first battle after the install writes `battle.txt` into `%LOCALAPPDATA%\BannerlordAgents\battle\`, with everything off. It is read as each battle opens, so nothing has to be restarted.

| Setting | At first | What |
|---|---|---|
| `battle_agent` | off | the whole thing |
| `battle_trial` | off | no agent: a fixed list of orders, with a line on the screen for each on whether the men did it; with `battle_sieges` on, in sieges too |
| `battle_wait` | on | the loading waits for the plan |
| `battle_wait_seconds` | 180 | how long at most (10 to 300) |
| `battle_place` | on | the agent places its men |
| `battle_orders` | on | it gives orders in the fight |
| `battle_form` | on | it splits and merges formations |
| `battle_sieges` | off | it commands in sieges too |
| `battle_engines` | on | in sieges it aims catapults, trebuchets and ballistas |
| `battle_wait_unplaced` | on | the loading waits also where I place no men, for example when another lord leads the siege; the battle's time stands still meanwhile |
| `battle_wait_least` | 200 | the loading waits only when the enemy's army has so many men, those still to come included; in a smaller fight the agent is asked all the same and leads as soon as it answers |
| `battle_any_enemy` | off | it commands any enemy army, also one whose realm has no agent |
| `battle_least_gap`, `battle_quiet_most`, `battle_silence` | 20, 120, 60 | seconds: when it is woken, and when it counts as silent |
| `battle_lost_share`, `battle_army_share`, `battle_least_lost` | 0.25, 0.15, 10 | heavy losses since the last wake: the share of a formation, the share of the whole army, and so many men at least. They wake it each time anew |
| `battle_attack` | on | the agent is asked for an attack or a retreat when it stands idle as the attacker |
| `battle_attack_idle`, `battle_attack_losses` | 60, 2 | it counts as idle after so many seconds without an attack, unless I have lost so many percent of my men in that time |
| `battle_attack_wait`, `battle_attack_waits` | 60, 1 | how many seconds one wait may last, and how many there may be between two attacks |
| `battle_retreat_open` | on | an army that attacks me in the open may retreat, and what is left of it stays on the map. off: to the death, as in 0.44 |
| `battle_retreat_rest` | 12 | for so many hours an army that retreated keeps away from me (0 to 72) |
| `battle_room`, `battle_room_fresh` | empty, 15 | the battle room's program if it lies elsewhere; seconds without a sign of life until it counts as gone |

## Trying it, in this order

1. **The trial, without an agent.** `battle_agent = on`, `battle_trial = on`. An ordinary field battle in which I place my men, with some hundred men on the other side. The lines beginning with "Trial:" say what is ordered (yellow) and whether the men did it (green: as ordered, red: not, with what was seen): set down before the fight, a shield wall, a march of 30 m, a third of the men split off to the left, the men back together, a look for good places to shoot from (how many sight lines, how much of the game's time), a march to the best of them, an advance, a charge, and the way back to the game's AI after a little under three minutes. A last line counts them.
2. **The agent in the field.** `battle_trial = off`, and `battle_any_enemy = on` if the enemy's realm has no agent.
3. Then a second field battle in which I attack, so that its men are hidden while I place mine.
4. **The trial of a siege, without an agent** (`scripts\battle.ps1 siege-trial`: `battle_trial` and `battle_sieges` both on), once the field works. The list depends on the side:
   - I storm, the enemy holds the walls (about two and a half minutes): its infantry is set down in the yard, closes a passage with a shield wall as wide as it is, a question for spots looks from the castle's named places at that infantry, its archers go to the best one, an engine is aimed at my nearest formation, the infantry holds the gate's side in the game's own way, and the army goes back to the game's AI.
   - I hold the walls, the enemy storms (two minutes): its infantry is set down 10 m further back, stands in a shield wall, a question for spots looks at my nearest formation, its archers go to the best one, an engine is aimed at the outer gate, the infantry storms by the gate in the game's own way, and the army goes back.
   Green for the engine means that it has shot since the order. The trial runs in every siege until it is switched off, and its losses are real; whoever holds the walls can't leave the battle without surrendering, so storm first.
   What a castle doesn't have (an engine, a passage of known width, a marked yard) is left out with a line that says so.
5. The agent in sieges, `scripts\battle.ps1 sieges`: first one in which I storm.

In both, after a battle: `helper.log` (lines "the battle agent"), and the battle's folder with every wake and answer. The recording holds the agent's wakes and orders too when `battle_record` is on.

## Written orders

An order can be a small set of rules that a formation follows between two answers ([contract](../ontology/contracts/battle-runner.md)). Four are always there: hold a place, strike, stay by, shoot and keep away. The agent writes others, in a session after a battle or in any answer. Each is checked as a whole before it can run, and one that is faulty is refused with every fault named.

## Good places to shoot from

Code names no high places. The agent asks: from where can these men see and shoot at that, without being seen by those others? (`find_spots`; `check_spot` for one place of its own choice, or for a formation as it stands; [contract](../ontology/contracts/battle-spots.md)). The answer takes a second or two:

1. The battle room goes over the area in the map's files, up to 1,500 places, and takes the 24 best by the ground alone. These files know hills but no houses.
2. The module looks at them in the loaded field with real sight lines, a millisecond in each of the game's pictures. Where the game shows fewer than 40 pictures a second it is a twenty-fifth of each, and under the loading picture it is five milliseconds; it is never more than that. The call is the one the recorder's sight uses, passing over what an arrow passes over.
3. The best five are looked at once more with 48 lines for each target, get a name ("spot 3") and are told with their numbers: height, how much is seen and in reach, how much the others see and reach, room, way and time, and what lies in front. An order can name them.

In a siege it is the same question: it looks on the walls and in the yard as well as outside. The battle room knows the walls' bodies from the ground on top of them, and lets a block turn up to 60 degrees to line up along a wall. Men count as having room on a wall only where they stand up there, not down the stairs. A spot keeps its height, so an order can send men up there by its name. Bare metres inside a castle mean the ground, the yard and its lanes, and never the top of a wall.

The lines are straight: men in between and an arrow's arc aren't counted, and the answer says so. How many lines were looked at and how long that took stands in `helper.log` and in the recording, the searches for a way apart, since one of them can't be spread over several pictures. The recorder asks for ways too, once for each separate piece of ground; `battle_ground_ways = off` in the module's settings stops that alone.

Ground counts as passable only where men can get to (`MapReach` in `src/Common/BattleMapFiles.cs`). The maps have no walking ground under closed houses, but castles and towns have small pieces that no way leads to; these are closed on the picture, in the recording and for the castle's places.

## What it is told of its men

A formation's numbers come from its men, not from the ranks the game has planned: in a castle, where many places have no ground, those reach up to 90 m back from men who stand together somewhere else.

- **Its block** is the ground its men stand on (`BattleBlocks`). Contact, the nearest enemy and every distance in a written order are measured from it, by one measure.
- **At its place:** how many of its men stand where its order sends them, at that height, and how many have ground there. It has arrived when seven in ten do, or seven in ten of as many as have ground. When fewer got there and nobody more comes, that is told too.
- **Losses** come with what brought the men down: arrows and javelins, engines, or weapons in the hand. Not who did it, for that would tell where I am. The score of both armies stands under the tables.
- **Places** that the search in the map's files finds after the fight has begun are told in words in the next message. "Behind" a gate or wall is a place only where the map marks one; else the message says that none is marked, and that the gate's or wall's own place is the opening.
- **A castle's sides** are left, middle and right. The gate can lie on any of them.
- **The map's files** are named with their full path. When they can't be read, the agent's message, the log and a line on my screen say so.
- The numbers for a clear shot are left out until it is certain what the game means by them. The recording keeps them raw.

## The same tools on my own side

My lieutenant can use them for my own men (docs/LIEUTENANT.md "In a battle" has the talking; contract `ontology/contracts/battle-lieutenant.md`, rules `battle-lieutenant.*`). There is one set of tools: which army they serve, what of the other one may be seen and where the files lie is handed in from outside (`BattleSeat`, and `Role` in the battle room). `battle_lieutenant` in `battle.txt` has four steps, each with the ones before it, and it doesn't lean on `battle_agent`:

- **off**, as it ships: no part joins the battle and no program is started.
- **marks**: **Ctrl+B** marks the spots from which the formation I have chosen sees the nearest enemy, without Claude and without moving anybody: the game's facing arrow at each spot, small flags where some of the men would stand, a board with the numbers (whole at the spot I look at, one line at the others), the refused places with their reason, and that spot's sight lines, green where they are free and red up to where something cuts them. Ctrl+B again takes it all away. **Ctrl+P** measures the point I look at. **Ctrl+M** keeps the moment as a note, "this was wrong", with the question, everything the game saw for it and where everybody stood (`note-<n>.json` in the battle's folder). `battle_lieutenant_keys` holds the four letters.
- **talk**: Enter opens the box. It answers and shows, and every order in its answer comes back as refused.
- **orders**: it orders my men on my word, in the field and in sieges. `battle_lieutenant_sieges` sets a step of its own for sieges, never further than `battle_lieutenant`. There its ways to storm, hold and take back a side are steps of our own, made of the game's ordinary orders (contract `ontology/contracts/battle-my-sieges.md`); the game's plan and its AI are not touched.

**Whose men they are** is one book without the game (`BattleMyMen`), and only what comes out of it is carried out (`BattleHandsMine`):

- A formation is the lieutenant's by a word of mine or by an order that names it. My own order for it, through the game's order menu, ends the lieutenant's at once, moves of men under way too, and words I sent before it never move that formation again. **Ctrl+C** ends all its orders, and so does an error of ours.
- An order that the game or another mod changes is not given again: the formation is mine, and I am told.
- What the men were told last stays. Only men under a written order, which nobody follows any more, stand where they are. The game's AI is never switched on for them; after my fall the formations it has are taken back from it.
- My bodyguards take one plain order at a time, and only when my words name them. Nobody is moved into their formation or out of it.
- While I place my men as the attacker the game hides the enemy from me, and my side then knows nothing of them either.

**After a battle** `scripts\battle.ps1 review` opens a page with everything the enemy's agent was told, asked and ordered, and `my-review` the same for my lieutenant. During a battle there is no such page.

## What its realm's agent learns of a battle

After a battle the agent led against me, the agent that plays its realm on the campaign map reads how it went and, in the commander's own words, why ([contract](../ontology/contracts/battle-report.md), rules `battle-report.*`).

- **What the game counted** goes at the realm's next hour on the map: where and when, both sides' men, who fell, ran or never came in, what it cost the realm, how it ended, and from when on the game's own AI led. A battle that wasn't won wakes that agent at once; one it won opens its next message.
- **The commander's words**, why it went so and what it would take next time, are asked for in the look back, for each battle by itself. They go along when they are there by then. Else they come later, and for a battle that wasn't won they wake that agent within 6 hours of the map if no message has gone before. Nobody waits for them, and a look back that fails takes nothing from the rest.
- **In place of the news.** That realm's agent no longer reads the game's own line on such a battle. Every other realm reads its lines as before, and so does a realm whose agent is off.
- **A load.** The campaign's `battle_reports.jsonl` keeps the battle, the words and the moment each was told apart. A save from before a battle knows nothing of it, also in the same hour. A save from between the battle and its report tells it anew.
- **When I fight one battle in several goes**, each go the agent served in has a report. The result and its cost stand in the last.
- Nothing of it comes onto my screen or to my lieutenant. The log says when a report is made, and the realm's agent has all of them on its page `intelligence/commander-reports`, the newest ten whole.

In the code: `BattleAgent.Tell` notes what the field knows as I leave it, `BattleReportMap` makes the report when the battle has ended on the map, `BattleReportDesk` brings it to the agent, and `BattleReports.cs` has the sentences and the book. In the battle room `Reports.cs` asks for the words and reads them.

## The battle room

- Only one runs at a time (`room.lock`). It writes `room.json` every second and runs below normal priority.
- Before the fight the agent can't look again, since nothing moves then and its message shows all there is. It can ask for spots, though.
- Each battle is one conversation: begun when the battle opens, carried on at every wake, used once more for the session after the battle. A new one begins with the instructions, the agent's own written orders and its summary of its notes.
- The plan before the fight waits at most three seconds for the opening's few words. That turn is then cut, and the plan is asked for in a new conversation that is told everything.
- A wake that can't be answered (Claude Code missing, silent for 45 seconds, an answer that can't be read twice) gets `"ok": false` with the reason at once.
- Nothing may run away, since the room runs on the same subscription as my test runs. A battle gets at most 100 calls, its session apart, and none after four failed ones in a row; whatever goes wrong is asked again once at most. A usage limit or a lost sign-in, known by Claude Code's own words, ends the calls for that battle and the sessions until the next start. A session has one attempt after its battle and one after the next battle or start; then the battle stays without one. All of this is kept with the battle, so a new start doesn't count again.
- The program ends after 20 minutes without work, within a minute of the game's closing when no session waits, and in any case after three hours without a new file.
- During a battle nothing is written into the agent's folder (`memory\<campaign>\`). The orders it wrote are put there when the battle is over, its notes and its summary after the session.

**What the agent is told.** `Instructions.md` holds facts only: how battles work in this game, what each order does, how to answer. The orders that are always there are filled in from the module's own code. I give no advice on how to fight. The pictures (`BattlePictures.cs`) are made for a model to read: flat colours, names on the things themselves, the agent's own metres along the edges, ahead up. Heights, woods and the ground men can walk on come from the map's files, and what isn't known is written on the picture. In a siege a second picture shows the castle from closer by; a castle's many places have their names only in the large one of these, at a battle's start and when it asks for the field. While it writes, the agent can look again: `show_formation` and `show_field` ask the module for the field as it is at that moment.

| `BattleRoom ...` | What |
|---|---|
| `run` | waits for battles; also without a verb |
| `page --recording <file> --t <s> --out <folder>` | a moment of a recorded battle as the agent would get it: `page.txt`, `field.png`, `wake.json`. Also `--kind field\|fight\|event`, `--map <scene folder>` (for a castle with `--levels "level_1 siege"`, the stage its walls stood at), `--side <points>`, `--formation <name>` |
| `ask` (the same options) | the same, and one real call |
| `rehearse --recording <file> --out <folder>` | a whole recorded battle through the room, a wake every `--every` seconds, `--wakes` at most, with made-up answers; `--real` asks the model. The recorded battle goes its own way |
| `once --wake <file>` | answers one wake file with a real call |
| `selftest` | its own checks, without a real call |

Its settings are in `battleroom.txt` in the battle folder, written with their defaults the first time and read again as each battle opens:

| Setting | At first | What |
|---|---|---|
| `model`, `effort` | `claude-opus-5-5`, `high` | |
| `thinking_cap`, `plan_thinking_cap` | 3000, 8000 | the most it may think, in tokens: a wake in a fight; the plan and the session |
| `stall_seconds` | 45 | a call from which nothing comes for so long is stopped |
| `longest_seconds`, `plan_seconds`, `session_seconds` | 120, 170, 300 | the longest an answer, the plan before the fight and a session may take |
| `calls_most` | 100 | the most calls to the model in one battle, its session apart |
| `fails_most` | 4 | failed calls in a row after which no further one is made in that battle |
| `looks_most` | 3 | looks the agent may take for one answer; each is one more request to the model |
| `spots_most` | 6 | how often it may ask for spots for one answer |
| `spots_tried`, `spots_shown`, `spot_points` | 24, 5, 8 | places looked at in the game; spots told; at how many places a target is looked at |
| `crossing_narrow`, `crossings_most` | 40, 5 | a way over ground nobody can cross that is narrower than this (metres) is a crossing; how many are told |
| `crossing_rocks`, `crossing_detour` | 30, 150 | a rock less than this across makes no crossing; how much farther men must have to go without it (metres) |
| `crossing_seconds` | 10 | the longest the search for crossings may take; one that takes longer is given up, and they aren't known |
| `tokens_most` | 150000 | a conversation longer than this isn't carried on: the next wake begins a new one that is told everything and its own notes |
| `claude_path` | empty | the newest Claude Code in VS Code's extension folder |
| `language` | English | of its notes |
| `large_picture`, `small_picture` | 1008, 672 | sides in points |
| `large_picture_at` | field, fight | the wakes with the large picture |
| `siege_near_picture` | on | the second picture in a siege |

To read afterwards: `log.txt` has a line for everything that happened, `calls.jsonl` the time, tokens and list price of each call. Each battle's folder keeps its wakes and answers, and in `talk\` every message, picture, reply and the summary of the agent's thinking.
