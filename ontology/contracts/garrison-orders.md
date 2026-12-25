# Contract: who gives orders for garrisons and buildings

For two entries: plans.who-orders and plans.orders-alone. Names and shapes only. What must happen is in the entries and their notes. The wording of a refusal is free. The facts an entry names must be in it.

They are checked in a domain of its own that finds the game's DLLs, set up as in [ruler-gold](ruler-gold.md). What wakes the lieutenant, and its message `chat.json`, are in [lieutenant-wakes](lieutenant-wakes.md).

## The orders

- `garrison_template`, `garrison_defaults`, `garrison_plan`, `garrison_party` and `projects` (what is built). They name a holding (`"at"`) or a template (`"name"`), and no lord.
- The three that need the fewest of the game's types:
  - `{"do": "garrison_template", "name": "front", "set": {"max_size": 300}}`; with `"drop": true` it is dropped.
  - `{"do": "garrison_defaults", "vassals": "front", "clan": "none"}`.
  - `{"do": "projects", "at": "castle_mine", "queue": []}` empties the building queue of a castle of my own clan. It says nothing of gold.

## Ways an order comes

- **My lieutenant's answer to me:** `Lieutenant.Sent(n)`, then the file `chat-n.json` read by `Lieutenant.ReadAnswer(path, realmId, out _)`, then the queues drained.
- **A proposal I approve:** `"propose": [orders]` in such an answer, then `Lieutenant.Approve()`, then the queues.
- **Another agent:** `AgentChannel.OrderFrom(JObject, null, 7, "poke-7.json")` with its `Realm` set, then `Orders.FromAgent(order, (status, reason) => ...)`. It can be of my realm or of another one. A realm has its place in `Bridge.Seats`, and its agent in `Bridge.Configs` (`Kind = "realm"`, `Mode = "live"`).
- **A file in my lieutenant's folder that answers no message of mine:** `poke-7.json` in `<ChannelDir>\orders\`, read by `agent.Channel.Scan()`.
- **What a lord does next:** `"then": {order}` inside an order.
  - It starts in the same call after an order that is done at once, for example a gift from one lord to another.
  - It starts later once a lord's order is over: `Orders.MoveThen(lordId, realmId, "agent", 7, then)`.

## What a test reads

- `Garrisons.GarrisonKeeper.Book`: `Templates` (by name), `ForVassals`, `ForClan`.
- `Town.BuildingsInProgress`, the building queue. It needs nothing of the garrison mod.
- The first four orders need the mod Improved Garrisons, which isn't there in a test. An order that was let through is then refused with "Improved Garrisons cannot be reached". The mod counts as there once the private fields `_tried`, `_settingsType`, `_getTownSettings` and `_mainBehavior` of `Garrisons.IgLink` are set, to `true` and to any type, method and property. `Settings.Garrisons` is on.
- The game's word on each order is a line in the `receipts.log` of the folder it came by.
- What my lieutenant is told: `refused` in the next `chat.json`.
