# Record formats (install 1, with the logs of version 0.3, the tools of 0.4, the memory of 0.5, the council of 0.6 and the dashboard of 0.7)

**As of Dec 2026:** the formats below still hold in module 0.29.2 / war room 0.24.0, with fields added since, and the frozen set the playerless runs keep (module 0.28.1 / war room 0.23.5, `scripts\tooling.ps1`) writes the same files. Since 0.8 there is one channel per agent, so the per-realm files carry the realm's id. The files and folders added after 0.7 are listed one line each under [Added since 0.7](#added-since-07); their fields are in the docs named there.

Everything the bridge writes is JSON, one object per line (JSON Lines). Names are snake_case, and empty fields are left out. `hours` is in-game hours since the calendar began. `date` is the game's own date text, and `wall` is the real clock.

The agents' answers are under [Agent channel](#agent-channel) below. Tool definitions are in [docs/TOOLS.md](../docs/TOOLS.md), and the war room's own logs in [docs/WARROOM.md](../docs/WARROOM.md).

## Where the files are

`%LOCALAPPDATA%\BannerlordAgents\`

| Path | One line or file per | Notes |
|---|---|---|
| `logs\bridge.log` | human-readable log | carries across launches; past 8 MB the old one becomes `bridge_prev.log`; alarms start with `!!` |
| `logs\sessions\<date-time>\` | game launch | the detailed logs (below, and [docs/LOGGING.md](../docs/LOGGING.md)); the newest 30 launches are kept, 2 GB at most in all |
| `logs\warroom\` | war room call | the Orcs' war room; since 0.9 each agent's war room writes the same into its own `log_dir` (`logs\warroom-<realm>\`, `logs\warroom-lieutenant\`). `calls.jsonl` (one line per call: the poke, model, effort, thinking cap, seconds, tokens, orders, retries and denied reads, and `ways_asked`, the questions to the "ask the way" tool), `routes.jsonl` (0.7, one line per question to that tool: `at`, `campaign`, `realm`, `poke`, `call` (answer or council), `hours`, `from` and `from_id`, `to` and `to_id`, `also`, `lines` (the answer) or `error`, `ms`; [docs/ROUTES.md](../docs/ROUTES.md)), `calls\<date>\<time>-poke-N\` (the prompt, Claude Code's event stream and the answer), `warroom-<date>.log`, `system-<hash>.md` ([docs/WARROOM.md](../docs/WARROOM.md)) |
| `settings.txt` | settings | `watch`, `bridge`, `record`, `perf`, `notify`, `agent`, `agent_lords`, `agent_dir`, `sighting_distance` (30: enemy lords further than this from all the realm's holdings poke only when heading for one or chasing its parties), `detail` (full or everyday), `witness`, `ai_reasons`, `screen_alarms`, `answer_alarm_minutes`, `freeze_probe`, `dashboard` (0.7: the walking map, the planned ways and the hourly frames), `keep_loads` (12: loads of a campaign whose frames are kept); the console commands change these |
| `perf\perf_<yyyyMMdd>.csv` | second of campaign-map play | see the columns below |
| `data\<campaign id>\pokes_<realm id>.jsonl` | poke of the watched realm | carries the full view and the report text |
| `data\<campaign id>\reports\<realm id>_latest.txt` | the latest poke's report | overwritten each poke |
| `data\<campaign id>\reports\<realm id>_now.txt` | the report from `agents.view` | overwritten each time |
| `data\<campaign id>\notices.jsonl` | ruler notice | for the watched realm and the player's realm; `quiet` says why one was kept to the logs instead of poking (see below); `record_only`, one that goes only into the chronicle |
| `data\<campaign id>\chronicle_<realm id>.jsonl` | line of the realm's chronicle (0.5) | `hours`, `date`, `kind`, `text`, `place`, `party`, `from` ("game" for a line from the game's own history log). Only ever added to; a load shows the lines of its save's sessions ([docs/MEMORY.md](../docs/MEMORY.md)). |
| `data\<campaign id>\chronicle_<realm id>.index.json` | where each session's lines stand in the chronicle | `version`, `covers` (bytes), `stretches`: `load`, `from`, `bytes`, `lines`, `mark` (a fingerprint). Made anew whenever it is missing or doesn't fit; may be deleted with the game closed. |
| `data\<campaign id>\orders.jsonl` | order event | issued, arrived, reissued, ended; for hand, agent and vassal orders, tools included |
| `data\<campaign id>\record\decisions.jsonl` | decision of the player's | with what the player could see |
| `data\<campaign id>\record\events.jsonl` | event around the player | entered or left a settlement, attacked, realm votes, vassal orders ended |
| `data\<campaign id>\record\clicks.jsonl` | change of the player's course | raw, before corrections are merged |
| `data\<campaign id>\record\pokes_you.jsonl` | poke the player would have had | same rules as the agents' pokes, using the game's own view of the player |
| `data\<campaign id>\handbacks.jsonl` | save made while lords held our orders | `save`, `saved`, `lords` (hero ids handed back), `clean` (all checked free before the game wrote); every load checks these lords |
| `data\<campaign id>\ids_shown.txt` | id shown to the agent | every id in brackets the agent has been shown in this campaign; an order naming any other id raises an alarm. Since 0.8 one per realm, `ids_shown_<realm id>.txt` |
| `data\<campaign id>\recruitment.jsonl` | day of the watched realm (0.6) | `type` "recruitment", `hours`, `date`, `realm`, `summary` (lords, average fill, below the party-gold bar, below the clan-gold bar, ranks full, starving, no wage room, recruiters, recruited, volunteers waiting, within the ruler's reach, places with volunteers, places), `hours_counted`, `hours_where_recruiting` (lord id: hours spent where it could recruit), `lords` (each: `lord`, `name`, `clan`, `leads_clan`, `men`, `limit`, `gold`, `gold_bar`, `clan_gold`, `clan_bar`, `wage`, `wage_limit`, `wage_room`, `starving`, `in_army`, `held`, `inside`, `may_recruit`, `recruited`, `recruited_at`), `places` (each town and village: `id`, `name`, `kind`, `culture`, `state`, `waiting`, `ruler_could_take`). Logs only ([docs/LOGGING.md](../docs/LOGGING.md#recruitment-since-06-oct-9-logs-only-never-shown-to-the-agent)). |
| `data\<campaign id>\loads.jsonl` | load of the campaign (0.7) | `load_id`, `loaded_at` (the save's in-game hour), `realm`, `wall`, and `offsets`: the byte length of `pokes_<realm>.jsonl`, `orders.jsonl`, `notices.jsonl` and the war room's `calls.jsonl` and `routes.jsonl` when the load began, so one load's lines can be read alone (the dashboard's log) |
| `live\current.json` | the newest hour (0.7) | `campaign`, `load_id` (the folder of its frames), `hours`, `date`, `dir`, `frame`, `map` (the walking map's checksum), `realms` (the realms in the frames), `agent`, `agent_on`, `written`, and `calendar` (`hours_in_day`, `days_in_season`, `seasons_in_year`, `season_names`) |
| `live\<campaign id>\<load id>\frames\h<hour>.json.gz` | in-game hour (0.7) | the dashboard's frame, gzipped; see [Frame](#frame-07) below. Only the newest `keep_loads` loads keep theirs |
| `live\<campaign id>\view_<realm id>.json` | the agent's realm, each hour (0.7) | its view alone, for the "ask the way" tool: `hours`, `map`, `own` (its lords: `id`, `lord`, `name`, `x`, `y`, `men`, `army_men`, `strength`, `pace` (base speed), `final_speed`, (0.7.3) `march` (the parts of its speed sum: `base`, `factors`, `other`, `feats`, `perks`, `foot_share`, `flat`), `doing`, `in_settlement`, `route`, `tx`, `ty`, and (0.7.4, for the "battle odds" question) `morale`, `tactics` (its leader's Tactics skill), `army_strength`, `wounded`), the view's own `seen`, `last_seen` (each with its `march`, `arrives`, `arrives_at`), `trails` and `holdings`, (0.7.3) the marching rules in force: `speed_model`, `culture_speeds` (culture id: bonuses by ground kind, GamePace order: none, plain, forest, swamp, steppe, desert, snow, night), `culture_names`, `perk_values`, and (0.7.4) the view's `frontier` (the enemy castles and towns near its lands, garrison and defence only where its eyes reach) and `enemy_holdings` (each realm at war with it, by name: the ids of its castles and towns, as the map shows anyone; for the "roads in" question). Never anything the realm did not see |
| `map\<checksum>\` | walking map (0.7) | `meta.json`, `ground.bin`, `height.bin`, `crossing_faces.json`, `places.json` from the bridge; `atlas.json`, `speed_factors.json`, `learned.bin` (cells opened by the game's own planned ways: int32 cell indices) and `picture-v1.png` added beside them by the dashboard or the war room ([docs/ROUTES.md](../docs/ROUTES.md)) |
| `logs\dashboard\` | the dashboard (0.7) | `dashboard-<date>.log`, and `accuracy.jsonl`: one line per lord checked, the game's planned length (`game`) and, for each guess (`shortest`, `forest counted twice`, `fords and bridges counted twice`), our `length`, `gap_pct`, `apart` (mean map units between the two ways) and `ms` |

The campaign id is the game's own id for the campaign, so separate campaigns never mix.

### Added since 0.7

In the records folder, `%LOCALAPPDATA%\BannerlordAgents\`:

| Path | What it holds |
|---|---|
| `data\<campaign id>\saves.jsonl` | a history note per save, found again at its load by name and hour (0.9.1, [docs/MEMORY.md](../docs/MEMORY.md)) |
| `data\<campaign id>\orders\<save>.json` | the orders, wage caps and watches in force at that save, carried on at its load (0.13.5, `CarryOn`, [docs/TOOLS.md](../docs/TOOLS.md)). Since Dec 30 an order also has `starts` (which of its options my starting values put in), its run `limit` (the hours running in which its limit for pulling back was met), and the file `sieges_told` (my lieutenant knows of its sieges from before that limit, or there are none). It also has `hosts`, what each realm's agent knows of the enemy hosts from before (`HostBook`), by realm id: `next` (the next host's number), `last` (the look of the last hour) and `notes` (one every six hours, for two days and a little more); a look has `hours`, `sight` (the places of others the realm could look over then) and `hosts`, each with its `id`, `place`, `count` (lords), `men`, `strength` and `lords` (party ids). And `sightings`, by realm id: the enemies out of its sight who were seen in the last day (`SightBook`), each with where, when, how strong, what he did and, for an army, `with` (its lords' party ids) Since 0.45.0 `battle_words`: what each realm's agent has told its army's commander for battles against me, by realm id, a list each: `for`, `kind` ("realm", "lord" or "place"), `name`, `x`, `y` (a place's), `say`, `losses_men`, `losses_percent`, `at_all_costs`, `until` (the hour at which its time is up), and when it was given: `hours`, `load`, `campaign`, `poke`. What a word doesn't have is left out, and so is the field when there is none. |
| `data\<campaign id>\pokes_<realm id>.number` | the realm's newest poke number, so numbers carry on across loads |
| `data\<campaign id>\wake_<realm id>.jsonl` | every line of news with how the wake rule sorted it, and each wake (0.15, [docs/WARROOM.md](../docs/WARROOM.md)) |
| `data\<campaign id>\takings.jsonl` | each won battle's loot and prisoners by lord (0.9.4) |
| `data\<campaign id>\in_person.jsonl` | the human player's battles, side by side (0.17.3) |
| `data\<campaign id>\battle_reports.jsonl` | what the realms' agents are told of the battles their commander led against me ([docs/BATTLE-AGENT.md](../docs/BATTLE-AGENT.md)). Only ever added to; a line's `type` is `battle` (the report without the commander's words; `hours`, `load` and `wall` say when the battle opened), `words` (`why`, `next`, and when they came), `told` (`part`: battle, words, both or rests, and the message, `poke`, that held it) or `rests` (the line for the agent of another `realm` whose lords retreated in that army). Shapes: [contract](../ontology/contracts/battle-report.md), section 4 |
| `battle\<battle>\report.json` | the commander's words for its realm's agent, from its look back: `battle`, `why`, `next`, `at`. Written by the battle room, read by the module at the realm's hours |
| `data\<campaign id>\battle-<yyyyMMdd-HHmmss>.jsonl` | one battle I fought in a scene, frame by frame: formations, my orders, the game's battle AI, sight (0.34.0, off unless `battle_record = on`; [Battle recording](#battle-recording-034), [docs/BATTLE-DISCOVERY.md](../docs/BATTLE-DISCOVERY.md)) |
| `data\<campaign id>\episodes.jsonl`, `toolbook.jsonl` | the training record and every tool run with its outcome (0.13, [docs/LOGGING.md](../docs/LOGGING.md#the-training-record-since-013)) |
| `data\<campaign id>\diplomacy.jsonl`, `allies.jsonl` | diplomatic acts, votes, offers, letters and joint plans (0.13, [docs/DIPLOMACY.md](../docs/DIPLOMACY.md)) |
| `data\<campaign id>\lieutenant\` | the lieutenant's whole chat (`chat.jsonl`) and its Party AI Controls orders (`party_ai.jsonl`) (0.10, 0.11.1, [docs/LIEUTENANT.md](../docs/LIEUTENANT.md)) |
| `data\<campaign id>\intervention-at-next-load.txt` | a fix read once at a load, then renamed `intervention.done-<time>.txt` (0.17.4) |
| `map\<checksum>\navmesh.bin` | the walking mesh copied out of the engine, for the copy of its way-finder (0.21, [docs/ROUTES.md](../docs/ROUTES.md)) |
| `dashboard\slim\` | the dashboard's light copies of a run's hours (dashboard 0.10, [docs/DASHBOARD.md](../docs/DASHBOARD.md)) |
| `runs\<run>\` | each test run: `run.json`, `setup.json`, `days.jsonl`, `events.jsonl`, and at its end `bundle.zip` with `bundle-manifest.json` (0.11, [docs/RUNS.md](../docs/RUNS.md)); beside them `current.txt` (the open run), `arms.log` and `overnight.log` |
| `archive\<run> <test>\` | everything of each run, by game session and by agent: calls, questions, conversations, memory, instructions, records, game logs (Runs 0.14, `Runs.exe archive`, [docs/RUNS.md](../docs/RUNS.md)) |
| `autopilot\` | the autopilot's command box (`in\`, `out\`, `status.json`, `events.jsonl`, `on.json`, `answers.txt`, `stop.txt`) and the war rooms' `busy\` and `due\` marks (0.23, 0.26, [docs/AUTOPILOT.md](../docs/AUTOPILOT.md)) |
| `crashes\<time>-<pid>\` | the files `autopilot.ps1` gathers after a crash or freeze (0.23) |
| `perf\snapshots\<campaign>-<load>\` | hourly copies of the world saved for the helper's speed test (0.12.0, [docs/LOGGING.md](../docs/LOGGING.md#the-helper-on-time-since-0120)) |
| `tooling.txt` | which set of tools is in the game, frozen or fixed, and since when (Dec 7, `scripts\tooling.ps1`) |

In each agent's folder (outside this repository; [docs/WARROOM.md](../docs/WARROOM.md)):

| Path | What it holds |
|---|---|
| `agent.txt`, `warroom.txt` | the agent's realm, kind, mode and lords for the game; its war room's settings (0.9) |
| `warroom\book\` | the question book the war room answers from: `poke-N.json` per wake, `now.json` and its stamp `now.txt` from the newest hour (0.14, 0.18.1) |
| `warroom\files\` | the realm's files, built before each call (war room 0.20, [docs/FILES.md](../docs/FILES.md)) |
| `warroom\library\`, `warroom\tools\` | the realm's own kept tools, and every tool's whole definition (0.13) |
| `warroom\clock.txt`, `spare.txt`, `run-finished.json` | the newest hour copied; the hour my own battle began (the clock stands still, so a handover can be written); a finished run's mark, after which the war room makes no new call (0.15, 0.15.1, 0.25.0) |
| `warroom\orders\book-request-*.json`, `toolcheck-request-*.json` | the war room asking the game for a fresh book, or for a tool's try (0.18.1, 0.13) |
| `warroom\chat.json`, `warroom\orders\chat-N.json` | the lieutenant's channel: my words out, its answers in (0.10) |
| `memory\<campaign id>\conversation.json`, `checkpoints.jsonl` | the realm's one conversation, and a checkpoint after each answer for reloads (war room 0.18, 0.18.7) |
| `memory\<campaign id>\transcripts\`, `past\`, `handover-*.md` | the war room's copy of each Claude Code transcript, the ended conversations word for word, and the handovers (war room 0.18.9, 0.18.10) |

## Battle recording (0.34)

One battle I fight in a scene, written by the read-only battle recorder (`BattleRecorder` on the game's thread, `BattleLog` on the helper) only while `settings.txt` has `battle_record = on`, into `data\<campaign id>\battle-<yyyyMMdd-HHmmss>.jsonl`. JSON Lines, snake_case, empty fields left out (up to version 3 a missing number is 0, a missing flag false; the fields new in version 4 are always written, also when they are 0, and a number that couldn't be had is -1). Every line has `k`: `header` first, then `frame` and `event` lines in the order they happened, (0.34.1) one `ground` line among them once the ground's survey is whole, `end` last. Positions are the battle scene's metres (x east, y north); times `t` are seconds of battle time (`Mission.CurrentTime`). A formation's id is `t<team>f<slot>` (slot: the game's FormationClass index, 0-7 the eight regular slots, 8 General, 9 Bodyguard). `scripts/battle-replay.py` turns a file into a replay page and pictures.

**header**

| Field | Meaning |
|---|---|
| `version` | 1 (0.34.0: the ground's heights in `ground` here); 2 (0.34.1: no ground here; the whole survey is the `ground` line); 3 (a formation's row names who struck its men down, `by`); 4 (a frame has the men still to come, `to_come`, and brings the counts of what the men have, `count`; the `ground` line keeps the woods and the walking ground from the map's own files) |
| `wall`, `hours`, `date`, `load`, `run` | when (the computer's clock; the campaign's hour and date), the save's history label, the test run if one is open |
| `kind`, `place`, `scene`, `generated`, `siege` | field, storm, sally, siege outside, raid or hideout; the holding fought over; the scene's name; `generated`: ground made from the campaign map (`scn_generated...`); a siege battle |
| `hz` | frames a second (`battle_record_hz`) |
| `teams` | each team: `team` (its index), `side` (attacker, defender), `role` (player: my own team; ally: the separate allied team, run by the game's AI; enemy), `realm`, `general` and his `tactics` skill, `men` at the start, `ai` (the team AI's class, TeamAIGeneral in field battles), `tactic_options` (the tactics it may choose from) |
| `boundary`, `boundary_name` | the battle's edge as x, y pairs |
| `ground` | version 1 only: terrain heights on a coarse grid over the edge: `x0`, `y0`, `step`, `nx`, `ny`, `heights` (row by row, y outer) |

**ground** (0.34.1)

The survey of the battle's ground (off with `battle_ground = off`, 0.34.2), taken a little each frame from the battle's start (at most 0.3 ms of the game's thread a frame, apart from the recorder's own budget) and written once whole, usually during deployment; since version 4 in a battle for a castle only when the placing is over, because until then ladders, towers and engines are still chosen. A grid over the edge, about 150 points along its longer side and never closer than 4 m; each list has one value a point, row by row (y outer).

| Field | Meaning |
|---|---|
| `x0`, `y0`, `step`, `nx`, `ny`, `points` | the grid |
| `heights` | the terrain's height (m) |
| `surface` | how far anything standing on the ground rises above it (m): walls, buildings, rocks, trees' trunks (`Scene.GetHeightAtPoint`); 0 for none |
| `walk` | one character a point: `1` soldiers can walk there, `0` not (cliffs, deep water, walls' sides, rocks). Since version 4 a point is `1` when they can walk at the ground itself, whatever stands above it (a gate passage, a roof, a tree), or on top of what stands there; before, only the top was looked at, so gate passages and ground under roofs read `0` |
| `water` | the water's depth (m), 0 for none; left out when there is no water at all |
| `materials`, `material` | 0.34.1 only: the ground's physics materials by name, and one index into them a point, read from the terrain's own node grid. Since 0.34.2 left out: those calls are the editor's and aborted the game in a siege. |
| `material_check` | 0.34.1: how the material grid was checked; since 0.34.2 a note that the material is not read |
| `places` | the places the map's maker marked for the game's AI: `what` position (`kind` Regional, HighGround, ChokePoint, Cliff, SpecialMissionPosition; `region` it belongs to; `x`, `y`, `dx`, `dy` facing, `width`, `slope`, `insurmountable`) or region (`kind` Forest, DifficultTerrain, Opening; `x`, `y`, `radius`) |
| `objects` | the castle's and the siege's objects as they stood: `id`, `kind` (gate, wall, ram, tower, ladder, and the catapults and ballistas by class), `side`, `x`, `y`, `z`, `state` (the game's own: a gate Open or Closed, a ram's or tower's or ladder's stage, a wall whole or breached; destroyed), `hp`, `max_hp`, `destroyed`. Since version 4 each section of a wall stands there once, only ladders, towers, rams and engines that take part (when a garrison comes out or a relief strikes the camp: all that stand there, a catapult or ballista then in the state `unmanned`, since the game lets nobody work it), and outside a battle for a castle a wall or gate has the kind `obstacle` and no side: scenery, a thing in the way. Left out when the battle closed while the men were still being placed |
| `t`, `ms`, `frames` | the battle time it was whole, its cost on the game's thread in all (ms), and over how many frames |
| `source`, `fault` | (version 4) which of the two the walking ground is from: `files`, the map's own (`walk_runs`), or `survey`, this one (`walk`). `fault`: why the files, or a part of them, were not used; left out when all of them were |
| `walk_x0`, `walk_y0`, `walk_step`, `walk_nx`, `walk_ny`, `walk_runs` | (version 4) the walking ground from the files on a grid of 1 m, row by row (y outer): 0 nobody can stand there, 1 on the ground, 2 on a wall (more than 2 m above the ground), 3 on both; 2 and 3 only in a battle for a castle. Packed: each run of equal points as the value's letter (a = 0, b = 1, c = 2, d = 3) and its length, `a120b45` |
| `woods` | (version 4) `listed`: the map lists its trees one by one; `painted`: it paints them in as areas, whose outline is known and their number only roughly (listed trees may stand besides); `none known`: which isn't the same as no trees |
| `trees` | (version 4) x, y pairs of the listed trees within the field's edge, flattened, one decimal; empty when none stands there, left out when the map lists none |
| `wood_step`, `wood_nx`, `wood_ny`, `wood_runs` | (version 4) how thickly painted trees stand, on a grid from `walk_x0`, `walk_y0`, packed the same way: letters a to p for 0 to 15 (the paint's strength, 0 to 255, divided by 17) |

**The map's own files** (version 4). Each battlefield is a folder `SceneObj\<scene>` of a mod, with its heights and paints (`terrain.bin`), walking ground (`navmesh.bin`), plants (`flora.bin`) and a description (`scene.xscene`). `src/Common/BattleMapFiles.cs` reads them without the game, on the helper, as the battle starts, beside the survey. They are used only when their heights agree with the game's at 20 points spread over the field (at least 90 of 100 within 0.5 m), asked for on their own at the start; a later battle writes over the files of ground made from the campaign map, and an older form isn't read (`ZGR4`, `ZGR5`). They show the castle as it is before the battle, so the walls of the stage in force are taken (`Mission.SceneLevels`), and the ground that a breach shuts or opens as the game has set it.

**frame**

| Field | Meaning |
|---|---|
| `n`, `t` | frame number, battle time |
| `teams` | each team's `tactic` (the team AI's current tactic class), (0.34.1) `stage` (the tactic's own stage where the game keeps one: a siege's DefendCastle ProperDefense, DesperateDefense, RetreatToKeep, SallyOut; BreachWalls AssaultUnderRangedCover, TotalAttack, Retreating) and `men` |
| `f` | each formation with men: `id`, `team`, `slot`, `class`, `men`; `x`, `y` (average position), `dx`, `dy` (the facing it holds), `w`, `d` (width, depth); its orders: `move` (Move, Charge, ChargeToTarget, Stop, Advance, FallBack, Retreat, Follow, FollowEntity, AttackEntity), `tx`, `ty` (where a Move points), `target` (the formation it targets), `arrangement` (Line, ShieldWall, Loose, Circle, Square, Skein, Column, Scatter), `facing` (LookAtEnemy, LookAtDirection), `firing` (FireAtWill, HoldYourFire), `form` (Deep, Wide, Wider, Custom); `ai` (its orders come from the game's AI); `behavior` and `behavior_weight` (the formation AI's active behaviour and the weight its tactic gave it), `weights` (every behaviour the tactic switched on, with its weight); `morale` (its men's average, 0-100), `routing` (men running away), `killed`, `wounded`, `fled` (since the frame before), `captain`; (version 3) `by`: its killed and knocked out since the frame before by striker, as striker name to number of men, adding up to `killed` and `wounded` (left out when there are none; those who fled have no striker). A formation emptied since the frame before appears with `slot` -1 and only its losses; men in no formation are under `t<team>fx`. |
| `a` | a thin sample of soldiers, flattened as x, y, team (every one when 300 or fewer, else an even share) |
| `sight` | each team's `seen` and `hidden` enemy formation ids by the recorder's stand-in (within 40 m, or a ray from its nearest formation at eye height to the enemy's centre meets nothing first; at most 48 rays a frame, pairs past that in neither list) |
| `to_come` | (version 4) by side, `attacker` and `defender`, the men not on the field yet whom the game would still send in, by the game's own number; -1 where it can't be had (a keep's hall, a hideout). An ally's men stand in it together with mine. |
| `count` | (version 4) the count that ended since the frame before, below; left out when none did |
| `ms`, `rays` | the recorder's own time on the game's thread for this frame, and the rays it cast |

Striker names in `by` (version 3):

| Name | Who |
|---|---|
| `t1f0`, `t1fx` | the men of that formation, or of that team in no formation (an archer who fell before his arrow landed is in none). A horse's charge counts for its rider. A side's own men appear like any other. |
| `me` | the player's own soldier, as the game's kill count has it; a shot of mine that lands after I fall is still mine |
| `engines:attacker`, `engines:defender` | that side's catapults and ballistas, their fire and blasts, by the game's own mark on the hit; also an engine I work myself. Stones dropped by hand count for the man's formation. The men lost with a siege tower an engine destroys count for the shooter's formation, since the game doesn't mark them. |
| `unknown` | the game named nobody, or the fallen man himself (a fall, drowning), or a horse with no rider left |

Men lost after the last frame and before the battle closes come in one last frame (version 3) that holds only their rows, as an emptied formation's: `teams` is empty, and there are no men or positions. `t` is when the last of them fell. Since version 4 that frame also brings the `count` that was still running as the battle closed or had not been written yet, and is written for such a count alone too, `f` then empty. Its `to_come` is -1 on both sides, since the game is asked nothing any more. The replay passes over such a frame: the field stays as the frame before shows it.

**What the men have** (`count`, version 4)

Every 5 seconds of battle time from when both armies stand on the field, also while I still place my men, the recorder goes once through all men, at most 0.3 ms in a game frame and never in one that writes a frame of the recording. A man counts for the formation he is in when his turn comes; whoever falls, flees or arrives meanwhile may be missing.

| Field | Meaning |
|---|---|
| `from`, `to` | battle time at which the count began and ended |
| `known` | false: it wasn't finished when the next was due or the battle ended, or no man could be asked, and was dropped whole; there is no `f` then, and its numbers are not known |
| `f` | a row for each formation that had at least one man counted, the generals' and guards' too, by its id |

| In a row | Meaning |
|---|---|
| `arrows`, `archers`, `dry` | arrows and bolts left, added up (the one on the string or in the crossbow too); men with a bow or crossbow; those of them with nothing left to shoot |
| `shields`, `spears`, `mounted` | men with a shield; with a pole weapon, also one that can be thrown; on any beast |
| `javelins`, `throwers` | thrown weapons left, added up (javelins, axes, knives); men who have at least one |
| `steps` | men on each of the game's eight steps of training (`GetBattleTier`), step 0 first; lords and companions stand on step 7 |

What a weapon is goes by the game's own sorting of it (`ItemObject.ItemType`).

`battle-replay.py` shows each side's losses by striker, up to the moment shown and for the whole battle, or says that a recording doesn't name strikers (versions 1 and 2). With `--every N`, a kept frame carries the losses of the frames left out before it, in the page and in the `--trim-out` file. It also shows, for the moment shown, each side's men still to come and the latest count with its time, or says that a recording doesn't count them (versions 1 to 3); a kept frame without a count of its own brings along the latest one of the frames left out before it. The ground is drawn from the map's files where the recording holds them (listed trees as dots, painted woods as areas, walls men can stand on), else from the survey, and the page says "woods not known" where they aren't. A crash can cut a recording off in the middle of its last line: that line is left out, the page and the output say so, and a `--trim-out` copy keeps it in mind as `last_line_cut` in its header. A line that can't be read anywhere else is an error.

**event**

| Field | Meaning |
|---|---|
| `t`, `n` | battle time, and the frame it came after |
| `what` | `order`, `tactic`, `behavior`, `contact`, `rout`, `deployment_end`; (0.34.1) `stage`, `retreat`, `object`, `result` |
| `team`, `formations` | whose, and which formation ids |
| `order`, `path`, `x`, `y`, `x2`, `y2`, `dx`, `dy`, `width`, `count`, `target` | an order (the game's OrderType) as the game announced it (`Team.OnOrderIssued`, after the formations hold it): `path` player (my order controller, with me as its owner), master (the game's own controller: the AI's unit transfers and splits); a place (one or two points), a facing, a width, a number of men, or the formation, soldier or object it aims at. A drag order comes as one Move, LookAtDirection and FormCustom per formation, then the MoveToLineSegment for all. |
| `from`, `to`, `text`, `weights` | a tactic or behaviour change: the old and new class names; for a tactic the team's own power ratios then, for a behaviour `ai` or `player` (who gives the formation its orders) and the tactic's weights |
| `x`, `y` | `contact`: where two enemy formations met (centres within their half-depths and 15 m) |
| `count`, `text` | `rout`: men running when a quarter of a formation runs; (0.34.1) `retreat` instead when they run on an order (a Retreat order, or the retreat behaviour of a tactic's run for the border); the text gives the share and the morale |
| `target`, `from`, `to`, `x`, `y`, `text` | (0.34.1) `object`: a gate's, wall's or siege engine's change of state, its destruction, or a tenth of its hit points lost (`target` its id in the ground's `objects`; since version 4 a wall section's always under the section's one id) |
| `from`, `to`, `text` | (0.34.1) `stage`: a tactic's stage changed (`text` the tactic) |
| `text` | (0.34.1) `result`: the battle's result as the game announced it (`OnMissionResultReady`); up to version 3 the recorder was never told, so no such line is there |

**end**

| Field | Meaning |
|---|---|
| `t`, `result`, `wall` | battle time at the end; player won, player lost, enemy retreated (since 0.34.1 as the game announced it), or how the recording ended |
| `frames`, `events`, `orders`, `tactic_changes`, `behavior_changes`, `rays` | totals |
| `frame_ms_median`, `frame_ms_p95`, `frame_ms_max`, `tick_ms_max`, `over_budget` | the recorder's time on the game's thread: per frame written, and the worst game frame between; frames over budget (2 ms a frame written, 0.5 ms between; each also raises the `battle_recorder_slow` alarm) |

## Poke

```json
{"type":"poke","faction":"mistymountainorcs","faction_name":"Misty Mountain Orcs","hours":1001.0,"date":"...",
 "triggers":[{"hours":1001.0,"kind":"enemy_in_view","text":"Enemy army in view: ...","party":"..."}],
 "view":{...},"report":"REPORT FOR MISTY MOUNTAIN ORCS\n..."}
```

A realm is poked at most once per in-game hour. Everything that happened in that hour is merged into one poke.

Since 0.14 (docs/PLAN-news.md) the poke of an agent whose news mode is shadow or theatre also has `news` (the news report), `news_mode` and `theatre` (as `poke.json`'s `news`), and in theatre mode `sent: "news"`, when the news report is what the agent read; `report` stays the whole report either way, and the view has `clock_items` (each siege's and battle's place and the hour it is decided).

Poke numbers carry on across loads: the first poke of a session takes the number after the highest one in the channel's `pokes.log` and in the campaign's poke file, so a number never means two different pokes. A trigger that came from a notice carries `notice`, the notice's own `id`.

Trigger kinds:

| Group | Kinds |
|---|---|
| Seen | `first_look`, `enemy_in_view` (an army, or a lord close to the realm: within `sighting_distance` of one of its holdings, heading for, besieging or raiding one, or chasing one of its parties; on first coming close, or again after 12 hours without), `quiet_day` |
| Notices | `war`, `peace`, `alliance`, `alliance_ended`, `call_to_war`, `call_to_war_ended`, `besieged`, `siege_started`, `siege_ended` (lifted; 0.5), `raided`, `looted`, `holding_changed`, `army_dispersed`, `party_destroyed`, `battle`, `captured`, `lord_killed` (0.5), `proposal`, `decided`, `peace_offer`, `tool`, `order_arrived`, `order_ended` |

Since 0.3.1 (after the first session's 125 pokes, [docs/reports/2026-10-08-pokes.md](../docs/reports/2026-10-08-pokes.md)), some notices are **kept quiet**: written to `notices.jsonl` and the trace with `quiet` set, but never a trigger, never in the report's news, and (since 0.5) never in the chronicle.

| `quiet` | What |
|---|---|
| `bandits`, `a caravan`, `villagers`, `no lord on one side` | a battle away from any town, castle or village without lords on both sides. A battle still pokes when it is an assault, a sally or a raid, or has lords on both sides. |
| `raid already announced` | the same raider on the same village within 24 hours (the game says "being raided" twice per raid) |
| `the capture says it` | a lord's party wiped out as its lord was taken prisoner; the `captured` notice says it |

Enemy lords further off are still listed in the report; the trace logs each one the old rule would have poked for as a `sighting` event, `far off`.

## View

| Field | Meaning |
|---|---|
| `faction`, `faction_name`, `ruler`, `hours`, `date`, `night` | who and when |
| `at_war`, `allies` | realm names |
| `forces` | the realm's own lords' parties and armies, as *view parties* (members of an army are folded into its leader) |
| `captives` | the watched realm's lords held prisoner (0.6): `hero`, `name`, `holding` with `holding_name`, `holding_kind`, `holding_faction` (where they are held), or `party_lord`, `party_name`, `party_faction` (the party holding them, when not in a holding), and `since` (in-game hour) |
| `sum` | the watched realm in a few numbers (0.6): `lords`, `men` and `strength` (an army counted with its leader), `armies`, `army_lords` (parties in them), `ordered` (holding the agent's orders), `forts`, `garrison_men`, `militia`, `besieged`, `villages`, `looted`, `raided`, `captives` |
| `holdings` | the realm's own settlements, as *view holdings*, each with the nearest enemy in view |
| `seen` | lords and enemies in view: enemy armies, enemy lords, bandits, then allies and neutrals, each nearest to the realm's holdings first; at most 40, but every enemy army (0.6.3; `seen_not_listed` counts the rest) |
| `others_in_view` | caravans, villagers and other small neutral parties in view (counted, not listed) |
| `last_seen` | parties seen earlier and now out of sight, up to 72 hours back; at most 25, cut in the same order as `seen` (bandits and neutrals first), never an enemy army (0.7) |
| `trails` | each enemy army's trail (0.6.4), as the realm saw it: `id`, `lord`, `name`, `faction_name`, `army_men`, `army_parties`, `strength`, `in_view`, `last_seen_hours`, and `points` oldest first, each with `hours`, `x`, `y`, `near`, `near_distance`, `nearest_holding`, `holding_distance`, `doing`, and `after_gap` (hours out of sight just before it). A point is added when the army's course changes, after 10 map units, every 6 hours, or when it comes back into sight; points older than 48 hours go, 12 at most; only trails of 2 points or more are listed |
| `hosts` | (Dec 30) the enemy hosts named, the strongest first, then one line that counts the rest: `text` (the report's line), `x`, `y` |
| `frontier` | enemy castles and towns within 60 map units of the realm's holdings; the garrison is known only when in sight (`garrison` is -1 otherwise) |
| `news` | notices from the last two days, as text |

A **view party** has `id`, `name`, `faction`, `faction_name`, `relation` (own, enemy, ally, neutral), `kind` (lord, bandit, ...), `men`, `army_men` and `army_parties` (when it leads an army), `strength` (the game's own estimate), `x`, `y`, `near` and `near_distance` (the nearest settlement), `nearest_holding` and `holding_distance` (the realm's nearest holding), `doing`, `seen_by`, `seen_hours`, `toward` (0.7: the holding its `doing` names, when it names one), and (0.7.1) `near_road` and `holding_road` (the two distances by road, as the game reckons a march; NaN when not known) and `entrance` (the holding whose gate the game counts its road distances from). The nearest holding is the nearest by road where known. A trail point has `near_road` and `holding_road` too, and a view holding `threat_road`.

## Frame (0.7)

One in-game hour for the dashboard ([docs/DASHBOARD.md](../docs/DASHBOARD.md)): written by the bridge's worker (`LiveMap`), gzipped JSON, snake_case. Empty, zero and false fields are left out, so a reader must take a missing field as 0 or false.

| Field | Meaning |
|---|---|
| `v`, `campaign`, `load_id`, `hours`, `date`, `night`, `player`, `player_party`, `watched`, `map` | which frame, and the walking map it stands on |
| `factions` | every faction seen: `id`, `name`, `color` (#rrggbb), `kingdom`, `at_war` and `allies` (kingdom ids), `ruler`, (0.7.4) `lords` (its living lords, as its encyclopedia page counts them) |
| `settlements` | every holding as the hourly copy has it (the settlement row: `garrison`, `militia`, `besieged_by`, `besieger`, `village_state`, (0.7.5) `hit_points` (a village's health, 0 to 1: a raid loots it at 0), `garrison_strength`, `militia_strength`, `wall_level`: since 0.7.4 for every castle and town, before only the watched realm's and its allies'; the agent's view still shows another's only where its eyes reach) |
| `parties` | every party as the hourly copy has it (the party row), with (0.7) `tx`, `ty` (where it walks to), `final_speed` (lords: speed with ground and night), `route` (lords and caravans on the march: the corners still ahead of the game's planned way, x, y pairs, at most 48; since 0.7.3 128, and for lords always, not only with the dashboard on), `straight` (walking straight there, no planned way), (0.7.1) `entrance` (the holding whose gate the game counts its road distances from), and (0.7.3, lords not in another's army) `speed_base`, `speed_factors` (the game's cached base speed sum: base number and sum of factors), `terrain` (TerrainType under it), `culture`, `scout_perks`, `foot_share`, `snowing`, and (0.7.4, lords) `morale` (-1 for other parties), `tactics` (its leader's Tactics skill), and (0.19, lords) `disorganized_until` (the hour its slowdown after a battle ends, NaN when not slowed), `last_battle_end` and `last_retreated` (its last battle since the load and whether its side retreated), `aggressiveness` (the game's own, -1 for other parties); a settlement row has its gate, `gx`, `gy` |
| `speed_model`, `culture_speeds`, `culture_names` | (0.7.3) the marching rules in force |
| `sieges` | (0.7.3) every siege: `settlement`, `besieger`, `besieger_faction`, `strategy`, `start_hours`, `prep`, `prep_rate`, `engines` (`type`, `progress`, `hitpoints`, `reserve`), `rates` (engine type: progress an hour), `wall_level`, `walls_down`, `wall_share`, `advantage`, `built`, `max_progress`, `defenders`, `attackers`, `garrison_power`, (0.7.4) `attacker_men`, `defender_men` (healthy men of the parties the storm test counts), `attacker_morale` (weighted by men), `player_inside`, `food`, `food_change`, `food_cap`, `garrison_regulars`, `garrison_wounded`, `starving`, `cohesion`, `cohesion_per_day`, `storming` |
| `battles` | (0.7.3) every battle with a lord or a holding in it: `key`, `kind` (siege, sally, siege_outside, raid, field), `settlement`, `town`, `x`, `y`, `start_hours`, `settlement_advantage`, `retreating`, `attackers` and `defenders` (`leader`, `faction`, `settlement_led`, `healthy`, `wounded`, `casualties`, `start_healthy`, `power`, `advantage`, `morale`, `parties`) |
| `realms` | by realm id, each followed realm (the agent's, and the player's from the game's own sight flags): `name`, `agent`, `player`, `view` (the very view its report was written from this hour), `in_sight` (party ids), `cut` (enemies and lords in sight that the report's list left out), `counted_only` (small parties in sight the report only counts), `remembered` (view parties remembered but left out of SEEN EARLIER), `orders` (the agent's realm: party id to its order in force, as the report words it) |

A **view holding** has `id`, `name`, `kind` (town, castle, village), `faction`, `faction_name`, `garrison`, `militia`, `x`, `y`, `status` (under siege by ..., being raided, looted), and `threat`, `threat_men`, `threat_distance`. The realm's own castles and towns also have (0.6.3) `wall_level`, `defence` (garrison, militia and the lords inside, the realm's and its allies'), `lords_inside` (that part of it) and `holds_up_to` (the besiegers' strength it holds against: defence times what the walls are worth, `World.WallFactor`).

## Decision (the player's)

```json
{"type":"decision","kind":"go_to","text":"You set out for Fornost (castle, yours).","hours":...,"date":"...","wall":"...",
 "faction":"...","you":{...},"target":{...},"seen_by_you":[...],"realm":{"forces":[...],"holdings":[...]},"recent_pokes":[...]}
```

| Field | Meaning |
|---|---|
| `kind` | `go_to`, `go_to_point`, `chase`, `follow`, `patrol`, `march_to_besiege`, `march_to_raid`, `march_to_defend`, `assault`, `attack`, `besiege`, `raid`, `form_army`, `join_army`, `proposal`, `vassal_order`, `vassal_release` |
| `you` | the player's party: `id`, `name`, `men`, `army_men`, `strength`, `x`, `y` |
| `target` | `kind` (settlement, party, point), `id`, `name`, `faction`, `men`, `x`, `y` |
| `seen_by_you` | everything the game showed the player at that moment, nearest first, up to 60. Each entry has `id`, `name`, `faction`, `kind`, `doing`, `men`, `army_men`, `strength`, `x`, `y`, `distance` and `hostile`. |
| `realm` | the player's realm at the last in-game hour: its lords (`forces`) and its castles and towns (`holdings`) |
| `recent_pokes` | the triggers of the player's own pokes in the last 24 in-game hours |

A movement counts as a decision once it has held for a quarter of an in-game hour. Quick corrections are merged into it; a movement decision also carries `settle_hours` (in-game hours from the first change of course to the decision) and `corrections` (how many quick corrections were merged).

## Event, click, order, notice

| Record | Fields |
|---|---|
| Event | `type`: "event", `kind` (entered, left, attacked, joined_your_army, realm_decided, vassal_order_ended), `text`, `hours`, `date` |
| Click | `type`: "click", `hours`, `wall`, `behavior` (the game's own name), `settlement`, `party`, `x`, `y` |
| Order | `type`: "order", `event` (issued, arrived, reissued, ended), `id` (numbered per session), `source`, `poke`, `hours`, `lord`, `lord_name`, `verb` (the current move), `tool` (for the agent's and the console's orders), `place`, `target`, `reissued`, `text` |
| Notice | `id`, `hours`, `kind` (as the trigger kinds above, plus `released` and `army_formed`, which only go into the chronicle), `text`, `factions` (the realms told), `party`, `place` (the holding it is about), `quiet`, `record_only`; since Dec 30 `news` and `reason`, an order's news of a kind of its own and in one word why (`pulled_back`, `near`), null for all else. Kind `battle_report` is the report of a battle its commander led against me, for that realm alone, with `news` `battle_lost` (it wakes at once) or `battle_words` (the commander's words, which may wait like other news) |

## Agent channel

The channel lives in the folder set by `agent_dir` in `settings.txt`, now `C:\Users\karab\Projects\orc-war-council\warroom` (the war room's; until Oct 8 the agent chat's `...\channel`). It is used when `agent` is `shadow` or `live`. Since 0.9 each agent is a folder listed in `agents` in `settings.txt` (as of Dec 2026 the Orcs', Dol Guldur's, the kingdom's and my lieutenant's), each with its channel in `<folder>\warroom` and its mode in its own `agent.txt`.

| File | Written by | Contents |
|---|---|---|
| `pokes.log` | bridge | one line per poke of the watched realm: `#12 \| Summer 3, 1085, 14:00 \| <first trigger> (and N more)` |
| `poke.txt` | bridge | `POKE #12, <date>`, how to answer, the mode, then the report with the poke's sections (below). It is written before the poke's line appears in `pokes.log`. |
| `report.txt` | bridge | `SITUATION AT <date>` and the mode, then the report without triggers, with the orders in force. Since 0.12.0 a realm agent's is written when its war room asks for a council (`orders\council-request-*.json`, below); the lieutenant's is refreshed every in-game hour. |
| `orders\council-request-<time>.json` | war room | since 0.12.0: a council is sitting and asks for its briefing (`{"asked": <ISO time>}`, moved in whole). The bridge's helper writes `report.txt` then `council.txt` from the newest hour at once and deletes the request; the war room waits up to 20 s for `council.txt` to be newer than it. |
| `council.txt` | bridge | the briefing for a council of war (0.6), written when the war room asks (since 0.12.0; every in-game hour before): `COUNCIL BRIEFING FOR <realm>, <date>`, then YOUR PURSE (the ruler's clan's gold and influence, every other clan's influence), EVERY LORD (men of the size limit, army, strength, food, speed, what it is doing, the order it holds or "free", its clan and the clan's influence), MUSTER AT EACH OF YOUR CASTLES AND TOWNS (running totals within one, two and three days) and YOUR CAPTURED LORDS ([docs/TOOLS.md](../docs/TOOLS.md)). The war room reads it with `report.txt` for a council. |
| `tools.txt` | bridge | the order library the agent reads: every move, tool and army order with what it takes, its settings and ranges, and when it calls back. Written at every campaign load (and by `scripts\setup-agent.ps1`). |
| `lookups\<id>.txt` | bridge | one file per holding of the realm (with the full muster for a castle or town, since 0.6), lord of the realm, captured lord of the realm (0.6) and enemy it knows of, and `captured.txt` (0.6); README.txt says what is in each. Rewritten before each poke. |
| `chronicle.txt`, `chronicle.jsonl` | bridge | the realm's chronicle (0.5): to read, one dated line each, oldest first; and for the war room, `hours`, `date`, `kind`, `text` per line. Rewritten whole at each load, then a line added as each comes ([docs/MEMORY.md](../docs/MEMORY.md)). |
| `poke.json` | bridge | the latest poke for the war room (0.5), written before `poke.txt`: `number`, `hours`, `date`, `campaign`, `realm`, `realm_name`, `load_id` (new at every load), `loaded_at` and `loaded_at_date` (the save's in-game hour), `chronicle_lines`; since 0.14 `news`: `mode` (full, shadow, theatre) and, unless full, `recipe` (theatre, whole, realm), `why`, `kinds`, `book`, `report_chars`, `news_chars`, `full_chars`, `usual_lag`, `late_lag`, `focuses` (`id`, `name`, `trigger`, `decided_at`, `how`, `horizon`), `lords` and `others` (each with its hours), `places`, `names` and `realms` |
| `orders\*.json` | agent (war room) | one answer per file, in the form shown below; a council's answer is `poke-N-council-<time>.json` with `"kind": "council"` (0.6). Each file is read once and moved to `orders\done\`. |
| `receipts.log` | bridge | one line per order (APPLIED, CHECKED in shadow mode, or REFUSED, with the reason and the answer time), and later lines for what became of agent orders (ended, and `tool:` lines for every call-back). Also: RECEIVED, at once, for a file read while the game's clock is stopped (its orders are answered when the clock runs again); SET ASIDE for a file written before the game session began (moved unread to `orders\stale\`); REFUSED for every order in a file answering a poke from before the last load, and (since Dec 23) for every order and diplomatic act that still waited for the game's clock when another game was loaded; UNREADABLE for a file that is not valid JSON after five tries. |

The poke's sections, after WHY YOU ARE ASKED NOW (since 0.4):
- **WHAT CHANGED SINCE YOUR LAST ANSWER (to poke #K):** the reasons of every poke after #K, then "What became of your orders since then" (the receipts written since poke #K was).
- **YOUR ORDERS IN FORCE:** one line per held lord: the order with its ids, what it is doing now, since when, settings that differ from the defaults, and its next order (then).
- **READY-MADE FACTS:** for up to four things the poke is about, the realm's lords soonest to it (strength, rough hours, free or ordered) and enemies near it; for a besieged holding of the realm, the strength inside and when it sallies out (0.6); the muster at the first holding (0.6); then the count of free lords.
- **YOUR REALM IN SUM** (0.6), before YOUR LORDS AND ARMIES: the field forces, the castles and towns, the villages and the lords held prisoner, in three lines; and **YOUR CAPTURED LORDS** (0.6), after YOUR HOLDINGS, grouped by where they are held.
- In YOUR LORDS AND ARMIES, a held lord's line ends with "(your order: <tool>)".
- **RECENT HISTORY, LAST TWO DAYS (from your chronicle)** (since 0.5): the report's last section, the chronicle's last 25 lines within 48 hours, in place of NEWS. The war room adds the rest of the realm's memory before the poke ([docs/MEMORY.md](../docs/MEMORY.md)).

An answer file:

```json
{"poke": 12, "orders": [
  {"lord": "lord_MM1_2", "do": "defend", "at": "castle_MM1", "radius": 25, "why": "..."},
  {"lord": "lord_MM1_5", "do": "gather", "at": "castle_MM1", "lords": ["lord_MM1_6", "lord_MM1_7"], "then": {"do": "relieve", "at": "town_MM2"}},
  {"lord": "lord_MM1_9", "do": "adjust", "settings": {"caution": 0}}],
 "note": "..."}
```

- `lord`, `at` (a holding), `target` (a lord) and `lords` (a list) take the ids shown in [brackets], or names. `target` and `at` stand in for each other where a tool takes only one.
- `do` is any order of the library in `tools.txt` (docs/TOOLS.md), or `free`, `release`, `add`, `disband`, `adjust`; later also `wages` (0.9.4), `gift` (0.18.3), `boost` (0.28.0), `grain` (Dec 30) and, for the lieutenant only, `party_ai` (0.11.1).
- A council's answer may also carry `"council_in"`: in-game hours until the next council (4 to 72); the war room reads it, the bridge ignores it.
- Added later: `tools` (the agent's own tools, 0.13), `diplomacy` and `letters` (0.13, [docs/DIPLOMACY.md](../docs/DIPLOMACY.md)) and `watch` (a continuous agent's watches, 0.18), and `battle_word` (0.45.0: what a realm's agent tells the commander of its army for battles against me, below) for the bridge; `review_in` (0.18) and `pages` (a files agent's own pages, war room 0.20) for the war room.
- `battle_word` is a list of objects: `for` ("realm", a lord of the realm, a castle, town or village, or a spot `pX_Y`), `say` (text; one over 1,000 characters is cut at a space, and the receipt says so), `losses_men`, `losses_percent` (1 to 99), `at_all_costs`, `until` (hours from now), `end`. A second one for the same `for` replaces the first. Each is answered in `receipts.log` as `word N (<whom>): KEPT`, `CHANGED`, `ENDED` or `REFUSED`; one kept or changed also names the lords whose orders lead them at the human player just then. It has a line with `type` "agent_battle_word" in `orders.jsonl`. It is taken as the file is read, also while the game's clock is stopped. Shapes and wording: [battle-word.md](../ontology/contracts/battle-word.md).
- Settings are numbers: in `"settings": {...}`, or as any other number at the order's top level.
- `then` is an order without a lord (it is the same lord's), checked against the game when it starts.
- `"orders": []` is a valid answer: nothing changes.
- A bare list of orders, or a single order object, is accepted too.
- Each order is read by itself, and so is each letter, act, tool and watch (Dec 26). One that can't be read, such as a list where one word belongs, is REFUSED in `receipts.log` with the reason, and the rest is carried out. A `then` that can't be read is left out with what follows it and told as `then order 1`; the order before it goes on. A number may stand in quotes; `true`, `false` and `"3,000"` are no numbers and refuse the order. What counts as broken is in [ontology/contracts/broken-answers.md](../ontology/contracts/broken-answers.md).
- If handling an answer breaks off all the same, its orders are refused (BROKE OFF), the file goes to `orders\done\`, and the next answers are read. A file another program holds is read once it is let go, and never twice.

Every receipt is also kept in the campaign's `orders.jsonl` as a record with `type` "agent_receipt". It has `poke`, `file`, `index`, `lord`, `do`, `target`, `why`, `status`, `reason`, `hours`, `answer_seconds`, `answer_game_hours`, `waited_seconds` (when the order waited at least 2 s for the game's clock) and `mode`.

The orders folder is watched by Windows, so a new answer file is read within about half a second; a slow check every 10 seconds is the safety net. `poke.txt`, `report.txt` and the reports are written beside the old file and swapped in whole, so a reader never sees half a file (a swap the virus scanner refuses twice is written in place, since 0.12.0 without waiting). Look-up files are written in place, and only when their text changed (0.12.0). A poke whose picture the game has moved on from by two in-game hours or more says so in its head ("This picture is N in-game hours old ..."). Orders the player gives through `agents.vassal` become decision records of kind `vassal_order`, with `lord` and `verb` fields.

## The enemy's commander in a battle

The files between the game and the battle room (`battle\<battle>\wake-N.json`, `answer-N.json` and the others) are described in [battle-talk.md](../ontology/contracts/battle-talk.md). Since 0.45.0 the realm's agent speaks to the commander through them ([battle-word.md](../ontology/contracts/battle-word.md)):

- `wake-N.json` can have, beside `why`: `word`, the word of the realm's agent for this battle in finished lines (in the first wake, and again only when it changed), and `word_passed`, one line in every wake after the one in which its losses were reached.
- Its `about` has `realm_agent` (true: the realm of the lord who leads has an agent that is switched on), `plan_folder` (that agent's memory folder of this campaign, in which the battle room reads the plan; `plan_file` is no longer written), `leader` and `leader_id`, `place_id`, and `names` (id to name, for what the realm's agent writes by its id).
- An answer can have `against_word`: why the commander goes against the word.

## The detailed logs (version 0.3)

One folder per game launch, `logs\sessions\<yyyyMMdd-HHmmss>\`. What each file is for, in plain words, is in [docs/LOGGING.md](../docs/LOGGING.md).

**`trace.jsonl`**: one record per line, `{"t": local time with offset, "h": in-game hours, "k": kind, "w": what, "d": {details}}`. Kinds:

| Kind | `w` and `d` |
|---|---|
| `session` | loaded, modules, watchdog started, campaign started, campaign ended, end |
| `self_check` | "N of M" with every check and its problem; the helper's half |
| `state`, `speed`, `focus` | the game's screen (campaign map, in a menu, battle or scene, loading, ...), its speed (stopped, play, fast), the game window in front or in the background |
| `command` | a console command typed, with the first line of its answer |
| `hour`, `vision`, `snapshot` | each hourly copy: counts, the worker's delay after the hour, the parts' times; the realm's sight; impossible values |
| `sight_check` | our sight rule against the game's for the player's party, with every disagreement's numbers |
| `fog` | a leak found in a report |
| `notice`, `poke` | every notice with its `id` (and `quiet` when kept from the agent); every poke with its triggers, the notices it carried, its size by section, and its delay |
| `sighting` | an enemy lord newly seen far off, not poked for (`far off`: distance, nearest holding, what the lord was doing); a lord seen with a new party |
| `answer` | each answer file (written, read, seconds after its poke, newer pokes already out, duplicate), each receipt, files set aside or unreadable, ids never shown |
| `order` | issued (with the words, and the lord's state before and after), checked (shadow), hour, arrived, moved (a tool's new move, and whether the game took it), reissued (with who turned the lord away), replaced, ended, after release, refused at the door, lord lookup |
| `tool` | library written (with any problems the checker found), started (tool, lord, places, lords, settings, next order), step (from, to, the rule that fired, the move), no target, sheltered and resumed (the safety rule), adjusted, then, replaced, ended (why, steps, hours), cleared |
| `army` | formed (leader, place, lords called, lords sent to join (0.6), influence cost now and the far lords' cost now, the clan's influence before, army type); joined (0.6: the lord, the leader, the cost, the influence before) |
| `recruitment` | day (0.6): the summary, how many lords sat where they could recruit, the hours counted |
| `chronicle` | game history read (entries scanned, lines about the realm, unread, ms; at load), loaded (lines, those of other histories, seeded from the game; since Dec 28 `lines_read`, `places` (how the sessions' places were had), `bytes_searched`, `pieces`, `longest_piece_ms`, `meanwhile`, `wall_ms`), places don't fit |
| `lord` | a change in what a lord of the watched realm (or a lord we hold) is doing |
| `ai` | the game's AI weighing its options: kept plan (the best other option), changed plan or called an army (the options and their scores, the bar) |
| `witness` | the movement watcher: who changed the plan of a lord holding our order, with the call trail |
| `save`, `load`, `sweep` | each save's hand-back; the switch sweep at load and the check of earlier hand-backs; the daily sweep |
| `recorder`, `decision`, `pac` | the recorder paused or resumed; each decision recorded; changes in Party AI Controls' list |
| `freeze`, `probe`, `blackbox`, `hooks` | the game's thread stopping and moving again; the freeze probe started; a black box written; the game hooks attached |
| `alarm`, `error` | every alarm (`text`, `n`, `serious`) and every error (`type`, `message`, `n`, `handled`) |

**`health.csv`**, one row a minute: `time`, `game_hours`, `state`, `speed`, `clock_running`, `window`, `frames`, `campaign_ticks`, `our_ms_on_game_thread`, `top_hooks_ms`, `slowest_call_ms`, `slowest_call`, `helper_jobs_total`, `helper_queued`, `helper_slowest_job_ms`, `helper_cpu_ms`, `helper_on_efficiency_cores`, `orders_held`, `pokes`, `answers`, `waiting_for_answer_s`, `alarms_total`, `errors_total`, `gc0`, `gc1`, `gc2` (collections that minute), `private_mb`, `threads`, `handles`, `open_files`, `names_cached`, `trace_mb`.

**`lords.log`**: one line per event, `<game date>  <lord> [<id>]: <what>`. The game's AI weighing options: `weighed N options and kept the plan: ... (best other: ... 0.120)`, or `changed plan: A -> B` followed by an `options:` line (up to eight, with scores) and a `best ... against a bar of ...` line.

**`freeze-*.txt`**: the freeze probe's report: a verdict (BUSY in a loop, BUSY moving around, or WAITING, with the share of a core), ten samples of where the main thread was, its call trail (module+offset, Windows functions by name, C# methods by name), the busiest threads, and the C# stacks.

## Performance log columns

| Column | Meaning |
|---|---|
| `time`, `seconds` | the wall clock, and the length of the sample |
| `ticks` | campaign ticks in the sample |
| `fps_engine`, `fps_main`, `fps_render` | the engine's own frame-rate counters |
| `our_ms` | time the bridge spent on the game's thread in that second |
| `bridge` | on or off |
| `speed` | the game's speed setting |
| `game_hours` | in-game hours at the sample |
| `main_thread_on_performance_cores` | the share of ticks the game's thread ran on a performance core |
| `performance_cores_avg` / `_max`, `efficiency_cores_avg` / `_max` | how busy each kind of core was |
| `core_loads` | every core's load, separated by semicolons |
