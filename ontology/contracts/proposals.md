# Contract: what a proposal shows, and next orders refused at once

For two entries: lieutenant.proposal-whole and lieutenant.refused-next. Names and shapes only. What must happen is in the entries and their notes. The wording is free unless it stands in quotes here. The facts an entry names must be in it.

They are checked in a domain of its own that finds the game's DLLs, set up as in [ruler-gold](ruler-gold.md): `Lieutenant.Sent(n)`, an answer file read by `Lieutenant.ReadAnswer(path, realmId, out _)`, the queues drained. What wakes the lieutenant, and its message `chat.json`, are in [lieutenant-wakes](lieutenant-wakes.md). Orders for garrisons and buildings are in [garrison-orders](garrison-orders.md).

## An order, as my lieutenant writes it

- `{"lord": "<lord id>", "do": "gather", "at": "<holding id>", "lords": ["<lord id>"], "places": ["<holding id>"], "wait_hours": 72, "then": {order}}`. `target` is a lord. Numbers stand at the top or in `"settings": {}`. `why` is the reason and no part of what is given.
- `then` is what the lord does next. It can have a `then` of its own. It names no lord, for it is the same one's. If it does name one, it is that lord's.
- What can't be read as a next order: a list (`"then": [{"do": "rest"}]`), and an order whose `do` isn't a word (`"then": {"do": ["rest"]}`). An empty `then` (`{}`, `[]`, `""`, `null`) is none.
- An order that names no lord: `my_army` (with `lords`), and those for garrisons and buildings.
- An order for Party AI Controls: `{"lord": "<lord id>", "do": "party_ai", "order": {...}, "queue": [...]}`.

## lieutenant.proposal-whole

- `Lieutenant.ProposalWords()` is the list I read: `"Waiting for your answer:"`, then a line for each order, beginning with `"- "`. It is empty when nothing waits.
- Lords and holdings go by their names. One the game doesn't know goes by its id, and in a bare test a lord's name is his id.
- Whole numbers from 1,000 on have a comma. An underscore in the name of an order or of a number is shown as a space.
- What a lord does next stands in the same line, in its order, after the word `"then"`. The mark on what can't be given has `"won't be given"` in it.
- What takes no next order: `free`, `wages`, `adjust`, `party_ai`, `my_army`, `release` without `lords`, a gift from my own purse (`"lord": "ruler"`), and every order for a garrison or a building.
- After a load the list is made anew from the orders kept with the save (`Lieutenant.Restore`).

## lieutenant.refused-next

- Done the moment it is given, and followed at once by its next order: a gift from one lord to another, `disband`, `boost`, `add`, and `release` with `lords`. A gift needs the fewest of the game's types.
- What can't be read, and what follows an order that takes none, is refused as the answer is carried out, with the game's clock still standing.
- A next order that the game refuses on bare types: one whose order nobody knows, `{"do": "no_such_order"}`, or a gift to a lord nobody knows.
- `Orders.FromAgent(order, (status, reason) => ..., refused => ...)`: the third is called once for each next order refused in the same call. It can be left out.
- What my lieutenant is told is `refused` in the next `chat.json`, once all orders of the answer have had their turn. Its text begins `"Of the <n> orders in your answer to message #<number>"`, and a next order refused at once is one of the n. Whatever else the answer holds, its other orders and its letters, goes its way.
