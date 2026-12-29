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

## Turning back from a fight he rides to help in

The option `help_back_at` on every order, offered and kept like `caution`, with the value and limits of orders.help-back. It is the odds of the fight he rides to (orders.odds); above it he turns back and his order goes on, and at 0 he never does. The option of the rider's own order counts, for an army its leader's, and the agent is told when he turns back.

- Whatever its value, he sets out only when our side is the stronger, and not when his own bar would turn him back at once.
- Above 1 he rides on until that bar. At 0 only the end of the fight, or being too late for it, stops him.
- After turning back he may be sent again once the odds are better.

## Settled between builder and tester (Dec 24)

**Who helps**
- **One bar for everybody.** A fight is helped only if those in it and all who could be sent are together stronger than every enemy who could reach it in time; for a lord who comes out of a shelter, the enemies he hides from are added. Then lords with nothing pressing go, nearest first, until orders.help-enough, and busy ones, nearest first, only while our side is under orders.help-busy.
- **Nobody is too weak, too tired or too busy.** A lord under half his ranks, a resting one, one in garrison, in reserve, on his way to buy food, or alone on his way to strike may all be sent; orders.attack-together is the only exception for a strike. Those who rest or are in garrison are busy.
- **Riders arriving one after another:** as today, no new rider goes if the fight, run ahead with everybody coming in at his own hour, would be lost or over before he arrives.
- **A lord of ours who fights a band** is helped by the same rule. On the band's side only bands count that would join it.
- **From a siege camp:** camp lords are busy and go after the lords outside the camp. If those needed to reach orders.help-busy, or to be the stronger where that can't be reached, are half of the camp's strength or more, all go, the leader too, the siege is given up, and each goes on guard after the fight.
- **One fight at a time:** he counts in the fight he would reach first among those he would really be sent to. If he isn't needed there, he is free for the next.
- **An army being gathered:** a lord still on his way to its leader may be sent like any busy lord, and rides on to the army afterwards.
- A fight of the human player, and an ally's fight that nobody of ours can see, stay as they are today.

**Danger and shelter**
- **"The enemy a lord goes at"** (orders.target-danger) is the one he goes at, those who ride with that one, and everybody who counts on their side in that fight. They work only through his order's own bar. Every other enemy is still a danger he may shelter from.
- **Our side by a lord in danger:** the fight he would have where he stands, with every lord the rule for help would send to it in time.
- **Coming out:** the hours, the look half as far ahead again and the share of the bar hold for any lord, the bar being his `caution`, and for one who keeps away in the open too. How far ahead he looks stays as today.
- **"Wouldn't hold"** for a lord who leaves or gives up a place is asked against the enemy who marches on it (guard.marched-on), with those who march in his army. An army that stands near or marches elsewhere doesn't count, however strong. `would_hold_within` counts everyone near, so this needs a question of its own.
- **A place whose defenders we can't see** (an ally's, out of sight) is never called weak, so nobody leaves it for that. Nor does it count as one that would hold when a lord looks for a shelter.
- **Leaving a weak place** ends the order as `fail`. It holds for a lord inside under any order that isn't `defend` or `garrison`, also one left standing there by an order that has ended, but not for one who only shelters there or is still on his way. "In time" is the hour in which the enemy counts as marching on the place (guard.marched-on).

**Endings and food**
- **On guard:** villages count as holdings. "Would hold" is asked with him inside, and a village an enemy marches on never holds. The one message names why the order ended and the holding. When none will do, the message says so, he holds, and nothing goes to `ThenSink`.
- **Food:** "a little longer" is a day and a half, as today. A lord inside a town isn't sent, since the game feeds him there, nor is one in shelter.
- "Every few hours" for volunteers and "at most half his gold" happen on the game's side; a reader checks them.

## Settled with the builder (Dec 25)

**Counting in the open**
- **An attack of ours that hasn't begun** (`fight_odds`, `fight_side`): our side is he, those with him, our lords going at the same enemy, and those the rule for help would send there once it begins, up to its two numbers, if they would be there in time, that is within his march and the battle's hours, less the time to spare.
- **One place at a time:** a helper counts first in a battle already being fought, then in the attack under way that he would reach first, then for the lord in danger he would reach first. An order that only weighs an attack takes nobody away from these.
- **Lords beside each other are in one place:** those whom the same enemy threatens and who could be beside each other in time count each other, whoever is sent to one of them counts for all, and those who go at that very enemy now count with them. But they count each other only as long as they and all who could be sent are together stronger than that enemy. If not, nobody would ride to the one he attacks, so each counts alone, as in the next line but one: three of 700 stand against 1,400, and take shelter from 2,400. Two lords threatened by different enemies are in two places. In the same way, a lord who already stands or would come against an enemy counts for an attack on him that is only weighed.
- **"Our lords going at the same enemy"** includes one whom the game itself leads at him, that is me, the ruler, or a vassal without an order. At a siege camp of ours it stays as in relief-together: one whom the game moves by itself doesn't count.
- **A lord in danger** counts alone, with his riders and those in the same shelter, when he and all who could be sent aren't stronger than the danger, since then nobody would be sent. "In danger" for the line above is a lord whose danger reaches his own bar (`caution`, or `shelter_at` for a guard) when he counts only himself and his riders.

**Who helps**
- When a sheltering lord's own hidden enemies would tip a fight, he alone stays, and the others are weighed again without him.
- An agent's own order counts as busy unless its name has "recruit" in it. A lord left standing by an order that has ended counts as holding, so he has nothing pressing.
- A siege given up for a fight ends our lords' orders at that camp; an ally's lords there stay as they are. The agent gets one message for the siege, not one for each lord.

**Danger**
- "The enemy a lord goes at" is also the one his order waits to strike.

**Endings**
- Whatever ends on the game's side goes the same way: supply, recruit, a join that can't be carried out, a next order the game refuses, an order that can't be carried over a save, and an own order stopped for being too slow.
- **A lord whose army breaks up,** whether a join or the agent's gather brought him into it, goes on guard then. This needs code on the game's side, so it comes last and in a commit of its own; a reader checks it.

## After my remarks (Dec 25)

**What waits in Party AI Controls** (orders.rulers-waiting, orders.over-in-siege, orders.ruler-first)
- The runner knows nothing of it any more: `PartyRow.Waits`, `Runner.NothingWaits` and `Runner.TakeWaiting` are gone. However an order ends, its lord goes on guard or on to the next order it named, and nothing is handed over through `Runner.ReleaseSink` for an order waiting there.
- `Runner.RulersOver(lords)` stays, for lords who gave way to an order I gave by hand which is over now: each goes on guard, with one message for all of them.
- **Whether an order in force there was given by hand** is one plain function: `PacRules.ByHand(now, mirror, waited, queue, backup, takenOff, itsOwn)`. All but the last two are any objects, compared as the same object.

| | |
|---|---|
| `now` | the order in force there now; null for none |
| `mirror` | ours that was shown there for him; null for none |
| `waited` | what stood in his queue at our last look, with what my lieutenant has put there since |
| `queue` | what stands in it now |
| `backup` | his backup order |
| `takenOff` | something has happened by which Party AI Controls takes an order off by itself: he joined another lord's army, the enemy it goes at is gone, or the place it besieges is no longer an enemy's. The game's side never says so where none of ours was shown: there was nothing to take off |
| `itsOwn` | its own hourly look put it in force: the recruiting it starts by itself |

- True means that I gave it: then an order of ours that runs ends, and a guard he would go on by himself gives way. False means that ours goes on.
- An order out of his queue isn't by hand when it has moved up by itself, that is after `takenOff`. Moved up by my own hand, it leaves ours (`mirror`) standing in the queue. With both signs at once it is by hand. Where nothing shows which it was, it is by hand.
- **An order I add to his queue** counts as given by hand too: while an order is in force there, the panel puts a new one at the end of the queue. `PacRules.Added(queue, waited, mirror)` gives the first one in `queue` that is neither in `waited` nor `mirror`, compared as the same object; null for none. It is put in force, and then everything holds as for any order I give by hand.
- **What I have done by hand** with a lord whom an order of ours holds: `PacRules.Did(order, raids, commanded, was, called)`, all true or false: `order`, I have given one there (`ByHand` or `Added`); `raids`, I have sent him on a raid in my own talk, for which Party AI Controls has no order; `commanded`, he is one I may order there (the talk puts a vassal on that list; "Act as you see fit", or calling him to an army, takes him off it); `was`, he was one when ours began; `called`, I have called him since to an army, my own or one I raised under another lord in the talk. The game's army screen knows nothing of that list, and a lord of my own clan is on it always.

| Answer (`PacRules.ByRuler`) | When | Then |
|---|---|---|
| `Raid` | `raids` and `commanded`, and not `called` | ours ends, he raids |
| `LetGo` | `called`, whatever the rest; `raids` without `commanded`; or no order, `was`, and no longer `commanded` | ours ends, he is the game's until he gets another order; called to an army, he goes on guard once he is out of it |
| `Order` | `order`, no raid, and not `called` | ours ends, he carries mine out |
| `Nothing` | otherwise | ours goes on |

- **When my own order to him is over** he goes on guard like any lord whose order is over. `PacRules.Stands(order, raids, commanded, raided, leads, waited)` says how such a lord stands: `Raid` or `Order` while it goes on; `LetGo` when he raids or has no order any more and isn't `commanded`; `Over` otherwise, and also without `commanded` when he raided at the last look (`raided`), since the end of a raid takes him off the list by itself. One who leads an army himself is no different.
- **The army I raised** in the talk waits after a raid for my next order. Then its leader (`leads`, and `commanded`) stands as `Waits` instead of `Over`, from the end of the raid on (`raided`, afterwards `waited`), until I give him one, let him go, or the army is no more.
- **A lord who is no longer mine to order** (dead, a prisoner, without that party, or gone to another realm) has been given nothing by hand and isn't let go, whatever stands in his entry there: ours ends for what happened to him.
- **Who else takes him out of an army** he doesn't lead (orders.later-word, orders.ruler-first). `OrderRules.ChatOf(file)` gives the number of my message an answer's file answers, null for any other file.

| | An army I called him to | An army the game's own AI formed |
|---|---|---|
| A guard he would go on by himself | gives way | gives way |
| The next order he carries (`then`) | doesn't start: my call is the later word | starts and takes him out |
| An order of my lieutenant's that answers a message of mine from before the call | refused, with a line that says so | takes him out |
| One that answers a message from after it | takes him out | takes him out |

- **The third row** holds for every order that would take him out: one to himself, `my_army`, and one to the leader of that army. `release` leaves those I have called in it and lets the others go; `disband` is refused while one of them is there. What comes after a gift (`then`) answers the same message as the gift.
- **A lord my lieutenant itself calls** to an army I raised (`add`) isn't one I have called.
- The right-hand column is meant so: out of an army the game formed my lieutenant takes a lord, as I wished on Oct 29, or he would keep escaping to the game's AI. An agent of another realm is refused there and told to order the army's leader, as before.
- A next order an agent had named before I gave him an order by hand doesn't start either: mine is the later word.
- `tests/SmokeTest/RulersOwnOrder.cs` walks this on the game's own types, with small stand-ins for Party AI Controls and my talk. What it can't reach is when the game asks: each hour before the orders' own look, before a move of ours, after a talk, before a save, and on the tick after a party is gone, a lord has joined an army or a holding has changed hands. Then Party AI Controls may have switched the game's AI on for a lord of ours: it goes off again, and his order goes on.

**A part of a siege camp** (orders.camp-leader-stays)
- "Can be sent": he has an order of ours and could be there in time, nothing holds him back, and his own order wouldn't turn him back at once (`help_back_at`).
- "That force is enough to beat the enemy" is measured as for everybody who helps: our side in the fight with all who really go must be the stronger. If it isn't, nobody goes for the sake of that fight, from the camp or from elsewhere.

**An order given inside a besieged place** (orders.out-of-a-siege, guard.looks-first, guard.inside-already)
- A lord is inside when his row's `InSettlement` names the holding, and it is besieged when the holding's `BesiegedBy` is set. What an order makes him do is the first move handed to `Runner.MoveSink` in `Runner.Start(id, order)`, which weighs the newest hour there is (`Brain.OnHour` before it).
- gather with that place as `at`, and follow and reserve of a lord who is inside it (orders.stays-with-him): the move handed over is `enter` that place. In the hour after the siege, or after that lord has gone out, it is the order's own again.
- The answer to an order takes its line on this from `Runner.TakeReceiptNote(id)`, once, after `Start`. No line (null) where the order keeps him inside. Another note may stand before it in the same text.
