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
  - In my lieutenant's answer. "As soon as his order is given" is when the answer is carried out, with the game's clock still standing. `Lieutenant.GivenForTest = order => ...` takes each order the answer gives in place of the game: `order.Do`, `order.Then` (its next order; null for none).
  - After another agent's order that is done at once, for example a gift from one lord to another: in the same call. What becomes of another agent's own order isn't part of these entries.
  - Already waiting in a save: the game's side starts it once the lord's order is over, with `Orders.MoveThen(lordId, realmId, "agent", 7, then)`. When it is refused, the lord goes on guard through `Tools.Runner.NextRefused`, as after any next order the game refuses ([order-any](order-any.md)).

## What a test reads

- `Garrisons.GarrisonKeeper.Book`: `Templates` (by name), `ForVassals`, `ForClan`.
- `Town.BuildingsInProgress`, the building queue. It needs nothing of the garrison mod.
- The first four orders need the mod Improved Garrisons, which isn't there in a test. An order that was let through is then refused with "Improved Garrisons cannot be reached". The mod counts as there once the private fields `_tried`, `_settingsType`, `_getTownSettings` and `_mainBehavior` of `Garrisons.IgLink` are set, to `true` and to any type, method and property. `Settings.Garrisons` is on.
- A bare realm needs its list of holdings for the first four orders, an empty one will do: `_settlementsCache` of `Kingdom`.
- The game's word on each order is a line in the `receipts.log` of the folder it came by. A next order has a line of its own, `then order i (<lord> <order>): REFUSED.` and the reason, where i is the number of the order it was written in.
- What my lieutenant is told: `refused` in the next `chat.json`, once all orders of that answer have had their turn. A next order counts as an order of the answer.
