# Contract: reading an agent's answer

For orders.unreadable, orders.read-alone, orders.next-unreadable, orders.broken-answer and lieutenant.answer-broken. Names and shapes only. What must happen is in the entries and their notes. The wording is free unless it stands in quotes here.

## An answer handed in

- A realm's agent: `poke-N.json` in the folder `orders` of its channel, `{"poke": N, "orders": [...], "letters": [...], "diplomacy": [...], "tools": [...], "watch": [...]}`. All but `orders` may be missing. My lieutenant: `chat-N.json`, in its own folder.
- `AgentChannel.Scan()` looks into the folders of all realms, the oldest file first. A file younger than 300 ms waits for a later look. A file that was handled lies in `orders\done`.
- What goes on to the game waits in `Background.ToMain`; `Background.ToMain.OfAgents()` lists it: `AgentChannel.AgentOrder` (`Lord`, `Do`, `Then`, `Index`) and `DiploAct`.
- `AgentChannel.Answering` (`Action<string>`, null in the game) is there for the tests. It is called with the file's path: for a realm's agent once the answer's tools, acts, letters and watches are handled and before its orders are, for my lieutenant before its answer is read. One that throws stands for "any other reason".

## What the agent is told

In `receipts.log` of its channel (after `Files.FlushAll()`), which the war room reads: `Room.TakeRefusals()` gives the agent every line with `REFUSED` in it.

- An order: `poke #N, poke-N.json order i (<lord> <do>): REFUSED. <why>`. `i` is its place in the answer, from 1. A lord or a `do` that can't be read is `?`.
- A next order left out: `poke #N, then order 1 (<lord> <what>): REFUSED. <why>`. `<what>` is its name, or `a list`, `the word ...`, `an order`.
- A letter, an act, a tool, a watch: as before, `letter i`, `diplomacy i`, `tool i`, `watch i`, each `REFUSED`.
- An answer that broke off: one line with `poke #N, poke-N.json` and `REFUSED`.
- `<why>` names the field at fault where that is known: `"do"`, `"order"`, `"verb"`, `"lord"`, `"why"`, `"at"`, `"place"`, `"target"`, `"lords"`, `"places"`, `"poke"`.

## What I am told

- `Diag.AlarmCount("agent_answer_broke_off")` counts the alarms for a realm agent's answer, `Diag.AlarmCount("lieutenant_unreadable")` those for my lieutenant's, whose text names `chat-N`.

## What can't be read

- An order: a word, a number, a list or `null` in the place of an object; `do` missing, empty, a list or an object; `lord` or `why` a list or an object; `poke` no whole number; `at`, `place` or `target` an object; an object inside `lords` or `places`.
- A next order: the same, and a list of orders. It holds for each link of a chain; the links before it stay.
- Not broken: `then` empty (`{}`, `[]`, `""`, `null`), which is none; a list in `at` or `target`, whose first counts; `do` written as `order` or `verb`; `orders` holding one order without the list; an answer whose own `poke`, `kind` or `call` is of the wrong kind, which counts as not given.
- An order that can be read but that the game refuses (no such lord, no such order) is not this unit's.

## In the war room

- `Room.DecisionPicks(JsonArray orders)` picks the orders that get a map before they go out. One that can't be read is no pick, and doesn't keep the others from being picked.
- An answer whose orders hold something that is no object, or an order without `lord` or `do`, is still given back to the agent to write again (`Room.Extract`), as before.
