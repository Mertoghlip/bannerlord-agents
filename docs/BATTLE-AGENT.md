# The battle room

In the battles I fight myself an AI agent can lead the enemy's army. Two programs share that work. The module in the game (`src/BannerlordAgents/Battle/`) sees the field, holds the loading picture until the agent has placed its men, and gives the orders. The **battle room** (`src/BannerlordAgents.BattleRoom/`) is the program beside the game: it writes the agent's messages, draws the field from above, asks the model through Claude Code on my subscription and writes the answers down. They pass files in `%LOCALAPPDATA%\BannerlordAgents\battle\`; their shapes are in `ontology/contracts/battle-talk.md`, and what must happen is in the entries (`ontology/entries/battle-*.yaml`).

## How it runs

- The module starts `BattleRoom.exe run`, hidden, when a battle for the agent opens and nobody is there. Only one runs at a time (`room.lock`). It writes `room.json` every second, runs below normal priority, and ends by itself after 20 minutes without anything to do.
- Each battle is one conversation: begun when the battle opens, carried on at every wake, used once more for the session after the battle. A new one begins with the instructions, the agent's own written orders and its summary of its notes.
- The plan before the fight doesn't wait for the opening's few words longer than three seconds. That turn is then cut, and the plan is asked for in a new conversation that is told everything.
- A wake that can't be answered (Claude Code missing, silent for 45 seconds, an answer that can't be read twice) gets `"ok": false` with the reason at once, and the game's own AI leads.
- During a battle nothing is written into the agent's folder (`memory\<campaign>\`). The orders it wrote are put there when the battle is over, its notes and its summary after the session.

## What the agent is told

`Instructions.md` holds facts only: how battles work in this game, what each order does, how to answer. The orders that are always there are filled in from the module's own code. I give no advice on how to fight.

The pictures (`BattlePictures.cs`) are made for a model to read: flat colours, names on the things themselves, the agent's own metres along the edges, ahead up. Heights, woods and the ground men can walk on come from the map's files. What isn't known is written on the picture. In a siege a second picture shows the castle from closer by.

While it writes, the agent can look again: `show_formation` and `show_field` ask the module for the field as it is at that moment.

## Verbs

| `BattleRoom ...` | What |
|---|---|
| `run` | waits for battles; also without a verb |
| `page --recording <file> --t <s> --out <folder>` | a moment of a recorded battle as the agent would get it: `page.txt`, `field.png`, `wake.json`. Also `--kind field\|fight\|event`, `--map <scene folder>`, `--side <points>`, `--formation <name>` |
| `ask` (the same options) | the same, and one real call |
| `rehearse --recording <file> --out <folder>` | a whole recorded battle through the room, a wake every `--every` seconds, `--wakes` at most, with made-up answers; `--real` asks the model. The recorded battle goes its own way |
| `once --wake <file>` | answers one wake file with a real call |
| `selftest` | its own checks, without a real call |

## Settings

`battleroom.txt` in the battle folder, written with its defaults the first time and read again as each battle opens.

| Key | Default | What |
|---|---|---|
| `model`, `effort` | `claude-opus-5-5`, `high` | |
| `thinking_cap`, `plan_thinking_cap` | 3000, 8000 | the most it may think, in tokens: a wake in a fight; the plan and the session |
| `stall_seconds` | 45 | a call from which nothing comes for so long is stopped |
| `longest_seconds`, `session_seconds` | 120, 300 | the longest an answer and a session may take |
| `claude_path` | empty | the newest Claude Code in VS Code's extension folder |
| `language` | English | of its notes |
| `large_picture`, `small_picture` | 1008, 672 | sides in points |
| `large_picture_at` | field, fight | the wakes with the large picture |
| `siege_near_picture` | on | the second picture in a siege |

## Reading afterwards

`log.txt` has a line for everything that happened, `calls.jsonl` the time, tokens and list price of each call. Each battle's folder keeps its wakes and answers, and in `talk\` every message, picture, reply and the summary of the agent's thinking.
