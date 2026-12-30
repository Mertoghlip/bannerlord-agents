# Contract: a front in my lieutenant's hands (handed-over)

For the lieutenant.task* entries and lieutenant.hands-over. Names and shapes only. What must happen is in the entries and their notes. The wording of every line is free; the facts an entry names must be in it. In the code a task is called `Front`, because `Task` is a word of the language.

Four parts that can be built and checked apart: the card and its limits, what wakes it, the talk in the game, the war room's conversation.

## 1. The card and its limits: `FrontCard`, `FrontBook`, `FrontRules` (they need no game)

`FrontCard`: `Name`, `Goal`, `EndsWhen` (texts); `Hold`, `Take`, `Places` (ids of castles, towns and villages: held, may be taken, and others that belong to it); `Lords` (lord ids); `ClanLords` (`bool`: my lieutenant may suggest other lords of my own clan for it; one who stands in `Lords` is allowed whatever this says); `PullBack` (`double`), `Stay` (`int`, a number for every place of `Hold`), `ReportDays` (`double`); `Given` (`int`, the message of mine whose answer began it or changed it last), `Since` (`double`, hours of the game).

- `FrontCard.Read(JObject o, FrontWorld w, out List<string> faults)`: a card as an answer writes it. `faults` are what can't stand, each with the name it is about; a card with faults isn't shown as one that can begin.
- `card.ToJson()`, `card.Words(FrontWorld w)` (the lines I read, a `List<string>`), `card.Same(FrontCard other)`.
- As an answer writes it: `{"name": "orc front", "goal": "...", "hold": ["town_R1"], "take": ["town_MM3"], "places": [], "lords": ["lord_E3_4"], "clan_lords": false, "pull_back": 0.75, "stay": 3, "report_days": 3, "ends_when": "..."}`. What is left out has the setting's value.

`FrontWorld`: what these parts must know of the game, filled by the game or by a check: `Player` (my hero id), `ClanLords` (a set of ids), `Func<string, bool>` `IsLord` (leads or led a party, of my realm), `LeadsNow`, `IsPlace`, `Ours`; `Func<string, double[]>` `PlaceAt`, `LordAt`, `PartyAt` (x and y, or null); `Func<string, string>` `Name`; `Func<string, bool>` `HostNear` (an enemy host within a day's march of that place); `Func<string, int>` `Guarding` (how many of the task's lords guard that place now); `Func<string, string>` `GuardOf` (the place that lord guards, or null). And

- `Func<string, string>` `Id`: the id of a place or lord however it was written; null when there is none or two have that name; not set, a word stands for itself;
- `Func<string, string[]>` `ArmyOf`: the ids of the lords in the army that lord leads or marches in, its leader first; null when he is in none; not set, `disband` is refused, because nobody can say who marches there;
- `Func<double[], string>` `NearestOurs`: the castle or town of ours nearest to that x and y that isn't besieged; null when none is free, and then a retreat may go to any of ours; not set, no order leads out of the area, not to pull back either;
- `Func<JObject, double>` `Influence`: what my own clan would pay in influence for that order (`gather`, `add`, `join` or `boost`, by itself, without its next ones); 0 for nothing, no number (NaN) when nobody can say. The cost stands in the verdict's `Why`. Not set, an order that calls lords under a lord of my clan (`ClanLords`), or buys his army cohesion, becomes a proposal, since nobody can say what it costs.

`Guarding` and `GuardOf` include the orders given just before in the same answer: `garrison` at a place counts as guarding it, a guard order whose `then` leads away doesn't.

`FrontBook`: `Running` (a `FrontCard`, or null), `Shown` (the card that waits for my yes, or null), and

- `Show` and `Begin` know no `FrontWorld`: whoever calls them never does it with a card that has faults.
- `Show(FrontCard card, int chat)`;
- `Showing`, an `int`: new each time a card is shown that differs from the one that waits. The same card shown again keeps its number, and I could read it since the answer that showed it first (`read` is held against that one). Once I have ordered a lord of the waiting card away, the card that waits is the one without him: shown so it keeps its number, shown again with him it counts as a new showing: a yes I wrote before it is refused, the card waits, and the answer says why;
- `Begin(FrontCard asked, int chat, bool typed, int read, double hours, bool seen = true)`, a `string`: null when it has begun, else why not. `asked` null stands for the card shown; `typed`: I typed the words of message `chat`; `read`: the last answer I had when I wrote them; `seen` false: the card that waits now came into the window only after I had written them. The two are checked apart, and either one is enough to refuse: a late answer to an older message can show a card after my yes, and `read` alone wouldn't tell. The talk notes `Showing` when a message of mine goes out (`FrontTalk.Sends`) and gives `seen` as "it is the same now";
- `Change(JObject fields, int chat, bool typed, FrontWorld w)`, a `string`: null when it holds, else why not (it is `Shown` then); in `fields`, null leaves a field as it was, `[]` empties a list;
- `End(string why)`; `Leaves(string lord, string why)`; `Struck(string lord, string why)`; `News()`, the lines on lords who left or were struck off since it was last asked;
- `KeepForSave()`, a `JObject`; `AtLoad(JObject kept)`; `Clear()`.

`FrontRules.Judge(JObject order, FrontCard card, FrontWorld w)`, a `FrontVerdict`: `Allowed` (`bool`), `Why` (a `string`, when not), `Order` (the order as it is given, with the card's limit in it), `Note` (a `string`, null for none: what the answer to an allowed order has to say beside it, such as that no castle or town of ours is free for a retreat). It looks at the whole order, `then` and every lord, place, target and list in it.

The limit goes into `pull_back` of besiege, relieve and gather (contract `safer-orders.md`), into `give_up_odds` of engage, `withdraw_at` of harass, `bigger_ratio` of hunt and `avoid_ratio` of raid; a smaller number is the stricter one. `strike_below` of defend and harass and `raid_below` of harass come down to it as well: named or usual (`FrontRules.StrikeBelow`, `FrontRules.RaidBelow`), whichever is looser than the card is written as the card's; in adjust only when they are named. `shelter_at` stays as it is written.

`FrontRules.InArea(FrontCard card, FrontWorld w, double[] at)`, a `bool`; `at` is x and y.

Settings, `internal static`, for a check to set: `FrontRules.Around`, `FrontCard.UsualPullBack`, `FrontCard.UsualReportDays` (`double`), `FrontCard.UsualStay` (`int`).

## 2. What wakes it: `FrontNews`, `FrontWakes`, `FrontClock`, `FrontPace`

- `FrontNews { double Hours, string Kind, string Text, string Lord, string Place, bool Danger }`. `Kind`: `battle`, `siege`, `place`, `host`, `lord`, `food`, `order`, `decision`, `limit`, `quiet`.
- `FrontWakes.Of(FrontView now, FrontView before, IEnumerable<Trigger> triggers, FrontCard card)`, a list of `FrontNews`: what is new for that task between two hours. `FrontView`: `Hours`, `Lords` (id, `Name`, `InBattle`, `Besieging`, `Leads`, `Prisoner`, `Men`, `Strength`, `FoodDays`, `Near`, the strength of the enemies within a day's march, `Party`, his party's id, `Attacked`, a `bool?`: the enemy began the fight he is in, and `InArmy`, a `bool`: he marches in somebody's army), `Places` (id, `Name`, `Ours`, `Besieged`, `BesiegedByUs`, `FoodDays`, `Besiegers`, the strength of those who besiege it, 0 when it isn't known), `Hosts` (`Place`, `Lords`, `Men`, `Strength`).
- `FrontClock`: `Add(FrontNews n)`; `Due(double hours, DateTime real)`, a `string` (why it looks now) or null; `Take()`, the news of this look, the danger first; `Looked(double hours, DateTime real)`; `Answered()`; `Failed(DateTime real)`; `Left(DateTime real)`, how many answers are left in the hour; `UsedUp(DateTime real)`, `bool`, true once for each time they run out. It reads no clock of its own. `Due` gives `danger`, `news`, `quiet` or `again`, the words `kind` has in `front\chat.json`. Also `Danger` (an `int`, new for each danger), `DangerWaits(DateTime real)` and `GaveUp()` (`bool`, true once when the second answer didn't come either). `Overdue(DateTime real)`, a `bool`: the answer that is out has taken longer than a task waits; whoever asked then calls `Failed`, and only after that does `Due` give `again`. While an answer is out, `Take()` gives all news no answer has come to. `Answered()` settles the news of the look that is out, not what came after it was sent. When `real` goes back by more than a minute, the answers of the hour and the wait for one are counted anew from there.
- `FrontPace.Next(FrontPace.State s, CampaignTimeControlMode mode, bool dangerWaits, int danger)`: the mode the game is to have now (null: leave it), `s` remembering what I had and for which danger I sped it up again. `danger` is a number that is new for each danger.
- `FrontReading.KeepForSave()`, a `JObject` (null: nothing read yet), and `FrontReading.Follow(FrontCard card, JObject kept)`: the picture of the hour of a save, with what was last told of each danger and host. In a save's orders file: `front.reading`.
- Settings, `internal static`, for a check to set: `FrontWakes.PullsBack`, `.Grown`, `.LordFood`, `.PlaceFood`; `FrontClock.GathersHours`, `.QuietHours`, `.AnswersAnHour`, `.KeptForDanger`, `.WaitsSeconds`; `FrontPace.On`.

## 3. The talk in the game: `FrontTalk` (static, internal; the game's thread unless said)

- Folder: `front` inside the lieutenant's own channel folder: `front\chat.json` out, `front\orders\chat-N.json` in, `front\receipts.log`. Its messages have numbers of their own, from 1 on for each campaign.
- **My lieutenant's answer** may have `task`: `{"do": "card", "card": {...}}` shows a card; `{"do": "begin"}`, with or without `card`; `{"do": "change", "card": {only what changes}}`; `{"do": "take_back", "lords": "guard" | "keep" | "free"}`; `{"do": "tell", "words": "..."}`, words of mine for the task; `{"do": "agree", "proposals": [2, 3]}`, my yes to proposals of the task by their numbers, without `proposals` to all that wait. They go out with `Front` = true and `Of` = the message with my yes, each once; one of gold, grain or another realm goes the way my lieutenant's own go. `{"do": "refuse", "proposals": [1]}`, my no, without `proposals` to all that wait: they are gone, and the task is told. Both count only for words I typed after the proposal stood in the window. An order written out in `orders` counts as the yes to a proposal only when lord, order, place, numbers, lords beside him and next orders are all the same; any other is an order of my own.
- **The task's answer** (`front\orders\chat-N.json`): `chat`, `say` (the first line for me, or null: nothing to report), `detail`, `orders`, `propose`, `ask` (a question for me, or null), `ended` (null, or why it ends), `failed`. `orders` are as in every answer. They go to the game through `Orders.FromAgent` with `Front` = true and `Of` = the message of mine that gave the task (`FrontCard.Given`).
- `FrontTalk.Frame()`: the look of one frame on the game's thread. It asks the clock whether the task is due, sees that an answer is overdue and notices my own orders. It doesn't ask for the map screen. `FrontTalk.Real`, a static `Func<DateTime>`: real time, for the wait for an answer and the answers an hour; left alone it is a clock that goes on evenly whatever is done to the laptop's own. An hour of the game comes through `Brain.OnHour(snapshot)`, news also through `FrontTalk.Clock.Add`.
- `FrontTalk.Sent(int n)`, `FrontTalk.ReadAnswer(string path, string realm, out string trouble)`, `FrontTalk.Book` (the `FrontBook`), `FrontTalk.Clock`, `FrontTalk.Reset()` (a load begins), `FrontTalk.KeepForSave()`, `FrontTalk.AtLoad(JObject)`: as with the lieutenant's own. In a save's orders file: the field `front`.
- `front\chat.json`: `number`, `kind` (`begin`, `news`, `danger`, `quiet`, `words`, `again`), `date`, `hours`, `campaign`, `realm`, `load_id`, `loaded_at`, `save_history`, `card` (the card as JSON, with `since`, the hour it was handed over, which stays when the card changes), `card_words`, `news`, `words` (mine since the last look), `lords`, `area`, `orders` (what became of those it gave before), `proposals` (`number` and `text` each; the numbers count on as long as the task runs), `question` (the one that still stands), `report_due` (`bool`), `answers_left`. `front\report.txt`: the realm's report of that hour.
- **What my lieutenant is told of the task:** `front` in its own `chat.json`, a list of lines (absent when no task runs and no card waits). After a task has ended it stands there once more, with why.
- `begin`, `agree`, `refuse` and `take_back` count only in an answer to words of mine. In one my lieutenant gives to a wake of its own, or to a refused order, they do nothing; a `change` there is shown to me and waits for my yes.
- An answer file of the task that names another `campaign` or another `load_id` than the one that is open is set aside unread: the numbers begin at 1 in each campaign. One without these fields is taken.
- An answer to an older message of the task that comes while a newer one is out is taken too, and the newer one's after it. The clock goes on waiting for the newer one, and the news the older look had is settled (`FrontClock.Settled(news)`).
- When a report is due (`FrontCard.ReportDays`), the task looks at that hour by itself, with `report_due` true; it doesn't wait for news. When its answer has nothing to `say`, the game's side makes the line for me out of what happened since the last report, and the report counts as given.
- `ask` in the task's answer is the question that stands now: written again it is the same question, null means it is settled.
- `{"do": "change", "card": {...}, "lords": "guard" | "keep" | "free"}`: `lords` says what those do whom the change takes off the card; left out, `guard`, as with `take_back`. When a card has changed, each order under way of a lord who stays on it, and its next ones, are judged by it anew. They go through `FrontRules.Judge` again. One that doesn't fit ends for good, a next one too (it doesn't come back when the change is taken back), and one that fits gets the card's limit when that is stricter; which, stands in the window and in the line of `front` in my lieutenant's next message; an order I agreed to beyond the card goes on.
- `FrontTalk.NextFits(string lord, JObject then, out string why)`, a `bool`: may the next order of a front's lord start by the card as it is now? The game asks it when the hour has come (`Orders`); a no is told like any refused next order.
- An order of mine to a lord who leads an army takes off the task all who march in that army with him.
- A lord my own order took off the task comes back by `{"do": "change", "card": {"lords": [the whole list]}}`.
- Kept in the save's conversation (`chat.jsonl`): `k` = `front` (what it told me; `say`, `t`), `front_card`, `front_ended`.
- `FrontTalk.Line()`, the line in my lieutenant's window (null: no task runs); `FrontTalk.TakeBack(string lords)`; the window's data: `LieutenantVM.HasFront`, `FrontText`, `FrontCardShown`, `FrontCardText`, `ExecuteFront()` (a click on the line), `ExecuteTakeBack()`.
- Told to me: `LieutenantWindow.Add` and `InformationManager.DisplayMessageInternal`.
- An order of mine for one of its lords: through my lieutenant (`Lieutenant.Carry`), `PacLink.ByHand(Hero)`, `Orders.CalledByRuler(MobileParty)`; a check calls `FrontTalk.Mine(string lord, string how)`. Gold, grain and a wage limit of mine for him are no order to him: he stays on the task.

## 4. The war room's conversation: `FrontRoom`

- It runs in the lieutenant's war room beside the other conversation, on a thread of its own, with the same settings (`warroom.txt`), its own memory folder `memory-front\<campaign>` and its own `chat.json` and `orders` in `front`.
- Its instructions: `agent/lieutenant-front.template.md`, in the lieutenant's folder `warroom-front.md`. Without that file no task can begin, and my lieutenant is told why with its next message, also one whose memory is written anew each time (`memory = written`).
- The lieutenant's own instructions gain a part on tasks: when to show a card, what stands on it, and how `task` is written.
- The answer the lieutenant's room writes for the game carries `task` as the agent wrote it. Without `warroom-front.md`, `card` and `begin` are left out of it.
- `LieutenantRoom.Run` starts it. There is no door of its own: a check works through the files.
- Of `front\chat.json`, `news`, `words`, `lords`, `area`, `orders` and `proposals` are lists of lines. The war room also takes objects or one text. `question` is the question that still stands. A field it doesn't know reaches the prompt whole, under its name in capitals.
- The first line of every message says which conversation it is, also of one asked again; my lieutenant's own messages stay as they are.
- A look is known by campaign, load and number together.
- After a load its conversation goes back to the last answer that save holds, as my lieutenant's own does, and the message says so. A new one begins only when the save is older than the conversation. A save of another game than the one it went on with isn't carried on, however late that save is: the conversation goes back to where the two games parted. What an older game handed over isn't shown in this one (`load` in the list of handovers). My lieutenant's own conversation does the same.
- `again` comes from the game. The war room repeats a failed call by itself as in the other rooms, and stops one the game no longer waits for.
- It reads `warroom.txt` once, when the war room starts, as my lieutenant's own conversation does; the instructions with every call. It has the same `tools.txt`, and is handed over to a fresh conversation in the same way. Another task begins one of its own.
- One order for several lords may be written once, with `each` (their ids) in place of `lord`; in the answer's file it is one order for each, however often he is named; an empty list is no order. With a `lord` beside the list the order is refused, in `propose` too, the others of the answer go through, and the task reads why with its next message.
- `say` is one line. What stands after its first line goes to the front of `detail`.
- Every field of an object in one of those lists that it doesn't know stands in that object's line.
- The file of an answer is put there whole: from the moment it is there, every reading of it is whole.
- The file of an answer always has all its fields, `campaign` and `load_id` of the message it answers among them; `failed` is true when there was no answer or none that could be read.
- An answer that names a field twice can't be read (`FrontRoom.Extract`).
- For checks without Claude: `Claude.Fake`, as in the other rooms; the prompt says which conversation it is in its first line.

## For the checks

Parts 1 and 2 need no game. Part 3 needs the game's own types, bare, in a domain of its own, as in [ruler-gold](ruler-gold.md): the order `{"do": "defend", "lord": "...", "at": "..."}` is the simplest one that goes through, and `receipts.log` in `front` has one line for each. Part 4 is checked in the war room's self-test.
