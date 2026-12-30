# The strategists' flight recorder

The logs follow every poke, every answer, every order and every lord from start to finish, so a problem shows up the moment it happens instead of hiding until something breaks. They are modelled on the battle logging from the engine work:
- heartbeats that notice when something stops;
- alarms raised the moment a rule is broken;
- a trail that names who did what;
- timings for every step;
- a summary at the end, and a command for the state right now;
- a switch between everyday and full detail.

Installed with version 0.3 of the module (Oct 8); version 0.4 added the tools' and armies' records, and 0.5 the realm's chronicle. The record formats are in [protocol/README.md](../protocol/README.md).

## What the logs show

### Whether everything is alive
- There is a heartbeat for the game's own thread, our background helper, the hourly look at the map, and the check of the agent's folder.
- If one stops, an alarm says which, since when, and what our code was doing at that moment.
- The watchdog knows when the clock stops for a good reason (paused, a menu, a battle, loading, the window in the background), so it does not raise false alarms.

### Where a freeze is
- When the game's thread stops moving for 20 seconds, the freeze probe runs: a small program outside the game.
- It samples the game's main thread ten times in a second and says, in plain words:
  - whether the thread is **busy** (and in one small loop, or moving around), or **waiting**, and for what;
  - its call trail through the engine, with Windows' own functions named;
  - the C# stacks of every thread running C#, read from a snapshot so the game is not held;
  - the busiest threads over the same second.
- It writes `freeze-(time).txt` into the launch's log folder.
- A freeze during play (on the map or in a battle) also raises a red alarm after 2 minutes. A long loading screen is only noted.

### The session
- Which build of the mod ran, with its file time and fingerprint.
- The full mod list with versions, and every setting as read, including any line not understood.
- A start-up self-check: the realm under watch and its lords, the war with you, the calendar, the game's sight rules, Party AI Controls' list, the game hooks, whether held lords are kept from Party AI Controls' hourly look (0.6.3), the log folder, the freeze probe, the agent's folder, and the helper's cores.
- Every console command typed, and the first line of its answer.
- Every change of game speed, pause, battle, menu and screen, and every time the game window loses focus, in real and in-game time.
- Loading another save: proof that nothing from the old one carried over.

### What the orcs see
- **Every in-game hour:** how many parties they see, from how many eyes, which holdings they look over, and how the hourly copy's time split between its parts. (`hour` events, `parts_ms`: kingdoms, holdings, parties with sieges and battles, the realm, sight, names; since 0.7.5 three more at the end splitting the parties part: the rows, the march rules and sieges, the battles.)
- **The sight check, every 3 in-game hours:** our sight rule against the game's own view for your party, with the numbers behind every disagreement.
  - Since 0.10.4 it compares only where the game itself refreshes its "seen" flags: within its largest sight range, plus 5, of your party, and never garrisons or militias. Beyond that the game leaves a party's flag as it was when last refreshed. On Oct 22 an orc army seen days before, 247 away, still counted as seen, which brought agreement down to 86–91%. Without those old flags, every launch from Oct 8 to Oct 23 agrees on 99.9–100%.
- **The fog check, on every report:**
  - every enemy listed in view really is in sight;
  - "seen earlier" never lists a party still in sight;
  - garrisons show only for holdings in sight;
  - every id in brackets belongs to something the realm owns, sees, remembers, knows from the map, or was named by the game's own news to it. "Owns" includes its lords riding in its armies. Both sources were added in 0.10.4, after two false alarms: on Oct 23, YOUR PURSE named lords riding in the orcs' armies; on Oct 22, a poke named a raider of an orc village, known only from the raid notice and gone from sight before the hour's look.
- **Alarms** for:
  - a whole day blind while at war;
  - seeing more than 60% of the enemy lords on the map;
  - the game's sight model failing and a stand-in value being used;
  - garbled names;
  - impossible values in the hourly copy.
- **Report size** in tokens, section by section, and each time the 40-party limit hid parties.

### Pokes
- Every notice is numbered, and followed to the poke that carried it.
- Pokes by reason, and how long after the hour each poke's files were written.
- **What was kept from the agent** (since 0.3.1): small fights, repeated raid notices and lost parties whose capture already says it, each logged with the reason; and each enemy lord newly seen far from the realm's holdings. The summary counts both.
- **Alarms** for:
  - twelve poked hours in a row;
  - the same enemy setting off three sightings in a day at the edge of sight;
  - a lord seen with a new party, which counts as a stranger.

### The agent's answers
- **A timeline for every answer:** when it was written, read and carried out, how many seconds and in-game hours after its poke, and at what game speed.
- **Late and repeated answers:** answers to a poke a newer one had replaced, and second answers to the same poke.
- **Bad files:** broken, unnumbered, left from an earlier session (set aside unread), or answering a poke from before a load (refused).
- **Ids the agent was never shown:** made up, or learned outside its folder. This is the in-game half of the independence check.
- **Silence:** a red alarm when 5 minutes pass with no answer after a poke.

### Every order, start to finish
- **How it began:** the words it came from, and which lord and place they matched.
- **Whether it took:** the lord's state just before and just after.
- **Every in-game hour after that:** distance to the target, arrival, every time it had to be given again (and who turned the lord away), the end and its reason, and three hours of watching after release.
- **Alarms** for:
  - a command the game did not take;
  - no progress for 6 in-game hours;
  - given again 3 times in 6 hours;
  - a released lord whose AI is still switched off;
  - something else switching the AI back on for a lord we hold.

### Tools and armies (since 0.4, Oct 8)
- **Every tool, start to finish** (`tool` events, [TOOLS.md](TOOLS.md)):
  - how it began: the tool, the lord, the places and lords, the settings, and the next order;
  - each step from state to state, with the rule that fired and the move made;
  - each call-back to the agent, each shelter from danger and each return, each change of settings;
  - how it ended, and after how many steps and in-game hours.
- **Every move a tool makes** (`order` events, "moved"): what the game was told, and whether it took.
- **Every army** (`army` events): the leader, the meeting place, the lords called, the influence price, and the clan's influence before.
- **Alarm** for a tool in the library that fails the checker, at every load.

- **Join orders** (since 0.6): each lord sent to join an army (`army:sent to join`), each one that joined (`army` "joined", with the influence it cost and the clan's influence before), and each that could not (its order's end, with why).

### Recruitment (since 0.6, Oct 9; logs only, never shown to the agent)
Why the watched realm's parties do or do not refill, measured against the game's own gates (`Recruitment`; read in the 1.4.8 code, `RecruitmentCampaignBehavior` and `HeroHelper`). A lord the game runs may recruit only in an hour it spends in a town (not besieged) or an unraided village, and only when:
- its party's gold is above **50 + 20 a man** (up to 150 men);
- for a lord who does not lead the clan, the clan's gold is above **50 + the clan leader's party wages + 40 a man in that party**;
- the party is below its size limit, not starving, and has room in its wage budget for the recruit;
- a notable there has volunteers waiting, within the slots the notable's relation allows.

What is recorded:
- **Once a day** (game's thread, a few milliseconds), one line in `recruitment.jsonl` in the campaign's folder: for each lord, its gold against the party bar, its clan's gold against the clan bar, men against the size limit, wages against the wage limit, starving, in an army, held by our order, inside where, whether every gate is open, and the men it recruited that day and where; for each town and village of the realm, its state, the volunteers waiting, and how many of them the ruler's relations would reach (a stand-in for every lord's); and the totals.
- **Every recruit** by the realm's lords as it happens (the game's `OnTroopRecruitedEvent`, counted on the game's thread without allocating for anyone else's).
- **Every in-game hour** (worker), which lords sat where they could recruit.
- **A sentence a day** in `story.log`, for example: "recruitment, Summer 10, 1087: 49 lords at 24% of their size limits on average; 31 below the party-gold bar, 12 below the clan-gold bar, 5 without wage room, 0 full, 2 starving; 140 men recruited by 14 lords; 210 volunteers waiting in 6 of the realm's 11 towns and villages (95 within what the ruler's relations allow); 19 of 49 lords spent at least one of the last 24 hours where they could recruit". Since 0.13.4 castles count too ("... of the realm's N towns, castles and villages", and the hours a lord spent in one), since the pack's castles have notables.
- `agents.recruits` prints the same as of now, and the last whole day.

### The realm's memory (since 0.5, Oct 9)
- **At every load** (`chronicle` events): how many entries of the game's own history log were read, how many were about the watched realm, any that could not be read, and the time it took on the game's thread; then the chronicle's lines, how many were cut because an earlier save was loaded, and how many came from the game's log. Since Dec 28 also how many lines were read, in how many pieces, the longest, and the time from the load to the chronicle being whole. Alarms: `history_unreadable` (another program holds a chronicle shut), `history_lines_lost` (lines it could not take before the game was left).
- **The chronicle itself** is the record: one dated line per thing the realm learned, in the campaign's folder ([MEMORY.md](MEMORY.md)). `agents.chronicle [n]` prints its last lines.

### The war room
The war room keeps its own logs, beside the game's: every call with its times and tokens, the prompt, Claude Code's full event stream, and the answer; every council of war, with why it sat and which of its orders were dropped because a faster answer had ordered those lords; and every rewrite of the story so far, with what the memory carried into each answer ([WARROOM.md](WARROOM.md)).

### Who moved a lord, and why the game's AI chose
These are the only two pieces that hook into the game's code instead of reading it. Each has its own switch.
- **The movement watcher** (full detail only):
  - Every movement command in the game passes through one common step.
  - When anything other than us uses it on a lord holding our order, `lords.log` names who: the game's own decision, its army logic, its quick reactions (chase or flee), Party AI Controls, or another mod.
- **The AI's reasons:**
  - Each time the game's AI weighs its options for a lord of the watched realm, `lords.log` records what it chose.
  - When it changes plan: up to eight of the options it weighed, with their scores.
  - When it keeps its plan: the plan, and the best other option with its score.
  - The game moves to its best option only when a random roll falls under that option's score and the score clears a small bar; the log gives both.
- **Every plan change:** `lords.log` also gets a line whenever the game changes what a lord of the watched realm is doing, whether or not anyone orders them.

### Saves
- At every save: which lords were handed back, checked free before the game wrote, and taken back after. `handbacks.jsonl` keeps the list.
- At every save (since 0.13.5): the orders in force, written down beside the save's history note (`data\<campaign>\orders\<save>.json`, one file per save name, overwritten with it): each tool run with the definition it runs, its settings, state, remembered values, move in force and its record so far, and the agents' wage caps; since Dec 23 also `garrison_plans` (whether the lieutenant had plans set) and `waiting`, the orders and diplomatic acts of each realm's answers that still waited for the game's clock (`{realm: [{poke, orders, acts}]}`), which the save does not hold; since Dec 30 `hosts`, what each realm's agent knows of the enemy hosts from before ([TOOLS.md](TOOLS.md)). A load of that save at that hour carries them on (`CarryOn`; "orders carried on" and each "order carried on" or "not carried on" in the trace and the run's events; `run_resumed` in the toolbook). What still waited for the clock at a load goes with the game that was left: "work left with the game before" in the trace, and the count "work left with its game". The test run's `run.json` is written at every save and when the game closes, with the hour it stands at; since Dec 23 a save's goes with the save's own files, ahead of the helper's ordinary work, and each state is numbered, so an older one still waiting never lands on a newer.
- At "save and exit" (since Dec 23): the game's map screen hears that the save is over before this module and ends the campaign inside its own call, so what the save's files need (its hour, history, orders and wage caps) is taken down as the save begins (`SaveMoment`), each step after it has its own guard, and the exit is held until the helper has written them, 8 s at most (`CarryOn.HoldForWrites`: "held for the save's files" in the trace; the alarm `save_files_late`, in `watchdog.log`, when that was not enough). The game closing waits the same way. What is taken down is that one save's: the next save, or this one's end, throws it away.
- At a load of a save with no orders file of its own hour (none, another hour's, or one that cannot be read; since Dec 23): the alarm `orders_not_carried`, a line in the lieutenant's window and on screen, and a sentence in each realm's first look and in the lieutenant's next message: none of the orders, wage caps and watches from before are in force. With no agent switched on, only the log says so. The same for the lieutenant's garrison plans (`garrison_plans_not_taken`; told to me and the lieutenant), when it is on and the save was made with plans set.
- At every load: every party in the game whose AI is switched off, by realm, and a check that every lord we ever handed back is free.
- Once a day: lords whose AI is switched off by anyone but us (Party AI Controls is named).

### Your own play
- For each decision: how long it took to settle and how many quick corrections were merged.
- When the recorder pauses (you march in someone else's army).
- Each change in Party AI Controls' list, and an alarm if it cannot be read.

### Cost
- Time on the game's thread for each of our hooks, every minute, and the slowest single call. An alarm for any call over 5 ms.
- The background helper's processor time, and how much of it ran on the efficiency cores.
- Memory, threads, open files, garbage collections, and our caches, once a minute.

### Errors and crashes
- Every error is counted by where it happened; the first three of each kind go to `errors.log` with the full trace. 26 places that used to swallow errors silently now report them.
- **The black box:** the last 1,000 things the mod saw and did, written on a serious alarm, an uncaught exception, or `agents.blackbox`.
- If a launch does not close cleanly, the next launch says so and names what it left.

## What runs where

- **The game's own thread** only copies numbers and stamps heartbeats. It never writes a file, and it never waits on the disk.
- **Everything else** runs on two threads that Windows keeps on the efficiency cores:
  - the background helper: all writing, checks and formatting, at low priority in efficiency mode, except its urgent work (orders and each hour's order rules), which runs at normal priority out of efficiency mode (since 0.12.0, [below](#the-helper-on-time-since-0120));
  - the watchdog, at low priority.
- **The freeze probe** is a separate program, started only when the game freezes.
- **The graphics card** is not used: logging is small branching work, and moving it there and back would cost more than doing it. The card's spare room is kept for the small model in November. (Dec 2026: that model was not built; only the research into which open models would fit beside the game was done, and it is a next step.)
- **Folder watching:** the agent's orders folder is watched by Windows (no polling); a slow check every 10 seconds is the safety net.

## The helper on time (since 0.12.0)

**Why:** in run 20261025-1417-C2 the background helper fell up to 142 s behind the game, about two game days at the runs' speed (an in-game hour every 3.3 s). Every order, every shelter and every poke landed that late: Beleg's four attack orders each waited about 49 s to start, and the agent's order to go inside Lasgalor landed after Thrurg had caught Aragorn. The helper needs to be on time, every time.
- **What was found:**
  - Last night's run had already needed a median 2.85 s of the helper's time per game hour when it was backed up, against the 3.3 s the game gives; that run was behind for 26% of its hours. This one needed 3.47 s and was behind for 86%.
  - A probe of the helper caught it writing look-up files in 10 samples out of 10. 216 to 339 files per agent were rewritten for each poke, each written beside the old one and swapped in. That took 1,179 ms for 216 files, against 75 ms written plainly. A swap refused while the virus scanner held the file slept 15 ms, up to four times a file.
  - Every hour, for every agent, it also rebuilt the realm's view twice and wrote the situation report and the council briefing, which only a council reads.
  - New orders started in the same first-come queue as all of that.
  - The backlog alarm (up to 2,051 of 4,096 jobs waiting, 174 times) was not marked serious, so no watch saw it.
- **The three lanes** (Background; one thread still does everything, so nothing it keeps is shared between threads):
  - **urgent:** the agents' answers, an order's start, change and end, and each hour's order rules and look (`Brain.Decide`: the tools, what each realm sees, the trails, the recruitment log). Always first, at normal priority and out of Windows' efficiency mode, on the same efficiency cores;
  - **regular:** logs and records, first come first served, as before;
  - **reporting:** the views, pokes, look-ups and the dashboard's picture of the newest hour only (`Brain.NextStep`), one step at a time and only when nothing else waits: the snapshot checks, then each watched realm, then the dashboard. Hours that come while a round runs are folded into the next. What each hour saw waits in the realm's memory (`Memory.Waiting`), with its ruler's notices, so the next poke carries all of it.
- **Less work:**
  - look-up files are written in place, and only when their text changed (`Files.WriteIfChanged`);
  - swaps no longer sleep: one more try at once, then the file is written in place;
  - one view per realm and hour serves both its poke and the dashboard;
  - a realm agent's situation report and council briefing are written when its war room asks (`Brain.Briefing`, [WARROOM.md](WARROOM.md#the-council-of-war));
  - the very same order given again keeps the one already running ("already holds this very order ... not started again"). Our siege order is the exception (Dec 23): its receipt says whether it goes on where it stands or, its bar having lifted that siege, starts again (docs/TOOLS.md, "The siege order's camp").
- **What it records:**
  - **Each hour's `hour` event:** `behind_hours` (how far the order rules were behind the game), `orders_ms` (calibrate, orders, look, recruitment) and `orders_total_ms`.
  - **Each report round's `reports` event:** `folded` hours, `behind_hours`, `ms` by part (checks, sight, view, facts, report, fog check, look-ups, look-up files, files, dashboard), and look-up files written and left unchanged.
  - **`agent` / `briefing written`** with its ms.
  - **summary.txt:** each hour's orders and look, the report rounds and the briefings (median, average, largest), hours folded, look-up files written and left unchanged, swaps tried again, files written in place, and orders kept as they were.
  - **The run's day lines:** `helper` (the most the orders and the reports were behind that day, report rounds, hours folded); the run report has the worst of the run.
  - **A poke folded from hours the game has moved on from** (two hours or more) says so in its head.
- **Alarms, all serious:**
  - `helper_late`: the order rules 2 or more in-game hours behind the game while the clock runs;
  - `helper_reports_late`: the reports 6 or more;
  - `helper_backlog`: over 1,000 jobs waiting;
  - `helper_dropped`: work dropped because the queue was full.
- **Catching up when I fast-forward (0.29.4, Dec 14, `CatchUp`).**
  - **Why:** in my A game against three agents (run 20261214-0528-A, days 5 to 9) the reports fell up to 11 in-game hours behind the game once I fast-forwarded, so the agents read an old map.
  - **What was found:**
    - At fast-forward an in-game hour passed every 1.7 s; at play speed (map_speed 0.5), every 6.8 s.
    - A report round took a median 3.5 s of work (largest 8 s) and 7 to 15 s of wall time while behind. Rounds already report only the newest hour and fold the rest, but each one took too long to keep up.
    - Two thirds of a quiet round (median 2.2 s) was the lieutenant's look-up files, rebuilt every hour though it reads them only when I speak to it.
    - A round in which a realm agent was woken took a median 4.7 s, of which about 2 s was that agent's own look-up pages for its question book.
  - **The rule, in a game somebody plays** (never in a run nobody plays, which keeps its brakes; `MapPace.Brakes`):
    - A round is **light** while the clock runs at fast-forward, or while the reports are an in-game hour or more behind the hour the round began with.
    - A light round leaves the lieutenant's look-ups for later. It also leaves the dashboard's picture for later, unless that picture is 6 in-game hours old.
    - A realm agent's poke never waits. Its question books and briefings were already written from the newest hour on asking.
  - **Catching up:**
    - As soon as the clock stops (paused, a menu, a battle, the lieutenant's window) and the newest hour is reported, what light rounds left is written from that hour, once for each hour (`Brain.BeginCatchUp`).
    - Before my words go to the lieutenant, its report and look-ups are brought up to the newest hour where they are older (`Brain.LieutenantPapersNow`, on the regular lane just ahead of the chat; the clock is held while its window is open).
    - Neither ever writes over a paper of a newer hour.
  - **Expected, from that game's own timings:** a quiet round from about 3.0 s to 0.3 s of work, and a round with a realm agent's poke from about 4.7 s to 2.4 s. At fast-forward, quiet rounds keep up and a poke round lags about an hour and a half.
  - **What it records:**
    - The `reports` event's `waited` (what the light round left).
    - A `catch-up` event for each catch-up (`with the clock stopped`, `the lieutenant's papers before your words`), with its parts in ms.
    - Counters `catch-up:*` in the summary.
  - **What it does not change:** an agent woken while I fast-forward still thinks for its usual 20 s to 1.5 min of real time, which is 12 to 50 in-game hours at fast-forward. Only the map's pace can shorten that.
- **Pages made when asked, and ways side by side (module 0.30.0, war room 0.26.0, Dec 14).**
  - **The root cause of the late reports:**
    - Every report round, every rival's wake, every question a rival asked (its fresh book) and every review rebuilt the realm's whole set of look-up pages. That meant one page for each holding, each lord and each enemy the realm had seen in the last three days: about 210 pages on day 0 of my A game, and 650 to 760 by day 2.
    - Each enemy page lists "your lords who can reach it soonest", a way from up to every one of the realm's ~80 lords to each of hundreds of enemies. Lords move every hour, so the kept ways barely help.
    - With 300 enemies remembered (my day-1 hours with every enemy on the map seen earlier: `SmokeTest --lookups <hours> --ways <map> --compare`), building the pages took 9.6 to 10.5 s an hour on the efficiency cores, about 15,000 ways, 95% of it that one line.
    - The agents read about 15 distinct pages a session (Dol Guldur 15, the Orcs 14, Rhûn 5). About 70% of the helper's whole work in that session went into pages.
    - The efficiency cores and Windows' efficiency mode were not the cause: the same pages took 0.33 s there against 0.28 s on any core.
  - **Pages made when asked:**
    - An enemy's page in the question books, the look-up files of a council and the lieutenant's look-up files is its first line only (`Facts.LookupsSteps` with onRequest). The book names such pages (`onRequest`), and the lieutenant's files add a line on how to ask.
    - When an agent looks one up, the game makes that one page from its newest hour (docs/WARROOM.md, "An enemy's page made when looked up").
    - The realm's own pages stay whole in the book, since the realm files are built from them: a lord's hours to the holdings, a settlement's lords within a day, the enemy holdings' nearest lords. No realm agent read the old look-up files (every read in the three rivals' and the kingdom's conversations was of the realm files).
  - **Ways side by side (`WayPool`, settings.txt `route_threads`, 6 by default; 0 or off: none):**
    - Six threads on the efficiency cores, placed as the helper is, work out ahead the ways a ranking or a muster is about to ask for (`World.WarmWays`, `Ways.Prefetch`, three candidates a thread at a time). The rankings then run one by one as before and find the ways kept.
    - The copy of the game's way-finder gave the same 4,000 ways one by one, side by side and in reverse order (`--ways-check`).
    - The pages built both ways from the same state were the same, 4,062 of 4,062 (`--compare 6`).
    - Two builds of one hour can differ a little when different hours were built before them, threads or not: the builds carry something over from hour to hour. So the comparison starts both runs from the same state.
  - **Measured on my day-1 hours, every enemy on the map remembered, at the helper's placement:**

    | Work | One way at a time | With the way threads |
    |---|---|---|
    | Every page (the old way) | 9.6 s an hour | 4.2 s |
    | The own pages and the enemies' first lines (the new hourly work) | about 0.3 s | about 0.3 s |
    | An enemy's page made when asked | 125 ms | 38 ms |

  - **What it records:**
    - `agent` / `page made on asking` (realm, key, page_ms, wall_ms) and `page asked, none`.
    - Counters `pages:made on asking`, `pages:not known`, sample `helper:page ms`.
    - The war room logs each look-up with its wait, and says when the game gave no page.
- **The speed test** (`tests\SmokeTest\bin\Release\SmokeTest.exe --perf [folder] [--budget ms]`): the helper's whole hour, its orders and look and then its report round, with a watching agent per watched realm, on the helper's own cores and priority, timed by part. It fails when the 95th slowest hour in a hundred takes more than the budget (1,000 ms, a third of a game hour). With no folder it uses a big made-up world (nine realms, three watched, 828 holdings, about 2,950 parties): on 0.12.0, median 62 ms an hour, 95th 67 ms, most 615 ms (the first look). The real test is hours the game saved: each launch saves `perf_record_hours` (12) consecutive hourly copies of the world from `perf_record_after` (24) in-game hours into a load, to `perf\snapshots\<campaign>-<load>\` (`PerfRecord`, on the regular lane).

## Detail levels

| Level | What it leaves out | Use |
|---|---|---|
| **full** (default for the first tests) | nothing | the first tests |
| **everyday** | the 4-times-a-second watch on ordered lords, and the movement watcher | long sessions and measured runs |

Each summary reports what the logging itself cost on the game's thread.

## The training record (since 0.13)

What each side saw, what it did and what came of it, linked by ids and tagged by run, for the training sets of November ([PLAN-0.13.md](PLAN-0.13.md) Part C). As of Dec 2026 the training sets and the small model are not built (a next step); the record is kept all the same and serves the run reports. Everything is written on the helper; the game's thread only copies. In the campaign's folder (`data\<campaign>\`) unless said:
- **Run tags** (`RunTags`): every poke line, `poke.json`, answer, receipt, order record, notice, tool step, diplomatic act, letter and the war room's call lines carry the run and its arm (none outside a run).
- **`episodes.jsonl`**: one line per poke (its number, reasons, its report's fingerprint and file), answer (the kind of call and its folder, counts of orders, tools, diplomatic acts and letters), receipt (with the tool run it started), order's outcome, tool of an answer (`tool`), diplomatic act (`diplomacy`), letter (`letter`), and each realm's numbers at each in-game day's start (`day`).
- **`toolbook.jsonl`** (`Outcomes`, `OwnLibrary`): every tool run's start (who wrote the tool and its version, the lord, settings, places, poke), its steps and call-backs (held ones marked), and its end with the outcome (the lord's numbers at start and end, battles fought and won and men lost each way, lords taken and lost, holdings gained and lost at its places, how it ended, its states with their hours); every tool written in an answer with its whole definition, its check and what became of it; every try of "check a tool".
- **`diplomacy.jsonl`** (`DiploBook`, [DIPLOMACY.md](DIPLOMACY.md#the-record)): every act and its receipt, each vote held, voted, decided, concluded or cancelled, each offer held, accepted, declined or lapsed, each proposal and its cost, mercenaries hired and released, every letter and every change of a joint plan.
- **`allies.jsonl`** (`Allies`): the letters and joint plans as kept, each line labelled with its session, so a load keeps those of its save's history.
- **Your moves** (`record\`): `decisions.jsonl` only while you rule your realm yourself (`RecordRules.Yours`); its new kinds (recruits at a stop, trade, prisoners sold or put in a dungeon, troops left in or taken from a garrison or a clan party, wages, storms and sallies, fights declined, escapes, stays, armies called and sent away, votes and your choice as ruler, fiefs given, mercenaries, your answers to offers, what you say to the lieutenant and do with its proposals); each with your realm's report of that hour (`record\reports\h<hour>.txt.gz`, the text an agent of your realm reads, and its fingerprint), the run, the arm, the load and its details; in a run of yours (A, B) the report every hour too (`record\hours.jsonl`). Party AI Controls' own refills are events, not your orders. `Runs.exe marks` marks the records made inside the agent runs before 0.13 as not yours (`record\marks.jsonl`), deleting nothing.
- **The agents' library** (in each channel folder, `library\`): `index.json` and each kept tool's versions as written, carried over between campaigns and runs; `tools\<name>.json` every tool's whole definition.
- **The war room** ([WARROOM.md](WARROOM.md#logs-localappdatabannerlordagentslogswarroom)): `calls.jsonl` with run, arm, realm, the instructions' and the library's fingerprints, the thinking's length and the answer's counts; `thinking.txt` in each call's folder; every `check_tool` in `routes.jsonl`.
- **The run's bundle** (`Runs.exe bundle [run]`, and by itself when a run reaches its last day: day 60 then, `run_days` in settings.txt, 200 for the runs since Nov 25): everything of a run in `runs\<run>\bundle.zip` with `bundle-manifest.json` (each file's lines, bytes, fingerprint and span) and a check of what is missing (an answer's call folder, a poke the index names, a move's report). Lines are chosen by the run's tag; for older runs by the run's loads and hours, or its wall-clock windows. `Runs.exe report` has "The training record".

### The backup (since 0.13.1)

Oct 28: I keep the data local for now, on the D: drive. Everything the project records is copied to the laptop's second drive (its own disk), at `D:\BannerlordAgents-backup`, the place `backup` in `settings.txt` names (empty: no backup).
- **When:** at a run's end, right after its bundle (the bridge starts `Runs.exe bundle <run> --backup`; its words go to the run's `bundle.log`), and by hand with `Runs.exe backup [--to <folder>]`.
- **What:** `records\` is the records folder (`%LOCALAPPDATA%\BannerlordAgents`: every campaign's records, the hourly pictures, the logs, the runs and their bundles, the settings); `agents\<folder>\` is each agent's folder named in `agents` (instructions, memory, channel, library of tools). The game's saves are not in it: they live in Documents, which OneDrive keeps.
- **How:** it never deletes: a file gone from its place stays in the copy (the dashboard keeps the hourly pictures of only the newest `keep_loads` loads; the copy keeps all). A file that only grew (the logs, the pokes) gets its new bytes added; one that shrank or was rewritten is copied whole, and the copy it replaces goes to `earlier\<time>\`. A file another program holds shut is named and left for the next backup. It works at background priority, so the game keeps the disk, and it refuses a place inside what it copies (links followed, since 0.13.2), or a drive without room for it and 1 GB more.
- **The same disk** (since Oct 28): the records themselves now live on D: too (below), so the backup guards against mistakes (a file wiped, rewritten or deleted), not against that disk failing. A copy off it is for later.
- **What it says:** a line per backup in `backup.log` beside the copy (files, new, grown, rewritten, unchanged, what it wrote, what was in use or failed); `README.txt` there says what each folder is.

## Where the files are

On my laptop the records folder has lived on the second disk since Oct 28 (the records themselves moved to D: as well): `%LOCALAPPDATA%\BannerlordAgents` is a link (a junction) to `D:\BannerlordAgents`, so the bridge, the war rooms, the dashboard, Runs.exe and the scripts all find it at the usual place. Write to the usual place, never to `D:\BannerlordAgents` by name.

`%LOCALAPPDATA%\BannerlordAgents\logs\`:
- `bridge.log`: the readable story, across launches;
- `sessions\(date-time)\`: one folder per game launch. The newest 30 are kept, 2 GB at most in all;
- `warroom\`: the war room's calls ([WARROOM.md](WARROOM.md)), and `routes.jsonl`, every question to the agent's "ask the way" tool (0.7); since 0.9 each agent's war room logs to its own folder (its `warroom.txt`'s `log_dir`): `warroom\` is the Orcs', beside `warroom-dolguldur\`, `warroom-new_kingdom\` and `warroom-lieutenant\`;
- `dashboard\`: the dashboard's own log, and `accuracy.jsonl`, our way-finder against the game's planned ways (0.7, [DASHBOARD.md](DASHBOARD.md), [ROUTES.md](ROUTES.md)).

| File in a session folder | What it holds |
|---|---|
| `story.log` | the readable story of this launch; alarms start with `!!` |
| `trace.jsonl` | everything, one record per line; at 200 MB it goes on in `trace-2.jsonl`, `trace-3.jsonl` and so on, up to five files a launch, then only alarms and errors (Dec 7) |
| `lords.log` | what the game's AI did with the watched realm's lords, and why |
| `health.csv` | one row a minute; since 0.22.1 also the working set, the scripting heap, the process's graphics memory on the card and shared (Windows' "GPU Process Memory" counters, read on a pool thread) and the memory tidies with what they freed (docs/ENGINE-NOTES.md, "Memory on the campaign map") |
| `summary.txt` | the totals, every 10 minutes and at the end |
| `errors.log` | full traces of the first errors of each kind |
| `blackbox-*.txt`, `freeze-*.txt`, `crash-*.txt`, `watchdog.log` | only when something goes wrong |

The agent cannot read any of this: a war room call can read only the channel folder. (The agent chat's settings blocked the whole folder.)

## Commands

| Command | What it does |
|---|---|
| `agents.health` | alarms so far and the state right now |
| `agents.blackbox` | writes the black box now |
| `agents.probe` | runs the freeze probe once, to check it works |
| `agents.detail full` or `everyday` | the detail level |
| `agents.hooks on` or `off`; `agents.hooks witness` or `reasons on` or `off` | the two game hooks |
| `agents.alarms on` or `off` | red alarms on screen |
| `agents.recruits` | why the watched realm's parties do or do not refill, as of now and for the last whole day |
| `agents.map` or `agents.map again` | where the copy of the walking map stands, and the dashboard's frames this session; again: copy the map anew (0.7) |

**What reaches the game's message log** (since 0.13.7; Oct 29: in-game I only want to see what comes from my lieutenant and the normal game logs and updates; the dashboard stays the same): the game's own messages; the lieutenant's answers and what became of its orders (when its window is closed); the lines of your own orders (the console's `agents.order`, your vassal orders) as they start, arrive and end; the test run's lines (readied, carried on, its last day: day 60 then, `run_days` now); and the red alarms (above). The other agents' pokes and orders no longer go there; they are in the logs, the run's events and on the dashboard as before.

Outside the game, `scripts\probe.ps1` runs the probe on the running game, for example during a loading-screen hang before the mod is up.

## What the logs cannot see

- **What the agent chat read outside its folder:** for the first session this shows only in Claude Code's own record of the chat. Since Oct 8 the war room keeps every call's event stream, so each read the agent tries, and each one refused, is in its logs.
- **Inside battles:** by design. Battle results arrive as notices. Since module 0.34.0 the read-only battle recorder can record a battle I fight in a scene (`battle_record = on`, off by default): formations, my orders, the game's battle AI and sight, in `battle-<time>.jsonl` ([docs/BATTLE-DISCOVERY.md](BATTLE-DISCOVERY.md)); its cost shows as `battle recorder frame ms` in the summary and the `battle_recorder_slow` alarm.
- **The engine's own reasons:** the probe names where in the engine a thread is, as an address; what that code does needs the disassembly tools from the battle work.
