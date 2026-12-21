# Battle recorder discovery: earlier battle logging, our module's battle code, generated ground, record formats

Written 2026-12-21. Read-only discovery; nothing outside this file was changed.
Project rule (CLAUDE.md line 31): never add code to TFAOMFixes or copy code from it. Everything below from TFAOMFixes is a
**pattern to follow**, not code to copy.

---------------------------------------------------------------------------------------------------------------------

## 1. The earlier battle logging (the "engine work")

### 1.1 Where it is

| What | Path |
|---|---|
| Current source (1.4.8) | `C:\BannerlordArchive\src-TFAOMFixes148\` : `MissionGuard.cs`, `PoolWatch.cs`, `BattleWatch.cs`, `FrameProfiler.cs`, `FrameParts.cs`, `CrushWatch.cs`, `SpawnLog.cs`, `HelmetAudit.cs`, `Common.cs` (LogDir / Diag / Setting / BootLog), `SubModule.cs` (wiring) |
| Older snapshots | `src-TFAOMFixes148-before-watcherfix-20261003`, `-before-troopfix-20261007`, `-before-battlerepair-20261008`, `-before-realmfiefs-20261210-2049` |
| Pre-1.4.8 ancestor | `C:\BannerlordArchive\src-TFAOMFixes\SessionLog.cs` (Watchdog + MissionTrace, Aug 2026), `Fixes.cs:5440-5464` (`battle_trace.txt` FlowLog) |
| Live outputs | `%LOCALAPPDATA%\TFAOMFixes\` (never synced): `boot_log.txt` (+ `boot_log_prev.txt` past 8 MB), `profile_<yyyyMMdd_HHmmss>.csv` (one per battle, 145 files Oct 2 to Dec 21), `profile_live.txt`, `recorder_status.txt`, `gpu_*.csv` |
| Archived outputs | `C:\BannerlordArchive\logs-archive\battle_trace.txt` (Aug, 20,764 lines), `spawn_log.txt` (Oct 1), `boot_log_prev.txt` |
| Outside-the-game tools | `C:\BannerlordArchive\tools\wpr\Record-Battle.ps1` + `tfaom_battle.wprp` (Windows Performance Recorder; waits on `profile_live.txt`), traces in `C:\BannerlordArchive\traces\battle_*.etl` (1.5-4 GB each, with `.report.txt`); `tools\Sampler`, `LiveStacks`, `LiveStatics`, `HeapLists` |
| Switch file | `Documents\Mount and Blade II Bannerlord\TFAOMFixes\diagnostics.txt` (here `C:\Users\karab\OneDrive\Belgeler\...`), **currently `profile`** - so the TFAOMFixes profiler already runs in every battle |
| TAOM's own (not ours) | `<game>\bin\Win64_Shipping_Client\Logs\taom_debug_<launch>.log` lines tagged `[BattleLoad]`; decompiled at `C:\BannerlordArchive\procscenes\taom-decomp\TAOM.Features.BattleLoadDiagnostics*` |

Game folder on this laptop: `C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord` (GamePath.props names a D: path that does not exist).

`C:\BannerlordArchive\Diag\` is August boot-test scripts (Test-Boot.ps1, Analyze-BootLog.ps1), not battle logging.
Nothing battle-related in `D:\BannerlordAgents`, `D:\BannerlordAgents-backup` or the repo's `tools\` (only FreezeProbe).

### 1.2 The pieces, what each logs, and how it hooks in

**Switch (Common.cs:91-145, `Diag`)**: `diagnostics.txt` = `quiet` (default; written if missing) / `full` / `profile` /
`profile-deep`; read once, lazily. `Setting.ReadBoolPath`/`ReadChoice` (Common.cs:147-214): a missing file is written with
the default; an unknown word is logged ("means nothing - rewritten as ...") and rewritten. Logs live in
`LogDir.Path` = `%LOCALAPPDATA%\TFAOMFixes` (Common.cs:65-89) because Documents is in OneDrive. `BootLog.Log`
(Common.cs:216-260): one timestamped line, `File.AppendAllText` under a lock, a "GAME STARTED" banner per launch, rolled at 8 MB.
Note: BootLog writes **synchronously from whatever thread calls it** (including the game thread). Our module must not do this.

Wiring (src-TFAOMFixes148/SubModule.cs:78-113): `MissionGuard.Arm(harmony)` and `PoolWatch.Start()` at load; in
`OnMissionBehaviorInitialize(mission)`: `BattleWatch` (full), `FrameProfiler` (profile), `SpawnLog` (full),
`SkinListGauge`, `TrimsBattle`, `BattleEndMark`, `HelmetAuditBattle` always.

| Piece | Hook | Logs | Rate | Format |
|---|---|---|---|---|
| **MissionGuard** (MissionGuard.cs:29-310) | Harmony **prefix on `Mission.Tick(float)`** (`Beats++`, :245); in `full` also a finalizer on it and `AppDomain.FirstChanceException`; always a vectored exception handler (copies fault code/address only) | beat count; "MISSION FAULT in ..." with beats so far, first 6 stack lines; faults rate-limited (same signature only every 100th, 200 lines max) | per beat (counter only) | boot_log lines |
| **BattleEndMark** (MissionGuard.cs:325-337) | MissionLogic: `EarlyStart` resets; `OnEndMission` -> "the battle ended"; `OnMissionStateFinalized` / `OnRemoveBehavior` -> "the battle was closed" (closing the game skips OnEndMission); ignores a finalize of an old mission when a newer one is current | sets `MissionGuard.BattleOver/Why` for the watcher | once | static flag |
| **PoolWatch** "battle watcher" (PoolWatch.cs) | **own background thread** (`Start` :112, `Loop` :180), sleeps 500 ms, reads engine memory with ReadProcessMemory only; detects battle start/end by the engine's battle-block pointer changing; never touches game objects | start: block address/room/layout check; every ~2 s (every 4th wake): soldiers (from engine counters), beats, pointer lists, armour pages; "the battle got going N s after it began loading" (>= 8 beats per 2-s sample twice running); "still loading after 5 minutes"; "game window went to the background ... not a freeze"; ★★ "THE BATTLE HAS STOPPED BEATING while N soldiers stand" (2 quiet samples while in front); end: "battle over (why) - most soldiers at once N; ... beats N, no faults" (:718); speaks only when numbers move | 2 s | boot_log lines; console `tfaomfix.battlestate` (:734) = state now |
| **BattleWatch** (BattleWatch.cs, full only) | MissionBehavior; `OnBehaviorInitialize` (never fires on 1.4.8 when added from OnMissionBehaviorInitialize), `OnMissionTick` | "battle watch +Ns: on the field N (+d since last second), riderless mounts N; still to arrive N, battle size N, opening spawn done" via reflection on `DefaultBattleMissionAgentSpawnLogic`; stops after 60 lines; helmet audit at 12 s | 2 s real time (not battle time) | boot_log lines |
| **FrameProfiler + FrameParts** (profile) | MissionLogic; **`EarlyStart`** arms (FrameProfiler.cs:81, comment :73-80 on the 1.4.8 trap); prefix/postfix timers on `Mission.Tick`, `Module.OnApplicationTick`, `MissionState.OnTick`, `Mission.OnTick`, `Mission.TickAgentsAndTeamsImp`, `Team.Tick`, screen ticks, `ManagedScriptHolder.TickComponents`; `OnEndMission`/`OnRemoveBehavior` -> `Final()` (:128-130) | every 10 s and at end: frames, fps, median/95/99/worst frame ms, native step ms, "where each frame goes" table, long frames vs GC kind, managed MB, fast-core share, thread census (busiest threads); **per-second CSV row** | 1 s rows, 10 s reports | `profile_<yyyyMMdd_HHmmss>.csv` columns: `time,seconds_in,fps,paused_frames,avg_frame_ms,worst_frame_ms,engine_fps,engine_main_fps,engine_render_fps,native_step_ms,<part>_ms...,agents,camera_up,shader_compiles,gc_quick,gc_partial,gc_full,fast_core_pct,crowd_warnings,near_1m_avg,packed_pct,crush,fast_cores,crowd_ai` |
| FrameParts write path (FrameParts.cs:75, 187-192, 233-265, 319-354) | game thread builds the row string and **enqueues** it (`ConcurrentQueue<KeyValuePair<path,line>>`); a BelowNormal background "clock" thread wakes every 1 s, appends all queued rows per file, writes `profile_live.txt` (`battle=1 agents=N seconds=N paused=0/1 crush=0/1 at=...` or `battle=0 at=...`, battle = a frame within 3 s), and does the 10-s thread census | | | |
| **CrushWatch** (CrushWatch.cs, profile) | `Sample()` once a frame from a behaviour tick (:78): 8 random active humans, `AgentProximityMap.BeginSearch/FindNext` within 1 m and 1.5 m height; `PerSecond()` (:111) adds CSV columns | crush on/off lines ("CROWD CRUSH BEGAN m:ss into the battle ...", "ended ... after ..."), end summary OUTSIDE/DURING | per frame sample, per second state | CSV columns + boot_log |
| **SpawnLog** (SpawnLog.cs, full) | MissionLogic `OnAgentBuild(agent, banner)`; opens the file on the first spawn (scene name and combat type not reliable at attach); only `MissionCombatType.Combat` | one line per spawn after the opening wave (first 15 s of mission time) and first appearances during it: `HH:mm:ss.fff  t=12.3s REINF #N Attacker <troop> [new troop] monster= race=  NEW ITEMS: ...`; start/end banner lines with scene, agents, reinforcements, distinct items | per agent | `spawn_log.txt` (Documents; flushed every line; restarted past 4 MB) |
| **HelmetAuditBattle** (HelmetAudit.cs:130+) | MissionLogic, `EarlyStart` + `OnMissionTick` once | one line at battle start: soldiers, mounts, helmet counts, bare-headed by troop type | once | boot_log |
| Other end lines | Trims, MountGuard, SlotGuard, SkinListGauge, FastCores | "... this battle: ..." one summary line each at mission end | once | boot_log |

Pre-1.4.8 ancestor (src-TFAOMFixes/SessionLog.cs): `MissionTrace.OpenPrefix` (:130), a Harmony prefix on
`MissionState.OpenNew` that names the mission, scene, siege target, `MapEvent.PlayerMapEvent` kind and men per side
**before** the blocking load ("OPENING BATTLE 'X' scene 'Y' besieging: ... kind: ... mine: N theirs: N"); `FrameCheck`
(:173) from the module tick: notices `Mission.Current` appearing/disappearing (no hook a game update could move), samples
`Agents.Count` every frame into a volatile, logs headcount every 10 s and "battle ended - most living things at once N";
a watchdog thread (:26-100) reports a frozen frame counter every 5 s with the last named phase. Fixes.cs:5440-5464:
`battle_trace.txt` lines for battle start flow settings, spawn gate passes, "refill landed: N men for the X (living things now N)".

**TAOM's own** (decompiled, `TAOM.Features.BattleLoadDiagnostics`): phases `EncounterStart, MissionOpenNew,
BattleSceneSelected, MissionInitialize, ..., FinishMissionLoadingDone, BattlePlayable, ExitBegin, ..., FirstMapTick`
(Domain/BattleLoadPhase.cs) each as `[BattleLoad] seq=N t=+Nms phase=X key='value' gc=a/b/c heapMB privMB wsMB`;
`BattlePlayable` = first `OnMissionTick` of its `BattleLoadPhaseBehavior` (Hooks/BattleLoadPhaseBehavior.cs); a stall
watchdog polls every 5 s and writes `taom_crash_*.zip` after ~300 s. Example from today (taom_debug_2026-12-21_14-04-09.log):
`BattleSceneSelected mapIndex=56 sceneId='battle_terrain_020'` then `MissionOpenNew mission='Battle' scene='scn_generated_terrain1' ... side=Attacker main=826 enemy=487`, `BattlePlayable scene='scn_generated_terrain1' agents=0`, `ExitBegin ... agents=2915/2933`.

### 1.3 Measured costs (recorded)

- Quiet mode = one static call per frame (`Beats++` prefix on Mission.Tick); the vectored handler costs nothing until a fault (Common.cs:94-103, MissionGuard.cs:206-237).
- `full` was turned off by default on 2026-09-30 because: the finalizer wraps the hottest method every frame; FirstChanceException fires for every managed exception process-wide (RTSCamera throws a storm); BattleWatch's helmet audit walked all ~2,500 agents' kit in one frame; SpawnLog per agent (memory tfaom-performance-profile.md lines 27-34).
- Logs in OneDrive were part of a slowdown: boot_log every 2 s + spawn log at 2,500 soldiers; fixed by moving logs to `%LOCALAPPDATA%` (same note).
- `profile-deep` per-call timers "cost more than what they measure": reflection objects were 85% of all garbage in the Caradhras siege and roughly doubled the soldiers' update (Common.cs:138-144). Light `profile` = two timer reads per timed once-per-frame call; judged honest (memory tfaom-framerate-research.md line 74).
- CrushWatch: 8 proximity look-ups a frame, "a fraction of a millisecond a frame" (CrushWatch.cs:20-21).
- TAOM's `MissionDiagnosticBehavior.CaptureActionSetsFromAgents` ~11 ms/frame but only in the first 5 s of battle (memory line 83).
- Context: big battles here run 15-31 fps with frames of 30-60 ms; native battle step 16-35 ms of a frame (today's 4,727-soldier field battle: whole battle 19 fps, median 46.7 ms; boot_log 14:53:45). Any per-frame cost is taken from that budget.
- First battle after a mod-set change rebuilds the shader cache: ~4-5 min to "got going" (today 304 s); later ones 20-30 s. A recorder's "loading" alarms must allow this.

### 1.4 What a new recorder can reuse (patterns to follow; no code copied)

1. **Attach per battle from `OnMissionBehaviorInitialize`, start work in `EarlyStart`**, never `OnBehaviorInitialize` (1.4.8 never calls it for such behaviours; FrameProfiler.cs:73-81, MissionGuard.cs:327, memory bannerlord-148-behaviour-init-trap). Our module has no `OnMissionBehaviorInitialize` yet (SubModule.cs).
2. **End on any of three exits**: `OnEndMission` (normal), `OnMissionStateFinalized` and `OnRemoveBehavior` (game closed mid-battle), once, and ignore a late finalize of an older mission (BattleEndMark).
3. **Game thread copies, a background thread writes**: the profiler's row-queue + 1-s clock thread is the same rule as our `Diag`/`Background`. Copy plain numbers on the game thread, format and write elsewhere.
4. **Real seconds, not battle time** for heartbeats (deployment freezes battle time); a battle counts as **under way** only after brisk beats twice running; "still loading" noted once after a long time, never an alarm; a still beat with the window in the background is a wait, not a freeze (PoolWatch.cs:478-530).
5. **Speak only when numbers move**; one summary line at the end with peaks (most soldiers at once, beats, faults); a console state command.
6. **Rate limits** on anything per-event (same signature once, then every 100th; cap lines).
7. **Open the battle's file late** (first spawn or first tick), when scene name and combat type are reliable; skip non-combat missions (`Mission.CombatType != Combat`) - towns, arenas, conversations (SpawnLog.cs:62-81). Today's log shows a 'Conversation' mission opening after the field battle.
8. **Per-battle file named by start time** (`profile_<yyyyMMdd_HHmmss>.csv`), header row first, one row per second.
9. **Sample a few random soldiers per frame** rather than walking all agents (CrushWatch); never walk all agents' equipment in one frame (the helmet audit lesson).
10. **Name the battle before the long load**: a prefix on `MissionState.OpenNew` / the encounter's `MapEvent.PlayerMapEvent` gives kind, place and men per side (MissionTrace) - our module already has these sides from `PlayerBattles`.
11. Optional cross-reference only (never a dependency): TAOM's `[BattleLoad]` lines and TFAOMFixes' `profile_*.csv` for the same battle share the wall-clock start time.

---------------------------------------------------------------------------------------------------------------------

## 2. What our module already does around battles (src\BannerlordAgents)

### 2.1 Battle-related code

- **Watchdog.cs**
  - `Frame()` (:53-94) every frame from `SubModule.OnApplicationTick`: stamps `LastFrame`, `Frames`; reads `GameStateManager.Current.ActiveState`; on a change emits `Diag.Event("state", ...)`; `Describe` (:138-146) maps `MissionState` to `"battle or scene"`; on entering a MissionState calls `SceneBegan()` (:77).
  - `SceneBegan()` (:128-136): only when `Bridge.Running && Settings.Bridge && MapEvent.PlayerMapEvent != null`: `PlayerBattles.AsFought()` then `Background.PostFirst("the player's battle began", () => AgentChannel.PlayerBattle(hours))` (AgentChannel.cs:161-165: tells each war room, `Diag.Event("agent", "the player's battle began", {hours, date})`).
  - Own thread `Loop`/`Check` (:165-220): once a second counts a time bucket (`time:battle or scene` etc., :189-195), focus changes, `CheckFrames` (freeze 20 s -> probe; 2 min -> `game_frozen` serious alarm while playing, `long_load` while not; `Playing()` :270 treats "battle or scene" as play), `CheckHelper`, then `Diag.RequestDrain()`; health row every 60 s, summary every 600 s.
  - Fields readable by any thread: `State`, `Speed`, `InFront`, `Doing`, `MainThreadNative`.
- **PlayerBattles.cs** (game thread only): `OnStarted(me)` (:32, from `MapEventStarted`), `Frame()` (:44, every frame: takes a battle the player joined late; no allocation when none), `AsFought()` (:58, at scene start, sides with the ring's joiners), `OnEnded(me)` (:64, from `MapEventEnded`): fills losses and winner, `Kind` = storm / sally / raid / siege outside / field (:81), `Place`, then `Background.Post("the human player's battle", () => InPerson.Add(b, player))` (:85). `Count(side)` (:94-123): realm, leader, men (healthy), strength, lords, foot/archers/horse/horse archers.
- **InPerson.cs** (worker only): `InPersonSide`/`InPersonBattle` (:9-25: Hours, Date, Kind, Place, Load, Won, His, Other, Known); `Reset(dataDir, history)` (:43-70) sets `_file = <dataDir>\in_person.jsonl` and reloads lines held by the save's history; `Add` (:73-88) decides which realms knew of it, appends with `Files.Append(_file, Json.Line(b))` (:85), `Diag.Event("in person", "battle", ...)`.
- **BridgeBehavior.cs**: `MapEventStarted`/`MapEventEnded` listeners (:285, :287); `OnBattleStarted`/`OnBattleEnded` (:557-558) run inside `Guard(...)` (:314-327: sets `Watchdog.Doing`, times with `Diag.Hook(name)`/`Diag.Took`, errors to `Diag.Error`) and call `PlayerBattles.OnEnded`, `BattleEnds.OnEnded`, `Notices`, `Run.OnBattleEnded`, outcomes.
- **BattleEnds.cs**: each lord party's last battle end and whether it retreated (in memory, campaign side).
- No `MissionBehavior`, no `OnMissionBehaviorInitialize`, no Harmony patch on any mission type exists in the module today.

### 2.2 Where the campaign's data folder is

- `Paths.Root` = `%LOCALAPPDATA%\BannerlordAgents` (or `BANNERLORD_AGENTS_ROOT` for the smoke test) (Log.cs:13-24); on this laptop a junction to `D:\BannerlordAgents`; always write to the usual place, never to D: by name (LOGGING.md:273).
- `Paths.Data(campaign)` = `<Root>\data\<campaign id>` (Log.cs:35); campaign id = `Campaign.Current.UniqueGameId` (`Bridge.CampaignId`, BridgeBehavior.cs:33, :42).
- `Brain.Dir` (Brain.cs:116) is set in `Brain.Reset` (`_dir = Paths.Data(campaign)`, :158) on the worker (posted from BridgeBehavior.cs:149); `InPerson.Reset(_dir, History)` (:177).
- So `in_person.jsonl` = `%LOCALAPPDATA%\BannerlordAgents\data\<UniqueGameId>\in_person.jsonl`; today: `D:\BannerlordAgents\data\Ah2auppicLLJ\in_person.jsonl`.
- Per-launch logs: `<Root>\logs\sessions\<yyyyMMdd-HHmmss>\` (`Diag.SessionDir`); `Paths.Sessions` (Log.cs:29).

### 2.3 Settings: how an on/off key is declared, read and defaulted (Settings.cs)

1. Field with a doc comment and default: e.g. `public static bool FreezeProbe = true;` (:80), `MemoryTidy` (:132), `FallenJoin = false` (:122).
2. Read in `Load()` (:180-285): `"key = value"`, `#` comments, key lower-cased; `case "freeze_probe": FreezeProbe = On(value, FreezeProbe); break;` (:221). `On()` (:372-380) accepts on/true/yes/1 and off/false/no/0, **anything else keeps the default** (unlike numbers, which go to `Unknown` for the self-check).
3. Add the key to the list at :279-280 so an older settings.txt gets it written in (`missing` -> `Save()`).
4. `Save()` (:287-358): a `# comment` line saying what it does and what off means, then `key = on|off`.
5. Optionally a console command (Commands.cs, e.g. `agents.detail` :157-167: no args prints state and usage; with an arg sets, `Settings.Save()`), and a self-check line (SelfCheck.cs:97 style).
6. Also document it in protocol/README.md's settings row (:18) and docs/LOGGING.md.

### 2.4 Diag / Log: events, counters, alarms, timings; the rule that the game thread never writes files

- `Diag.Event(kind, what, data)` (Diag.cs:228-239): any thread; `data` only text and numbers (anonymous objects fine), never a game object; enqueued to `trace.jsonl`; a kind in `RunKinds` (:44-48) also goes to the run's `events.jsonl`; time on the game thread charged to the hook "the logging itself".
- `Diag.Count(name, by)` (:320), `Diag.Sample(name, v)` (:331; summary gives median/avg/max), `Diag.Alarm(code, text, serious, data, direct)` (:264-289: first 3 written, then every 10th; serious -> on screen at most every 10 min and black box once), `Diag.Error/Swallowed` (:303-318).
- Timing our own game-thread code: `Diag.Hook(name, limitMs)` + `Diag.Took(hook, start)` (:348-371; over the limit raises `slow_call`); `Guard` in BridgeBehavior (:314-327) also sets `Watchdog.Doing`.
- `Log.Line(text)` (Log.cs:69-75): from the game thread it is queued (`Diag.QueueLine`) while the helper runs; written by the helper.
- Writing: the watchdog calls `Diag.RequestDrain()` once a second (Watchdog.cs:217); the helper's `Drain()` (Diag.cs:388-454) writes story/trace/errors/lords; trace rolls at 200 MB into trace-2..5.
- `Background.Post(name, job)` (Background.cs:139; regular lane), `PostFirst` (:146; urgent), `ToMain` (:120; back to the game thread on campaign ticks only, so not during a battle), `ToUi` (:122; drained every frame).
- `Files.Append(path, line)` (Util.cs:148-163): keeps a StreamWriter per path under one lock; worker only in the game; `Files.FlushAll()` (:237); `Files.Overwrite` / `WriteIfChanged` for whole files.
- State command: `agents.health` -> `Diag.HealthText` (:798) / `Diag.StateLines` (:547-570); summary.txt via `Diag.Summary(final)` (:694).
- CLAUDE.md line 38 (main-thread budget: only copy fields on the game thread) and line 49 (hand Diag only text and numbers; the game's thread never writes a file).

### 2.5 Every place that checks `Mission.Current != null` to stand down

| File:line | What stands down |
|---|---|
| Autopilot.cs:276 | `OnMapScreen()` false while a mission is up |
| Autopilot.cs:306 | `CannotWait()` -> "later: a battle or scene is up" |
| Autopilot.cs:369 | saving -> "FAILED: saves are made on the campaign map" |
| Autopilot.cs:723 | `DoMove()` (the box's move) returns |
| Autopilot.cs:756 | `EndSave()` returns |
| Lieutenant.cs:1042 | chat-box input prefix lets the game handle input (no lieutenant) |
| LieutenantWindow.cs:125 | `OnMap()` requires `Mission.Current == null` |
| MapExport.cs:126 | the walking-map copy's per-frame slices pause |
| MemoryTidy.cs:67 | `OnTheMap()` false: no memory tidy in a mission |
| Playerless.cs:85, :209 | playerless switch / undo refused: "Leave the battle or scene first." |
| Ways.cs:372 | `Frame()` (navmesh dump work) returns |

Related, not `Mission.Current`: Watchdog.cs:77 and :142 detect `MissionState` for the state text and `SceneBegan`.
Note: `SubModule.OnApplicationTick` (:89-101) runs every frame in battles too: `Watchdog.Frame`, `Run.Frame`,
`Background.DrainToUi`, `LieutenantWindow.Frame`, `MapExport.Frame`, `NavSetup.Frame`, `PlayerBattles.Frame`,
`MemoryTidy.Frame`, `Autopilot.Frame` - each stands down itself.

### 2.6 Rules in the repo a battle recorder touches

- CLAUDE.md line 48: "Recorder: campaign map only, never inside battles." (that is the decision recorder; a battle recorder is a new, separate thing and the line will need a note).
- docs/LOGGING.md:313: "What the logs cannot see - Inside battles: by design. Battle results arrive as notices." (will need updating).
- CLAUDE.md line 31: separate module, never copy from TFAOMFixes. Line 34: never write under Documents.
- docs/CHANGELOG.md entry for every install (memory cs329m-change-log).

### 2.7 Patterns a new battle recorder in this module should follow

1. Switch: `battle_record = on|off` in settings.txt, declared as in 2.3 (default chosen by the owner; Measured runs must stay comparable, so think about the C arms).
2. Attach: add `OnMissionBehaviorInitialize(Mission)` to `SubModule` and add a `MissionLogic` only when the switch is on and it is a campaign combat mission; do work from `EarlyStart` / first `OnMissionTick`; end on `OnEndMission` / `OnMissionStateFinalized` / `OnRemoveBehavior` once.
3. Game thread: copy a small fixed set of numbers into preallocated structs (no LINQ, no allocation per frame; sample a few agents per frame if positions are needed); hand them over through a `ConcurrentQueue` or `Background.Post`; time itself with `Diag.Hook("battle recorder", limit)` + `Diag.Took` so `slow_call` and summary.txt report its cost.
4. Worker: format and append to `<Brain.Dir>\battle-<yyyyMMdd-HHmmss>.jsonl` (or a `battles\` subfolder) with `Files.Append`; `Diag.Event("battle", ...)` for start/end so the trace and the run's events carry them (add "battle" to `Diag.RunKinds` if runs should keep it); `Diag.Count`/`Sample` for totals.
5. Heartbeat/alarms: reuse the Watchdog's existing freeze probe (battles are already "play"); any battle-specific alarm in real seconds, quiet during loading and while the window is in the background.
6. Link it: the battle's file can carry the `PlayerBattles` sides (realms, men, strength, mix) and the end's `InPersonBattle` (winner, losses), the run tag, the load id, and whether the ground was generated (section 3).
7. Note: during a battle `Background.ToMain` does not drain (campaign ticks only), and the campaign clock is stopped, so `Diag.Hours` stays at the battle's start hour; use wall time and mission time.

---------------------------------------------------------------------------------------------------------------------

## 3. Generated battlefields: how to tell, from code, at battle start

### 3.1 The two mods

- **ProceduralScenes** v1.0.2 (Nexus 14407): `<game>\Modules\ProceduralScenes` (SubModule.xml Id `ProceduralScenes`, DLL `ProceduralScenes.dll`, class `ProceduralScenes.SubModule`). Method bodies are encrypted: of 12 decompiled files only `ProceduralScenesAPI.cs`, `ProceduralSceneBeforeGenerationEventArgs.cs` and `TerragenNative.cs` have signatures (C:\BannerlordArchive\procscenes\decompiled\ProceduralScenes). Public surface:
  - `static bool ProceduralScenesAPI.AutoInterceptFieldBattles { get; set; }`
  - `static event Action<ProceduralSceneBeforeGenerationEventArgs> BeforeSceneGenerated` (args: `SceneName`, `CampaignPosition` Vec2, `EncounterDirection` Vec2, `ProfilePath`)
  - `static event Action<ProceduralSceneResult> AfterSceneGenerated` (members not readable: encrypted)
  - `CreateAndGetScene(...)`, `TryPrepareMissionRecord(ref MissionInitializerRecord, out ProceduralSceneResult, Vec2? campaignPosition, Vec2? encounterDirection, ProceduralSceneRequest)`, `OpenProceduralBattleMission(...)`
  - It patches `SandBoxMissions.OpenBattleMission` / `OpenCaravanBattleMission` (field and caravan battles only; not sieges) and swaps the scene. Settings `Modules\ProceduralScenes\procsettings.xml`.
- **TAOMProceduralScenes** (helper 0.3.0): source `C:\BannerlordArchive\src-TAOMProceduralScenes` (net48), installed `Modules\TAOMProceduralScenes` (ProceduralData maps + TerrainProfile.xml, DLL). Log: `%LOCALAPPDATA%\TAOMProceduralScenes\helper.log`; switches `direction.txt`, `banks.txt` there. Pieces: `KeepTaomScenes` (Harmony Priority.First prefix + finalizer on OpenBattleMission/OpenCaravanBattleMission: keeps a mod's own battlefield by setting `AutoInterceptFieldBattles = false` for that call; logs "the game picked X -> left to Procedural Scenes / kept"), `BattleDirection` (subscribes to `BeforeSceneGenerated`, logs "generating <scene> at (x, y), encounter direction (dx, dy)", sets `BankStart.GenScene`), `BankStart` (postfix on `DefaultTeamDeploymentPlan.MakeDeploymentPlan`, moves a side's formations to its own bank), `WaterSlow` (MissionBehavior added in `OnBeforeMissionBehaviorInitialize` for generated scenes), `MordorSky`, `TestBox`.
- Both are my own play only, started with `C:\BannerlordArchive\procscenes\play.ps1 -With ProceduralScenes,TAOMProceduralScenes`; never ticked in the launcher; not in test runs (memory procedural-scenes-taom.md). So the recorder must work with them absent.

### 3.2 Scene names they produce

- `scn_generated_terrain1` ... `scn_generated_terrain5`: five reusable slots, folders `Modules\ProceduralScenes\SceneObj\scn_generated_terrainN` (beside `scn_mod_reusable`); terrain shaders under `C:\ProgramData\Mount and Blade II Bannerlord\Shaders\TerrainShaders\ProceduralScenes\scn_generated_terrain1`. Counts in helper.log: terrain1 81, terrain2 52, terrain3 32, terrain4 23, terrain5 17 mentions. The name is reused, so it says "generated", not which ground.
- The game's own pick before the swap: base fields `battle_terrain_020`, `battle_terrain_biome_047`, etc. TAOM's hand-made battlefields (TAOM_Map's 46, LOTRLOME_Armory's 9, the mods' `SceneObj` folders) are kept by the helper and are NOT generated.

### 3.3 How a recorder can tell (best first)

1. **Scene name prefix** at battle start: `Mission.SceneName` (or `MissionInitializerRecord.SceneName`) `StartsWith("scn_generated", OrdinalIgnoreCase)`. This is exactly the helper's own test (src-TAOMProceduralScenes/SubModule.cs:33, BankStart.cs:91, KeepTaomScenes.cs:71/100, TestBox.cs:245). No reference to either mod needed; works when they are absent. Reliable in `EarlyStart`/first tick (SpawnLog's note: not at attach time).
2. **Module present**: `ModuleHelper.GetActiveModules()` contains Id `ProceduralScenes` (and `TAOMProceduralScenes`); our `SubModule.Modules` already lists them (SubModule.cs:80-83). Says the generator was loaded this launch, not that this battle was generated.
3. **Where and which way it was made (optional, by reflection only)**: subscribe to `ProceduralScenes.ProceduralScenesAPI.BeforeSceneGenerated` if the type is loaded (`AccessTools.TypeByName`/`Type.GetType`), read `SceneName`, `CampaignPosition`, `EncounterDirection`, `ProfilePath`, and match the name at mission start (the helper does this: BattleDirection.cs:126-128). Don't reference the assembly; it is not always loaded.
4. **The game's original pick**: TAOM's `[BattleLoad] phase=BattleSceneSelected sceneId='...'` line and the helper's "the game picked X" line (logs, after the fact); in code, a low-priority prefix on `SandBoxMissions.OpenBattleMission` would see the record before the swap, but ordering with two Priority.First patches is fragile - not recommended.
5. Not useful: `AutoInterceptFieldBattles` (a global switch the helper flips per call and restores), file presence in SceneObj (slots always exist once made).
6. Field ground also differs from the game's in ways a recorder might see: the helper moves formations to opposite banks at deployment (BankStart) and slows soldiers within 0.6 m of the water line (WaterSlow) on generated ground only; sieges and hideouts are never generated.

---------------------------------------------------------------------------------------------------------------------

## 4. protocol/README.md: how record formats are documented

- **Title and status** (:1-3): "Record formats (install 1, ...)"; an "As of Dec 2026" note on which versions the formats hold for; per-realm files carry the realm id.
- **General conventions** (:5): every file the bridge writes is JSON Lines; names snake_case; empty fields left out; `hours` = in-game hours since the calendar began; `date` = the game's date text; `wall` = the real clock. Frames (:133): empty, zero and false fields left out, so missing = 0/false.
- **"Where the files are"** (:9-40): a table `| Path | One line or file per | Notes |` under `%LOCALAPPDATA%\BannerlordAgents\`, paths in backticks (`data\<campaign id>\...`), the notes cell listing fields inline in backticks with the version that added them in parentheses, e.g. recruitment.jsonl (:32) which lists `type`, `hours`, `date`, `realm`, nested objects with their fields in parentheses, and ends "Logs only ([docs/LOGGING.md](...))".
- **"Added since 0.7"** (:42-65): a shorter table `| Path | What it holds |`, one line each, with the version and the doc that has the fields, e.g. `data\<campaign id>\in_person.jsonl | the human player's battles, side by side (0.17.3)` (:53). Then a table for each agent's folder (:67-79).
- **One section per record kind** (`## Poke`, `## View`, `## Frame (0.7)`, `## Decision (the player's)`, `## Event, click, order, notice`, `## Agent channel`, `## The detailed logs (version 0.3)`, `## Performance log columns`): each starts with one sentence of what writes it and when, then optionally a short JSON example in a ```json block (Poke :83-87, Decision :150-153, answer :203-209), then a `| Field | Meaning |` table (or `| Column | Meaning |` for CSV, :261-274), with nested objects described in **bold** paragraphs ("A **view party** has ...", :129), and rules as plain sentences or bullets after the table. Versions in parentheses at the field or row they were added.
- Plain words throughout; links to the docs that explain the behaviour (docs/LOGGING.md etc.).

**To add `battle-<time>.jsonl` in the same style:**
1. A row in "Added since 0.7" (:46-65): `| data\<campaign id>\battles\battle-<yyyyMMdd-HHmmss>.jsonl | one battle fought in person: ... (0.33.x, [docs/LOGGING.md](...)) |` (or wherever the file goes).
2. A new section `## Battle (0.33.x)` with: one sentence (who writes it, when: the worker, from numbers the game thread copied, one file per battle named by the wall time it began); a short ```json example of the head line and one sample line; a `| Field | Meaning |` table per line type (e.g. `type` "start" / "second" / "event" / "end"), with `wall`, `hours` (the campaign hour the battle stands at), `t` (mission seconds), snake_case names, empty fields left out; a sentence on what is never in it (it reads only, changes nothing), and on generated ground (`scene`, `generated`).
3. The settings row (:18) gets the new key; `trace.jsonl` kinds table (:230-253) gets a `battle` row if Diag events are added.
