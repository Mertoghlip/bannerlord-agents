# Contract: ten more orders

For order-engage, order-hunt, order-shadow, order-raid, order-follow, order-leave, order-gather, order-recruit, order-garrison and order-reserve. Names and shapes only. What must happen is in the entries.

- Each is one file in `src/BannerlordAgents/Tools/Library/`, in the language of the orders, which the module's own checker accepts. A test starts it through `Runner` on a made-up world, as `tests/SmokeTest/RelieveOrder.cs` does, and sees the moves it gives, the messages it sends and how it ends.
- The agents write these names, so they never change:

| Order | Kind | Given at or for | Options (their numbers are in the settings) |
|---|---|---|---|
| `engage` | move | `target`: an enemy lord | `give_up_odds` (engage.give-up-odds) |
| `hunt` | tool | `target`: an enemy lord | `lose_hours` (hunt.lose-hours), `bigger_ratio` (hunt.bigger-ratio) |
| `shadow` | tool | `target`: an enemy lord | `keep` (shadow.keep), `report_hours` (shadow.report-hours), `lose_hours` (shadow.lose-hours) |
| `raid` | tool | `at`: an enemy village | `reach_hours` (raid.reach), `avoid_ratio` (raid.avoid-ratio), `avoid_hours` (raid.avoid-hours) |
| `follow` | move | `target`: a lord of ours | none |
| `leave` | move | nothing | none |
| `gather` | army | `at`: a friendly holding, `lords` | `wait_hours` (gather.wait-hours) |
| `recruit` | move | `at`: a friendly holding | `max_days` (recruit.max-days) |
| `garrison` | tool | `at`: a friendly castle or town | `stay_inside` (garrison.stay-inside), `idle_days` (orders.idle-days) |
| `reserve` | tool | `target`: a lord of ours | `keep` (reserve.keep), `away` (reserve.away) |

- **Endings:** `free` when the order was carried out, and when it lost sight of its enemy for good; `fail` when it failed or was broken off, also when its place is lost; `hold` when it leaves its lord standing. An enemy who is gone ends his order as `free`, a lord of ours who is gone as `fail`. What each ending then does (the next order, going on guard, telling where) is the unit order-any, built apart from this one: a test here looks at the ending and at the order's own message, not at what follows.
- "The agent is told" is a message by the order (`poke`), or for the moves that end on the game's side the message they already send. The wording is free; the facts an entry names must be in it.
- What holds under any order (danger, food, help) is not part of these units, nor how a fight is weighed: `fight_odds` and the others are asked as they are. A test keeps enemies and hunger away where they aren't the point, or switches them off as the other smoke tests do.
- **`gather`:** the next order (`then`) is what the army does once it has gathered. It ends as `hold` either way: the next order starts, or the army stands ready.
- **`garrison` with `stay_inside` 1:** that help and food don't take him out is order-any's part, which looks at the option. This unit's part is that the order itself never takes him out, and its two messages (garrison.no-matter-what).
- **`garrison`, leaving a place that wouldn't hold:** the test for "hold" and for "an enemy comes" are the questions `would_hold_within` and `marched_on`.
- **`reserve`:** the lord rides to a fight by the rule for help alone. The order itself gives only the move that keeps him by the lord he backs.
- What the moves themselves do (`tour`, `raid`, `follow`, `engage`, the gathering of an army) is code that no unit builds yet. Where an entry about them already holds, nothing changes; where it doesn't, say so in the report and, if it is a small change, make it.
- A new question an order must be able to ask may be added to the language. It gets a line in `ToolDef.cs` and in `docs/TOOLS.md`, and existing questions keep their answers.
- Texts for the agents (`about`, `calls_back`, the options' words, the lists in `agent/`) say what the order now does. Facts only, no advice.
- **"Near him" for a raider** (raid.pulls-back) means within `avoid_hours` of his own march, and nobody farther who could join later. **"In as many as he can reach in a day"** (recruit.where) sets no limit of its own: he recruits in every place he gets to.
- **Food runs low** (garrison.no-matter-what) by the measure of orders.food.
- If nobody has come when `gather`'s time is up, the leader goes on alone.

## Settled between builder and tester (Dec 24)

- **`fail` as well:** engage giving up a chase, a raider who gives up on the way to a later village, a garrison lord leaving a place that wouldn't hold.
- **Once the battle has begun,** engage goes on like hunt: neither the odds, nor the chase hours, nor lost sight ends it.
- **What is told at a break-off:** one message with the lord, the enemy (garrison: the place) and, for engage and hunt, the odds or both strengths as `fight_odds` and `fight_side` give them in that hour. A message that no entry asks for is a fault: none for losing sight for a while (shadow has its own rules), for the next village, for a reserve who can't help, for arriving in garrison, for following or stepping out.
- **raid:** a village that is looted already, or no longer an enemy's, leaves nothing to raid there. **Forces near him** are measured as in guard.danger: all enemy lords and armies within the hours together, or the strongest band with those who could join it, whichever is worse, never their sum; a village's militia doesn't count. At exactly the bar he gives up. Once he is raiding that village, no force ends the order, and none is told of.
- **gather:** orders.place-lost holds for its meeting place until the army has formed. The reminder is a message in the first hour. "In full" names the next order, its place or enemy, the options given with it and its own next order. Lords who march first count as coming. An army that breaks up before the time is up is `fail`; "goes on alone" is for the time running out.
- **recruit** in a siege (recruit.in-a-siege) is decided on the game's side, by `OrderRules.TourStays(string here, bool besieged, string named, bool onward)`: `here` the castle or town he is inside (null: none), whether it is besieged, `named` the first place his order names, and whether his tour has gone on from that place. True: he stays where he is. An order that names another place, to which he hasn't been yet, takes him out (orders.out-of-a-siege).
- **recruit** goes on elsewhere when its first place is lost. The end after `max_days` stands in the order's own file, counted from the hour the order was given.
- **hunt:** "can't catch him" is judged by the two speeds alone, equal ones included, and told once in the whole order.
- **shadow:** the hours to the next report run from the last report of any kind. An enemy who headed nowhere and now heads for a place counts as turning. Out of sight from the start: no "lost sight" is told, the first sight brings the first report, and the full time without any sight ends it as `free`. shadow.turns-on-him is built and tested with order-any: "comes at him" is an enemy marching to attack him, and one who only gets nearer makes him step back; "about to fight another enemy" is another enemy who could reach him within the danger hours, and the one he trails counts then if he could join that fight.
- **garrison:** he gives a weak place up on his way there too. With `stay_inside` 1 he rides in as long as no siege has begun. The order ends also when no other holding would do; where he goes then is order-any's part. With `stay_inside` 1, "wouldn't hold" is told once, when the enemy marches or else when the siege begins, and again only for a new enemy or a new siege. A siege under way when he gets the order inside is told at once. A place that falls is told as lost, not as a siege that is over.
- **"Wouldn't hold"** for a lord who leaves or gives up a place is asked against the enemy who marches on it (guard.marched-on), with those who march in his army. An army that stands near or marches elsewhere doesn't count, however strong. `would_hold_within` counts everyone near, so this needs a question of its own.
- **A place whose defenders we can't see** (an ally's, out of sight) is never called weak, so nobody leaves it for that. Nor does it count as one that would hold when a lord looks for a shelter.
- **"From the second hour on"** is the look one hour after the order.
- `gone(p)` follows orders.gone: an enemy whose realm is no longer at war with us is gone.
