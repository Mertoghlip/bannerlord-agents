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
- **harass.comes-back:** the danger to him is looked at half as far ahead again, as for a guard. The set time counts from the hour he began to shelter, also when he changes his shelter.
- **His shelter:** if it is lost or besieged before he is inside, he picks the next one by the same rule. If it wouldn't hold against an enemy marching on it, orders.leaves-weak-place holds: a better one, or he stays. If it is besieged with him inside, he goes at the camp by guard.comes-out, the bar being his `strike_below`, and stays otherwise.
- **`caution`** stays an option of this order. When it is lower than `shelter_at`, it is the bar; at 0 only `shelter_at` counts. The rule for shelter under any order doesn't act beside his own.
- **The ranks** are looked at also in shelter and at our siege.
- **What comes first:** the order's end, danger, our siege of the place, going home, closing up, strikes, raids.
