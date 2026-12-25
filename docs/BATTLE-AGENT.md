# The battle agent: an agent that commands the enemy in battles I fight

In a battle I fight against a realm with an agent, that army's formations can be led by an agent of their own instead of the game's AI. It places its men while the loading picture waits, gives orders, and is woken when something happens. This page says what is built, how to switch it on, and what to watch. The rules it follows are the battle entries in [ontology/entries](../ontology/entries); the shapes both programs agree on are in [ontology/contracts](../ontology/contracts).

**Nothing of this has been tried in a battle yet** (Dec 25, 2026). It compiles, its parts without the game are checked, and a reader went over the way back to the game's AI.

## Two programs

- **The module** (`src/BannerlordAgents/Battle/`, in the game) shows the field, holds the loading picture, sets men down, gives orders and hands the army back.
- **The battle room** (`src/BannerlordAgents.BattleRoom/`, beside the game) writes the agent's messages, draws the field from above, asks the model through Claude Code on my subscription, and keeps the agent's folder between battles.

They pass files in `%LOCALAPPDATA%\BannerlordAgents\battle\`, a folder for each battle. The game never waits for a file. The module starts the room when a battle for it opens (`BattleRoom\BattleRoom.exe` in the module's folder), and the room ends by itself after 20 minutes without work. While `battle_agent` is off nothing of either runs.

## The one rule before all others

The battle goes on whatever happens. The enemy fights under the game's AI until something the agent ordered has been carried out, and goes back to it when

- the agent hasn't answered for 60 seconds in a fight, or its program is gone (its next answer takes the army again),
- our own code fails (after the third time for the rest of the battle),
- I press **Ctrl+Delete** (for the rest of the battle),
- the battle is decided.

The loading waits at most 3 minutes once both armies stand there, and never beyond 10 minutes after the battle opened. **Space** ends the wait.

## Switching it on

The first battle after the install writes `battle.txt` into `%LOCALAPPDATA%\BannerlordAgents\battle\`, with everything off. It is read as each battle opens, so nothing has to be restarted.

| Setting | At first | What |
|---|---|---|
| `battle_agent` | off | the whole thing |
| `battle_trial` | off | no agent: a fixed list of orders, with a line on the screen for each on whether the men did it |
| `battle_wait` | on | the loading waits for the plan |
| `battle_wait_seconds` | 180 | how long at most (10 to 300) |
| `battle_place` | on | the agent places its men |
| `battle_orders` | on | it gives orders in the fight |
| `battle_form` | on | it splits and merges formations |
| `battle_sieges` | off | it commands in sieges too; less sure than the field, so it is tried after it |
| `battle_engines` | on | in sieges it aims catapults, trebuchets and ballistas |
| `battle_wait_unplaced` | off | the loading waits also where I place no men; the least sure part |
| `battle_any_enemy` | off | it commands any enemy army, also one whose realm has no agent |
| `battle_least_gap`, `battle_quiet_most`, `battle_silence`, `battle_lost_share` | 20, 120, 60, 0.5 | when it is woken, and when it counts as silent |
| `battle_room`, `battle_room_fresh` | empty, 15 | the battle room's program if it lies elsewhere; seconds without a sign of life until it counts as gone |

## Trying it, in this order

1. **The trial, without an agent.** `battle_agent = on`, `battle_trial = on`. An ordinary field battle in which I place my men, with some hundred men on the other side. The lines beginning with "Trial:" say what is ordered and whether the men did it: set down before the fight, a shield wall, a march of 30 m, a third of the men split off to the left, an advance, the men back together, a charge, and the way back to the game's AI after 100 seconds.
2. **The agent in the field.** `battle_trial = off`, and `battle_any_enemy = on` if the enemy's realm has no agent.
3. Then a second field battle in which I attack, so that its men are hidden while I place mine.
4. Sieges, with `battle_sieges = on`, once the field works: first one in which I storm.

In both, after a battle: `helper.log` (lines "the battle agent"), and the battle's folder with every wake and answer. The recording holds the agent's wakes and orders too when `battle_record` is on.

## Written orders

An order can be a small set of rules that a formation follows between two answers ([contract](../ontology/contracts/battle-runner.md)). Four are always there: hold a place, strike, stay by, shoot and keep away. The agent writes others, in a session after a battle or in any answer. Each is checked as a whole before it can run, and one that is faulty is refused with every fault named.
