# Reading notes behind docs/BATTLE-DISCOVERY.md

Five readings of the Bannerlord 1.4.8 decompile, TAOM 2.0.26 and the mods I load, made on Dec 21, 2026 for the battle discovery. Each point names the type and method with its file and line in the decompile (`C:\BannerlordArchive\refsrc\TW148`) and is marked as read in the code, inferred, or measured. `<scratch>` stands for the folder the mods were decompiled into for the reading.

| Notes | What they cover |
|---|---|
| [hooks-structure-time.md](hooks-structure-time.md) | how a module attaches to a battle, the start-up order and its trap, threads and the per-frame loop, Team → Formation → Agent, the game's cached figures, time control |
| [orders-levers.md](orders-levers.md) | how my orders reach the game and whether each can be caught, RTS Camera and PlayerSelectionSwitch, the calls an outside commander would use, what overwrites orders and how often |
| [ai-tactics.md](ai-tactics.md) | the team AI, the tactics a campaign battle gets and their weights, re-picking, formation behaviours and their scores, the general's Tactics skill, what TAOM and each mod change |
| [sight-cost.md](sight-cost.md) | what each side can see by the game's rules, calls for testing sight, the stand-in the recorder uses, and the cost of reading the battle |
| [existing-logging-ground.md](existing-logging-ground.md) | the earlier battle logging, what this module already does around battles, telling generated ground, how record formats are documented |
