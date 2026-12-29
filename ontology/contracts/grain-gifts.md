# Contract: gifts of grain (grain-gifts)

For the grain.* entries. Names and shapes only. What must happen is in the entries and their notes. The wording of every line is free; the facts an entry names must be in it.

Two parts lean on this: the agents' order (below), and what my lieutenant's side builds on top, my own way of sending by hand and the lieutenant's order. All of it runs on the game's thread.

## The shared part: `GrainGifts` (static, internal)

- `GrainGifts.Has(Hero giver)`, an `int`: the grain (`DefaultItems.Grain`) in the inventory of the party he leads; 0 without one.
- `GrainGifts.Bar(Hero giver, Hero lord)`, a `string`: why this giver can't send this lord any grain now, whatever the amount; null when he can. It is quick and looks for no way, so a list of lords may ask it for each.
- `GrainGifts.Keep(double? asked, out string note)`, a `double`: the days of food an order holds back, from its `keep_days` (null: none given), within the limits of grain.keep-days; `note` says in words that a number was taken as the nearest limit, and is null when it wasn't.
- `GrainGifts.Look(Hero giver, Hero lord, int amount, double keepDays)`, a `GrainLook`: what sending would do. It moves nothing. `keepDays` 0 holds nothing back: that is my own hand's (grain.keeps-food).
- `GrainGifts.Send(Hero giver, Hero lord, int amount, double keepDays, string by, out string refusal)`, a `GrainLoad`: sends it, or gives back null and the reason. `by` is `"hand"`, `"lieutenant"` or `"agent"`. It asks everything anew, whatever a `Look` said before.
- `GrainGifts.OnTheWay`, a list of `GrainLoad`: all grain under way, there, back or waiting for its giver.
- `GrainGifts.Hour(double now)`: what falls due by that hour of the game is given, turned round or given back. The game calls it once an hour, before the hourly copy is taken.
- `GrainGifts.Reset()`: nothing is under way (a load begins). `GrainGifts.KeepForSave()`, a `JArray`, and `GrainGifts.AtLoad(JArray kept)` (null: none) take it over a save. In the game they go through `SaveMoment.Grain` into the field `grain` of the save's orders file (`CarryOn`).
- `GrainGifts.InSave()`, a `JObject`: `realms`, how much is under way of each realm by its id, and `mine`, how much of it is my own. It goes into the save's note (`History.NoteFor(save, hours, grain)`, field `grain`), and `History.Of(...)` gives it back as `Grain` (null: the note says nothing). What is told of a missing file: `CarryOn.NoFileForRuler(save, why, mine)`, `CarryOn.NoFileForAgent(why, realms)`, and with no agent switched on `CarryOn.GrainLost(save, why, mine)`; with 0 the first two say nothing of grain.

`GrainLook`:

| Field | |
|---|---|
| `Refusal` | null: it can be sent |
| `Has`, `CanSend` | the grain the giver carries, and how much of it may go with `keepDays` |
| `GiverDays` | the days his food lasts after it (`double.PositiveInfinity`: he eats nothing) |
| `Hours`, `ArrivesAt` | how long the way takes, and the full hour of the game at which it is there; `NaN` when no way was looked for or found |
| `LordDays`, `LordDaysAfter` | the days the lord's food lasts now, and with this amount more |
| `LordRoom` | how much more grain he can carry without being overloaded |
| `Coming` | grain others have sent him that is on its way already |

`Has`, `CanSend`, `LordDays`, `LordRoom` and `Coming` are filled in with a refusal too, as far as both lead a party.

`GrainLoad`: `Id` (`int`), `Giver` and `Lord` (hero ids), `GiverName`, `LordName`, `Realm` (id), `Amount`, `SentAt`, `DueAt` (hours of the game, to the minute), `ArrivesAt` (the full hour at which it is there, on the way back the one at which it is back), `Back` (`bool`: it turned round), `Mine` (`bool`: it was my own grain), `By`.

## The agents' order

- `{"do": "grain", "lord": "<giver>", "target": "<lord>", "amount": 40, "keep_days": 3}`, by ids or names as in every order; `then` may follow, as after a gift of gold. It goes through `Orders.FromAgent(order, (status, reason) => ...)`; `status` is `"applied"`, `"refused"`, or `"checked"` for an agent in shadow mode.
- It is no order for the giver: he keeps the one he holds.
- **For my lieutenant:** an order whose `lord` is `"ruler"` or my own id goes to `GrainOrder.ForRuler`, a delegate `string (AgentChannel.AgentOrder a, Kingdom realm, bool shadow, ref string status)`. It looks itself whether the order came out of my lieutenant's own answer to my words. While it is null, such an order is refused. A `target` that is me is refused in any case.

## For the checks

- They need the game's own types, bare, in a domain of its own, as in [ruler-gold](ruler-gold.md). Heroes who lead parties need more there than the gold checks have: `MobileParty` with its `Party`, `ItemRoster` and position.
- `GrainGifts.WayLength`, a `Func<MobileParty, MobileParty, double>`: the way's length in map units, `NaN` for none. In the game it asks the game's way-finder. A check sets its own.
- `GrainGifts.Eats`, a `Func<MobileParty, double>`: what a party eats a day. `GrainGifts.Room`, a `Func<MobileParty, double>`: the weight it can still carry. Both ask the game's models, which a bare campaign has not.
- `GrainGifts.InventoryOpen`, a `Func<bool>`.
- `GrainGifts.Besieged`, a `Func<Settlement, bool>`; in the game `Settlement.IsUnderSiege`. Where a lord is: `MobileParty.CurrentSettlement`.
- `GrainGifts.Tell`, an `Action<IFaction, string, string, string, bool>`: realm, kind, text, party id, and whether it only goes into the history. In the game it is `Notices.Order`. The kinds: `grain_sent`, `grain_arrived`, `grain_turned`, `grain_back`, `grain_lost`.
- Whether a line wakes an agent: `WakeRules.Sort(trigger)`, then `WakeRules.SortSelf(trigger, null)` for one that sets its own wakes, with a `Trigger { Kind, Text, Hours }`; `Lane` is then not `WakeRules.Now`.
- The game's message log: the event `InformationManager.DisplayMessageInternal`.
- grain.seen: `PartyRow.Grain` (-1: not known) and `PartyRow.GrainComing`, a list of `GrainDue { Amount, ArrivesAt }` or null, on the rows of an agent's own lords in the hourly copy. The lord's own page (`Facts`, `lookups/<id>.txt`) says both, also that of one who marches in an army (`Attached`, `ArmyLeader`), and his leader's page names him with both; `Text.When(hours)` is how an hour is written.
