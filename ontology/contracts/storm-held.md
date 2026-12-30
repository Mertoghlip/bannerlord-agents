# Contract: what is said of a held storm (storm-held)

For besiege.held-said and besiege.held-why. Names and shapes only. What must happen is in the entries and their notes. The wording is free; the facts an entry names must be in it.

- A siege is a `SiegeRow` in `Snapshot.Sieges`, its order a tool in force: `besiege`, given and run as in `OrderBesiege.cs`. What holds a storm there: the storm guard (`storm_guard`), the question about whole realms (`storm_whole_realm`), and, after a load, that the order hasn't weighed a storm yet.
- **The report's line:** `Views.Clocks(snapshot, realm, sees, allies, items)` gives a line for each siege (part SIEGES AND BATTLES of the report), and with it a `ClockItem` in `items`: `DecidedAt`, the hour the siege is decided, by a storm or by hunger. A held storm gives none; hunger still does.
- The line comes from `Forecast.SiegeText(snapshot, siege, clock, ours, stormNow, known)`, with `clock = Forecast.Siege(siege, hours, rule)`. The rule is a `StormRule`: `Mode`, `Now`, `Hold`, `HoldWhy`, and new `HoldBy` (what holds it, in a few words) and `HoldEnds` (what would end it). `clock.Held` is that rule while it holds the storm, else null; `clock.RuleStormAt` stays the hour the order's own rule would be met.
- The rule the report goes by is the one the game goes by: `Runner.StormSink(party, rule)` hands it to the game, each hour and whenever the order's numbers change. `Runner.StormRuleGiven(party, snapshot)` gives the same one back.
- While a storm, or another battle at the camp, is being fought (`Storming`, `CampBattle`), nothing is said to be held.
- **The war room** repeats the siege's own clock in an answer on a battle there (`RouteTool.SiegeClockOf(place)`): from the report's line, up to the bracket with the besiegers' strength. What is said of the hold stands before that bracket, in one sentence with the rule's ("Your storm rule: ...; but the storm is held now by ..."), and is repeated whole.
- Of another realm's camp an agent learns nothing of this: neither that its storm is held nor by what rule it goes.
