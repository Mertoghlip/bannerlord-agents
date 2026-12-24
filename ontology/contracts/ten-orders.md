# Contract: ten more orders

For order-engage, order-hunt, order-shadow, order-raid, order-follow, order-leave, order-gather, order-recruit, order-garrison and order-reserve. Names and shapes only. What must happen is in the entries.

- Each is one file in `src/BannerlordAgents/Tools/Library/`, in the language of the orders, which the module's own checker accepts. A test starts it through `Runner` on a made-up world, as `tests/SmokeTest/RelieveOrder.cs` does, and sees the moves it gives, the messages it sends and how it ends.
- The agents write these names, so they never change:

| Order | Kind | Given at or for | Options (their numbers are in the settings) |
|---|---|---|---|
| `engage` | move | `target`: an enemy lord | `give_up_odds` (engage.give-up-odds) |
| `hunt` | tool | `target`: an enemy lord | `lose_hours` (hunt.lose-hours), `bigger_ratio` (hunt.bigger-ratio) |
| `shadow` | tool | `target`: an enemy lord | `keep` (shadow.keep), `report_hours` (shadow.report-hours), `lose_hours` (shadow.lose-hours) |
| `raid` | tool | `at`: an enemy village | `reach_hours` (raid.reach), `avoid_ratio` (raid.avoid-ratio), `avoid_hours` (raid.avoid-hours) |
| `follow` | move | `target`: a lord of ours | none |
| `leave` | move | nothing | none |
| `gather` | army | `at`: a friendly holding, `lords` | `wait_hours` (gather.wait-hours) |
| `recruit` | move | `at`: a friendly holding | `max_days` (recruit.max-days) |
| `garrison` | tool | `at`: a friendly castle or town | `stay_inside` (garrison.stay-inside), `idle_days` (orders.idle-days) |
| `reserve` | tool | `target`: a lord of ours | `keep` (reserve.keep), `away` (reserve.away) |

- **Endings:** `free` when the order was carried out, and when it lost sight of its enemy for good; `fail` when it failed or was broken off, also when its place is lost; `hold` when it leaves its lord standing. An enemy who is gone ends his order as `free`, a lord of ours who is gone as `fail`. What each ending then does (the next order, going on guard, telling where) is the unit order-any, built apart from this one: a test here looks at the ending and at the order's own message, not at what follows.
- "The agent is told" is a message by the order (`poke`), or for the moves that end on the game's side the message they already send. The wording is free; the facts an entry names must be in it.
- What holds under any order (danger, food, help) is not part of these units, nor how a fight is weighed: `fight_odds` and the others are asked as they are. A test keeps enemies and hunger away where they aren't the point, or switches them off as the other smoke tests do.
- **`gather`:** the next order (`then`) is what the army does once it has gathered. It ends as `hold` either way: the next order starts, or the army stands ready.
- **`garrison` with `stay_inside` 1:** that help and food don't take him out is order-any's part, which looks at the option. This unit's part is that the order itself never takes him out, and its two messages (garrison.no-matter-what).
- **`garrison`, leaving a place that wouldn't hold:** the test for "hold" and for "an enemy comes" are the questions `would_hold_within` and `marched_on`.
- **`reserve`:** the lord rides to a fight by the rule for help alone. The order itself gives only the move that keeps him by the lord he backs.
- What the moves themselves do (`tour`, `raid`, `follow`, `engage`, the gathering of an army) is code that no unit builds yet. Where an entry about them already holds, nothing changes; where it doesn't, say so in the report and, if it is a small change, make it.
- A new question an order must be able to ask may be added to the language. It gets a line in `ToolDef.cs` and in `docs/TOOLS.md`, and existing questions keep their answers.
- Texts for the agents (`about`, `calls_back`, the options' words, the lists in `agent/`) say what the order now does. Facts only, no advice.
- **"Near him" for a raider** (raid.pulls-back) means within `avoid_hours` of his own march, and nobody farther who could join later. **"In as many as he can reach in a day"** (recruit.where) sets no limit of its own: he recruits in every place he gets to.
- **Food runs low** (garrison.no-matter-what) by the measure of orders.food.
- If nobody has come when `gather`'s time is up, the leader goes on alone.
