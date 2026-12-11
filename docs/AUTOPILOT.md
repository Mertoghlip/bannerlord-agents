# The autopilot: test runs with nobody at the game

Since module 0.23.0 (Nov 23). Nov 22: I want the capability for you to launch the game, launch the test start save, switch my character to a wanderer and move into a safe settlement, start waiting there at normal speed, create the save for the playerless save, and do everything else needed (pausing the game, saving to the test save, quitting) so I can run those tests fully autonomously. Nov 23: build it for C1 and C2 first; normal speed; on a crash, note it, gather all the files needed for a fix and wait for my answer; on the usage limit, pause and wait for the reset; unknown pop-ups answered no or cancel.

Two halves:
- **The game side**, `src/BannerlordAgents/Autopilot.cs`: a command box and a set of keepers inside the module.
- **The run script**, `scripts/autopilot.ps1`: it starts the game, sends the commands, and watches the run to its end.

**As of Dec 2026:** from Dec 7 to Dec 9 every playerless run used the frozen set of tools (module 0.28.1, war room 0.23.5), which `autopilot.ps1` put in before it started (`scripts\tooling.ps1`; docs/KNOWN-FAULTS.md), while my own games had the fixed set. Since Dec 10 it puts in the fixed set (this repository's build) unless given `-Tools frozen`, so the playerless runs use it too. The runs are 200 in-game days (`run_days`, set by `overnight.ps1`).

## Running it

```
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\autopilot.ps1 -MakePlayerless   # once
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\autopilot.ps1 -DryRun           # proves it, starts no run
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\autopilot.ps1 -Arm C1           # or -Arm C2, -Arm C0 (the control)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\autopilot.ps1 -Arm C2 -Resume   # carries a running run on from TEST AUTO C2
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\autopilot.ps1 -StormRepro -ReproRealm dolguldur
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\overnight.ps1                   # C2, C1, C0 one after another, 200 days each
```

- **`-MakePlayerless`** loads `TEST START DGG MERGE` (`-From`) and makes the playerless switch (`agents.run playerless go`) with the clock stopped. It saves the result as `TEST START DGG MERGE PLAYERLESS` (`-Start`), quits, and adds that name to `run_save`. Every agent is switched off while it works and switched back afterwards, so it makes no model calls. It refuses if the playerless save exists already, so every arm starts from the same switch. The in-game hour is the same as the merge save's, since the clock never runs.
- **`-DryRun`** sets `run_save` aside and switches every agent off, so nothing readies a run. It then:
  1. loads the playerless save and runs the pop-up self-test (a question answered no, a notice closed, a list cancelled);
  2. waits at normal speed for `-DryMinutes`, pauses, checks the clock stood still, and resumes;
  3. moves the stand-in to another quiet town, waits again and saves as `AUTOPILOT DRY RUN`;
  4. restarts the game from that save, waits again, and quits.

  It puts `run_save` and the agents back as they were.
- **`-Arm C1|C2|C0`** sets the arm with `arm.ps1` and starts the game. It loads the playerless save, which readies the run, and checks the run would be that arm; anything else stops it before the clock runs. Then it puts the stand-in to waiting at normal speed, so the run begins, and minds the run to its end:
  - the run's own save every in-game day (`TEST AUTO <arm>`, made by the module);
  - since Nov 25, a kept save every `-KeepEveryDays` (5) in-game days, `TEST KEPT <arm> <run> d<day>`, the newest `-KeepSaves` (4) of the run kept: a save of the game's own, so the run counts it as one of its saves and a load of it carries the run on (run 20261125-1457-C2 left nothing from before the battle I wanted to replay); named apart from `TEST AUTO` so a stop or a restart never writes over one;
  - a restart from that save when the game holds more than `-MemoryRestartMb` (20,000);
  - a pause on the usage limit until it resets;
  - the run's end: the module saves `TEST END <arm> <run>`, and the script quits the game.
- **`-Arm C2 -Resume`** (Nov 24) loads the running run's own save (`TEST AUTO <arm>`) and minds it to its end, with no arm change and no new run; a run's length is its run.json's `days`, changed only with the game closed. Since Nov 30 `-ResumeFrom <save>` carries it on from another of the run's own saves instead, such as a kept one (`TEST KEPT <arm> <run> d080`); the hours after it are played again. `overnight.ps1` takes `-Resume` and `-ResumeFrom` too.
- **`-StormRepro`** (Nov 24, the storm-at-reload diagnosis): every agent off and `run_save` set aside; loads `-ReproFrom` (`TEST AUTO C2`), runs at fast-forward until a storm by `-ReproRealm` (any when empty) is under way (`agents.storms`), saves it as `AUTOPILOT STORM REPRO`, restarts, loads it and watches `-ReproWatchSeconds`, logging the storms; the module's AI probe writes each storming leader's decisions (kind `aiprobe`) to the session traces.
- **`scripts\overnight.ps1`** (Nov 24) runs the playerless arms one after another (`-Arms`, default C2, C1, C0; `-Days`, default 200), each with its arm set, the war rooms restarted and those the arm does not use stopped, `run_days` set, and the control's `map_speed` at `-ControlMapSpeed` (1, double the usual 0.5). It goes on only when a run finished (code 0), logs to `runs\overnight.log`, and puts `map_speed` and `run_days` back at the end.
- **Stopping it cleanly:** create `%LOCALAPPDATA%\BannerlordAgents\autopilot\stop.txt`. The script saves the run, quits the game and ends with code 4.
- **Exit codes:**
  - 0: done.
  - 2: could not set up; nothing started, or the script stopped before the run began.
  - 3: held. A crash waits for my answer, or something the script won't decide alone.
  - 4: stopped by `stop.txt`.
- **The laptop stays awake while the script runs**, through the script's own request to Windows; nothing is changed for good. The lid must stay open and the laptop plugged in.

## How the game is started

The script starts `bin\Win64_Shipping_Client\Bannerlord.BLSE.Standalone.exe` directly with `/singleplayer _MODULES_*...*_MODULES_ no_watchdog`. The modules are those ticked for single player in `Documents\Mount and Blade II Bannerlord\Configs\LauncherData.xml`, in order and with the duplicates, exactly as the launcher passes them (the rgl log's "Command Args"). Steam must be running; the script starts it if it isn't.

On Nov 22 the main menu came up 48 seconds after the start, with no pop-up. The game keeps running when its window isn't in front (`StopGameOnFocusLost=False`).

The game process is `Bannerlord.BLSE.Standalone`, not `Bannerlord.BLSE.Launcher`; `deploy.ps1` knows both. The game's own shutdown leaves a crash dump of its exit (about 90 MB, seen Nov 20 and Nov 22). The script removes that one after a quit it asked for; it is not a crash of the run.

## The command box

Folder `%LOCALAPPDATA%\BannerlordAgents\autopilot`:
- `in\*.txt` holds one command each, carried out in name order, one at a time; `out\<same name>.json` says how it ended (`ok`, `answer`). The script writes a command as `.tmp` and renames it, so the module never reads half of one.
- `status.json` is rewritten every two seconds. It shows:
  - where the game is (`main menu`, `loading`, `campaign map`, `campaign map, in a menu`, `battle or scene`) and the menu;
  - whether he is waiting, the clock, the save and load, the in-game date;
  - the stand-in and his town, and whether he rules the kingdom;
  - the run (id, arm, status, day, its newest save) and the end save's state;
  - the game's memory, and the pop-ups answered, incidents held back, clock restarts and town moves.
- `events.jsonl` logs every command, pop-up answered (with its full text), clock restart, incident held back, town move and save.
- `on.json`, written by the script, holds the game's process id, `wait`, `speed`, `save_name`, `save_hours`, `playerless` and `note`. The keepers work only while it names this very process. If I start the game myself they stay off, even with an old `on.json` left over.
- `answers.txt` (optional) holds lines like `yes | words in the title or text` or `no | words`. The first match decides a question's answer instead of the default.

The commands:

| command | what it does |
|---|---|
| `status` | writes the status at once |
| `load <save>` | from the main menu, loads the save the way the main menu's Continue does (`SandBoxSaveHelper.TryLoadSave`, then `SandBoxGameManager`). The "Module Mismatch" question that a save made with other mod versions raises is answered yes, for that save only. Done 3 s after the map screen is up. |
| `playerless [go] [name]` | `agents.run playerless` (Playerless.cs); with `go`, fails unless you no longer rule the kingdom afterwards |
| `wait [stopped]` | into the town's (or village's) wait menu, then the plan's speed. The game starts every wait at fast-forward (`GameMenu.StartWait`), so the speed is set after. `stopped` keeps the clock stopped in the same frame, so a run's clock never starts. |
| `speed stop\|play\|fast` | the clock: in a wait the unstoppable modes, else the stoppable ones |
| `pause`, `resume` | the clock stopped and held, so the keepers leave it alone; then released |
| `save <name>` | the game's own save-as. Done when the game says the save is over. Waits for a save already under way. |
| `check` | `agents.run check` |
| `console agents.<...>` | any `agents.*` console command; nothing else |
| `move` | the stand-in to the quietest other town |
| `selftest` | shows a question, a notice and a list, and passes if the keeper answered no, closed and cancelled |
| `menu`, `quit` | to the main menu (`MBGameManager.EndGame`), then for `quit` `Utilities.QuitGame`: the order of the game's own shutdown. The answer and the status are on disk before the game goes. |

## The keepers (only while `on.json` names the game's process)

- **Pop-ups.** The game keeps the pop-up on screen and its buttons in two static fields (`GauntletQueryManager._activeQueryData`, `_activeDataSource`). After a second on screen the keeper presses a button through them, exactly as a click does.
  - A question gets "no" unless `answers.txt` says otherwise.
  - A one-button notice is closed.
  - A list with a cancel button is cancelled; a list without one gets its first allowed choices.
  - Full-screen pictures (births, deaths, coronations in your clan) are closed after two seconds.
  - Each is logged with its full text, so I can see what was refused.
- **Incidents.** Since game version 1.3, waiting in a town starts an "incident" one hour in seven, at least 8 to 15 days apart (`IncidentsCampaignBehaviour`, `DefaultIncidentModel`). An incident is a choice screen that stops the clock. While the autopilot is on, `MapState.NextIncident` is cleared every campaign tick and hour, before the game's tick would start it. Nothing of it goes into the save.
- **The wait.** If the stand-in stands in a town menu, or in the wait with the clock stopped, for 5 seconds with nothing passing in the way (a question, a conversation, a save, a scene), he is put back to waiting at the plan's speed. A load restores the wait menu of a save made while waiting but leaves the clock stopped, and this restarts it.
- **The safe town (hourly).** The stand-in is moved at once to the quietest other town if any of these hold:
  - his town is besieged;
  - his kingdom is at war with its owner;
  - he is out on the map.

  "Quietest" uses the wanderer pick's rule (`Playerless.QuietTowns`). The move happens on a frame of its own, not inside the game's hourly step. If he is a prisoner it is only noted, since the game keeps its clock running then.
- **The run's own save.** Every `save_hours` (24) in-game hours, counted from the load, while a run is going, the module saves as `save_name`.
- **The run's end.** `Run.Finish` saves `TEST END <arm> <run>` without the question. The status shows it under `end_save`.

## The map's pace while the agents sleep (since module 0.26.0, war room 0.22.5)

Nov 28: I want the facts-only C2 test faster without the agent losing pace: fast-forward while the agent is not awake, normal time the moment it is. The clock still never stops for an agent; only the hours in which no agent would act go by faster.

- **Where it applies.** Only in a test run nobody plays (no side commanded by "you": C0, C1, C2), with the clock in a play mode (the game's own fast-forward is left as it is), and with settings.txt `map_speed_asleep` above `map_speed`. Never in arms A and B.
- **The paces.** Awake, the map runs at `map_speed` (0.5), as every run before; asleep, at `map_speed_asleep` (4: the campaign step of the game's own fast-forward, 8 times the steady pace, the most allowed). A long frame at the fast pace never moves the map more than a quarter of an in-game hour.
- **Awake** (`MapPace.Decide`, in this order), so a wake is noticed, answered and carried out in the same in-game hours as at the steady pace:
  1. the newest hour copied is not yet through the helper's order rules and its reports, where a wake is decided and its poke written (from the hourly copy on, as at the steady pace);
  2. orders handed to the game's thread wait to be carried out, or the helper's urgent lane has work (an order's start, change or end on its way to a move);
  3. the helper is writing something for a war room (a review's briefing, a fresh book);
  4. a live agent's poke waits for its answer (unless no war room has been at work for two minutes since: it is stopped; alarm `pace_poke_untaken`);
  5. a live agent's war room is at work: its busy mark, which war room 0.22.5 holds over a whole wake, review or chronicle, from taking it up (the shelf built, the briefing asked for) to its answer file written, not only over the call;
  6. an answer file waits in a live agent's orders folder;
  7. the hour a live agent's war room set for its next strategy review, or its chronicler's next look (the next in-game midnight), has come: `autopilot\due\<realm>.json` (`{"pid", "realm", "review", "chronicle"}`), written by the war room when the hours change and gone when there is none, the run has finished, or it stops.

  1 to 4 are read on the game's thread every frame; 5 to 7 by a watcher thread ten times a second. Only the marks of this load's live agents count (a war room of an agent switched off for the run keeps running, with its old review hours). The chronicler counts in 5 and 7 unless `chronicler_awake` is off (then the map may run fast while it writes, and its day pages may come later in in-game hours than at the steady pace).
- **What it gains.** In the facts-only C2 run (20261127-1453-C2, 200 days in 9.6 hours) the kingdom's war room was at work 77.6% of the time (64.0% without the chronicler; 912 calls, the median gap between them 1 second), so a run like it should take about 7.8 hours (about 6.6 with `chronicler_awake = off`). A run with no live agent (C0) runs fast all the way, as fast as the game can go. Measured since, start to finish by run.json: the facts-only C2 runs took 6.9 to 7.6 real hours (20261129-1125-C2, 20261205-1200-C2, 20261206-0712-C2), the doctrine ones 8.6 and 10.2 (20261205-2232-C2, 20261130-0840-C2).
- **Records.** Each day line's `pace`: real seconds and in-game hours at each pace, the switches, and the real seconds held at the steady pace by each reason. `setup.json`'s `timing`; the status file's `pace` (fast, or steady and why).

## Crashes, freezes, memory and the usage limit (the script)

- **A crash or freeze** means the game closed on its own, or there has been no status for 180 s (600 s while loading). The script gathers the files into `D:\BannerlordAgents\crashes\<time>-<pid>\` (the C: drive had only 9.7 GB free on Nov 22):
  - the game's rgl, error and watchdog logs of that process;
  - the engine's crash folder;
  - the TAOM crash zip (unpacked too) and debug log;
  - the TFAOMFixes boot logs;
  - Windows' dump of the process;
  - our session folder, bridge log and run record;
  - the autopilot's status, events and log.

  If the process is still up (a crash window open), it also writes a full dump of the game's memory, which names the dying soldier (`HeapLists --stackagents`). `summary.txt` says what happened, the last status, and the crash lines found.
- **The +0x6013cc engine fault** (`Agent.Die` on a mount whose falls the rider's moves lack): held. The game is left as it is, its crash window open, nothing restarts, and the script ends with code 3 until I answer. Other crashes restart from the run's newest own save, twice at most; a third holds. Before the run's first own save, a restart begins the run anew from the playerless save. In a playerless run I'm never in a battle in person, so this fault is unlikely.
- **Memory:** above `-MemoryRestartMb` the script saves the run, quits, starts the game again, loads that save and puts the stand-in back to waiting. The run carries on as from any of its own saves.
- **The usage limit:** new lines of every war room's `calls.jsonl` are read every 5 s. A failed call saying "You've hit your session limit · resets 10:50pm (America/Los_Angeles)" pauses the game. It resumes 3 minutes after the reset, converted to the laptop's time (Pacific is +11 h in Turkey), or as soon as a later call works. If the reset time can't be read, it waits up to 6 hours or until a call works.
