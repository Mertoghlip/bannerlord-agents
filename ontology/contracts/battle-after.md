# Contract: battle-after

Names and shapes only. What must happen is in the entries. All of it is in the battle room.

## The agent's folder

`%LOCALAPPDATA%\BannerlordAgents\battle\memory\<campaign>\` (`<campaign>`: as the module names it in the wake, `about.campaign`; `test` when there is none)

| Path | What |
|---|---|
| `orders\<name>.json` | a written order of the agent's own, whole |
| `notes\<battle>.md` | what it wrote down after that battle |
| `summary.md` | its own summary of all notes, written by it at the end of a session |
| `state.json` | `{"waiting": ["<battle>", ...], "battles": [{"battle": "...", "hours": 1234.5, "session": true}]}`: battles without a session yet, oldest first |
| `was\<battle>\...` | the folder as it stood before that battle, for a load of an earlier save |

## In code (`BannerlordAgents.BattleRoom`)

```csharp
internal sealed class BattleMemory
{
    internal BattleMemory(string folder);
    /// What a new conversation begins with: every own order whole, and the summary. Never the notes. "" when there is nothing.
    internal string Opening();
    internal IReadOnlyList<string> Waiting { get; }                 // battles without a session, oldest first
    internal void BattleBegins(string battle, double hours);        // keeps the folder as it stands; battles of later hours than this are undone first
    internal void BattleOver(string battle);                        // now waits for its session
    /// What the session's answer holds is written down. Gives one line for each order kept, changed, refused (with its faults) or thrown away.
    internal List<string> SessionDone(IEnumerable<string> battles, JObject answer, Func<string, string> check /* an order's text to its faults, null for none */);
}
```

A session's answer: `{"notes": "text for these battles", "summary": "the new summary of all notes", "orders": [{"name": "...", "definition": {...}} , {"name": "...", "drop": true}]}`. Parts may be left out; a summary left out leaves the old one.
