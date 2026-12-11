# Bannerlord Agents

Course project for CS 329M, Machine Programming (Stanford, autumn 2026).

Language-model agents rule realms in a *Mount & Blade II: Bannerlord* campaign running the TAOM Lord of the Rings pack: the Misty Mountain Orcs, Dol Guldur (with Gundabad folded into it for the tests since Nov 16), and my own Kingdom of Arnor and Gondor when I step aside. A fourth agent, my lieutenant, commands my realm's lords on my word while I play.

Each agent sees only what its realm's own parties and holdings could see. It keeps one running conversation about its war, wakes when something it watches for happens or at the hour it set for itself, and reads its realm's files: its lords, holdings, orders, plan, intelligence and chronicle. It answers with strategy, orders and diplomacy. Small deterministic programs, the tools, carry out the moves between its decisions: defend a holding, besiege a city, gather an army. The agents can also write tools of their own. A recorder logs how I play on the campaign map, in the same format.

The study asks how much to leave to the model and how much to code, and which strategist an everyday gamer could actually run.

## Where it ended (December 2026)

- **Built and in use:** the game module, the war room beside it (one agent per folder, on my Claude Code subscription), the tool language with its order library, the way-finder, the dashboard with whole-run playback, the run records and archive, and an autopilot that plays a test with nobody at the game.
- **Tested:** a series of 200-day runs from one starting save, played unattended, the last four on the same frozen tools (module 0.28.1, war room 0.23.5). In all three control runs, the game's own AI in my kingdom's seat ended with 0 or 1 of its 4 towns. In 9 of the 11 runs where an agent ruled my kingdom against the game's AI, it ended with more towns or castles than it started with; the best ended with 10 towns, 20 castles and 81 villages. Two sets of instructions were compared: a medieval commander's doctrine and a game-facts-only set. Agents also ruled all three realms against each other twice. Every run is in [docs/RUNS.md](docs/RUNS.md).
- **Known faults** found in the frozen tools are written down one by one in [docs/KNOWN-FAULTS.md](docs/KNOWN-FAULTS.md). They are fixed in this repository's build (module 0.29.2, war room 0.24.0, dashboard 0.10.2), which I use when I play against the agents myself, and left in the frozen set so the test runs compare. Since Dec 10 the playerless runs use the fixed build too.
- **Not reached:** training a small model from the agents' records to run on the player's own graphics card, a playbook written from my own play, and the runs where I play against the game's AI (arm B). The October plan's coalition of Mordor, Harad and Rhûn gave way to the realms already at war in my campaign. The plan and what became of each piece: [docs/PLAN.md](docs/PLAN.md).

## What's here

| Folder | What it holds |
|---|---|
| `src/BannerlordAgents/` | The bridge, the game module that runs inside the game. It is its own module, separate from TFAOMFixes. It works out what each realm sees, wakes its agent, checks and carries out every order, keeps the records, and runs the autopilot. Its `Tools/` folder holds the tool engine and the order library ([docs/TOOLS.md](docs/TOOLS.md)). |
| `src/BannerlordAgents.WarRoom/` | The war room, the program beside the game where each agent decides: one continuous Claude Code conversation per realm, with the agent's own wakes, strategy reviews and handovers, its realm's files, and the questions it can ask (the way, battle odds, the past) ([docs/WARROOM.md](docs/WARROOM.md), [docs/FILES.md](docs/FILES.md), [docs/MEMORY.md](docs/MEMORY.md)). The lieutenant runs here too ([docs/LIEUTENANT.md](docs/LIEUTENANT.md)). |
| `src/BannerlordAgents.Routes/` | The way-finder, outside the game: the walking map the module copies once per map, the shortest way across it as the game finds ways, how long a march takes, and the crossings that matter ([docs/ROUTES.md](docs/ROUTES.md)). |
| `src/BannerlordAgents.Dashboard/` | The dashboard, a page in your browser on this laptop: the live map, what each agent sees, the planned ways, the agent's moves beside it, a rewind, and whole test runs played back ([docs/DASHBOARD.md](docs/DASHBOARD.md)). It only reads files. |
| `src/BannerlordAgents.Runs/` | `Runs.exe`: each test run's scoreboard, watcher, report and comparison, the bundles, the backup, and the archive that keeps everything about each run in one folder ([docs/RUNS.md](docs/RUNS.md)). |
| `src/Common/` | Code shared by the module, the way-finder and the war room: the game's marching rule, its battle rules run ahead, the march clock, the copy of the game's own way-finder, the transcript reader. |
| `tests/SmokeTest/` | Runs the bridge's background half, the tools included, on a small made-up world outside the game; also the helper's speed test on hours the game saved. Mistakes surface there before they cost an in-game test. |
| `protocol/` | Every file the module writes, and the fields in each record. |
| `agent/` | Templates for the agents' own folders, which live outside this repository so an agent cannot read the code: the doctrine instructions, the facts-only set (`agent/facts-only/`, [docs/FACTS-ONLY.md](docs/FACTS-ONLY.md)) and the lieutenant's. `scripts/setup-agent.ps1` installs them. |
| `tools/FreezeProbe/` | A small program outside the game that says where the game is stuck when it freezes. The module starts it by itself. |
| `scripts/` | `deploy.ps1` builds everything, runs the checks, and installs the module (it refuses while the game is open or if a check fails). `setup-agent.ps1` prepares an agent's folder. `agents.ps1 start\|stop\|restart\|status` runs every war room, the dashboard and the archive keeper. `arm.ps1` sets a test's arm. `tooling.ps1` switches between the frozen and the fixed set of tools. `autopilot.ps1` and `overnight.ps1` play test runs with nobody at the game ([docs/AUTOPILOT.md](docs/AUTOPILOT.md)). `make-facts-only.py` makes the facts-only instructions from the doctrine set. `warroom.ps1`, `dashboard.ps1` and `probe.ps1` run one piece by hand. |
| `docs/` | The plan, the test runs, the tools, the war room, the realm's files, the memory, the lieutenant, diplomacy, the logs ([LOGGING.md](docs/LOGGING.md)), the autopilot, the known faults, the study of medieval military doctrine behind the agents' instructions ([DOCTRINE.md](docs/DOCTRINE.md)), what the game and the pack do under the hood ([ENGINE-NOTES.md](docs/ENGINE-NOTES.md)), every change with its notes ([CHANGELOG.md](docs/CHANGELOG.md)), the hours log, the session reports, and the proposal. |

Two git tags keep earlier designs for comparison: `fresh-calls-0.17.7`, the last version where every wake was a fresh call, and `frozen-0.28.1`, the tools of the frozen test series.

## Setting up on a computer

1. Install Git and the .NET SDK, version 8 or newer.
2. Install Bannerlord **1.4.8** and **TAOM 2.0.26**. TAOM needs exactly that game version (on Steam, the game's v1.4.8 branch).
3. Clone the repository: `git clone https://github.com/Mertoghlip/bannerlord-agents.git`
4. If the game is not in Steam's default folder, copy `GamePath.props.example` to `GamePath.props` and set your game folder in it.
5. Build with `dotnet build -c Release` in the repository folder. The ready-to-install module lands in `build/Modules/BannerlordAgents`.
6. With the game closed, install it: `powershell -ExecutionPolicy Bypass -File scripts\deploy.ps1`
7. In the launcher, tick **Bannerlord Agents**. My measured runs also load my usual mods (TFAOMFixes, Improved Garrisons, Party AI Controls, Cheats for Bannerlord), the same set in every arm.
8. For an agent: `powershell -ExecutionPolicy Bypass -File scripts\setup-agent.ps1 -Workspace <folder> -Realm <realm id> -Mode live -Continuous -Instructions doctrine` (or `facts`) once per agent, list its folder under `agents` in the module's `settings.txt`, then `scripts\agents.ps1 start` beside the game. It needs Claude Code signed in to your subscription ([docs/WARROOM.md](docs/WARROOM.md)). The lieutenant takes `-Kind lieutenant` instead of a realm.
9. To watch: `scripts\agents.ps1 start` also starts the dashboard at http://localhost:7329/ ([docs/DASHBOARD.md](docs/DASHBOARD.md)).
10. For a test run: `scripts\arm.ps1 -Arm A|B|C0|C1|C2` sets the agents' modes; the playerless arms run unattended with `scripts\overnight.ps1` ([docs/RUNS.md](docs/RUNS.md), [docs/AUTOPILOT.md](docs/AUTOPILOT.md)).

Nothing from the game itself is stored here. The build reads the game's own files from your install.

## Where the module writes

Everything goes under `%LOCALAPPDATA%\BannerlordAgents`, never the Documents folder, which OneDrive syncs. That covers its log, its settings, the performance log, one folder per game launch for the detailed logs, one folder per campaign for the realms' records, the test runs and their archive, and the autopilot's command box. [protocol/README.md](protocol/README.md) lists every file. In the game's console (Alt + ~), `agents.status` reports what the module is doing, `agents.health` lists any alarms, and `agents.help` lists the commands.
