# Contract: battle-report (what the realm's agent learns of a battle its commander led)

What the builders and the tester agree on: names, shapes and the wording of what is read. What must happen is in the entries (area battle-report). The way down, the word, is in the contract battle-word, and so are the words "commander" and "realm's agent". Nothing here holds for my lieutenant or for the battles he commands.

| File | What | Game types |
|---|---|---|
| `src/BannerlordAgents/BattleReports.cs` | a battle as the realm's agent is told of it, its sentences, the book of all reports of a campaign (sections 1 to 5) | none |
| `src/BannerlordAgents.BattleRoom/Reports.cs` | what the look back asks for, and what its answer gives (section 6) | none |

The first is in the namespace `BannerlordAgents`, the second in `BannerlordAgents.BattleRoom`. All internal, nothing in them throws. Times and numbers are handed in. Numbers for the realm's agent have commas (`Text.N`), dates are written with `Text.When`.

## 1. A battle

```csharp
internal sealed class BattleReport
{
    public string Battle, Campaign, Realm, Load, Wall;  // Battle: the name of its folder, yyyyMMdd-HHmmss. Load, Wall: as it opened; Wall as WallTime.Now() writes it
    public double Hours; public string Date;            // the campaign's hour as it opened, and that hour in words
    public string EndedUtc;                             // when its field was left (over.json), by the clock on the wall, ISO, UTC
    public string Where, Kind, Side, Leader;            // Where: "at Osgiliath [town_V2]", in the open "at the spot 4 west of Osgiliath [p412_388]". Kind: a word of BattleKinds. Side: "attacker" or "defender". Leader: the lord who led, or the castle or town
    public int OwnMen = -1, TheirMen = -1;              // both sides as it opened
    public int Fallen = -1, RanOff = -1, NeverCame = -1, TheirFallen = -1;   // at its end: killed or knocked down; panicked and off the field; still to come; theirs killed or knocked down
    public int Lost = -1; public List<string> Taken = new List<string>();    // what it cost the commander's own realm on the map: men, and the names of its lords who are prisoners now
    public string Rests;                                // after a retreat in the open: the sentence of contract retreat-rest on orders that rest; null otherwise
    public string Ended;                                // section 2
    public bool LeftByPlayer;                           // I left the field before it was decided
    public bool Answered;                               // at least one answer to a wake that asked for the plan or for orders came and could be read
    public double? AiFrom;                              // from when on (s) the game's own AI led to the end; null when the commander led at the end, and when it never answered
    public string Word;                                 // what became of the word (section 3); null: none counted
    public string Why, Next;                            // the commander's own words; null as long as there are none
}
```

A number of -1 is not known.

## 2. How it ended

```csharp
internal static class BattleReports
{
    internal const string Lost = "lost", BrokenOff = "broken off", Won = "won", Undecided = "without a winner";
    internal const double WordsWait = 6;                // battle-report.words-wait, hours of the map: those of the lane Wait
    internal const int WordsMost = 600, PageMost = 10;  // battle-report.words-most, page-most
    /// hasWinner, won: the game's result on the map, seen from the commander's side. retreatMade: my victory was declared while its whole army was on a retreat by its orders, and it was carried out on the map: a storm called off, or a retreat made in the open (contract battle-retreat). One that couldn't be carried out there is false.
    internal static string Ending(bool hasWinner, bool won, bool retreatMade);
    internal static string Cut(string text);            // line breaks become spaces, trimmed; longer than WordsMost: cut at the last space before it, and " (cut here)" after it. Null for nothing
    internal static string Text(BattleReport r);        // section 3
    internal static string Later(BattleReport r);       // the commander's words alone, for a battle that was told before
}
```

| won | retreatMade | hasWinner | `Ending` |
|---|---|---|---|
| yes | any | yes | `won` |
| no | yes | any | `broken off` |
| no | no | yes | `lost` |
| no | no | no | `without a winner` |

## 3. The text

`Text(r)`: these sentences in this order, a space between two, all on one line. A sentence whose numbers aren't known is left out, and of the third only the parts that aren't.

1. `The battle <Where>, <Date> (<Kind>), which the human player fought in person: <how>.` `<how>`: `you lost`; `your commander broke it off and retreated`; `you won`; `it ended without a winner`.
2. `You were the attacker, under Khamûl, with 11,772 men against 3,692.` Without both numbers: `You were the attacker, under Khamûl.`
3. `Yours: 3,012 fell, 420 ran off in panic, 5,500 never came in. Theirs: 812 fell.` A part with 0 stands there; a half without any known part is left out.
4. `It cost your realm 9,800 men and 3 lords, who are prisoners now: A, B and C.` One lord: `and 1 lord, who is a prisoner now: A.` None: `It cost your realm 9,800 men.` More than 20 names: the first 20 and `and 4 more`.
5. `Rests`. With `LeftByPlayer`: `He left the field before it was decided.`
6. Not `Answered`: `Your commander never answered in it: the game's own AI led your army.` With `AiFrom`: `From 640 s into the battle on the game's own AI led your army.`
7. `Word`.
8. With words: `Your commander says why: "<Why>" And what it would take next time: "<Next>"`. Only the first: `Your commander says why: "<Why>"`. Only the second: `Your commander says what it would take next time: "<Next>"`. Without words, and `Answered`: `Your commander's own words on it come with a later message, if it writes any.`

`Later(r)`: `Your commander on the battle <Where>, <Date> (<Ended>). Why it went so: "<Why>" What it would take next time: "<Next>"`; a part it didn't write is left out. Null without words.

**What became of the word:** `BattleWord.Became(w, mayRetreat, count, refused, retreat, against)`, null for no word. `count`: the reckoning at the end, null when the fight never began. `refused`: in how many of its answers a `retreat` was refused for the word. `retreat`: since when (s) its whole army was on a retreat by its orders that stood to the end, else null. `against`: its last `against_word`, cut like the other words. One text:

| Case | Sentences |
|---|---|
| always, first | `Your word for <whom> counted in it: "<say>".`, without text `Your word for <whom> counted in it.` `<whom>`: `the whole realm`, or the name of the lord or place. A text over 200 characters is cut at a space, with `...` |
| at all costs | `It was to be won at all costs.`, and with `refused` above 0 `Your commander asked for a retreat 2 times and was refused.` (1: `once`) |
| losses, no retreat allowed | `It named losses at which to retreat (<short>), but this battle allowed no retreat, so that didn't hold.` |
| a text, no losses, not at all costs, no retreat allowed | `This battle allowed no retreat.` (0.45.1) |
| losses, not reached | `The losses it named (<short>) weren't reached: 2,210 men were lost.` |
| losses, reached | `The losses it named (<short>) were reached after 412 s, and 3,350 men were lost in the end.` |
| after either of the last two, with `retreat` | `Your commander's whole army retreated from 431 s on.` |
| after "reached", without `retreat` | `Your commander went on.`, and without `against` also `It gave no reason.` Neither is said when the battle was already decided as they were reached, or the game's own AI led then: going on wasn't its doing |
| any word, with `against`, last | `Why it went against your word: "<against>"` |

`<short>`: `3,000 men`, `40 percent`, `3,000 men or 40 percent`. With `count` null nothing is said of losses.

## 4. The book

```csharp
/// What one message brings of one battle. Part: "battle", "words", "both" or "rests". Wakes: No: it goes along with the next message; Soon: it wakes the agent at once; Late: after WordsWait, if no message went before.
internal enum BattleWaking { No, Soon, Late }
internal sealed class BattleTelling { public string Battle, Part, Text; public BattleWaking Wakes; }

internal sealed class BattleReportBook
{
    /// Reads the file. file null: nothing is kept. history: the history of the game now running.
    internal BattleReportBook(string file, string campaign, History history);
    /// The battles that stand in this history, oldest first, each with its words when they are known.
    internal IReadOnlyList<BattleReport> Held { get; }
    internal void Over(BattleReport r);                 // it has ended on the map; a battle of that name that is there already changes nothing
    internal List<string> Missing { get; }              // names of the newest ten that were answered in and have no words yet
    internal void Words(string battle, string why, string next, double hours, string load, string wall);   // only for a battle it holds that has none yet; else nothing
    /// What is due for this realm now. Each part is given once, until a new book is opened.
    internal List<BattleTelling> Due(string realm);
    /// The message that holds it has been written.
    internal void Told(BattleTelling t, int poke, double hours, string load, string wall);
    internal string Page(string realm);
}
```

`Due`, for each battle of the realm that it holds, the oldest first:

| Told or given so far | And | It gives | `Wakes` |
|---|---|---|---|
| nothing | its words are there | `both`, `Text(r)` | `Soon`, for a won one `No` |
| nothing | they aren't | `battle`, `Text(r)` | `Soon`, for a won one `No` |
| the battle | its words are there | `words`, `Later(r)` | `Late`, for a won one `No` |
| both | | nothing | |

**The file:** `data\<campaign id>\battle_reports.jsonl`, one JSON object a line, only ever added to. The names are those of the fields in small letters with `_`; what is null is left out.

```json
{"type": "battle", "battle": "20261230-212335", "campaign": "Ah2auppicLLJ", "realm": "rhun", "load": "20261230-205811-112", "wall": "2026-12-30 21:23:35.120+03:00", "hours": 2192540.4, "date": "Autumn 3, 1089, 14:00", "ended_utc": "2026-12-30T19:41:07Z", "where": "...", "kind": "field battle", "side": "attacker", "leader": "Khamûl", "own_men": 11772, "their_men": 3692, "fallen": 3012, "ran_off": 420, "never_came": 5500, "their_fallen": 812, "lost": 9800, "taken": ["A", "B"], "rests": "...", "ended": "lost", "left_by_player": false, "answered": true, "word": "..."}
{"type": "words", "battle": "20261230-212335", "campaign": "...", "hours": 2192541.0, "load": "...", "wall": "...", "why": "...", "next": "..."}
{"type": "told", "battle": "20261230-212335", "campaign": "...", "part": "both", "poke": 214, "hours": 2192541.0, "load": "...", "wall": "..."}
```

- `hours`, `load` and `wall` say of a battle when it opened, of words when they came, of a telling which message held it.
- `{"type": "rests", "battle": "...", "campaign": "...", "realm": "...", "text": "...", "load": "...", "wall": "...", "hours": ...}` is the line for another realm (section 5). Its telling has the part `rests` and that `realm`; it goes with the next message, and is told again after a load like a battle. It names no battle of that realm, so it isn't in `Held`, `Missing` or `Page`.
- A battle stands when `History.HoldsLine(load, hours, wall)` says so for its line. A telling counts only when it says so for the telling's own line. Words count whenever their battle stands, whatever their own line says.
- A line that can't be read, or of another `campaign`, is passed over.

**What a load does,** for the checks:

| The save was made | After its load |
|---|---|
| before the battle, also in the same hour | nothing of it: not in `Held`, `Due` or `Page`, and words that come later are thrown away |
| after the battle, before the message | the report goes out anew, with the words if they are known by now, and wakes as at first |
| after code's part was told, before the words were | only the words, as `Due` has them |
| after both were told | nothing more |

## 5. To the realm's agent

- `Due` is asked at each in-game hour of the realm on the helper, before the hour's news is sorted. Before that, for each battle in `Missing`, the module looks whether `report.json` lies in that battle's folder (section 6), and so it does right after a load. Nothing asks between two hours, nothing waits, and nothing goes by the clock on the wall.
- One that wakes: a notice with `Kind` `battle_report`, `News` `battle_lost`, `Factions` only this realm, `Hours` now, `Place` the castle, town or village it was at. `WakeRules.NewsLanes` gets `["battle_lost"] = Now`, for every agent alike. For `Late` the same with `News` `battle_words` in the lane `Wait`.
- One that doesn't: a notice with the same `Kind`, `RecordOnly`, and its text in `Since` for this realm. So it opens the next message, under `Since your last answer:`. (The lane for quieter news doesn't do: an agent that works from files finds that only on its pages.)
- Either way the text stands whole in the realm's history.
- `Told` is called when the message that holds the text is written, not when the notice is made.
- For this realm, and only when a report is made of the battle, `Notices.OnBattleEnded` sends no `battle_big`, takes it out of the realms of `battle`, and out of `Since`. The human player's record (`InPerson`) stays as it is.
- The report is made when the battle has ended on the map (`MapEventEnded`), from what the battle noted as I left the field. Reckoned as `battle_big` does today: `Lost` and `Taken`. No commander in that battle, one that was left while it was loading, or an agent switched off by then: no report, and all news lines as before.
- After a retreat made in the open, each other realm that had lords in that army and has an agent that is switched on gets one line with its next message, a notice with `Kind` `battle_report`, `RecordOnly`, its text in `Since` for that realm: `Lords of yours retreated with <leader>'s army from the human player <Where>, <Date>. ` and then the sentence `Rests` for that realm. It is kept in the file as `{"type": "rests", "battle", "campaign", "realm", "text", ...}` and told again after a load like the battle itself.
- Nothing of a report goes onto my screen or to my lieutenant.
- The report's text isn't searched for the words that call a strategy review.
- Several goes at one battle of the map: a `BattleReport` for each folder. All but the last have `Ended` `without a winner`, `LeftByPlayer` true, `Lost` -1.

**The page.** `Page(realm)`, null when it holds none of that realm:

```
YOUR COMMANDER'S REPORTS ON BATTLES AGAINST THE HUMAN PLAYER (newest first)
- <Text(r)>
- <Text(r)>
(3 older battles are left out here.)
```

Those not told yet are among them. It is the look-up `commander_reports`, written with the realm's other look-ups, for the agents that have `battle_words` (contract battle-word, section 7). Agents that read files have it as the page `intelligence/commander-reports`, titled `Your commander's reports`; without the look-up it says `No report yet.` The name joins `Shelf.Reserved`, and the page is marked as changed when it did (`Fact`).

## 6. The look back

```csharp
internal static class Reports
{
    /// What the message of the look back adds for these battles; "" for none.
    internal static string Ask(IReadOnlyList<string> battles);
    /// The commander's words out of the answer, each cut (WordsMost), one for each battle that was asked for and has any.
    internal static List<ReportWords> Read(JObject answer, IReadOnlyList<string> battles);
}
internal sealed class ReportWords { public string Battle, Why, Next; }
```

- Asked for are the battles of the look back whose `about` has `realm_agent` true. If there is none, the message is word for word today's.
- In the example of the answer, `"reports"` comes first, with an entry for each of these battles: `{"reports": [{"battle": "20261230-212335", "why": "...", "next": "..."}], "notes": ...`
- `Ask`, a paragraph below the one on notes and summary: `"reports" is read by your realm's agent. It leads the war on the campaign map and has not seen this field. Tell it for each battle by itself, in "why", why it went as it did, and in "next", what it would take next time. At most 600 characters each. Battles: 20261230-212335.` Several are joined with `, `.
- `Read`: `reports` is a list, or one object. An entry without `battle` counts when only one battle was asked for; one with a name that wasn't asked for is passed over; of two for the same battle the last counts. Text that is empty or no text is no words. An entry without any is passed over.
- For each, the room writes `<battle>\report.json` in that battle's own folder: `{"battle": "20261230-212335", "why": "...", "next": "...", "at": "<wall clock, ISO>"}`; a part without words is left out. It is written before the session counts as done. A look back that fails writes none.
- The commander's notes, summary and orders are asked for and kept as before.
