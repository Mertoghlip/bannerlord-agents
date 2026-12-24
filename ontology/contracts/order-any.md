# Contract: what holds under any order

For the unit order-any. Names and shapes only. What must happen is in the entries.

## Whom it holds for

- Every lord of ours whom an order holds, one of mine or one an agent wrote itself, also when his order has ended and left him standing. After a save is loaded the same holds for him as before it, a lord left standing too.
- Not for a lord marching in another's army (his leader's order moves him), for my own party, or for a lord the agent hands back to the game itself (`release`, `leave_to_ai`).

## How an order ends

The endings an order's file can name stay as they are, since agents write them too:

| `end` | Means | Then |
|---|---|---|
| `free` | carried out, or lost sight of its enemy | his next order starts; without one he goes on guard |
| `fail`, `stop` | failed, or broken off | he goes on guard, and a next order doesn't start |
| `hold` | leaves its lord standing | his next order starts; without one he stands |

- **A place that is lost** (orders.place-lost) ends the order as `fail`, also in goto, rest and sell, which say `free` today. supply has its own rules for that.
- **An order aimed at one lord:** an enemy who is gone ends it as `free`, a lord of ours who is gone as `fail`.
- **He goes on guard** is `Runner.ThenSink(id, {"do": "defend", "at": <the holding's id>})` with nothing else set. From then on he is under that guard order like any other. If none of our holdings will do, he holds where he is and the agent is told that.
- **An end can name the holding:** `"guard_at"`, an expression, beside `"end"`. It is taken when it is a holding of ours that orders.goes-on-guard allows; otherwise the nearest is. `ToolDef` checks it like any other expression.
- **Nearest** is the one he reaches soonest at his own pace.
- **The one he has just given up** is the holding he leaves by orders.leaves-weak-place, or by a guard's or a garrison's own rule for the same.
- **The agent is told** once: a message that says why the order ended and where he goes on guard. If the order sends a message of its own when it ends, the rest is added to that one. Wherever the agent sees its lords and their orders, such a guard is shown as what it is, not as an order it gave.
- **`Runner.ReleaseSink`** is left for a realm that no agent serves any more and for the agent's own `release`. Whatever else calls it today puts the lord on guard.

## Each hour

- What holds under any order is looked at before the order's own rules, a guard's too, and in the order of orders.which-first. A test sees what a lord does by the move he is given: `engage` a party on the enemy's side of a fight (he helps), `enter` a place or `toward` a spot (he shelters or keeps away), `buy` (food); and by the messages.
- **"Set out together with others"** (orders.attack-together): his present move goes at that enemy, and at least one other lord of ours who isn't riding with him counts him there.
- **"Half of the camp or more"** (orders.help-from-camp) goes by strength.
- **Inside a place where he took shelter, and it is besieged:** "his bar" for going at the camp (guard.comes-out) is guard.strike-below for a lord whose order has none.
- **An enemy marches on a place** (guard.marched-on) for a lord whose order has no reach of its own: with guard.reach as it stands in the settings.
- **"Unless his order says that he stays"** (orders.leaves-weak-place) is the option `stay_inside` at 1. The orders `defend` and `garrison` have rules of their own for this; until their units are built, they do as today.
- **"An order to stay no matter what"** (orders.all-help) is a `garrison` order with the option `stay_inside` at 1, however the option came to that value. Neither help nor shelter nor food moves its lord.
- **Food runs low** (orders.camp-food) by the measure of orders.food. Told once, and again only after he has had more.
- **Where no shelter can be reached** before the enemy is there, he keeps away in the open as today.

## The questions an order can ask

The names stay, since the agents write them: `fight_odds`, `fight_side`, `side_strength`, `fight_hours`, `threat_within`, `threat_besides`, `strength_out`, `would_hold`, `would_hold_within`, `in_person` and the rest. In a fight in the open they count by orders.our-side, orders.their-side, orders.odds and orders.bandit-fight, and danger by guard.danger and guard.side, so that a lord's own order, the rule for help and the rule for shelter never give three answers about one fight. At a siege camp of ours, relief-together stays as it is. A fight with the human player in person stays as it is.

The options every order takes stay too: `caution` (orders.caution), `join_hours` (orders.join-hours), `danger_hours`, `danger_radius`, `unseen_floor` and `garrison_floor`; where no entry speaks of one, it does what it does today.

## What comes with it

- The relieve order is built again for relieve.afterwards. Its file changes only where the order ends.
- The nine simple orders keep their files but for that ending. A lord whom goto or leave left standing rides to help like any other and goes back afterwards.
- Every text that tells an agent what a lord does when his order ends, who rides to help, who is left out and what comes first: `Library.Text`, the instructions in `agent/` and `agent/facts-only/`, the messages, and docs/TOOLS.md. Facts only, no advice.
- Checks that hold the older rules are listed in the report, each with the entry that changed it, and not touched.

## Outputs

Stretches of `src/BannerlordAgents/Tools/Runner.cs` between `// ontology:begin any-order` and `// ontology:end any-order`. What must change outside them is part of the build and is listed in the report.

## Rules that still wait

Only orders.target-danger, whose last sentence is new: the option `help_back_at` on every order, offered and kept like `caution`, with the value and limits of orders.help-back. It is the odds of the fight he rides to (orders.odds); above it he turns back and his order goes on, and at 0 he never does. The option of the rider's own order counts, and the agent is told when he turns back. Build it so that it can be taken out alone.
