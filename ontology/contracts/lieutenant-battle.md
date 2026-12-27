# Contract: lieutenant-battle (I talk to my lieutenant in a battle)

Names and shapes only. What must happen is in the entries of the unit `lieutenant-in-battle`; how the tools and the talk meet is in [battle-lieutenant](battle-lieutenant.md). This is what stands inside the talk, so that it can be tried without a game.

## 1. In the module (`src/BannerlordAgents/`, namespace `BannerlordAgents`)

The shell the tools call is `LieutenantBattle` (contract battle-lieutenant, 3). It holds one `LieutenantBattleTalk` for a battle and drives the box.

```csharp
/// A wake as the talk sends it: every field of BattleWake, and its own.
internal sealed class LieutenantWake : BattleWake
{
    public string War;             // opening
    public string Said;            // words
    public List<string> Earlier;   // words: null when there are none
    public bool? Fight; public List<string> Given; public string Level;   // "talk" | "orders"
    public double[] LookFrom, LookTo;   // words: from where I look as I send them, and which way ([ahead, beside])
    public List<string> Marks;          // words: what is marked on the field now; null when nothing is
}

/// One battle's talk, without the game: it needs an IMySide and nothing else.
internal sealed class LieutenantBattleTalk
{
    internal LieutenantBattleTalk(IMySide side, string war, Action<object> kept = null);   // kept: a record of everything said, as it is said
    internal Func<double[]> View;                  // from where I look, on the map: x, y, dx, dy; may stay null
    internal void Open();                          // sends the opening wake
    internal void Says(string words);              // I pressed Enter in the box; the words go out with the next Tick
    internal void Tick(double dt);                 // each frame; dt: seconds by the clock on the wall
    internal void Tell(MyTold what);
    internal bool Over { get; }                    // from the first Tick on in which side.Over is true
    internal void Close();                         // the battle is over
    internal string Report(string result, bool left, BattleMoment last);   // for the campaign's conversation; null when I said nothing

    internal List<Line> Lines;                     // everything the box holds, oldest first
    internal List<Line> Recent { get; }            // the last of them, as many as fit in the box
    internal List<Line> Shown;                     // to be said to me and not said yet (0.41.0)
    internal List<Line> TakeShown();               // that, and it is empty then
    internal static string InChat(Line l);         // how a line stands in the game's chat; with a second value true: whole, nothing cut off
    internal const int MostInChat = 240;
    internal string Status { get; }                // under the lines: "" when nothing is awaited
    internal bool Waiting { get; }                 // words of mine have no answer yet
    internal List<string> Notes, War;              // how I like my battles fought; my words about the war
    internal sealed class Line { public string Kind, Text; public bool Chat; public double? Drawn; }   // Drawn: when it first stood in the open box (the box's clock)
                                                   // Kind: me | it | told (code: refused, broken down, asked for, no answer, too late) | aside (small print)
                                                   // Chat: false when it is only in the box
}

internal static class LieutenantBattle             // beside what the tools call
{
    internal static bool Talks { get; }            // I can talk to it now
    internal static void Says(string words);
    internal static void Broke(string why);        // something of ours failed outside the tools' calls: the talk ends at once, a line says so, and side.Stop follows with the next Tick
    internal static void Reset();                  // another game is loaded
}

/// The box. Its frame comes from the game (LieutenantWindow.Frame), not from the battle.
internal static class LieutenantBattleBox
{
    internal static ILieutenantBoxScreen Screen;   // the game's own, or a made-up one
    internal static Func<double> Now;              // the clock on the wall (s)
    internal static void Frame();
    internal static bool TakesEnter(bool chatOpen);   // asked before the game's chat box looks at Enter
    internal static bool IsOpen { get; }
    internal static bool HasKeys { get; }          // the keyboard is the box's now
    internal static LieutenantBattleVM Data { get; }   // while it is open; what I type is Data.InputText
    internal static string Draft(bool take);
    internal static void Close(); internal static void Reset(); internal static void Fresh();
    internal const double LeftAlone, Alive; internal const int MostFaults;
}

/// What the box needs of the game.
internal interface ILieutenantBoxScreen
{
    Mission Battle { get; }                        // the battle on the screen, or null
    bool EnterInBattle { get; }                    // Enter was let go, the box shut and nobody else at the keyboard
    bool Standing { get; }                         // I stand on the field; while the box is open: the one I was as it opened
    void Show(LieutenantBattleVM box); void Hide();
    bool HasKeyboard { get; } bool Esc { get; } bool Enter { get; }   // in the box
    void Still(bool on);                           // my character doesn't listen to the keys
    void LetGo();                                  // called from the battle's frame (LieutenantBattle.Tick), all others from the game's
    void Follow(bool grown);
    void Say(string line, uint colour);            // into the game's own chat at the lower left
    double[] View { get; }
}

internal static class BattlePace                   // contract battle-lieutenant, 5
{
    internal const int Number;                     // the number its wish for a slower battle goes by
    internal const double Longest;                 // seconds after the last On at which Guard ends it, whatever the box says
    internal static Func<bool> StillOpen;          // for checks: whether the box is open
    internal static bool Slowed { get; }
}

internal static class LieutenantBattleKeys
{
    internal static void Install(Type manager = null);   // manager: the class behind TaleWorlds.InputSystem.Input.InputManager
    internal static string Fault { get; }          // null: not tried; "": it is so
    internal static Func<bool> Shut;               // for checks: whether the keyboard is the box's now
    internal static bool Kept(int key);            // a key nobody but the box sees while it is open
}
```

`Report`, `Notes` and `War` go to the campaign's conversation as `Lieutenant.AfterBattle(report, window, liked)`: lines of the kinds `battle` and `fought` in the campaign's `lieutenant\chat.jsonl`; the report stands in `notes` of the next messages (`Lieutenant.NotesFor(n)`) until one that carried it is answered; `Lieutenant.Liked()` gives the next battle what I like. My words about the war are sent by `Lieutenant.OnPlayerSays(words, inBattle: true)` once I am back on the map; what an answer to them may give stands in `LieutenantRules.InBattle(battle, n, waits, extras, ref carry, drop, ref orders, ref propose, out heldBack)`, and the message says `in_battle`. Everything said in a battle also stands in `lieutenant\battles.jsonl`.

**What is said to me** (0.41.0; `battle-lieutenant.in-the-chat`, `.opens-by-enter`): each line with `Chat` goes once through `Screen.Say`, in the box's next frame in which the box is shut and a battle is on the screen (`Screen.Battle` not null); until then it waits. What has stood in the open box for `LieutenantBattleBox.ReadAfter` (1 s) counts as read and isn't said. What came only just before the box was shut, had no room among the lines it shows (`Recent`), or was pushed out of it before that second was over, is said once it is shut; so is everything when the box couldn't be shown. The last lines of a battle are said as it ends, when it is still on the screen, and whole. An error in that costs neither the report nor the words I had typed. A line that can't be said is lost for the chat, stands in the box, and ends nothing. Nothing but Enter opens the box.

`InChat`: one line without breaks, `<` and `>` as brackets, beginning with `Lieutenant: ` unless it names the lieutenant within its first 60 letters (`Lieutenant: To the wood.`, `Your lieutenant has stopped: ...`); longer than `MostInChat` letters it is cut there and ends with `... (Enter shows the rest)`.

**Lines with no talk to hold them** (`battle-lieutenant.other-lines`): `LieutenantBattle.Say(string text)` says one about my lieutenant whole, through `Screen.Say` and `InChat`, as when the talk has broken: `Your lieutenant can't be talked to for the rest of this battle: our own code failed. What you wrote is kept. All your formations are yours, and keep what they were told last.` (the last sentence at the step `orders`). When no battle is on the screen, or that way fails, it goes as our other lines do, with `[Agents]` before it.

**Words of mine without an answer** (0.41.0; `battle-lieutenant.newer-words`, `.words-answered`): each message of mine waits by itself until it is answered or a line has said that it isn't, however many went out together and however often newer ones follow. `Earlier` holds all that wait besides the newest, oldest first. Messages that have become too old are given up; newer ones go on waiting, and an order of my hand is measured against the oldest that still waits. One line names all that are given up at once: `No answer to "archers to the hill" and "no, to the wood": nothing came for 45 s. Your men keep the orders they have.` An answer refused with `last` to the opening gives up what I had typed by then in the same way, and nothing of it goes out later. What became of its orders (`Last`) goes with every wake, oldest first, until one of those that held it is answered: a message that newer words overtake, or that nobody answers, was never read. The report calls only those messages unanswered to which none came, also when I wrote the same words twice.

## 2. In the battle room (`src/BannerlordAgents.BattleRoom/`)

`LieutenantRole` (contract battle-lieutenant, 9), its part in `LieutenantRole.cs`: `string Compose(Battle b, int n, JObject wake, Page.Extra x)` gives the message for the wakes `opening` and `words`; `string Instructions(string language)` is `LieutenantInstructions.md`, with the parts that hold for both sides taken from `Instructions.md` (`{{part: heading}}`); `string NotNow(string kind, Battle b)` why the field can't be looked at, or null. The answer is one JSON object, `{"wake": 3, "say": "...", ...}`; the room writes it into the answer's file as it is, and what only the talk reads (`say`, `mark`, `wrong`, `note`, `war`) the module takes from there.
