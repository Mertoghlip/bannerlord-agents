# Contract: what a proposal shows, and next orders refused at once

For two entries: lieutenant.proposal-whole and lieutenant.refused-next. Names and shapes only. What must happen is in the entries and their notes. The wording is free unless it stands in quotes here. The facts an entry names must be in it.

They are checked in a domain of its own that finds the game's DLLs, set up as in [ruler-gold](ruler-gold.md): `Lieutenant.Sent(n)`, an answer file read by `Lieutenant.ReadAnswer(path, realmId, out _)`, the queues drained. What wakes the lieutenant, and its message `chat.json`, are in [lieutenant-wakes](lieutenant-wakes.md). Orders for garrisons and buildings are in [garrison-orders](garrison-orders.md).

## An order, as my lieutenant writes it

- `{"lord": "<lord id>", "do": "gather", "at": "<holding id>", "lords": ["<lord id>"], "places": ["<holding id>"], "wait_hours": 72, "then": {order}}`. `target` is a lord. Numbers stand at the top or in `"settings": {}`. `why` is the reason and no part of what is given.
- `then` is what the lord does next. It can have a `then` of its own. It names no lord, for it is the same one's. If it does name one, it is that lord's.
- An order that names no lord: `my_army` (with `lords`), and those for garrisons and buildings.
- An order for Party AI Controls: `{"lord": "<lord id>", "do": "party_ai", "order": {...}, "queue": [...]}`.

## What can come next, and what can't

- Orders done the moment they are given: a gift from one lord to another, `disband`, `boost`, `add`, and `release` with `lords`. Any order can follow them but one for a garrison or a building.
- Orders that take no next one: `free`, `wages`, `adjust`, `party_ai`, `my_army`, `release` without `lords`, a gift from my own purse (`"lord": "ruler"`), and every order for a garrison or a building.
- All others keep their lord busy (`goto`, `defend`, `besiege`, `gather`, my lieutenant's own). Only another of these can follow, or `free` or `disband`. The game refuses any other there, a gift and `wages` too.
- A name nobody knows is one that is none of the game's orders, none my lieutenant keeps (`Tools.OwnLibrary`) and none the same answer brings along in its `tools`.
- What can't be read: a list (`"then": [{"do": "rest"}]`), a plain word (`"then": "rest"`), and an order whose `do` isn't a word (`"then": {"do": ["rest"]}`). An empty `then` (`{}`, `[]`, `""`, `null`) is none.
- So the first link of a chain that can't come next is marked in a proposal's list. When the answer is carried out, it is refused with all that follows it, with the game's clock still standing, and the links before it stay.

## lieutenant.proposal-whole

- `Lieutenant.ProposalWords()` is the list I read: `"Waiting for your answer:"`, then a line for each order, beginning with `"- "`. It is empty when nothing waits.
- Lords and holdings go by their names. One the game doesn't know goes by its id, and in a bare test a lord's name is his id.
- Whole numbers from 1,000 on have a comma. An underscore in the name of an order or of a number is shown as a space.
- What a lord does next stands in the same line, in its order, after the word `"then"`. The mark stands right behind the one that can't come next and has `"won't be given"` in it. What follows that one is shown too, without a mark of its own.
- After a load the list is made anew from the orders kept with the save (`Lieutenant.Restore`).

## lieutenant.refused-next

- Of the orders done at once, a gift needs the fewest of the game's types. A next order that could come next, but that the game refuses on bare types: a gift to a lord nobody knows.
- What can't come next at all is refused before the order it was written in has had its turn. So it is told also when that order is refused itself.
- One refused later, once the lord's own order is over, stands in the next message: a line of `history` in `chat.json`, `"(what became of an order: ...)"`, from the game's next hour on; and in `receipts.log`, `then order 1 (<lord> <order>): REFUSED.` and the reason. The war room's message to my lieutenant has the lines of `receipts.log` under the heading `"WHAT BECAME OF ORDERS"`.
- `Orders.FromAgent(order, (status, reason) => ..., refused => ...)`: the third is called once for each next order refused in the same call. It can be left out.
- What my lieutenant is told is `refused` in the next `chat.json`, once all orders of the answer have had their turn. Its text begins `"Of the <n> orders in your answer to message #<number>"`, and a next order refused at once is one of the n. Whatever else the answer holds, its other orders and its letters, goes its way.
