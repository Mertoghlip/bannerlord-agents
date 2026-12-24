# Contract: the nine simple orders

For order-goto, order-hold, order-patrol, order-join, order-rest, order-sell, order-supply, order-screen and order-watch. Names and shapes only. What must happen is in the entries.

- Each is one file in `src/BannerlordAgents/Tools/Library/`, in the language of the orders, which the module's own checker accepts. A test starts it through `Runner` on a made-up world, as `tests/SmokeTest/RelieveOrder.cs` does, and sees the moves it gives, the messages it sends and how it ends.
- The agents write these names, so they never change:

| Order | Kind | Given at or for | Options (their numbers are in the settings) |
|---|---|---|---|
| `goto` | move | `at`: any holding | none |
| `hold` | move | nothing | none |
| `patrol` | move | `at`: any holding | `radius` (patrol.radius) |
| `join` | army | `target`: a lord of ours | none |
| `rest` | tool | `at`: a friendly holding | `full` (rest.full), `max_days` (rest.max-days) |
| `sell` | tool | `at`: a friendly castle or town | none |
| `supply` | move | `at`: a friendly castle or town | `days` (supply.days), `keep_days` (supply.keep-days) |
| `screen` | tool | `at`: any holding | `reach_hours` (screen.reach) |
| `watch` | tool | `at`: a spot or a holding | `watch_radius` (watch.radius), `also_lords` (watch.also-lords) |

- "He is free" is the ending `free`, "he stands" is `hold`, "the order fails" is `fail`. "The agent is told" is a message by the order (`poke`), or for the moves that end on the game's side the message they already send. The wording is free; the facts an entry names must be in it.
- What the moves themselves do (`tour`, `supply`, `enter` with its selling, `join`) is code that no unit builds yet. Where an entry about them already holds, nothing changes; where it doesn't, say so.
- What holds under any order (danger, food, help) is not part of these units. A test keeps enemies and hunger away, or switches them off as the other smoke tests do.
- A new question an order must be able to ask (for example for each army near, not only the strongest) may be added to the language. It gets a line in `ToolDef.cs` and in `docs/TOOLS.md`, and existing questions keep their answers.
- **`goto` and the like after arrival:** when what holds under any order (shelter, food, help) has moved the lord away, he goes back to the place he was sent to, and the same order given again to a lord who isn't there sends him there.
- **`screen`:** one message for all armies then in reach (screen.one-message). **`watch`:** gone means watch.gone; until then an army is neither reported gone nor told of anew.
- **`rest`:** a lord who was never slowed gets no word that he can march at full pace.
- A new question of the language (one these orders brought with them) answers none for a place that isn't known, so that no rule fires on it. The older questions keep their answers: `friendly` of an unknown place is still no. A lord who is gone keeps his own rules (join.cant, orders.target-gone).
