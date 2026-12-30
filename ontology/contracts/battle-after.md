# Contract: battle-after

Names and shapes only. What must happen is in the entries. All of it is in the battle room. Since 0.45.0 a session's answer also has `reports`, the commander's words to its realm's agent (contract battle-report, section 6).

## The agent's folder

`%LOCALAPPDATA%\BannerlordAgents\battle\memory\<campaign>\` (`<campaign>`: as the module names it in the wake, `about.campaign`; `test` when there is none)

| Path | What |
|---|---|
| `orders\<name>.json` | a written order of the agent's own, whole |
| `notes\<battle>.md` | what it wrote down after that battle |
| `summary.md` | its own summary of all notes, written by it at the end of a session |
| `state.json` | `{"waiting": ["<battle>", ...], "battles": [{"battle": "...", "hours": 1234.5, "load": "...", "session": true}]}`: battles without a session yet, oldest first; `hours` and `load` as the wake's `about` names them |
| `was\<battle>\...` | the folder as it stood before that battle, for a load of an earlier save |

## In code (`BannerlordAgents.BattleRoom`)

```csharp
internal sealed class BattleMemory
{
    internal BattleMemory(string folder);
    /// What a new conversation begins with: every own order whole, and the summary. Never the notes. "" when there is nothing.
    internal string Opening();
    internal IReadOnlyList<string> Waiting { get; }                 // battles without a session, oldest first
    internal void Undone(IEnumerable<string> battles);              // these battles don't stand in the save now played: the folder goes back to before the earliest of them
    internal void BattleBegins(string battle, double hours, string load);   // keeps the folder as it stands
    internal void BattleOver(string battle);                        // now waits for its session
    /// What the session's answer holds is written down. Gives one line for each order kept, changed, refused (with its faults) or thrown away.
    internal List<string> SessionDone(IEnumerable<string> battles, JObject answer, Func<string, string> check /* an order's text to its faults, null for none */);
}
```

A session's answer: `{"notes": "text for these battles", "summary": "the new summary of all notes", "orders": [{"name": "...", "definition": {...}} , {"name": "...", "drop": true}]}`. Parts may be left out; a summary left out leaves the old one.

## Asked by the tester, Dec 25

1. A loaded save is told apart by the campaign's own history, not by the hour: every save knows the loads and hours it was made from. The module reads `state.json`, asks that history about each battle, and names those that don't stand in it in the opening wake (`about.undone`). The room calls `Undone` with them before `BattleBegins`. Names it doesn't know are passed over.
2. "The folder as it stood" is the orders, the notes, the summary and the waiting list. With several undone battles: as it was before the earliest of them; all battles after that one are gone too.
3. One text for several battles goes whole into each battle's file.
4. Orders: `check` and `orders\<name>.json` get the text of `definition` alone. A name may hold letters, digits, spaces and hyphens, 40 at most, and no name of a Windows device; any other is refused with a line, and nothing is written outside `orders\`. Names that differ only in capitals or in spaces at the ends are the same order: the new one replaces the old.
5. `{}` is an answer: the battles no longer wait. Null is none: they keep waiting. An empty or odd summary leaves the old one, notes that aren't text are passed over, a bad entry in `orders` gets a line and the others count. A refused order leaves the older one of that name as it was. Battles in the call that aren't waiting get nothing; if none of them waits, nothing at all is written.
6. A missing, empty or broken `state.json` throws nothing: orders, notes and summary stay, `Waiting` is empty, the next battle works. `BattleBegins` twice for one battle keeps the first copy. `BattleOver` twice: it waits once; after its session it never waits again. `BattleOver` for a battle that never began makes it wait. One that began and was never over doesn't wait.
