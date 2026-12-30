# Contract: what a proposal shows, and next orders refused at once

For two entries: lieutenant.proposal-whole and lieutenant.refused-next. Names and shapes only. What must happen is in the entries and their notes. The wording is free unless it stands in quotes here. The facts an entry names must be in it.

They are checked in a domain of its own that finds the game's DLLs, set up as in [ruler-gold](ruler-gold.md): `Lieutenant.Sent(n)`, an answer file read by `Lieutenant.ReadAnswer(path, realmId, out _)`, the queues drained. What wakes the lieutenant, and its message `chat.json`, are in [lieutenant-wakes](lieutenant-wakes.md). Orders for garrisons and buildings are in [garrison-orders](garrison-orders.md).

## An order, as my lieutenant writes it

- `{"lord": "<lord id>", "do": "gather", "at": "<holding id>", "lords": ["<lord id>"], "places": ["<holding id>"], "wait_hours": 72, "then": {order}}`. `target` is a lord. Numbers stand at the top or in `"settings": {}`. `why` is the reason and no part of what is given.
- `then` is what the lord does next. It can have a `then` of its own. It names no lord, for it is the same one's. If it does name one, it is that lord's.
- An order that names no lord: `my_army` (with `lords`), and those for garrisons and buildings.
- An order for Party AI Controls: `{"lord": "<lord id>", "do": "party_ai", "order": {...}, "queue": [...]}`.

## What can come next, and what can't

- Orders done the moment they are given: a gift from one lord to another, `disband`, `boost`, `add`, and `release` with `lords`. Any order can follow them but one for a garrison or a building and a gift from my own purse, which are never what comes next.
- Orders that take no next one: `free`, `wages`, `adjust`, `party_ai`, `my_army`, `release` without `lords`, a gift from my own purse (`"lord": "ruler"`), and every order for a garrison or a building.
- All others keep their lord busy (`goto`, `defend`, `besiege`, `gather`, my lieutenant's own). Only another of these can follow, or `free` or `disband`. The game refuses any other there, a gift and `wages` too.
- The name of a next order stands under `do`. Written under `order` or `verb` it is the same.
- A name nobody knows is one that is none of the game's orders, none my lieutenant keeps (`Tools.OwnLibrary`) and none the same answer brings along in its `tools`.
- What lacks something it needs (a place, a lord, `lords` for a `gather` or an `add`, a gift's `amount`), or names a number its kind doesn't have: the game refuses it whole. Each kind of the game's orders with its numbers and their limits is `Tools.Library.Get(name)`: `At`, `Target`, `Lords`, `Places`, `Settings` (`Min`, `Max`).
- What can't be read: a list (`"then": [{"do": "rest"}]`), a plain word (`"then": "rest"`), and an order whose `do` isn't a word (`"then": {"do": ["rest"]}`). An empty `then` (`{}`, `[]`, `""`, `null`) is none.
- So the first link of a chain that can't come next is marked in a proposal's list. When the answer is carried out, it is refused with all that follows it, with the game's clock still standing, and the links before it stay.

## lieutenant.proposal-whole

- `Lieutenant.ProposalWords()` is the list I read: `"Waiting for your answer:"`, then a line for each order, beginning with `"- "`. It is empty when nothing waits.
- Lords and holdings go by their names. One the game doesn't know goes by its id, and in a bare test a lord's name is his id.
- Whole numbers from 1,000 on have a comma. An underscore in the name of an order or of a number is shown as a space.
- What a lord does next stands in the same line, in its order, after the word `"then"`. The mark stands right behind the one that can't be given and has `"won't be given"` in it. The first order of a line can have it too, when the game would refuse it for what is written in it. What follows a marked one is shown too, without a mark of its own.
- Whatever else is written in an order and changes nothing stands behind it after `"not used: "`, name and value: lords for an order that takes none, `target` beside `at` for one that goes to a place, a word where a number belongs, a name the game doesn't read. `why`, `poke` and empty values are not named.
- A number beyond its limits is shown as the game will take it, with the one that was written: `"wait hours 120, not 500"`.
- A gift from one lord to another shows what the giver keeps, also when no `keep` is written: `"keep 10,000"` (`Tools.ToolDef.GiftKeep`). The game gives less when he hasn't enough above it.
- A tool in the answer's `tools` with a value of the wrong kind (`"about"` as a list, `"lords"` as a word) is one the checker doesn't pass, with the reason. The rest of the list, the window, the answer's other orders and letters, and my next words go on.
- Orders for garrisons and buildings, by what they do with each field: `garrison_plan` and `garrison_template` take the settings in `set`, or those at the top when there is no `set`, never both; `garrison_party` takes `men`, `pick` and `escort` for `guards` going out, `amount`, `culture`, `elites` and `horses` for a `recruiter` going out, `to`, and `troops` or `men` with `pick`, for a `transfer`, `rule` or `troops`, and `floor`, for a dismissal (`"party": "dismiss"`). Troops are shown each with their number, by name or id.
- Party AI Controls: each order has its name under `do` or `order` and its place or lord under `at`, `place` or `target`. A `new_template` is shown with its troops, and a `template` beside it isn't used. With `"managed": false` he is handed back to the game's AI, and all else in that order isn't used.
- The list is made each time it is read, from what the game knows then. After a load that is before the lieutenant's agent is set up: `Agents._all` is empty while `Lieutenant.Restore` runs, `Bridge.Configs` holds its realm already, and its own kept orders are known once the list is read.

## lieutenant.refused-next

- Of the orders done at once, a gift needs the fewest of the game's types. A next order that could come next, but that the game refuses on bare types: a gift to a lord nobody knows.
- What can't come next at all is refused before the order it was written in has had its turn. So it is told also when that order is refused itself.
- One refused later, once the lord's own order is over, stands in the next message: among the order news (`order_news` in `chat.json`, contract [order-news](order-news.md); until Dec 30 a line of `history`), from the game's next hour on; and in `receipts.log`, `then order 1 (<lord> <order>): REFUSED.` and the reason. The war room's message to my lieutenant has the lines of `receipts.log` under the heading `"WHAT BECAME OF ORDERS"`.
- `Orders.FromAgent(order, (status, reason) => ..., refused => ...)`: the third is called once for each next order refused in the same call. It can be left out.
- What my lieutenant is told is `refused` in the next `chat.json`, once all orders of the answer have had their turn. Its text begins `"Of the <n> orders in your answer to message #<number>"`, and a next order refused at once is one of the n. Whatever else the answer holds, its other orders and its letters, goes its way.
