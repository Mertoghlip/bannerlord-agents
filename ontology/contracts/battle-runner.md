# Contract: battle-runner (written orders)

Names and shapes only. What must happen is in the entries. Everything here is without game types, in `src/BannerlordAgents/Battle/`, namespace `BannerlordAgents.Battle`; the battle room links the same files for its checks.

## A written order

```json
{"name": "hold a place",
 "does": "one sentence",
 "needs": ["at"],
 "settings": {"reach": {"value": 40, "min": 10, "max": 200, "says": "m: how close an enemy may come"}},
 "init": {"size": "men"},
 "start": "stand",
 "steps": {
   "stand":  {"order": {"do": "go", "at": "=place"}, "rules": [{"if": "seconds_in_step >= rest and nearest_distance <= reach", "remember": {"foe": "nearest"}, "go_on": "go_at"}]},
   "go_at":  {"order": {"do": "charge", "target": "=foe"}, "rules": [{"if": "gone(foe) or from_place > leash", "go_on": "stand"}]}
 }}
```

- `needs`: any of `at`, `target`, `whom`: what the agent's order (`do`: `rules`) must bring along.
- `init`: what is remembered when the order starts, worked out once.
- A step's `order` is an order as in an answer (contract battle-talk), without `formation` and `then`, and never `rules`. A text beginning with `=` is an expression, worked out when the step begins; with `"again": 2` in the step it is worked out anew every so many seconds. A step without an `order` leaves the formation as it is.
- A rule has `if` and at least one of `go_on` (a step), `end` (true or the words why), `call` (words for the agent), `remember` (names and expressions).
- Expressions are those of the campaign's language (`Tools/Expr.cs`): numbers, true, false, none, names, functions, `+ - * /`, comparisons, `and or not`, brackets.
- The words of `call` and `end` may hold `{expressions}`, filled in when they are said.
- At most 12 steps and 40 rules. A name of an order: letters, digits, spaces, hyphens, 40 at most.

### Names

| Name | What |
|---|---|
| the order's settings, and what was remembered | |
| `place` | the order's `at`; without one, where the formation stood when the order started |
| `target`, `whom` | the order's; none when it has none |
| `seconds`, `seconds_in_step`, `battle_seconds` | since the order started, since the step began, since the battle opened |
| `men`, `had`, `fallen`, `fled`, `running`, `morale`, `arrows`, `shields`, `spears`, `javelins`, `mounted`, `width`, `depth`, `speed`, `ahead`, `beside` | of this formation, as in a moment; not known: none |
| `from_place` | metres from the middle of its front to `place` |
| `nearest`, `nearest_distance` | the nearest of theirs, and the ground between the two blocks, edge to edge; none when there is none |
| `in_contact` | true when any of theirs is within reach (contact) |
| `enemies` | how many formations of theirs are on the field |
| `general_there` | true while its general is on the field |
| `infantry`, `archers`, `cavalry`, `horse_archers` | the kinds, for `kind(x)` and `nearest_of(...)` |
| `done` | the step's order has ended, or, for `go`, the formation has arrived |

### Functions

`men(x)`, `speed(x)`, `ahead(x)`, `beside(x)`, `kind(x)`, `gone(x)`, `distance(x)` (edge to edge from this formation), `coming(x)` (metres a second by which the ground between them shrinks through x's march; negative when it goes away), `nearest_of(kind)` (of theirs), `near(x, metres)` (the place on this formation's side of x, that far from its block), `not_behind(place, metres)` (the place, moved ahead to that line when it lies behind it), `min(a, b)`, `max(a, b)`, `abs(a)`. `x` is a formation's name, one of its own or one of theirs. Of a formation that is gone everything is none, and `gone(x)` is true.

## In code

```csharp
internal sealed class BattleWritten
{
    public string Name, Does; public List<string> Needs; public Dictionary<string, BattleSetting> Settings;
    /// Null when there is a fault; every fault is named.
    internal static BattleWritten Read(string json, out List<string> faults);
    /// The orders I write myself: "hold a place", "strike", "stay by", "shoot and keep away". By name; null for none.
    internal static BattleWritten Ours(string name);
    internal static IEnumerable<string> OurNames { get; }
}
internal sealed class BattleSetting { public double Value, Min, Max; public string Says; }

internal sealed class BattleRunner
{
    /// order: the agent's own (Do "rules"). refused: why it can't start (a need or a setting), else null.
    internal static BattleRunner Start(BattleWritten definition, BattleOrder order, BattleMoment now, out string refused);
    /// One look: done says that the order last given has ended or arrived.
    internal BattleRun Look(BattleMoment now, bool done);
    internal string Step { get; }
}
internal sealed class BattleRun
{
    public BattleOrder Give;          // to give now; null: go on as before
    public string Ended;              // why the whole order ended; null while it goes on
    public List<string> Calls;        // words for the agent; never null
}
```

- The first `Look` gives the first step's order. Shape, width, facing, shooting and riding of the agent's order go with that first one, unless the step sets them itself.
- `Look` throws nothing: an expression that can't be worked out is none.
- The formation is found in the moment by `order.Formation`. Is it gone, the order ends.
- A setting outside its limits or unknown refuses the order, and the reason names it.
