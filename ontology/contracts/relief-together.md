# Contract: relief-together

Names and shapes only. What must happen is in the entries.

## Where it holds

At a castle or town of our own realm under siege, for any lord of ours whose order could strike the siege camp. Everywhere else fights are weighed as they are today, and those numbers don't change.

## The questions an order can ask, and their answers

The names stay as they are, since the agents write them in their own orders. With `h` the besieged place and `p` any party of its siege camp:

- `fight_side(p)`: our side's strength, a number.
- `relief_strength(h)`: the same number as `fight_side(besieger(h))` (together.one-reckoning).
- `fight_odds(p)`: their side as a share of ours, a number; it is weighed against that same side.

A test asks them through the running order's scope, as the smoke test's `ScopeFor(id, world)` does, and sees what a lord does by the move his order gives: `engage` a party of the camp, or not.

## How the entries' words show in the orders

- **Sent against the same camp** (together.sent): his running order's target, or the party his present move goes at, belongs to the camp; or he holds a `follow` or `join` order to such a lord, or marches in his army.
- **Waits to break that siege:** a `relieve` order at the place, or an order an agent wrote itself that attacks the place's besieger, still waiting for its odds.
- **The odds his own order asks for** (together.odds-asked): `strike_at` in `relieve` (our side at least that many times theirs); `strike_below` in `defend` and `harass` (their side at most that share of ours). `engage` asks for none before it sets out, and breaks off at `give_up_odds`. Whether another lord would set out is asked for the same hour: a guard who has passed on the camp and looks again only later doesn't count until he looks.
- **When an order looks:** an order given between two hours takes its first look at once, and counts only lords already on their way; the others look again only at the next hour. In the hourly look, a lord whom food, shelter or another fight takes away in this very hour doesn't count, whichever order is asked first.
- **A guard sheltering from this very siege** by his own order isn't held by it: he looks at the camp from his shelter.
- **While a storm is being fought** at the place, a lord who is held back from it doesn't count. All who fight in it on our side already do, the garrison and the militia too.
- **A fight already going on at the camp:** those in it, and those riding to it under the help rule, count only for a lord who is there before it should end. A rider whom that rule lets go in this very hour counts only if his own order would send him to the camp.
- **A camp the human player leads** is weighed as before this unit, for every question and every lord. When he is only one of its lords, or nobody plays him, it is a camp like any other.
- **How many hours after him:** `Library.HoursBehind`, of the same type as `Library.DangerHours`, with the name `hours_behind` and the value and limits of together.hours-behind. It is not offered as an option of any order. The enemy's two settings, relieve.enemy-hours and relieve.close-by, are `Library.EnemyHours` (`enemy_hours`) and `Library.CloseBy` (`close_by`), made and kept off the orders' options in the same way. An order's own `join_hours` plays no part at such a siege.
- **Several lords arriving one after another** (A, B and C, each within the hours of the next, A and C not): each counts only those within the hours of himself, so their numbers may differ. What must hold is that nobody sets out counting one who stays.
- **The late lord** (together.without-the-late):
  - Several late ones count as one: all who would come after the others are left out together. Leaving out only one of two who come equally late changes nothing.
  - He is left out only when that lets more enemies stay out of the battle and more of the others set out, and nobody stays home who would have gone with him. That covers the late ones themselves: they are left out only if each of them who would have gone still goes by his own reckoning. Those already riding whom nothing would turn back any more stay home for nobody. So in the hour in which such late ones set out together, one who could go alone stays; from the next hour on he goes ahead without them. Enemies who would stand at the camp by the start of the battle count here too, also when they are in the odds either way, since they decide whether the defenders come out. If the enemies are the same with him and without him, both in the odds and at the camp when the battle begins, nobody is late.
  - Those who ride with him (`follow`, `join`, his army) are left out with him. He himself counts them, since they go when he goes.
  - When lords arrive one after another, each in time only for the next, the one left out can be the lord in the middle, since he ties two battles together.
  - If someone in time has a rider who is late, the others and he himself go without counting that rider.
  - He goes by his own reckoning, with those who set out and those who ride with him, but without any other late lord.

## Outputs

One or more stretches of `src/BannerlordAgents/Tools/Runner.cs` between `// ontology:begin relief-together` and `// ontology:end relief-together`. What must change outside them (a line that calls them, the setting's definition, the words that tell an agent what a function counts) is part of the build and is listed in the report.
