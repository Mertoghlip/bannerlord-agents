# Contract: the realms' histories after a load

For memory.history-lines, .history-game, .history-broken, .no-order-waits, .piece-most, .report-waits, .own-sessions, .history-places, .left-reading and .history-held. Names and shapes only. What must happen is in the entries and their notes. The wording is free.

## Files, in `Paths.Data(campaign)`

- `chronicle_<realm>.jsonl`, the history: one line of JSON for each event, `{"hours", "date", "kind", "text", "place", "party", "from", "load"}`, all but `hours` may be missing. `load` is the session that wrote it; a line without one is from before sessions were noted. `"from": "game"` marks the game's own records. It is only ever added to.
- `chronicle_<realm>.index.json`, where each session's lines stand. What is in it is free. It may be deleted while no game is up.
- "Doesn't fit" (memory.history-places) means: the history is shorter than the file says, or a session's stretch doesn't begin, end or read as noted. Lines added at the end are no misfit: only they are looked through. Not noticed, and allowed: lines changed by hand to others of the very same length in the middle of another save's stretch.

## Reading

- `Chronicle.Aside` (`bool`, false unless the game sets it). False: `Ensure` reads the whole history there and then, as every check written before this one expects. True: it is read in pieces, as in the game. A check that sets it puts it back.
- `Chronicle.NextStep()` gives the next piece as an `Action`, or null when none is left to do now. `Writes.Next()` gives these pieces before any write of its own. In the game the helper takes one after the urgent jobs and before each regular one.
- `Brain.Reset(campaign, loadedAt, configs, histories, history)` is the load: pieces are there from then on. `histories` holds the game's own records by realm. `Chronicle.Ensure(realm, name, hours)`, which `Brain.Decide(snapshot)` calls for each realm, says that the first hour has come. Only after it can a history become whole, for its name and hour are needed.
- `Chronicle.For(realm)` is the realm's `ChronicleBook`. `Open`: its history is whole and shown. Until then `Count` is 0 and `Recent` is empty. `Line(...)` and `FromNotice(...)` may be called at any time.
- `ChronicleBook.LinesRead`: how many lines of the history the last reading took apart: those of the save's sessions, the broken ones standing among them, for which nothing says whose they are, and a last line without a line end, whosever it is. `ChronicleBook.BytesSearched`: how many bytes it had to look through to learn where sessions stand (0 when the noted places fit and nothing was added). Both are for the checks of memory.own-sessions.
- `Chronicle.ReadNow(realm, name, hours)` does all that is left for one realm at once. It is for my lieutenant's papers, written on the spot while the clock stands.

## What waits

- `Brain.Decide` never waits and reads nothing of a history.
- `Brain.NextStep()` gives null, and begins no round, while a realm of the newest hour has a history that isn't whole. Once it is, the round reports the newest hour as ever.
- A fresh book, a page or a briefing goes through `Writes`, so it comes after the pieces. One asked for before the first hour gets its old answer, that no hour has been copied yet.
- Lines that come between `Ensure` and `Open` are in the history's file at once (after `Files.FlushAll()`), with this session's `load`, and in the channel's `chronicle.txt` and `chronicle.jsonl` from `Open` on. Two exceptions: the file is held shut (below), and a line of the very hour of one of the game's own records from before the save, which is written at `Open`, behind those, and with it the lines that come after it until then.
- So the order in the file can differ from the old one: the game's own records are written at `Open`, behind the lines that came before it. The other lines keep their order among themselves. By the hour, which is what a load goes by, and within one hour the order is the old one.
- Until `Open` the channel's two files stay as they were, both; they are swapped in with the piece that opens the history.
- A last line without a line end, cut off by a crash, gets one before the next line is written. The half line itself stays as it is.
- Lines that come before `Ensure` wait for it, as before: first the notices, then the others.

## A history held by another program

- Opened by another program with `FileShare.None`: `Open` stays false, `Diag.AlarmCount("history_unreadable")` counts one alarm for each load and realm, and it is tried again after memory.try-again. `ReadNow` tries once, and then lets the lieutenant's papers go without it.
- Lines that come while it is held shut are kept, shown in their order from `Open` on, and written into the file as soon as it can be opened, each once. When the game is left or another game loaded before that, they are tried once more; if that fails, `Diag.AlarmCount("history_lines_lost")` counts it, and the text says how many lines.
