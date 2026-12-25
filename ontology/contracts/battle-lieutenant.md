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
| `orders` | also orders, in field battles. In a siege it stays at `talk` |

It doesn't lean on `battle_agent`: either runs without the other. `battle_lieutenant_pace` (0.25, 0.1 to 1): the battle's speed while the box is open; 1 is full speed. `battle_lieutenant_old` (60, 10 to 600): seconds of battle after which an answer is only shown.

## 2. What the talk calls (the tools build it)

```csharp
namespace BannerlordAgents.Battle
{
    internal enum MyLevel { Off, Marks, Talk, Orders }

    /// My side of the battle I'm in, for my lieutenant. One for each battle.
    internal interface IMySide
    {
        MyLevel Level { get; }                 // as it counts in this battle: never Orders in a siege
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
        void Mark(List<string> spots);         // these spots are marked on the field; empty: the marks go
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
        public string Kind;      // refused (at its turn, after Take) | broken (what I ordered has broken down) | asked (what I wanted to be told of) | hand (I took a formation back) | stopped
        public string Text;      // one line, in words for me
        public string Formation; // null when it is about none
    }
}
```

`wordsAt` is all the tools need: each formation remembers when my hand last ordered it, and an order for one that I ordered at or after `wordsAt` isn't given. The age of an answer (`Old`) and "newer words count" are the talk's: it doesn't call `Take` then.

Questions the agent asks while it writes (looks, spots) are answered by the tools straight from the files. The talk has nothing to do with them.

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

**An answer** is what battle-talk has (`men`, `place`, `orders`, `write`; no `engines`), and:

| Field | Read by | What |
|---|---|---|
| `say` | the talk | one line for me, up to three when I asked for advice. Always there |
| `take`, `give_back` | the tools | names of formations given to it, or back to me, without an order. `take` may be `["all"]`: all but my guards |
| `guards` | the tools | `true`: my words named my guards, so their formation may be ordered in this answer |
| `tell` | the tools | `[{"when": "distance(\"their cavalry\", \"archers\") < 120", "say": "their riders are close to the archers"}]`: said once when it comes true |
| `keep` | the battle room | names of written orders I told it to remember. Only these stay after the battle |
| `mark` | the talk, through `Mark` | names of spots; `[]` takes the marks away; left out: the marks stay |
| `wrong` | the talk, through `Wrong` | `{"words": "...", "spot": "spot 2", "right": false}` |
| `note` | the talk | how I like my battles fought, a list, from what I said |
| `war` | the talk | what I said about the war, word for word, for the campaign's conversation |

`BattleAnswer` has `Take`, `GiveBack` (lists of names), `Guards` (bool) and `Tell` (list of `BattleTell { Expr When; string Text, Say }`). `BattleAnswers.Read(text)` stays as it is; `BattleAnswers.Read(text, mine: true)` reads these four too.

**Conditions of `tell`** are written as those of written orders ([battle-runner](battle-runner.md)), without a formation of their own:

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

At most `SpotsMost` 8 spots, `RefusedMost` 12 refused places, `FlagsMost` 96 small flags and `SightsMost` 24 sight lines are drawn. All of it is gone when the battle is decided or left.

## 8. The note "this was wrong"

`note-<n>.json` in the battle's folder: `{"at", "t", "right", "words", "spot", "question", "answer", "marks", "about", "frame", "ground", "moment", "camera": [x, y, z, the way it looks], "recording"}`; `words` is left out when it was the key.

## 9. The battle room for either side

`Role` (`src/BannerlordAgents.BattleRoom/Role.cs`) says whom a room serves; the rest of the room is the same for both. `LieutenantRole` is the lieutenant's; the talk overrides in a part of its own (`LieutenantRole.cs`): `Fresh()` (its settings' defaults), `Instructions(language)`, `Compose(battle, n, wake, extra)` (a wake in words), `Opening(memory)`, `NotNow(kind, battle)` (why the field can't be looked at), `Read(answer)`, `Overtakes(kind)` (a newer wake stops this answer). It has no session after a battle.
