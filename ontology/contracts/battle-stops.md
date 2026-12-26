# Contract: battle-stops (0.40.0: a stop told at once, and my numbers for my formations)

Names and shapes only. What must happen is in the entries `battle-safety.stop-told`, `.stop-says`, `.next-battle`, `.last-answer` and `battle-lieutenant.my-numbers`, `.says-numbers`, `.number-is-place`. It goes on top of battle-talk, battle-lieutenant and lieutenant-battle.

## 1. The room says that it has stopped

`<battle>\stopped.json`, written by either battle room once in a battle, as soon as it knows that it will make no further call in it: `{"kind": "plan", "why": "the Claude plan is used to 90 percent (its week), and the agent stops at 90", "at": "<wall clock, ISO>"}`.

| `kind` | When |
|---|---|
| `plan` | my own setting: the plan is used to `usage_most` percent |
| `limit` | the plan itself is used up: Claude's own limit is reached, or a call would be charged as extra usage |
| `sign-in` | Claude Code is signed out |
| `calls` | `calls_most` calls were made in this battle; known right after the last one, not only when the next wake comes |
| `failed` | `fails_most` calls in a row brought nothing |

It is written before the answer file of the call that brought the news, whether that one holds an answer or not. So whoever finds the answer finds the stop, too. `"last": true` in an answer without one stays as it is. A session after the battle writes no `stopped.json`.

## 2. In the module

```csharp
/// Why no further answer comes in this battle. No game types.
internal sealed class BattleStop { public string Kind, Why; internal static BattleStop Read(string json); }   // null when it can't be read; an unknown kind counts as "failed"

internal static class BattleStops
{
    /// What I read. mine: my lieutenant, else the enemy's agent. led: it had the enemy's army. told: the kind I was told of in this battle already, by the other one; null: none, or `failed` for another reason.
    internal static string Words(bool mine, BattleStop stop, bool led, string told, string more = null);   // more: said right after the reason (1): my words that got no answer
}
```

`BattleStop.Of(string why)`: the same from the reason alone, as the room gives it.

`BattleChannel.TakeStopped()`: a `BattleStop` once, null else. `CameWith` then holds the answers that came with it; they don't come out of `Take`. From the first sign of a stop (the file lies there, or a call brought no answer and is marked `last`) all answers are kept back until the file could be read and no question is open, 2.5 seconds at most (`BattleStopHold`, no game types). If its file never comes or can't be read, the refusal marked `last` makes the stop. A good answer marked `last` makes none: it counts like any other.

What `Words` holds, in this order:
1. Who: `The enemy's agent has stopped` or `Your lieutenant has stopped`; then `why`. When `told` is the same kind: `for the same reason` instead of `why`.
2. Who leads now. The enemy's: `The game's AI leads the enemy's army` (`again`, when `led`). Mine: `Your men keep the orders they have, and only you give new ones`.
3. What I can do, left out when `told` is the same kind:

| `kind` | It names |
|---|---|
| `plan` | the setting `usage_most`, that any chat can change it, and that this counts from the next battle |
| `limit` | that nothing in the game lifts it and the plan fills up again by itself, and that the next battle tries again |
| `sign-in` | that I sign in to Claude Code again, and that this counts from the next battle |
| `calls` | the setting `calls_most`, and that the next battle begins anew |
| `failed` | that the next battle tries again, and that I tell a chat if it happens there too |

**When it is shown:** at the first frame in which the battle is on my screen without the loading picture. If the battle ends or I leave it before that, on the map. Once for each of the two in a battle. Words of mine that still waited for an answer are named in the same line, all of them: `Your words "..." and "..." got no answer.` No other line tells the same. My lieutenant's stands in its box, too, and in what goes to the campaign's conversation. After it, words of mine to the lieutenant are answered at once by a line that it has stopped; they are not sent.

**The enemy's army** goes back to the game's AI at the same moment, before any answer that lies there is read; nothing of such an answer is given. An answer marked `last` that is found afterwards gives no second line. The loading doesn't wait for a plan that can't come any more, and a stop while the men are being placed leaves them as the game places them.

**My lieutenant's** last answer counts: it is read before the stop is told.

## 3. My numbers

- `BattleFormation.Group` (`"group": 6`), only of my own side's formations and only on my side. In all tables the lieutenant gets, those its questions bring too, a column `my number`: `slot` + 1 for the places 0 to 7, nothing for a formation behind them, as my guards' is. The enemy's agent's tables have no such column.
- `IMySide.Groups`: `IReadOnlyDictionary<string, int>`, that number for each formation of mine by its name in the tables, also for those that have gone in this battle. A formation behind the eight places, as my guards' is, isn't in it. Never null.

```csharp
/// No game types.
internal static class LieutenantNumbers
{
    /// The names of my formations in a line that code wrote, with my number: "archers 3 can't get to the yard" becomes "group 6 (archers 3) can't get to the yard". Each name the first time so,
    /// afterwards only "group 6". Only where our lines speak of a formation of mine: at the line's beginning and after a semicolon (also `now: `), in `men from A to B`, after so many metres `ahead of`, `behind`, `left of` or `right of`, after `follow`, and right after `not given, `, `not done, `, `not understood: `, `ended: ` and `went, `. Anywhere else the same word stays: a place, a kind of men, an enemy's name, words in quotation marks. A null line or null groups come back as they are. The longest name counts: "archers 3" is never read as "archers".
    internal static string In(string line, IReadOnlyDictionary<string, int> groups);
}
```

- It is used for every line that code tells me about my formations: `MyTold` of all kinds but `asked`, what was given and what was refused. In `asked` only the name at the beginning that code put there. The lieutenant's own words (`say`, and `say` in `tell`) are shown as it wrote them; its instructions tell it to use my numbers.
- What goes to the lieutenant itself keeps the names of the tables.
