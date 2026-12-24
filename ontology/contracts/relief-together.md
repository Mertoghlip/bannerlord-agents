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

- **Sent against the same camp:** his running order's target, or the party his present move goes at, belongs to the camp.
- **Waits to break that siege:** a `relieve` order at the place, or an order an agent wrote itself that attacks the place's besieger, still waiting for its odds.
- **The odds his own order asks for:** `strike_at` in `relieve` (our side at least that many times theirs); `strike_below` in `defend` and `harass` (their side at most that share of ours). `engage` asks for none before it sets out, and breaks off at `give_up_odds`.
- **How many hours after him:** `Library.HoursBehind`, of the same type as `Library.DangerHours`, with the name `hours_behind` and the value and limits of together.hours-behind. It is not offered as an option of any order. The older `join_hours` no longer decides which of our lords count at such a siege.

## Outputs

One or more stretches of `src/BannerlordAgents/Tools/Runner.cs` between `// ontology:begin relief-together` and `// ontology:end relief-together`. What must change outside them (a line that calls them, the setting's definition, the words that tell an agent what a function counts) is part of the build and is listed in the report.
