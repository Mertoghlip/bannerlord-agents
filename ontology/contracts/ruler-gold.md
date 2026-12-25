# Contract: my gold (ruler-gold)

For gifts of my gold and gold set aside for building. Names and shapes only. What must happen is in the entries. The gifts have their tests already (`tests/SmokeTest/LieutenantGoldGifts.cs`); new here are the four entries on gold for building: gold.building-whole, gold.building-guarded, gold.building-rest and gold.all-or-none. Their tests go into `tests/SmokeTest/BuildingGold.cs`.

- **The order**, as the lieutenant writes it: `{"do": "projects", "at": "<holding id>", "reserve": 50000, "keep": 10000}`. `reserve` is the whole amount that is to lie there. `keep` is what must stay in the purse (gold.keep when left out). The same order may say `queue`, `add`, `first`, `remove` (building ids) and `daily`.
- `deposit` and `withdraw`, which added gold and took it out, are gone. An order with one of them moves no gold, and its answer names the whole amount to say instead.
- **A gift** in the same answer: `{"do": "gift", "lord": "ruler", "target": "<lord id>", "amount": 50000, "keep": 10000}`.
- **How a test gives an order:** as `LieutenantGoldGifts.cs` does, in a domain of its own that finds the game's DLLs. `Lieutenant.Sent(n)` sends message n; `Lieutenant.Sent(n, true)` sends one whose words came from a file. The answer is a file `chat-n.json` with `chat`, `say`, `carry_out` and `orders`, read by `Lieutenant.ReadAnswer(path, realmId, out _)`. Then the queues are drained: `Background.DrainToUi` for the frames, `Background.DrainToMain` only while the game's clock is to run.
- An order that didn't come out of the lieutenant's answer goes through `Orders.FromAgent(order, (status, reason) => ...)`.
- **What a test reads:** my purse is `Hero.MainHero.Gold`; what lies at a holding is `Town.BoostBuildingProcess`; what waits for my yes is `Lieutenant.ProposalWords()`. The game's word on each order is a line in the channel's `receipts.log`, `chat-n.json order i (...): APPLIED.` or `REFUSED.` and the reason.
- An order that says only gold is REFUSED when none can be set aside. One that also says something about the buildings is APPLIED then, and its line says that no gold was set aside, and why.
- A garrison order is let through only where the lieutenant serves: `Bridge.Configs` holds an `AgentConfig { Realm, Kind = "lieutenant", Mode = "live" }` for the realm, and `Settings.Agent` is `"live"`.
- **A bare castle of the game's own type** needs: a `Settlement` registered under its id with `Town` and `SettlementComponent`, and a `Town` with `_isCastle`, `_ownerClan`, `Buildings` (an empty list), `BuildingsInProgress` (an empty queue) and its `Settlement`.
- The wording of a refusal is free. The facts an entry names must be in it.
