# Contract: battle-lieutenant (my lieutenant in a battle I fight)

Names and shapes only. What must happen is in the entries `battle-lieutenant.*`; the plan is on the battle tab of the page.

Two parts:

- **The tools**: my side of the field, whom it may command, my hand, spots and marks, orders carried out, the way to the battle room, notes on a tool that was wrong. `src/BannerlordAgents/Battle/`, and in the battle room everything but the next line.
- **The talk**: the box, my words on their way and their answers, the battle's conversation, the report to the campaign. `src/BannerlordAgents/LieutenantBattle*.cs`, and in the battle room `Lieutenant*.cs` and `LieutenantInstructions.md`.

Everything in the game runs on the game's thread, inside a frame of the battle. Neither part throws into the other: each guards its own.

## 1. The setting

`battle_lieutenant` in `battle.txt`: `off` (as it ships), `marks`, `talk` or `orders`. Each holds what stands before it.

| | what runs |
|---|---|
| `off` | nothing of all this: no part joins the battle, no program is started |
| `marks` | the key for spots, the marks, the key for "this was wrong". No conversation, no call to Claude, no order |
| `talk` | also the box and the conversation. `Take` gives nothing and says so |
| `orders` | also orders, in the field and in sieges. For sieges `battle_lieutenant_sieges` sets a step of its own, never further than this one (contract battle-my-sieges) |

It doesn't lean on `battle_agent`: either runs without the other. `battle_lieutenant_pace` (0.25, 0.1 to 1): the battle's speed while the box is open; 1 is full speed. `battle_lieutenant_old` (60, 10 to 600): seconds of battle after which an answer is only shown.

## 2. What the talk calls (the tools build it)

```csharp
namespace BannerlordAgents.Battle
{
    internal enum MyLevel { Off, Marks, Talk, Orders }

    /// My side of the battle I'm in, for my lieutenant. One for each battle.
    internal interface IMySide
    {
        MyLevel Level { get; }                 // as it counts in this battle: in a siege never further than battle_lieutenant_sieges
        double Pace { get; }                   // battle_lieutenant_pace
        double Old { get; }                    // battle_lieutenant_old
        bool There { get; }                    // both armies stand on the field: it can be looked at and asked about
        bool Fight { get; }                    // the fight has begun
        bool Over { get; }                     // decided, or I have left
        double T { get; }                      // the battle's own time (s)
        BattleAbout About { get; }             // from the opening on. Side, lords and men from my side; TheirOrders and PlanFile stay null; Undone: battles of its memory that a load has undone
        BattleFrameOfReference Frame { get; }  // null until There
        BattleGround Ground { get; }           // null until There
        BattleMoment Moment(bool full);        // Own: all my formations, whoever leads them; Order: what each does, and by whose word. Theirs: what I can see
        List<string> Given { get; }            // the names of the formations it has been given
        List<string> Since();                  // what became of its orders since the last call, a line each, for "last"; empties itself

        int Send(BattleWake w);                // to the battle room: N and Battle are filled in here; gives N. An own class made from BattleWake is written with all its fields
        bool Answer(out BattleReply r);        // the next answer, once
        string[] Keys { get; }                 // the tools' four keys, for a line of help: spots, point, wrong, stop
        string Gone { get; }                   // why no answer can come now, in words; null while the battle room is there or about to be

        MySideTaken Take(BattleAnswer a, double wordsAt);
                                               // wordsAt: T when the words it answers went out
        List<string> Mark(List<string> names); // these spots, crossings and ends of crossings are marked on the field; empty: the marks go. Gives the names it doesn't know; when it knows none of them, the marks stay
        List<string> Marks { get; }           // what is marked now, by an answer or by my keys, a line each with place and numbers
        string Wrong(string words, string spot, bool right);
                                               // keeps the moment with all that belongs to it; right: "that was exactly right". Gives the note's name, null when it couldn't
        void Stop(string why);                 // its orders are over for all formations, and they are mine again; the men keep the last order they had
    }

    internal sealed class MySideTaken
    {
        public List<string> Given, Refused;    // a line for each part, in words for me: "archers: go to spot 2", "archers: not given, you ordered them yourself since"
        public bool Any;                       // something was given
    }

    internal sealed class MyTold
    {
        public string Kind;      // refused (at its turn, after Take) | broken (what I ordered has broken down, or an error of ours has ended it) | asked (what I wanted to be told of) | hand (I took a formation back) | instead (a place that came too late has become a march) | stopped
        public string Text;      // one line, in words for me
        public string Formation; // null when it is about none
    }
}
```

`wordsAt` is all the tools need: each formation remembers when my hand last ordered it, and an order for one that I ordered at or after `wordsAt` isn't given. The age of an answer (`Old`) and "newer words count" are the talk's: it doesn't call `Take` then.

Questions the agent asks while it writes (looks, spots) are answered by the tools straight from the files. The talk has nothing to do with them.

**While the game hides the enemy.** While I place my men as the attacker, the game hides the defenders from me. "While I place my men" means: the mission has a `DeploymentMissionController`, and `IsDeploymentFinished` is false. Every land battle of a campaign opens with such a controller; where I place nobody it says in the same step in which the armies are set up that it is over, so there `Fight` is true as soon as `There` is. Until the fight begins `Moment(...).Theirs` is empty then, no question can name a formation of theirs, nothing of them is marked, and the keys for spots say why they do nothing. The talk says nothing about them either; only that they stand somewhere ahead, which the frame gives away, is no secret.

## 3. What the tools call (the talk builds it)

```csharp
namespace BannerlordAgents
{
    internal static class LieutenantBattle
    {
        static bool Wanted();                        // a lieutenant serves my realm in this game. Asked once as the battle opens, and only from level talk on
        static void Opened(IMySide side);            // the battle begins to load: About is there
        static void Tick(float dt);                  // each frame of the battle, after the tools' own work; dt: the clock on the wall, whatever the battle's speed
        static void Told(MyTold what);               // something for my eyes, once
        static void Ended(string result, bool left); // decided, or left; then nothing more is called
        static bool BoxOpen { get; }                 // while true the tools read no key
    }
}
```

At level `marks` none of these is called. An error that comes out of one of them ends the talk for this battle and nothing else: the pace is set back, and `Stop` is called.

## 4. The keys

| Key | Whose | What |
|---|---|---|
| Enter | the talk | opens the box, sends |
| Ctrl+B | the tools | spots for the formation I have chosen (the first of them; none chosen: my archers), or, with marks on the field, takes them away |
| Ctrl+P | the tools | the point I look at is checked like a spot and marked beside the others |
| Ctrl+M | the tools | "this was wrong": the moment is kept |
| Ctrl+C | the tools | stop: its orders are over for all formations |

The four letters stand in `battle.txt`: `battle_lieutenant_keys = B, P, M, C`, by the names the game has for its keys. A line that isn't four different keys leaves all four as they are here.

## 5. The pace

```csharp
internal static class BattlePace   // the talk builds it (LieutenantBattlePace.cs), the tools call Off as the last thing in every way out
{
    static void On(Mission m, double pace);
    static void Off();             // never throws, also when nothing is on. It takes back only its own request for a slower battle: the order menu and another mod have theirs
    static void Guard();           // each frame of the game, from outside the battle: on for longer than the box is open, or in another mission: off
}
```

## 6. Files between the game and the battle room

The lieutenant's battle room is the same program with a folder of its own: `BattleRoom.exe run --for lieutenant`, `%LOCALAPPDATA%\BannerlordAgents\battle\lieutenant\`. Same files, names and shapes as in [battle-talk](battle-talk.md), [battle-spots](battle-spots.md) and [battle-loading](battle-loading.md), and its own `battleroom.txt`, `room.json`, `room.lock`, `memory\` and `calls.jsonl`. Neither room looks into the other's folder.

**Wakes.** `kind`: `opening` (`asks` `nothing`) and `words` (`asks` `answer`). Beside what a wake holds already:

| Field | In | What |
|---|---|---|
| `war` | opening | text: how the war stands, the last talk on the map, how I like my battles fought |
| `said` | words | my newest words |
| `earlier` | words | words of mine not answered yet, a list, left out when there are none |
| `fight` | words | whether the fight has begun |
| `given` | words | the names of the formations given to it |
| `level` | both | `talk` or `orders` |
| `changes` | words | what has changed on the field since the last message it answered, a line each, in the words of `BattleDesk.Changes` ([battle-talk](battle-talk.md)); empty with the first words of a battle. The count goes from the last message whose answer reached me (battle-lieutenant.changes-from): one that came while its words were the newest and still waited. What it holds plays no part: it may only say something, and it may come after more than `Old` seconds of battle, so that it is only shown. Thrown away, and no line says so, is an answer that comes after its words were given up (older than `Old` when I wrote again, `GiveUp` seconds without one, `Gone`, or the room said that none comes), or after newer words of mine. The next message then goes back to the last one whose answer reached me, so a change can be told twice but is never left out. Enemies hidden from me until the fight began make no line when they are first seen |

**An answer** is what battle-talk has (`men`, `place`, `orders`, `write`; no `engines`), and:

| Field | Read by | What |
|---|---|---|
| `say` | the talk | one line for me, up to three when I asked for advice. Always there |
| `take`, `give_back` | the tools | names of formations given to it, or back to me, without an order. `take` may be `["all"]`: all but my guards |
| `guards` | the tools | `true`: my words named my guards, so their formation may be ordered in this answer |
| `tell` | the tools | `[{"when": "distance('their cavalry', 'archers') < 120", "say": "their riders are close to the archers"}]`: said once when it comes true |
| `keep` | the tools and the battle room | names of written orders I told it to remember. Only these stay after the battle. In `BattleAnswer.Keep`; a name that no written order has (none of ours, none made in this battle or remembered before, none in `write`) comes back in `Refused` |
| `mark` | the talk, through `Mark` | names of spots, of crossings and of their ends ([battle-crossings](battle-crossings.md)); `[]` takes the marks away; left out: the marks stay. Names `Mark` gives back are told to me at once (`Not marked: there is no place called "crossing 7" here.`) and to it with my next words, under `last` |
| `wrong` | the talk, through `Wrong` | `{"words": "...", "spot": "spot 2", "right": false}` |
| `note` | the talk | how I like my battles fought, a list, from what I said |
| `war` | the talk | what I said about the war, word for word, for the campaign's conversation |

`BattleAnswer` has `Take`, `GiveBack` (lists of names), `Guards` (bool) and `Tell` (list of `BattleTell { Expr When; string Text, Say }`). `BattleAnswers.Read(text)` stays as it is; `BattleAnswers.Read(text, mine: true)` reads these four too.

**Conditions of `tell`** are written as those of written orders ([battle-runner](battle-runner.md)), without a formation of their own, 400 characters at most. A formation is named in quotation marks, single or double:

- names: `battle_seconds`, `seconds` (since it was asked), `enemies`, `general_there`, `infantry`, `archers`, `cavalry`, `horse_archers`
- functions: `men(f)`, `had(f)`, `fallen(f)`, `fled(f)`, `arrows(f)`, `morale(f)`, `running(f)`, `speed(f)`, `ahead(f)`, `beside(f)`, `kind(f)`, `gone(f)`, `in_contact(f)`, `distance(a, b)`, `coming(a, b)` (how fast a comes towards b), `nearest(f)` (the name of the enemy's formation nearest to f), `min`, `max`, `abs`

**Newer words.** A wake `words` that comes while an older one is being answered stops that answer: the older one is refused with `overtaken`, which counts as no failure, and its words stand in `earlier`.

**The answer as text.** `BattleReply.Raw` is the inner `answer` as it was written, for what only the talk reads.

**Spots without Claude.** The module writes `find-<id>.json`:

```json
{"id": "k1", "find": {"around": "archers", "see": "their infantry", "hidden_from": "their archers", "for": "archers"}, "point": null,
 "about": {...}, "frame": {...}, "ground": {...}, "moment": {...}}
```

`check` instead of `find` for one place, with `"at": "the point"` and `point` as `[x, y, z]` on the map. The fields are those of the agents' tools ([battle-spots](battle-spots.md)). The room looks with the agents' own search, at any level and without a call, and answers `find-<id>.out.json`: `{"id": "k1", "text": "<what an agent would be told>"}`. Of several open ones only the newest is answered.

The look files of such a question carry `"find": "k1"`. Every question for spots carries `men` (how many shall stand there), `one` (one place was asked about) and, for each place tried, `room` (how many have ground under them). What is marked the module takes from the question and from what it saw itself.

## 7. What is marked on the field

```csharp
internal sealed class MyMark
{
    public string Name;               // "spot 3"; null for a refused place
    public double[] At, Face;         // on the map
    public double? Width;
    public List<string> Lines;        // for its board: how high, what it sees, who sees it, room and way
    public string Short;              // what stands at it while I look at another one
    public string No;                 // refused: why
    public List<double[]> Stands;     // where some of the men would stand, for small flags
}
internal sealed class MySight { public double[] From, To, Cut; }   // Cut: where something stands in the way; null: free

internal sealed class BattleMarkBook  // what a battle's questions have brought, and what of it is marked. No game types
{
    void Looked(SpotQuestion q, IReadOnlyList<SpotRow> rows);   // a look at places is done; a first look (keep off) only says what was refused
    bool ShowFound(string find, bool add);                      // the spots and refused places of my own question; false: nothing to mark
    void Show(IEnumerable<string> names); void Clear();
    MyMark By(string name); List<MyMark> Shown; int Version; List<double[]> Flags();
    static List<MySight> Between(eyes, breasts, Func<from, to, share of the line that is free> free);
}
```

At most `SpotsMost` 8 spots, `RefusedMost` 12 refused places, `FlagsMost` 96 small flags and `SightsMost` 12 sight lines are drawn. All of it is gone when the battle is decided or left.

## 8. The note "this was wrong"

`note-<n>.json` in the battle's folder: `{"at", "t", "right", "words", "spot", "question", "answer", "first", "first_answer", "marks", "about", "frame", "ground", "moment", "camera": [x, y, z, the way it looks], "recording"}`; `words` is left out when it was the key. `question` and `answer` are those of the spot it is about, else the newest, also when nothing came of it; `first` and `first_answer` the look by which its places were chosen or refused.

## 9. Whose men they are

Everything my lieutenant may do passes one book, which knows no game: only what comes out of it is carried out.

```csharp
internal sealed class BattleMyMen
{
    BattleMyMen(MyLevel level);
    void Field(IEnumerable<string> mine, string guards);       // each look: the formations I command (as a guest only those), and my guards' formation or null
    void Hand(IEnumerable<string> names, double t);            // I ordered these myself at t; null: all of mine
    void Changed(string name, double t);                       // the game or another mod changed an order it had given
    MyPart Take(BattleAnswer a, double wordsAt, BattleMoment now);
    bool Stands(string name, int ticket);                      // asked again when an order's turn comes: nothing has come between. A ticket never given out stands for nobody
    void Gone(string name); void Done(string name, int ticket);   // an order that was to be given once has been given. Each of these has a ticket of its own
    void Stop(string why, double t); void Decided();
    bool Fight;                                                // set when the fight begins: nobody is set down from then on
    List<string> Given { get; } List<string> Since(); List<MyTold> Told();   // both empty themselves
    List<string> Fell();                                       // I fell: these are taken back from the game's AI, no other
}
internal sealed class MyPart                                   // what may be carried out of an answer, and what not
{
    List<BattleOrder> Orders; List<BattleMove> Men; List<BattlePlacing> Place; List<BattleTell> Tell;
    List<string> Refused; Dictionary<string, int> Tickets;     // by formation
    HashSet<BattleOrder> Late;                                 // of Orders: those that were a place and came after the fight had begun
    HashSet<string> Once;                                      // these formations are ordered once and are mine again right after
    List<KeyValuePair<string, string>> Write;                  // the answer's written orders, at level `orders`: the game's part keeps them on its shelf before any order of the answer is looked at
    List<string> Back;                                         // formations that were given and are given back by this answer: the game's part lets go of what it still holds for them
}
```

1. An order for a formation gives it; so does `take`, and a move of men for both formations it names. `take: ["all"]` is all I command but my guards.
2. My hand at or after `wordsAt` keeps everything of that answer from that formation, a move of men into or out of it too. The other formations of the answer go on. For a formation it was never given my hand changes nothing else.
3. My hand ends all that is the lieutenant's for that formation: the order, its `then`, a written order, a move of men under way, and what waits for its turn.
4. The formation that was once my guards' stays that to the battle's end, also after my fall. My guards: `take` never takes them. With `guards: true` an order that names them is given once; then they are mine again. A written order, a `then` and a move of men into or out of them are refused even so. No other formation gets their name.
5. `give_back` makes void whatever still waits for that formation from earlier answers. With an order for it in the same answer: that order is given once, then it is mine. `take` and `give_back` together: mine.
6. Below `orders`, orders, places, men, `take` and `write` give nothing and come back in `Refused`; `tell` works, for it moves nobody. After the battle is decided nothing works.
7. A formation is set down only before the fight. When `Fight` is true a `place` for a formation comes out as an order in `Orders`: `go` to the same place with its `face`, `width` and `shape`, before the answer's own orders, and stands in `Late`. All that holds for an order holds for it (my hand since `wordsAt`, my guards, `give_back`). With an order for the same formation in the answer it comes back in `Refused` instead: `archers: placed at spot 2: left out, the fight has begun, and the order for it in the same answer counts`. An engine's `place` is refused then, as before. Orders may come before the fight too; they are given when it begins, unless my hand has come between.

   When such a march is given, I and the lieutenant are told once (`MyTold`, kind `instead`): `archers: the fight had begun, so they march there instead of being set down`. When it can't be given, the line of any order that couldn't be given says so, and this one doesn't come.
8. When I fall, the formations it has are taken back from the game's AI, and what they were ordered stands. New words of mine may still give it others.
9. What is given back, for whatever reason, keeps what it was told last; only a written order ends with the men standing where they are. Nothing here ever switches the game's AI on, changes how they shoot or ride, or touches a formation it wasn't given.
10. `Stop` at `t` counts like my hand on every formation, also those never given: words up to `t` move nobody.
11. A formation that is no longer among `mine` in `Field` is no longer given, and its tickets don't stand. `mine` holds the guards' formation too.
12. A move of men that isn't made gives neither formation. In another lord's army men can't be moved to a formation of his.

**The conditions of `tell`:** `BattleWatch` with `static BattleTell Read(JToken t, out string fault)`, `void Add(BattleTell t, double at)`, `List<string> Look(BattleMoment now)` (what came true, each once), `void Clear()`. One that is true already is told at the next look. Giving a formation back or ordering it by hand leaves them; `Stop`, an error of ours that ends all orders, and the battle's end clear them.

**When our own code fails** (`battle-lieutenant.our-error`, `.our-error-all`, `.our-errors-most`; 0.41.0):

- An error clears what I asked to be told of only when all orders end.
- The new line has the kind `broken` and names the formation (`MyTold.Formation`).
- An error while a formation is only looked at counts as inside its order when it is under one, else as outside.
- Calling men back from a machine as my own hand takes their formation is one of its orders: when that fails, only that ends, and the others are called back all the same.
- A move of men from one formation to another is one of its orders too, though it names two formations: when it fails, only the move ends, and both formations keep what they had, their orders and whose they are. Men who have gone over by then stay there, the line says how many, and the game is told that both formations have changed.
- A formation that couldn't be looked at for a moment is neither there nor gone: `gone(...)` isn't known then, and what I asked to be told of waits.
- The three (`battle-lieutenant.our-errors-most`) is fixed in the code, not in `battle.txt`.
- After the third, whatever I ask for is answered with a refusal that says so: no more orders in this battle.

**The settings:** `BattleOptions.Lieutenant`, `.Pace`, `.Old`, `.Keys` (four names), `MyLevel LevelIn(BattleKind kind)`: in the field as set, in a storm the lower of this and `LieutenantSieges`, in every other kind `Off`.

## 10. What a wake and the battle's facts hold

A `call` in a written order on my side is told to me at that moment (kind `asked`) and wakes nobody.

`BattleWake`: `n`, `battle`, `kind`, `asks`, `t`, `why`, `last`, `changes`, `about`, `frame`, `ground`, `moment`. `about` (`BattleAbout`): `kind`, `side`, `realm`, `place`, `date`, `campaign`, `load`, `plan_file`, `terrain`, `walls`, `siege`, `hours`, `lords`, `their_lords`, `own_men`, `their_men`, `their_orders`, `undone`; on my side `realm`, `lords` and `own_men` are mine. `moment` on my side also has `allies` (others on my side, who take no orders here; left out when there are none), of each own formation `guards: true` for my bodyguards and `by` (`"me"`, `"you"` or `"another"`: whose order it has; `another`: a formation of my team that another lord commands), and `general` is myself.

## 11. The battle room for either side

`Role` (`src/BannerlordAgents.BattleRoom/Role.cs`) says whom a room serves; the rest of the room is the same for both. `LieutenantRole` is the lieutenant's; the talk overrides in a part of its own (`LieutenantRole.cs`): `Fresh()` (its settings' defaults), `Instructions(language)`, `Compose(battle, n, wake, extra)` (a wake in words), `Opening(memory)`, `NotNow(kind, battle)` (why the field can't be looked at), `Read(answer)`, `Overtakes(kind)` (a newer wake stops this answer). It has no session after a battle.

Of a message in words: `WHAT HAS CHANGED ON THE FIELD SINCE THE LAST MESSAGE YOU ANSWERED` has the lines of `changes`, and is left out when there are none and in the first message of a conversation that begins in the middle of a battle.

`Role.For(name)` gives the role, `role.Root()` its folder (below `BANNERLORD_AGENTS_ROOT` when that is set), `new Room(root, settings, gameWatch, echo, role)` a room for it. `Finds.Look(battle, settings, cancel)` answers the open `find` files, `Busy` until it has; `Finds.Map` stands in for the map's files in a check.

## 12. A battle that is over, to be read

`BattleRoom.exe review [--battle <folder>] [--for lieutenant]` writes `review.html` into the battle's folder: message by message what the agent was told, what it asked and was answered (`talk\<n>-questions.txt`: `ASKED <tool> <question>`, then the answer in words), what it ordered, and what became of it. Not while the battle goes on. `scripts\battle.ps1 review` and `my-review` open the last one.

## 13. The part inside the game

For checks on the game's own `Team`, `Formation` and `OrderController`. All of it runs in `OnMissionTick`, except where it says otherwise.

```csharp
internal sealed class BattleMine : MissionLogic, IMySide
{
    static void Attach(Mission mission);          // from SubModule.OnMissionBehaviorInitialize: settings, level, the way to the room; adds itself and the view of the marks
    BattleMine(BattleOptions o, MyLevel level, BattleAbout about, BattleChannel channel);   // what Attach makes. The talk isn't called unless Attach opened it
    override void OnMissionTick(float dt);        // each frame; the first one that finds both armies set down three frames running begins it (There)
    MySideTaken Take(BattleAnswer a, double wordsAt);   // an answer comes in; what waits is given in the following frames
    void Stop(string why);                        // may come from outside the battle's turn: the book closes at once, the men are touched in the next OnMissionTick
    override void OnAgentRemoved(...);            // my fall: the next OnMissionTick takes back what the lieutenant has
    override void OnMissionResultReady(MissionResult r);   // decided: the book closes, no formation is touched
    override void OnRemoveBehavior();             // the end, once; also OnEndMission and OnMissionStateFinalized
}
```

A private handler listens to `BattleSeat.My(mission).Own.OnOrderIssued` from There on, at level `orders`, until the end. It counts an order whose controller is that team's `PlayerOrderController`, for every formation in its list and among its parameters.

The orders themselves, which can also be driven alone:

```csharp
var seat = BattleSeat.My(mission);                // Own: PlayerTeam. Places: 0 to 7, and 9 for the guards
var field = new BattleField(mission, seat);       // SetFrame(siege) first; Moment(withMen, seen, order), Name(formation), By(name), Of(slot)
var hands = new BattleHands(mission, field) { Book = men, Full = () => field.Moment(true, true, null) };
hands.TakeMine(MyPart p, Func<BattleMoment> now, BattleGround ground);   // into the queue
hands.Work(false);                                // each frame: what waits, a millisecond's worth
hands.WatchMine(Func<BattleMoment> now, BattleGround ground, bool look); // each frame after it; look: twice a second, when rules are read
hands.SetDown(BattlePlacing p, BattleMoment now); // before the fight, at once
hands.Let(int slot, bool stand); hands.LetAll(bool stand); hands.TakeBack(IEnumerable<string> names);
bool hands.Holds(int slot);
```

`TakeOver`, `Watch` and `Release`, with which the enemy's agent leads a whole army, do nothing when `Book` is set (`Release` is `LetAll(true)` then).
