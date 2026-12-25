# Contract: harass, defend and besiege

For order-harass, order-defend and order-besiege, one after another. Names and shapes only. What must happen is in the entries.

- Each is one file in `src/BannerlordAgents/Tools/Library/`, in the language of the orders, which the module's own checker accepts. A test starts it through `Runner` on a made-up world, as `tests/SmokeTest/RelieveOrder.cs` does, and sees the moves it gives, the messages it sends and how it ends.
- **Endings:** as for the ten orders and order-any: `free` when the order was carried out, `fail` when it failed or was broken off, `hold` when it leaves its lord standing. An end can name where he goes on guard with `guard_at`. What an ending then does is order-any's part.
- "The agent is told" is a message by the order (`poke`). The wording is free; the facts an entry names must be in it. A message that no entry asks for is a fault.
- What holds under any order (help, food, leaving a weak place) is not part of these units, nor how a fight is weighed.
- A new question an order must be able to ask may be added to the language. It gets a line in `ToolDef.cs` and in `docs/TOOLS.md`, and existing questions keep their answers.
- Texts for the agents say what the order now does. Facts only, no advice.

## harass

| | |
|---|---|
| Kind, given at | tool, `at`: an enemy castle or town |
| `lords` | the lords the order names for his group |
| `places` | his post, a castle or town of ours; only the first counts; may be left out |
| Options (their numbers are in the settings) | `radius`, `standoff`, `reach_hours` (harass.reach), `strike_below`, `enough`, `keep_hours`, `raids`, `raid_below`, `shelter_at`, `withdraw_at`, `withdraw_hours`, `min_ranks`, `keep`, `storm_margin`, `idle_days` (orders.idle-days) |

The moves a test sees: `patrol` round the place with its two distances, `toward` a lord of his group, `engage` an enemy, `raid` a village, `enter` a shelter, `shadow` the camp's leader at `keep`, `besiege` the place when he joins the camp.

### Settled for harass (Dec 25)

- **His group's strength** (harass.goes-home) is that of all its lords who lead a party, wherever they are, an army counted once.
- **The enemies who could reach the place** (harass.goes-home, harass.comes-back) are the enemy lords and armies who could be there within harass.reach. Bands don't count, nor does the garrison.
- **The set time** of harass.goes-home runs on whatever he does meanwhile, also in shelter. "Got to the place" means that he has once been within his area's radius of it.
- **Going on guard** after harass.shelter-ends is at his post too, if the order names one.
- **Endings:** harass.falls-back, harass.goes-home and harass.shelter-ends end the order as `fail`; harass.ends ends it as `free`, with `guard_at` the place if it is ours, otherwise his post.
- **While we besiege the place,** harass.stays-at-siege switches off raids and harass.goes-home. Sheltering, falling back and harass.shelter-ends hold there as anywhere.
- **harass.after-siege** also for one who was in a camp given up for a fight elsewhere: he helps there, then harasses again. His order doesn't end with the siege.
- **At the place,** for harass.stays-close and for closing up, means within harass.strike-area of it, and out in the open. A lord of the group who shelters isn't there.
- **Several enemies he could strike:** the weakest first, together with those who could join him. One he leaves alone for a while doesn't keep him from the next. An enemy inside walls isn't struck.
- **On a chase** the danger that sends him into shelter is that of the others, measured against our side in that fight. The one he chases works only through harass.chase-ends.
- **A chase also ends** when the enemy gets behind walls. However he gives a chase up, he leaves that enemy alone for the six hours of harass.chase-hours; losing sight of him isn't giving up.
- **At a bar exactly:** he strikes at harass.strike-below, shelters at harass.shelter-at, gives up at harass.withdraw-at, chases on at guard.break-off, and stays out of the camp at harass.storm-margin.
- **"Our side there"** (harass.raid-below) is he and those of his group who could be at the village within `join_hours`.
- **In our camp** he takes no shelter; at his post beside it he does.
- **Lords who come to relieve the place** may be struck beyond harass.strike-area when they head for it, up to harass.leash, since a chase beyond it is given up.
- **harass.comes-back:** the danger to him is looked at half as far ahead again, as for a guard. The set time counts from the hour he began to shelter, also when he changes his shelter.
- **His shelter:** if it is lost or besieged before he is inside, he picks the next one by the same rule. If it wouldn't hold against an enemy marching on it, orders.leaves-weak-place holds: a better one, or he stays. If it is besieged with him inside, he goes at the camp by guard.comes-out, the bar being his `strike_below`, and stays otherwise.
- **`caution`** stays an option of this order. When it is lower than `shelter_at`, it is the bar; at 0 only `shelter_at` counts. The rule for shelter under any order doesn't act beside his own.
- **The ranks** are looked at also in shelter and at our siege.
- **What comes first:** the order's end, danger, our siege of the place, going home, closing up, strikes, raids. Going home is looked at each hour, also while he closes up, chases or rides to a raid.
- **Closing up** ends as soon as he is within harass.keep-hours of the nearest of them.

## defend

| | |
|---|---|
| Kind, given at | tool, `at`: a holding of ours, a village too |
| `places` | his loop, friendly holdings in order; left out: the holding, then its villages, the nearest first |
| `lords` | the other lords of his group |
| Options (their numbers are in the settings) | `reach_hours` (guard.reach), `stay_hours`, `start_stop`, `turn`, `strike_below`, `shelter_at`, `days` (guard.food-days), `enough`, `stay_inside`, `idle_days` (orders.idle-days) |

The moves a test sees: `goto` a stop, `hold` there, `recruit` its volunteers, `engage` an enemy, a band, a hideout or the camp's leader, `supply` the holding (his ride in with his spare food, and the trips for food), `enter` a shelter.

### Settled for defend (Dec 25)

- **Endings:** guard.ends and guard.moves-on end the order as `fail` (orders.place-lost). After guard.moves-on the holding he gave up isn't the one he goes on guard at.
- **An enemy marching on the holding** (guard.first-things, guard.stands-siege): whether he "can't strike him by his bar" goes by the odds alone, or because he leaves him alone for a while. When the odds allow it he strikes him by the rule for strikes, as soon as that one is in his area and within his reach, and only if he is needed. Until then, and when others go, he keeps to his loop.
- **A holding without walls** (a village) is never ridden into for a siege, nor given up for one: an enemy marching on it is one more danger.
- **He rides in** (guard.stands-siege) also out of a shelter elsewhere, once for each time an enemy marches. If the enemy turns away before he is inside, he goes back to his loop.
- **guard.nowhere-better** is asked where he would go on guard. One who stands a siege for want of anything better is told of once, until no enemy marches on the holding or besieges it any more.
- **A siege of the holding** (guard.siege-shelter): the reasons are that the odds are too bad, that he has too few men, that he is only just out of shelter, and that the camp is out of our sight. That he goes at the camp, and that he stands the siege inside, is told the same way: once for each siege, unless it changes. The end of a siege isn't told.
- **Besieged inside the holding,** he comes out at the camp as soon as his bar allows (guard.comes-out), but not with too few men (guard.not-fit).
- **guard.look-again:** in an hour he weighs the four weakest of a kind (lords and armies, hideouts, bands) that he doesn't leave alone. Those whose odds are too bad he weighs again two hours later. One who isn't needed against an enemy (guard.enough-go) looks again each hour.
- **A siege camp** that is too strong for him, or that he broke off from, all guards of the place look at again in the same hours, every two (together.guards-same-hours). What ends a chase (no closer, out of his area, out of his reach) doesn't end his ride to it.
- **"Weakest"** is, for lords and armies, together with those who could join him, and for bands and hideouts by their own strength.
- **On a chase** the danger that sends him into shelter is that of the others, measured against our side in that fight. The one he chases works only through guard.weighs-again and guard.chase-ends. A camp he goes at is left when the odds pass the bar for breaking off.
- **A chase also ends** when the enemy gets behind walls. He then leaves him alone for the same six hours.
- **A stop** that is besieged or no longer friendly is left out at once, and he doesn't set out for it on later rounds. A group's turn at the volunteers moves on by the stops left out as well.
- **His shelter** elsewhere: if it is lost or besieged before he is inside, he picks the next by the same rule. If it wouldn't hold against an enemy marching on it, orders.leaves-weak-place holds: a better one, or he stays. If it is besieged with him inside, guard.comes-out holds there too. If he can reach none before the enemy, he makes for his holding, or for the nearest castle or town if his holding has no walls or is besieged.
- **The set time** of guard.comes-out counts from the hour he began to shelter, also when he changes his shelter.
- **An ended order** whose lord holds for want of a holding to guard has no rules of its own any more: he shelters by orders.shelters, with his order's `caution`. So for harass.
- **`caution`** as for harass: when it is lower than `shelter_at`, it is the bar; at 0 only `shelter_at` counts. The rule for shelter under any order doesn't act beside his own.
- **Food:** "looks again two days later" holds for a trip that is too long and for one that adds too little. Neither is told. Begun under half of the mark, the trips go on one after another until guard.food-enough; after one that brought next to nothing he waits 12 hours. The holding's food is that of its stores, without what the lords inside carry. A siege, an enemy marching on the holding, danger and an enemy to strike break a food trip off.

## besiege

| | |
|---|---|
| Kind, given at | tool, `at`: an enemy castle or town |
| `lords` | the lords he waits for |
| Options (their numbers are in the settings) | `wait_hours`, `relief_ratio` (besiege.tell-at), `relief_radius`, `storm`, `engines`, `trebuchets`, `fire`, `storm_engines`, `storm_ratio`, `storm_guard` (besiege.guard-share), `storm_whole_realm` (besiege.whole-realm), `storm_on_relief` (besiege.storm-at), `withdraw_on_relief` (besiege.withdraw-at), `relief_hours` |

The moves a test sees: `near` the place, `hold` near it, `besiege` it, `enter` the place he withdraws to. The storm rule and the engine rule of the camp's leader go to `Runner.StormSink` and `Runner.DrillSink`, as today.

Two plain functions, for the engines and the storm:

- `SiegeDrill.Attacker(view, rule, againstMe, rolledOut, enemyActive, out rollNow)`, as today: what the camp builds, rolls out or takes back next, on plain values.
- `SiegeDrill.Storms(rule, wallsDown, againstMe, enemyActive, fireInPlace, towers, ram, out why)`: whether a camp whose storm waits for the walls (`storm` 3) storms now. `towers` and `ram` are those built and in place.

### Settled for besiege (Dec 25)

- **Endings:** the place taken, or no longer an enemy's, is `free`; a camp of ours that stood and is gone is `fail`. That is an hour after it was first seen gone, so that one hour's gap in the picture ends nothing. For a lord still on the march or waiting near the place, such a camp counts only if it stood in his order's second hour or later: a siege handed from one lord to another doesn't end the new lord's order. After besiege.withdraws the order ends as `stop`, with `guard_at` the castle or town he is in. A camp given up to help elsewhere is order-any's.
- **besiege.other-refuge:** while he holds for want of a castle or town of ours, the order goes on, and he marches to one as soon as there is one. "Our nearest" means our own realm's.
- **Before our camp stands,** both besiege.warned and besiege.holds-off count besiege.side-before. He holds off also after he has set out for the walls. The wait for named lords doesn't begin anew then.
- **Told to the camp's leader only** (besiege.leader-decides): the storm at its bar, the storm guard, the question about whole realms, and besiege.engines-hold. Another lord's order says and decides nothing about them. `Runner.Decider(snapshot, realm, place)` gives the party whose order decides, none where the leader has no siege order. Then the agent is told once (besiege.unled-told), by the strongest lord there who has one: once for the camp, whoever leads it or grows stronger later, also after a load. besiege.leaderless is a proposal: only with `Settings.StrongestDecides` on, which is off by default, does another lord's order decide instead: that of the lord who decided there in an hour before (as its leader, or chosen by this rule), while he is in the camp with his order and also when another grows stronger; if there is none, that of the strongest. Within an hour the choice stays open, so that of several orders given together the strongest lord's counts, not the first one given (`SiegeDrill.Decider(leader, camp, strength)` is the game's side of it, on plain values).
- **The storm guard** is looked at from two hours before the preparations are done. What the game is told of it is `StormRule.Hold`, through `Runner.StormSink`, for every siege order of ours there (besiege.guard-goes-on), and after a load at once (besiege.after-a-load).
- **besiege.storm-engines** counts the engines that stand in their spots and work, not those in reserve or on their way: `SiegeDrill.Standing(view)`.
- **besiege.asks-first:** an answer is a change of one of that order's storm settings (`storm` and those whose names begin with `storm_`): by an adjust, or by the order given again. A change of anything else is no answer. Until then the agent is asked again every 24 hours. The question about the place's own realm and the one about other realms are two questions.
- **A camp told not to storm** (`storm` 2) asks nothing, and no drill ends in a storm. A bar for storming (besiege.storms-at-bar) that the order gives as well still counts: once the relief has met it, the camp has been told to storm, and asks by besiege.asks-first when that question holds the storm.
- **The drill** (besiege.engine-drill): first the trebuchets, each into reserve when it is finished; once enough of them wait there they roll out together; then the two towers and the ram. A trebuchet that falls is built again before anything else.
- **When I defend in person** and `fire` is 1: after the trebuchets, four fire onagers also go into reserve, and only then do the trebuchets roll out. Once none of my engines works, the onagers take the trebuchets' places one by one, so that at least three engines keep firing: none goes to the reserve while another is still on its way to its spot. Then come the towers and the ram. The camp storms once both stretches of wall are down, none of my engines works and four fire onagers stand in place.
- **besiege.quick-storm:** with `engines` 2 and `storm` 3 the camp storms once both towers and the ram are built, or once the walls are down.
- **besiege.engines-hold:** the days run from the hour the camp's throwing engines are rolled out and mine still work. The agent is told once. "My engines" are those of a place I defend in person, as in besiege.fire-onagers: only there does the camp hold its storm for them.
- **`relief_told`:** "grown by half our side's strength" is measured from the strength it was told of last.
