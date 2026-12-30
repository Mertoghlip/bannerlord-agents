# Contract: safer orders (safer-orders)

For the entries of safer orders: orders.reach-*, .within-reach, .limit-*, .goes-home, .cant-come, .can-bring, .named-lost, .begin-*, .not-set-out; besiege.pull*, .storms-instead, .my-camp, .storm-allowed, .storm-not-begun, .food-home, .hungry-*; the new relieve.* and gather.*; reports.host*; wakes.pulled-back, .asked, .not-begun; lieutenant.limit-start, .food-start, .stand-start, .starts-*, .old-sieges. Names and shapes only. What must happen is in the entries and their notes. The wording of every line is free; the facts an entry names must be in it.

## The options

The agents write these names in their orders, so they never change. Each stands in the order's own file in `src/BannerlordAgents/Tools/Library/`, with the value and limits of its setting.

| Option | In | Setting |
|---|---|---|
| `pull_back` | `besiege`, `relieve`, `gather` | besiege.pull-back, relieve.pull-back, gather.pull-back |
| `near_hours` | `besiege`, `relieve`, `gather` | orders.reach-march |
| `food_home` | `besiege` | besiege.food-home |
| `ask_hours` | `relieve` | relieve.ask-hours |
| `stand_hours` | `gather` | gather.stand-hours |

- `engage` gets no `pull_back`: its `give_up_odds` is that limit already, weighed against those who could be in the fight. A limit from a front's card goes into `give_up_odds` there.
- `withdraw_on_relief`, `relief_hours`, `relief_radius`, `strike_at` and all `wait_hours` keep their names, values and meaning.
- Not options, but settings in code: `Safer.SeenHours` (orders.reach-seen), `Safer.LimitHours` (orders.limit-hours), `Safer.BeginHours` (orders.begin-hours), `Safer.BeginNearer` (orders.begin-nearer), `double`.

## Counting: `World`

- `World.WithinADay(string id, double hours)` and `World.WithinADay(PartyRow party, double hours)`, a `World.Reach`; `id` is a castle, town, village or party. Without `hours`: orders.reach-march.
- An enemy who fights at the siege of the place, or within 6 map units of it, is there: `Eta` 0. `ViewParty.With` and `ViewParty.Shut` (filled by `Views.Party`) say who marched with one last seen, and whether a siege shut him in then.
- `World.Reach`: `Lords`, `Men` (`int`), `Strength` (`double`): the enemies within reach; `Who`, a `List<World.Comer>`, the nearest in hours first (`Id`, `Name`, `Strength`, `Eta`, `SeenAgo`, `Doing`); `Ours` (`double`, orders.reach-ours); `Share` (`Strength` over `Ours`); `Defenders`, `DefenderMen` (`double`, `int`; 0 where nobody of ours besieges).
- An army counts as one `Comer` and with each of its lords in `Lords`.
- `Runner.PullBackOf(string party)`, a `PullBack` or null (he holds no order with a limit that counts now): `Limit`, `Share` (`double`, the higher of the two counts), `Hours` (`int`, how many hourly looks running it is met), `Reach` (the `World.Reach` of this hour), `Place`. Cheap: it reads what the hour's look of his order found.
- `World.HostNear(string place, double hours)`, a `Host` or null: the strongest host that could be at that place of ours within so many hours.
- `World.Hosts()`, a `List<Host>`, the strongest first, all there are. `Host`: `Id` (`int`, the same as long as it is the same host: the one that has most of its lords of the look before), `Place` (id of the castle, town or village nearest to it), `X`, `Y`, `Lords` (a `List<string>` of party ids), `Realms` (a `List<string>`), `Men` (`int`), `Strength`, `StrengthBefore`, `HoursBefore` (`double`), `Doing` (`string`), `OurPlace` and `OurPlaceHours` (our castle, town or village it could reach first), `OurCamp` and `OurCampHours` (the party id of the lord of ours who leads the nearest siege camp or army, and the hours to him; null and `NaN` for none). `HoursBefore`: how long ago `StrengthBefore` was. Both are `NaN` when nothing from before is known; for a new host `StrengthBefore` is 0.
- Settings: `Hosts.Near`, `Hosts.Lords`, `Hosts.Strength`, `Hosts.March`, `Hosts.Most`, `Hosts.Days`, `Hosts.Sample`.
- `HostBook`, one for each realm that has an agent: `HostBook.Note(World w)`, called once for each hourly picture; `HostBook.KeepForSave()`, a `JObject`; `HostBook.AtLoad(JObject kept)` (null: none); `HostBook.Reset()`. In a save's orders file: the field `hosts`.
- `SightBook`, for orders.sightings-kept, the same way (`HostBook.Note` calls its `Note`, `HostBook.Reset` its `Reset`): `Note(World w)`, `KeepForSave()`, `AtLoad(JObject kept)`, `Reset()`; in a save's orders file the field `sightings`.
- `Hosts.Lines(World w)`, a `List<string>`: the part of the report, one line for each host named, then one that counts the rest. Empty when there is none. The heading in the report is `ENEMY HOSTS`; where agents read files instead, the lines stand with the enemies.

## What an order can ask (the language)

For our orders and for those an agent writes. `x` is a place or a party, `h` a besieged castle or town of ours.

| Function | Gives |
|---|---|
| `reach_strength(x, hours)`, `reach_men(x, hours)`, `reach_count(x, hours)` | `Strength`, `Men`, `Lords` of `WithinADay` |
| `reach_side(x, hours)` | `Ours` |
| `reach_text(x, hours)` | the nearest of them in words, with hours and place, and the defenders apart |
| `lords_can_come()` | how many of the order's lords are there or can still come |
| `lost_text()` | those who can't, with why; `none` when all can |
| `can_bring(h)`, `can_bring_odds(h)` | the strength of orders.can-bring; their side as a share of it |
| `relief_line(h)` | the line of relieve.asks, for the lord who speaks for all whose `relieve` orders wait there; where none does, for a lord whose order an agent wrote and who waits there; `none` for every other |
| `food_past_home()` | the days of his food left after the way to `nearest_own_fort()`, grain on its way counted |
| `my_camp(x)` | whether the human player leads the siege camp at x |

Each gets a line in `ToolDef.cs` and in `docs/TOOLS.md`. Existing functions keep their answers; `could_reach` and `relief_coming` count otherwise and stay.

## Orders that didn't begin

- Asked by the runner for every order in force, ours and an agent's own. `Runner.NotBegun(ToolInstance t, World w)`, a `string`: what holds him, `""` when it isn't known, null when the order has begun, isn't due or is never meant.
- Kept with the run in a save: `begin_told`, `begin_from` (the distance to what the order names when it was given). A run without these fields is an order from before (orders.as-they-were).

## Messages

- Each goes out as an order's other messages do (`Brain.ToolNotice`), and carries beside its text: its kind (`Notice.News`, `Trigger.News`; null for every message from before), `Party` (our lord), `Place`, and `Reason`, one short word (null: none). In an order's file a rule names them beside its `poke`: `"news": "pulled_back", "reason": "near"`.
- The kinds, with their reasons: `pulled_back` (`near`, `relief`), `gather_broken_off` (`near`), `relief_asks` (`waited`, `out_of_reach`), `not_begun` (`fight`, `raid`, `shelter`, `siege`, `army`, `food`, `help`, `no_way`, `nobody_came`, `unknown`), `storm_not_begun` (`guard`, `realms`, `rule`, `leader`), `storm_begun`, `camp_attacked` (no reason; `Party` is the camp's leader; once for each battle in `Snapshot.Battles` at a place besieged by the realm, unless it is its own storm), `lord_lost`, `went_home` (`stood`), `hungry_home`.
- `WakeRules.Sort(trigger)`, then `WakeRules.SortSelf(trigger, null)` gives the lane by the kind: `WakeRules.Now` for `pulled_back`, `gather_broken_off` and `camp_attacked`; `WakeRules.Wait` for `relief_asks`, `lord_lost`, `went_home` and `hungry_home`; `WakeRules.Digest` for the others.
- The word of relieve.held-by-limit is an order's message without a kind. How strong those within reach are (besiege.pulls-back) stands in the answer to the order: `Runner.TakeReceiptNote(int id)`.

## Going home

- An army that is given up or has stood long enough breaks up through `Runner.BreakSink` (an `Action<int>`, given the run's id once, before its leader goes on guard). The game's side of it, `Orders.BreakArmy`, lets each of its lords go by himself as orders.over does (`Orders.OutOfArmies`); it needs a running game, so a check can see only the call, and the names in the message.
- The lords still on their way to it by a `join` order go home through `Runner.ThenSink`, each with a guard order for his own run, as its leader does.
- With the player's party (`Snapshot.PlayerParty`) in the army, `BreakSink` isn't called and the message says that it stays together.

## My lieutenant's starting numbers: `OrderStarts` (static, internal; it needs no game)

- `OrderStarts.PullBack`, `OrderStarts.FoodHome`, `OrderStarts.StandHours`, `double`.
- `OrderStarts.Fill(string tool, IDictionary<string, double> options, bool lieutenant)`, a `List<string>`: the names of the options it put in. `options` holds only what the answer named. It is called for an order as it is given and for each next order in it, by `Orders.FromAgent` for an order with `AgentOrder.OfLieutenant`: true for one out of a file named `chat-N.json`, where my lieutenant's answers lie, and where it is set. No other agent's order is one, also not one of an agent that rules my realm.
- What it put in counts as part of the order (`ToolOrder.Settings`), so the answer, the proposal and the list of orders show it.
- `CarryOn.SiegesWithoutLimit()`, a `List<string>`: a line for each siege of lieutenant.old-sieges, once. In `chat.json`: `sieges_without_limit`, null when there is none.

## For the checks

- An order runs on a made-up world through `Runner`, an hour at a time, as in `tests/SmokeTest/RelieveOrder.cs` and `OrderBesiege.cs`: `Runner.MoveSink`, `ReleaseSink`, `ThenSink` caught, the messages read as there.
- Places, lords and sight as there (`PartyRow`: `X`, `Y`, `Strength`, `Men`, `Speed`, `InSettlement`, `Besieging`, `InBattle`, `ArmyLeader`, `FoodDays`, `GrainComing`; `Spottable` false: nobody sees him). One seen earlier: a world in which he is seen, then one in which he isn't.
- `World.WithinADay`, `World.Hosts` and `Hosts.Lines` need no order: a `World` made of a snapshot is enough. Growth: `HostBook.Note` with one world after another.
- How strong and how near is far enough from a limit for a check: at least a tenth above or below it, and an hour of march from `near_hours`.
- An order from before: `Runner.Resume` with a record as `Runner.Export` wrote it before, without the new options and fields.
- To look at with own eyes, no check: Nanduhirion (Spring 18 to Summer 6, 1091), Dol Guldur (Spring 18 to 20, 1090) and Dale (Summer 15 to 17, 1091) from the recorded hourly pictures.

## Where it is built

- `besiege.json`, `relieve.json` and `gather.json` belong to the units order-besiege, order-relieve and order-gather: the entries on their options and endings join these units.
- New units for the rest: **safer-count** (`World.cs#safer-count`, `Hosts.cs`): orders.reach-*, reports.host*; **orders-begun** (`Runner.cs#orders-begun`): orders.begin-*, orders.not-set-out, gather.nobody-comes, besiege.storm-allowed, besiege.storm-not-begun, orders.named-lost; **order-starts** (`OrderStarts.cs`): lieutenant.*-start, lieutenant.starts-*.
