# Contract: what wakes my lieutenant, its watches, and new holdings

For five entries: lieutenant.refused, lieutenant.really-sent, lieutenant.watch-held, lieutenant.wake-short and plans.new-holding. Names and shapes only. What must happen is in the entries and their notes. The wording of every message is free unless it stands in quotes here; the facts an entry names must be in it.

The first three are checked in a domain of its own that finds the game's DLLs, set up as in [ruler-gold](ruler-gold.md): `Lieutenant.Sent(n)`, an answer file read by `Lieutenant.ReadAnswer(path, realmId, out _)`, the queues drained, a load as `Background.NewGame`, `Lieutenant.Reset`, `Lieutenant.Restore`. The fourth is checked in the war room's self-test, the fifth without the game.

## For the first three: the agent, and the messages it is sent

- The realm's lieutenant is `new RealmAgent(new AgentConfig { Realm, Kind = "lieutenant", Mode = "live", ChannelDir = <folder> })`, put into the private list `Agents._all`. Its watches are `agent.Watches` (a `List<Watch>`: `Name`, `CheckEvery`, `LastCheck`, `Until`), the newest hour it has seen is `agent.Latest` (a `Snapshot`; null: none since the load).
- A message to it is the file `chat.json` in that folder, written on the helper's thread. `Background.Ask(() => { Files.FlushAll(); return true; }, 20000, out _)` waits for it. A test that deletes the file after reading it sees whether another one comes.
- Its fields: `number`; `kind`, which is `"watch"` for a message without words of mine; `said`, my words, empty in such a message; `refused`, a list of texts on orders the game refused; `watch_news`, a list of texts from its watches; `watches`, the text of its watches as they stand.
- An answer may hold, beside `orders` and `carry_out`: `"watch": [{"name": "bree", "check_every": 12}]`, and `"propose": [orders]`.

## lieutenant.refused

- Orders can be refused on bare types, as in the gold checks: a gift from `ruler` to a lord nobody knows, or to myself, is refused; one to a lord of another clan is not.
- An order has had its turn once its job in `Background.ToMain` has run. `Background.DrainToMain(1)` runs one. `Lieutenant.WaitingOrders` says how many still wait.
- Woken: a new `chat.json` of kind `"watch"` with `refused`. How often: how many such files come.
- What waits for my yes is `Lieutenant.ProposalWords()`; what was given anyway shows in the purses.
- `Settings.LieutenantRefusals` is the switch; it is on.

## lieutenant.really-sent

- `ReadAnswer` is told the realm, not the folder, and takes a file from wherever it lies. The folder is told apart one step earlier: an agent's own answers lie in `<ChannelDir>\orders\`, and `agent.Channel.Scan()` (helper's thread, so through `Background.Ask`) reads what lies there. An agent that is no lieutenant has `Kind = "realm"`.
- `Scan` leaves a file alone for 0.3 seconds after it was written, and its first look puts away what is older than the game's session: call it once on the empty folder first. A file it is done with is in `orders\done\`.
- What was not taken is said in that folder's `receipts.log`: a line with the file's name and `NOT TAKEN`.
- `ReadAnswer` gives back false for a file it can't read or understand.

## lieutenant.watch-held

- A watch is set by an answer's `watch` list. It is set when it is in `agent.Watches`.
- Before the first hour `agent.Latest` is null. The first hour comes with `Lieutenant.TakeHeldWatches(agent, new Snapshot { Hours, Watched = realmId }, null)` on the helper's thread (`Background.Ask`). For an hour that has already been, set `agent.Latest` to such a snapshot before the answer is read.
- A name with a space in it (`"bad name"`) makes a watch wrong.
- What is said of a watch that was not set: `watch_news` of the next `chat.json`.
- What a save made now holds of the watches: `Watches.ExportAll(hours)[realmId]`, on the helper's thread.

## lieutenant.wake-short

- In the war room's self-test (`SelfTest*.cs`, a partial class of its own file). The lieutenant's room is `new LieutenantRoom(new Config { AgentDir = <folder>, Channel = "warroom", MemoryMode = "continuous" }, <log folder>)`. `Claude.Fake = (prompt, session) => new CallResult { Ok, Text, Raw, LastUuid, LastContext }` stands in for Claude, and `prompt` is the message's text. `room.Answer(LieutenantRoom.ReadChat(<channel>))` answers the `chat.json` that lies in the channel.
- The stand-in must leave a record of the conversation, or each message begins a new one: a line `{"type":"assistant"}` added to `<session>.jsonl` in `KeptTalk.ProjectFolder(<channel>)`.
- The realm's report is `report.txt` in the channel. A part begins with its heading in capitals on a line of its own, a count in brackets behind it if it has one, and ends with an empty line: `YOUR LORDS AND ARMIES (2, 900 men)`, then lines like `- Luda [lord_luda]: 500 men.` The parts the entry speaks of are `YOUR RULER` (where I am) and `SIEGES AND BATTLES` (the fights). Others: `YOUR HOLDINGS`, `YOUR GARRISONS`, `ENEMY REALMS`, `RECENT HISTORY`.
- Lords and holdings are known by their ids in square brackets. What woke it names them in `watch_news`, in `refused`, or in the watch's own line in `watches`: `- ash_report (ash = Ashurz [castle_ash]): checks in every 10 hours.`
- `chat.json` as above, with `campaign`, `realm`, `load_id`, `hours`, `date`, `earlier`, `history` (lists) and `history_total`.
- Within one conversation a part of the report that hasn't changed since it was last shown is only named, and long lists come whole again only after 6 to 24 hours of the game. That is older than these entries and not theirs. A test lets each part differ from message to message and more than 24 hours pass.

## plans.new-holding

- Without the game: `var book = new GarrisonBook { ForClan = "top", ForVassals = "vassal" }`, with `book.Templates["top"]` a `GarrisonPlan` filled by `plan.Set(JObject)`. Its fields: `dismiss` (a rule such as `"misfit"` or `"tier < 2"`), `dismiss_floor`, `list_only`, `send_to` (a list of holdings), `recruit`, `max_size`, `food_surplus`, `draw`, `draw_floor`.
- What the realm holds now, with the clan of each: `book.Look(pairs of holding and clan)`. It gives back the holdings that have just become new. The first look of a book is what the realm had from the start: none of it is new.
- `book.IsNew(holding)`.
- The plan the keeper goes by: `book.Effective(holding, ownClan, out _)`, a `GarrisonPlan`, or null for none. Read it with `Rule("dismiss")` (null: dismisses nobody), `Switch("list_only")`, `Holdings("send_to")`, `Switch("recruit")`, `Number("max_size")`. The keeper's day begins with `book.NewDay()`.
- An order for a holding's plan: `book.PutPlan(holding, ownClan, new HoldingPlan { Use = <template or null>, Own = <plan> }, new string[0], x => x, speaks)`, where `speaks` is null if `GarrisonOrders.OfTheWhole(order, <was the plan switched off?>)`, else `GarrisonOrders.SpeaksOf(order)`; `order` is the order as a `JObject`: `{"do": "garrison_plan", "at": "castle_won", "set": {"max_size": 300}}`; a template is `"use": "top"`, `"default"` or `"none"`. `book.DropPlan(holding, ownClan, x => x)` takes the holding's own plan away.
- A save and a load: `GarrisonBook.FromJson(JObject.Parse(book.ToJson().ToString()))`.
- What I am told of: `book.HeldBack(holding, ownClan, x => x)`, in words; null when there is nothing to tell.
