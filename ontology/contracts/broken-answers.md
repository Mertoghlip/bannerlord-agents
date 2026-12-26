# Contract: reading an agent's answer

For orders.unreadable, orders.read-alone, orders.next-unreadable, orders.broken-answer, orders.answer-once and lieutenant.answer-broken. Names and shapes only. What must happen is in the entries and their notes. The wording is free unless it stands in quotes here.

## An answer handed in

- A realm's agent: `poke-N.json` in the folder `orders` of its channel, `{"poke": N, "orders": [...], "letters": [...], "diplomacy": [...], "tools": [...], "watch": [...]}`. All but `orders` may be missing. My lieutenant: `chat-N.json`, in its own folder.
- `AgentChannel.Scan()` looks into the folders of all realms, the oldest file first. A file younger than 300 ms waits for a later look. A file that was handled lies in `orders\done`.
- What goes on to the game waits in `Background.ToMain`; `Background.ToMain.OfAgents()` lists it: `AgentChannel.AgentOrder` (`Lord`, `Do`, `Then`, `Index`) and `DiploAct`.
- `AgentChannel.Answering` (`Action<string>`, null in the game) is there for the tests. It is called with the file's path: for a realm's agent once the answer's tools, acts, letters and watches are handled and before its orders are, for my lieutenant before its answer is read. One that throws stands for "any other reason".

## What the agent is told

In `receipts.log` of its channel (after `Files.FlushAll()`), which the war room reads: `Room.TakeRefusals()` gives the agent every line with `REFUSED` in it.

- An order: `poke #N, poke-N.json order i (<lord> <do>): REFUSED. <why>`. `i` is its place in the answer, from 1. A lord or a `do` that can't be read is `?`. The reason for something that is no order at all names its place in the answer, so that two of them stay two.
- A next order left out: `poke #N, then order 1 (<lord> <what>): REFUSED. <why>`. `<what>` is its name, or `a list`, `the word ...`, `an order`.
- A letter, an act, a tool, a watch: as before, `letter i`, `diplomacy i`, `tool i`, `watch i`, each `REFUSED`.
- An answer that broke off: one line with `poke #N, poke-N.json` and `REFUSED`. None of its orders goes to the game; what of its tools, acts, letters and watches was handled before stays.
- `<why>` names the field at fault where that is known: `"do"`, `"order"`, `"verb"`, `"lord"`, `"why"`, `"at"`, `"place"`, `"target"`, `"lords"`, `"places"`, `"settings"`, `"poke"`.

## What I am told

- `Diag.AlarmCount("agent_answer_broke_off")` counts the alarms for a realm agent's answer, `Diag.AlarmCount("lieutenant_unreadable")` those for my lieutenant's, whose text names `chat-N`.
- `Diag.AlarmCount("lieutenant_held")`: once for an answer of my lieutenant's whose file can't be opened for five looks. It isn't counted as unreadable.

## What can't be read

- An order: a word, a number, a list or `null` in the place of an object; `do` missing, empty, a list or an object; `lord` or `why` a list or an object; `poke` no whole number; `at`, `place` or `target` an object, or a list whose first is no word; `lords` or `places` a number or an object, or one with a list or an object inside; `settings` anything but an object; one of the order's numbers written as a list, an object, `true` or `false`, or a text that is no number. All in `settings` counts as such a number. At the top of the order it is what the order has a number for: our orders (`adjust`: any order's), `amount` and `keep` of a `gift`, `cap` of `wages`, `cohesion` of a `boost`, and the numbers of the agent's own order, also of one it writes in the same answer. Anything else at the top is a remark and stays unread. An empty text is no number and no fault.
- A next order: the same, and a list of orders. It holds for each link of a chain; the links before it stay. After `adjust`, which takes no next order, any next one is left out and told the same way.
- An act between realms: any of its words a list or an object; `tribute` or `days` a text that is no number, or a number too large for a whole one.
- Not broken, for an order and for each link of its chain: `then` empty (`{}`, `[]`, `""`, `null`), which is none; a list in `at`, `place` or `target`, whose first counts; a word alone in `lords` or `places`; a number in quotes, which counts as that number (`"3,000"` is none); `at` `null` beside a `place`; the order's name under `order` or `verb` instead of `do`. The game gets such an order put straight: its name under `do`, one word in `at`, numbers as numbers.
- Not broken, for the answer: `orders`, `tools`, `diplomacy`, `letters` or `watch` holding one without the list; a `poke`, `kind` or `call` of its own that is of the wrong kind, which counts as not given.
- An order that can be read but that the game refuses (no such lord, no such order) is not this unit's.
- A letter that is refused leaves nothing behind, no joint plan either.

## Handled once

- A file held open by another program can be read but not moved (`FileShare.Read`). `Diag.AlarmCount("answer_not_moved")` counts it. Its answer isn't handled again; once the file is let go, a later look moves it.
- A file that can neither be read nor moved (`FileShare.None`) is another matter: it is read once it is let go, however long that takes, and it isn't moved unread before that.

## In the war room

- `Room.DecisionPicks(JsonArray orders)` picks the orders that get a map before they go out, two at most. One that can't be read is no pick, and doesn't take the place of another; a wrong number at the order's top counts as well, but for an order of the agent's own, whose numbers only the game knows.
- `Room.Extract(text, number, out JsonObject answer)` still gives an answer back to the agent to write again, with the reason, when its orders hold something that is no object, or an order without `lord` or `do`. An object that has the same name twice, at any depth, counts as text that is no JSON, there as in a handover, a story and the chronicler's pages (`Room.ReadWhole`). `orders` holding one order without the list is read as that one, and so is an order written straight into the answer (`lord` and `do` beside `poke`, no `orders`).
- The question about lords with no order: when its answer can't be read, the agent is told with its next message, and the lords are asked about again, once. After a second answer that can't be read they wait their day, as before.
- One tool, act, letter or watch written without its list goes on to the game as a list of one.
