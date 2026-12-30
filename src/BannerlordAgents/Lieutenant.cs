using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.MountAndBlade;

namespace BannerlordAgents
{
    /// <summary>
    /// The player's lieutenant (0.10, Oct 22: the player types orders to their lieutenant, which then orders lords to do
    /// things on the map: it proposes sending x, x, x lords there, and I verify and approve the order; Oct 23: keep
    /// everything verbal, its answers short and concise whenever possible, popups pause the game until the popup is
    /// closed, it commands every lord of the realm including my own clan's parties, and (0.10.1) a window of its own, opened
    /// with Enter, with buttons to approve or decline a proposal). An agent folder of kind lieutenant, "realm = player":
    /// - on the campaign map, Enter opens its window (LieutenantWindow) instead of the game's chat box, which keeps T
    ///   (ChatHook); what the player sends goes into the lieutenant's channel as chat.json, with the waiting proposal and what the
    ///   player did with the last one (notes);
    /// - its war room (LieutenantRoom) answers in orders\chat-N.json: a few words, maybe a proposal, maybe the orders the player
    ///   has just agreed to in words, maybe a longer text (shown in the window);
    /// - it never acts unasked: since 0.13.8 (Oct 29: I should only have to approve them in the chat since many times I
    ///   approve some but have comments on others) it answers only the player's words, and carries out the orders those words
    ///   asked for or agreed to ("carry_out"), all or some of the waiting proposal, or new ones he told it to give; what it would do
    ///   of its own idea, and what he wants changed, becomes the proposal and waits for his next words (LieutenantRules.Gate). The
    ///   Approve and Decline buttons are gone;
    /// - its orders go through the door every agent's go through (Orders.FromAgent), for the player's realm's lords, the player
    ///   and lords holding a Party AI Controls order excepted, and wait for the clock as every agent's do; what becomes of them
    ///   comes into the window.
    /// It is never poked. Answers are shown at once, even with the game paused (the frame's queue, Background.ToUi); orders
    /// are carried out on the game's tick (Background.ToMain). Game's thread, except ReadAnswer and Heard (worker).
    ///
    /// The conversation of a save (0.11.1, Oct 23: the chat I have with my lieutenant should be persistent within a save,
    /// even if each prompt is technically a different session, and I want to be able to reference previous things that were
    /// said in the chat throughout a save; the lieutenant should also have access to the chat): every line, the player's and
    /// the lieutenant's, the buttons, the proposals and what became of the orders, goes into the campaign's own
    /// lieutenant\chat.jsonl, labelled with the session and its in-game hour and wall clock. A load keeps the lines of its save's
    /// history (History.HoldsLine, the same rule as the chronicle's), shows them in the window and puts back a proposal still
    /// waiting; each message carries the latest of them (chat.json's history) and the whole conversation is conversation.txt
    /// in the channel, for the lieutenant to read. Nothing of it is in the save. Only the lieutenant's.
    /// </summary>
    internal static partial class Lieutenant
    {
        public const string Name = "Lieutenant";
        private const uint Voice = 0xFFE6C36Au, You = 0xFFC8C8C8u, Aside = 0xFF8FB3D9u, Refused = 0xFFD98F8Fu, Post = 0xFFB8D98Fu, Alarm = 0xFFEFA25Au, Front = 0xFF9AD0C2u;

        internal sealed class Proposal
        {
            public int Chat;
            public string Say;
            public JArray Orders;
            /// <summary>
            /// What it is, a line an order, as the game would take it now: made each time it is read, since what my lieutenant has written and kept can change, and is not known yet while a
            /// save's talk is brought back at the first load (Dec 25).
            /// </summary>
            public string List
            {
                get
                {
                    // whatever is written in it: the window and my next words wait for this list (Dec 25)
                    try { string list = InWords(this); Unshown = null; return list; }
                    catch (Exception e)
                    {
                        Diag.Error("putting the lieutenant's proposal into words", e);
                        Unshown = e.Message.TrimEnd('.');
                        return "(It can't be put into words: " + Unshown + ". So a yes to it gives nothing.)";
                    }
                }
            }
            /// <summary>Why the list couldn't be made when it was last read (null: it could). My yes is none then: I hadn't seen what it is for (lieutenant.unread-proposal).</summary>
            public string Unshown { get; private set; }
            public string Words => "Waiting for your answer:\n" + List;
            /// <summary>The tools of the same answer that were carried out at once, until the helper has taken them into the library (Carry).</summary>
            public JArray Brought;
            /// <summary>Since 0.13 (docs/PLAN-0.13.md B5): tools it would write, diplomatic acts and letters to allies, waiting for the same yes.</summary>
            public JArray Tools, Diplomacy, Letters;
            public double Hours;
            public int Count => (Orders?.Count ?? 0) + (Tools?.Count ?? 0) + (Diplomacy?.Count ?? 0) + (Letters?.Count ?? 0);
        }

        private static Proposal _pending;
        private static int _next = -1;
        // what the player said since the lieutenant's last answer (it answers the newest, with these before it)
        private static readonly List<string> Unanswered = new List<string>();
        // what the player did with a proposal (the buttons), told with the next words
        private static readonly List<string> Notes = new List<string>();
        // letters from the realm's allies since the lieutenant's last answer (0.13), told with the next words
        private static readonly List<WatchNote> Mail = new List<WatchNote>();
        // the conversation of this save (0.11.1): its lines as kept, oldest first; where the words not yet answered begin
        private static readonly List<JObject> Thread = new List<JObject>();
        private static int _unansweredFrom = -1;
        private static string _chatFile;

        /// <summary>
        /// 0.31.0: news from the lieutenant's watches for it (docs/LIEUTENANT.md "Watches"): a condition turned true, a check-in come due, a followed lord's order news,
        /// a watch ended or refused. Each rides every message to the lieutenant until one holding it is answered (Chat: the first message it went in; -1 not sent yet).
        /// Wakes: it is sent on its own when no message waits for an answer; the rest ride the next. Fix: a refusal of a watch, sent back once for the lieutenant to put right.
        /// </summary>
        private sealed class WatchNote
        {
            public string Text;
            public int Chat = -1;
            public bool Wakes, Fix;
        }
        private static readonly List<WatchNote> WatchNews = new List<WatchNote>();
        /// <summary>What the game refused of the lieutenant's answers (Dec 25, LieutenantWakes), kept and sent as its watches' news is.</summary>
        private static readonly List<WatchNote> RefusalNews = new List<WatchNote>();
        /// <summary>
        /// Order news my lieutenant has not answered a message with yet (Dec 30, OrderNews; lieutenant.news-answered), each with the first message that held it (-1: none so far). Every message
        /// brings all of it, however much. A load puts back what its save has of it; what was heard after that save stays with the game I left. That of lords whom a watch follows stands here too
        /// (Line.Watch) and goes as that watch's news.
        /// </summary>
        private static readonly List<OpenNews> NewsOpen = new List<OpenNews>();
        private sealed class OpenNews
        {
            public OrderNews.Line Line;
            public long Number;
            public int Chat = -1;
        }
        /// <summary>
        /// The number of the newest piece kept (news.i in chat.jsonl). They only grow, over loads too, so that the line an answer leaves behind (NewsRead) says of each piece whether a message that
        /// held it was answered.
        /// </summary>
        private static long _newsNumber;
        private const string NewsRead = "news_read";
        // the messages written for the lieutenant by its watches, not the ruler (their answers' orders only wait for the ruler's yes), and whether one was a refusal sent back
        private static readonly Dictionary<int, bool> WatchMessages = new Dictionary<int, bool>();
        // the newest message written for the lieutenant and the newest it answered: a watch's message goes on its own only when none waits for an answer
        private static int _lastWritten = -1, _lastAnswered = -1;
        internal static int LastSent => _lastWritten;   // the newest message of this load (-1: none): what I do in the game afterwards is the later word (Orders.CalledSince)
        // where the watch news not yet answered begins in the conversation (not sent again among its earlier lines)
        private static int _newsFrom = -1;

        /// <summary>The lines of the conversation the lieutenant gets with each message; the rest are in conversation.txt.</summary>
        public const int HistoryLines = 60;

        /// <summary>Waiting for the lieutenant's answer.</summary>
        public static bool Thinking { get; private set; }

        /// <summary>The lieutenant of this load (null: none in the agents' settings, or its channel is off).</summary>
        public static RealmAgent Agent => Agents.All.FirstOrDefault(a => a.Config.IsLieutenant && a.On && a.Realm != null);

        /// <summary>A lieutenant serves the player's realm in this game.</summary>
        public static bool Active
        {
            get
            {
                if (!Bridge.Running) return false;
                RealmAgent a = Agent;
                return a != null && Bridge.SeatOf(a.Realm) != null;
            }
        }

        public static void Reset()
        {
            _loads++;
            // what the game that is left still owed: the answer awaited, and what was agreed to and waited for the clock. Kept until told, through a second load too; another campaign's is
            // told in none but its own, once that is loaded again (Dec 25; until then it was forgotten)
            if (!Idle) LeftAwaited.Add(_lastWritten);
            lock (WaitLock) foreach (KeyValuePair<int, int[]> w in Waiting) LeftWaiting[w.Key] = w.Value;
            if (Bridge.CampaignId != _campaign)
            {
                Owed[_campaign ?? ""] = new KeyValuePair<List<int>, List<KeyValuePair<int, int[]>>>(LeftAwaited.ToList(), LeftWaiting.ToList());
                LeftAwaited.Clear();
                LeftWaiting.Clear();
                if (Owed.TryGetValue(Bridge.CampaignId ?? "", out KeyValuePair<List<int>, List<KeyValuePair<int, int[]>>> mine))
                {
                    LeftAwaited.UnionWith(mine.Key);
                    foreach (KeyValuePair<int, int[]> w in mine.Value) LeftWaiting[w.Key] = w.Value;
                }
            }
            _campaign = Bridge.CampaignId;
            _loadToldIn = -1;
            WordsOpen.Clear();
            _highest = Math.Max(_highest, _lastWritten);
            _firstHere = -1;
            ForgetWaiting();
            _lostAtLoad = _lostAnswersAtLoad = 0;
            _lostSave = null;
            _pending = null;
            _next = -1;
            Thinking = false;
            Unanswered.Clear();
            Notes.Clear();
            Mail.Clear();
            Battles.Clear();
            Thread.Clear();
            _unansweredFrom = -1;
            _chatFile = null;
            WatchNews.Clear();
            WatchMessages.Clear();
            BattleWords.Clear();
            _lastWritten = _lastAnswered = _newsFrom = -1;
            SentNow.Clear();
            AnsweredNow.Clear();
            _handed = new ConditionalWeakTable<AgentChannel.AgentOrder, object>();
            LieutenantGold.Reset();
            LieutenantGrain.Reset();
            LieutenantWakes.Reset();
            RefusalNews.Clear();
            NewsOpen.Clear();
            LieutenantWindow.Reset();
            LieutenantBattle.Reset();
            FrontTalk.Reset();
        }

        /// <summary>
        /// At load, once the save's history is known (Bridge.Start): the conversation this save lived through, back in the window,
        /// and its proposal still waiting, if one was.
        /// </summary>
        public static void Restore(History history)
        {
            try { RestoreTalk(history); }
            finally { TellUnanswered(history?.Save); }
        }

        // ---------- an answer, and the game it was written for (Dec 23) ----------

        /// <summary>
        /// Loads so far, and the first message sent in this one. An answer belongs to the game its words were said in. Until Dec 23 a save loaded while the lieutenant was still answering
        /// had the answer's orders carried out in it, and orders already agreed to and waiting for the clock came along too.
        /// </summary>
        private static volatile int _loads;
        private static int _firstHere = -1;
        /// <summary>The highest number sent before this load: a number is never used twice, even when the load came before chats.log was written.</summary>
        private static int _highest = -1;
        /// <summary>
        /// What the lieutenant must hear with my next words about the game that was left at a load: the messages it was still answering, and the orders, acts and letters of its answers
        /// that waited for the clock (answer: how many of each), which its conversation takes for given.
        /// </summary>
        private static readonly SortedSet<int> LeftAwaited = new SortedSet<int>();
        private static readonly SortedDictionary<int, int[]> LeftWaiting = new SortedDictionary<int, int[]>();
        /// <summary>The same for the campaigns not being played now (by their ids), as they were left.</summary>
        private static readonly Dictionary<string, KeyValuePair<List<int>, List<KeyValuePair<int, int[]>>>> Owed = new Dictionary<string, KeyValuePair<List<int>, List<KeyValuePair<int, int[]>>>>(StringComparer.Ordinal);
        /// <summary>The campaign of the game being played, so that a load knows whose game is left.</summary>
        private static string _campaign;
        /// <summary>
        /// The first message of this load that carried what must be told of it (-1: none). It goes with every message until an answer to one that carried it is taken: the war room reads
        /// only the newest message, so two sent before an answer would lose it with the first.
        /// </summary>
        private static int _loadToldIn = -1;
        /// <summary>The words this save holds with no answer to them, and the save's name.</summary>
        private static readonly List<JObject> WordsOpen = new List<JObject>();
        private static string _wordsOpenSave;

        /// <summary>A message goes out in this game (its answer is then this game's).</summary>
        internal static void Sent(int n, bool fromFile = false)
        {
            if (_firstHere < 0) _firstHere = n;
            _lastWritten = Math.Max(_lastWritten, n);
            SentNow.Add(n);
            LieutenantGold.Book.Sent(n, _lastAnswered, fromFile);   // what I had read by then, and what of my gold still waited (Dec 24)
            LieutenantGrain.Book.Sent(n, _lastAnswered, fromFile);   // and of my grain (Dec 30)
            FrontTalk.Sends(n, Math.Max(_lastAnswered, _firstHere - 1), !fromFile);   // for my yes to a front's card (Dec 30): what stood in the window at the load I could read as well
        }

        /// <summary>The messages sent in this load.</summary>
        private static readonly HashSet<int> SentNow = new HashSet<int>();

        /// <summary>
        /// Is message n one of this game's? One sent before the load is not, nor one from a game session before, nor (Dec 24) a number never sent: until then any number past the first
        /// was taken for one.
        /// </summary>
        private static bool SentHere(int n) => SentNow.Contains(n);

        /// <summary>
        /// The messages of this load whose answer has been taken, and whether a second one was told of. A file that can't be moved away is read again every few seconds, and an answer to a
        /// wake, whose orders only wait for my yes, was carried out at the second reading as if I had said it (Dec 25, found by a reader): one answer to a message, and no other.
        /// </summary>
        private static readonly Dictionary<int, bool> AnsweredNow = new Dictionary<int, bool>();

        private static int NextNumber(RealmAgent ag) => Math.Max(Math.Max(1, ag.Channel.LastChatNumber() + 1), _highest + 1);

        /// <summary>An answer to words said before this load, or to a message never sent: nothing in it is taken. The lieutenant reads so in receipts.log.</summary>
        private static void LeaveBehind(JObject a, int n, string realmId, bool second = false)
        {
            int orders = (a["orders"] as JArray)?.Count ?? 0;
            bool carry = (bool?)a["carry_out"] == true;
            int newest = Math.Max(_highest, _lastWritten);   // of this session (-1: nothing said yet, so it can only be older)
            string line = "file chat-" + n + ".json: NOT TAKEN. " + (second ? "Message #" + n + " has been answered already" : "It answers message #" + n) + (second ? "" : newest >= 0 && n > newest ? ", which was never sent" : ", from before this game was loaded") + ", so nothing in it was carried out" + (carry && orders > 0 ? " (" + orders + " order" + (orders == 1 ? "" : "s") + ")" : "") + ".";
            Background.Post("an answer from before the load", () => AgentChannel.Event(realmId, line));
            Diag.Count("lieutenant:answers from before a load");
            Diag.Event("lieutenant", "answer from before the load", new { chat = n, first_here = _firstHere, carry_out = carry, orders });
        }

        /// <summary>
        /// At a load: the words this save holds with no answer. I am told in the window (they stand there with nothing under them), the lieutenant with my next words, together with what
        /// the game that was left still owed (LoadNotes).
        /// </summary>
        private static void TellUnanswered(string save)
        {
            WordsOpen.Clear();
            WordsOpen.AddRange(LieutenantRules.Unanswered(Thread));
            _wordsOpenSave = save;
            string window = LieutenantRules.UnansweredForRuler(WordsOpen);
            if (window != null) LieutenantWindow.Add(window, Refused, true);
            if (LoadNotes().Count > 0) Diag.Event("lieutenant", "left behind at the load", new { save, words = WordsOpen.Count, awaited = LeftAwaited.ToList(), waiting = LeftWaiting.Values.Sum(w => w.Sum()) });
        }

        /// <summary>What the lieutenant is told of the load with my next words.</summary>
        internal static List<string> LoadNotes()
        {
            // the words the save itself holds say it already for their own message
            List<int> awaited = LeftAwaited.Where(n => !WordsOpen.Any(w => (int)w["n"] == n)).ToList();
            return new[] { LieutenantRules.UnansweredForLieutenant(WordsOpen, _wordsOpenSave), LieutenantRules.LeftAnswering(awaited), LieutenantRules.LeftWaiting(LeftWaiting), CarryOn.LieutenantNote, LieutenantGold.LoadNote, LieutenantGrain.LoadNote }.Where(x => x != null).ToList();
        }

        /// <summary>What message n tells the lieutenant of what I did since its last answer, the load first: that again with every message until it is answered (LoadTold).</summary>
        internal static List<string> NotesFor(int n)
        {
            List<string> load = LoadNotes(), all = load.Concat(Notes).Concat(BattlesFor(n)).ToList();
            Notes.Clear();
            if (_loadToldIn < 0 && (load.Count > 0 || _lostAtLoad > 0 || CarryOn.SiegesWithoutLimit().Count > 0)) _loadToldIn = n;
            return all;
        }

        /// <summary>The allies' letters message n carries: each goes with every message until one that carried it is answered (Dec 25), since the war room reads only the newest of my messages.</summary>
        internal static List<string> LettersFor(int n)
        {
            foreach (WatchNote l in Mail) if (l.Chat < 0) l.Chat = n;
            return Mail.Select(l => l.Text).ToList();
        }

        /// <summary>What the game refused, as message n tells it: until a message that carried it is answered.</summary>
        private static List<string> RefusedFor(int n)
        {
            foreach (WatchNote r in RefusalNews) if (r.Chat < 0) r.Chat = n;
            return RefusalNews.Select(r => r.Text).ToList();
        }

        /// <summary>For a save (CarryOn.OnSaved): the orders an earlier save did not hold are not in this one either, and while the lieutenant has not been told, a load of this one must say so.</summary>
        internal static void NotToldYet(ref int orders, ref int answers, List<int> chats)
        {
            if (_lostAtLoad <= 0) return;
            orders += _lostAtLoad;
            answers += _lostAnswersAtLoad;
            chats.AddRange(_lostChats.Except(chats).ToList());
        }

        /// <summary>The answer to message n is taken: what was to be told of the load is told, when that message carried it.</summary>
        internal static void LoadTold(int n)
        {
            if (_loadToldIn < 0 || n < _loadToldIn) return;
            _loadToldIn = -1;
            WordsOpen.Clear();
            LeftWaiting.Clear();
            LeftAwaited.Clear();
            _lostAtLoad = 0;
            CarryOn.LieutenantTold();
            CarryOn.OldSiegesTold();   // every message since the load had them (SiegesWithoutLimit)
            LieutenantGold.LoadTold();
            LieutenantGrain.LoadTold();
        }

        /// <summary>
        /// A line made on the helper's thread from an hour of some load (watch news, what became of an order), shown on the next frame, unless another save has been loaded since: it is
        /// news of the game that was left. load: the load its hour was copied in (null: not known, shown).
        /// </summary>
        internal static void ShowIfSameGame(string load, Action show)
            => Background.ToUi.Enqueue(() => { if (load == null || load == Bridge.LoadId) show(); else Diag.Count("lieutenant:lines from before a load"); });

        private static void RestoreTalk(History history)
        {
            Thread.Clear();
            _chatFile = Path.Combine(Paths.Data(Bridge.CampaignId), "lieutenant", "chat.jsonl");
            if (history == null) return;
            Thread.AddRange(LabelledLines.Read(_chatFile, history, out int ofItsSessions, out int clockOff));
            int shown = 0;
            foreach (JObject l in Thread)
            {
                KeyValuePair<string, uint>? line = Shown(l);
                if (line == null) continue;
                if (shown++ == 0) LieutenantWindow.Add("(Earlier in this save:)", Aside, false);
                LieutenantWindow.Add(line.Value.Key, line.Value.Value, false, (string)l["k"] == "you");
            }
            // allies' letters that came after its last answer: it has not read them yet, so they go with my next words (Dec 25)
            int read = Thread.FindLastIndex(l => (string)l["k"] == "lt");
            foreach (JObject l in Thread.Skip(read + 1).Where(l => (string)l["k"] == "letter")) Mail.Add(new WatchNote { Text = (string)l["t"] });
            foreach (JObject l in Thread.Skip(read + 1).Where(l => (string)l["k"] == "battle")) Battles.Add(new WatchNote { Text = (string)l["t"] });   // and a battle's report (Dec 25)
            foreach (JObject l in Thread.Skip(read + 1).Where(IsFront)) FrontTalk.NotHeard((string)l["t"], (double?)l["h"] ?? 0);   // and what a front in its hands reported (Dec 30)
            // order news no answered message held, wherever it stands: also what came while an answer was being written, and all of it when the answer failed (Dec 30)
            long told = Thread.Where(l => (string)l["k"] == NewsRead).Select(l => long.TryParse((string)l["t"], out long upTo) ? upTo : 0).DefaultIfEmpty(0).Max();
            foreach (JObject l in Thread)
            {
                if (!((long?)(l["news"] as JObject)?["i"] is long number)) continue;
                _newsNumber = Math.Max(_newsNumber, number);
                if (number > told) NewsOpen.Add(new OpenNews { Line = NewsOf(l), Number = number });
            }
            _newsNumber = Math.Max(_newsNumber, told);
            // a proposal is still waiting when nothing answered it before the save
            int last = Thread.FindLastIndex(l => (string)l["k"] == "proposal");
            if (last >= 0 && !Thread.Skip(last + 1).Any(l => Resolves((string)l["k"])))
            {
                JObject p = Thread[last];
                JObject x = p["x"] as JObject;
                Proposal back = Make((int?)p["n"] ?? -1, (string)p["say"], p["o"] as JArray ?? new JArray(), (double?)p["h"] ?? 0, x?["tools"] as JArray, x?["diplomacy"] as JArray, x?["letters"] as JArray);
                if (back.Count > 0)
                {
                    _pending = back;
                    LieutenantWindow.Add("(Your lieutenant's proposal from before still waits for your answer.)", Aside, false);
                }
            }
            // at every load since 0.21.5, none brought back too (Nov 19 and 20: four loads of TEST START DGG MERGE brought back nothing, and the log
            // said nothing): the lines its sessions wrote in all, and any whose wall clock disagreed with the in-game hour about the save
            Diag.Event("lieutenant", "conversation restored", new { lines = Thread.Count, shown, pending = _pending?.Chat, save = history.Save, found = history.Found, of_its_sessions = ofItsSessions, clock_off = clockOff });
            if (Thread.Count == 0 && ofItsSessions > 0)
                Diag.Alarm("lieutenant_chat_empty", "The lieutenant's window came back empty for save '" + history.Save + "', though the game sessions this save lived through wrote "
                           + ofItsSessions + " lines of its conversation. Either everything was said after the save, or the rule that finds the save's lines is wrong.", data: new { save = history.Save, of_its_sessions = ofItsSessions });
            // the talks of the ruler's other saves and the words left for this load (0.16): both need the lieutenant, whose agent the helper sets up after
            // this (Brain.Reset), so they wait for the first frame back on the map (AfterLoad). Nov 7: at 0.16.0 both looked for it here, found none, and did nothing.
            _afterLoad = true;
            _afterLoadFrames = 0;
            _wordsSave = history.Save;
            _loadCampaign = Bridge.CampaignId;
        }
        private static bool Resolves(string kind) => kind == "approved" || kind == "declined" || kind == "carried" || kind == "dropped" || kind == "proposal";

        /// <summary>
        /// Words for the lieutenant at the next load (0.16, Nov 7: could you communicate with my lieutenant directly such that the active orders are
        /// regularized to the final versions when next I load the game?): a file at-next-load.txt in its folder, written at my request, is sent as my
        /// words on the first frame back on the campaign map after a load, once the orders carried on from the save are in force again, and is then kept
        /// as at-next-load.sent-(time).txt. A first line "for save: NAME" holds it until that save is loaded. The words say who wrote them, so the
        /// record and the lieutenant know they were not typed in the window. Nothing else is ever sent for me.
        /// </summary>
        public const string WordsFile = "at-next-load.txt";
        private static bool _afterLoad;
        private static int _afterLoadFrames;
        private static string _wordsSave, _loadCampaign;
        /// <summary>How many frames on the map the lieutenant's after-load work waits for its agent before giving up (about ten seconds).</summary>
        private const int AfterLoadFrames = 600;

        /// <summary>The lieutenant's after-load work waits (set at every load; a flag's check otherwise).</summary>
        public static bool AfterLoadWaiting => _afterLoad;

        /// <summary>
        /// On the campaign map after a load (LieutenantWindow.Frame), once the lieutenant's agent is set up: its talks in the ruler's other saves are written
        /// (on the helper's thread), and the words left for this load are sent. Tried each frame until the agent is there, at most AfterLoadFrames.
        /// </summary>
        public static void AfterLoad()
        {
            if (!_afterLoad) return;
            RealmAgent ag = Agent;
            string dir = ag?.Channel?.Dir;
            if (dir == null || !Active)
            {
                if (++_afterLoadFrames < AfterLoadFrames) return;
                _afterLoad = false;
                Diag.Event("lieutenant", "after load: no lieutenant", new { frames = _afterLoadFrames });
                return;
            }
            _afterLoad = false;
            string campaign = _loadCampaign, save = _wordsSave;
            // 0.31.1 (Dec 15: at a load of my A game this was one job of 100 s, with 770 saves, and everything else of ours waited behind it): in small steps, each a job
            // of its own posted behind whatever came meanwhile, so the agents' answers, the orders and the reports go on between them
            var began = System.Diagnostics.Stopwatch.StartNew();
            int stepsRun = 0;
            System.Collections.IEnumerator steps = LieutenantChats.Steps(dir, Path.Combine(Paths.Root, "data"), campaign, save, talks =>
                Diag.Event("lieutenant", "other saves' talks written", new
                {
                    conversations = talks.Count, saves = talks.Sum(t => 1 + t.Also.Count), lines = talks.Sum(t => t.Lines), steps = stepsRun, wall_ms = Math.Round(began.Elapsed.TotalMilliseconds, 1)
                })).GetEnumerator();
            void Next()
            {
                bool more;
                try { more = steps.MoveNext(); stepsRun++; }
                catch (Exception e) { more = false; Diag.Error("writing the lieutenant's talks in other saves", e); }
                if (more) Background.Post("lieutenant's talks in other saves", Next);
            }
            Background.Post("lieutenant's talks in other saves", Next);
            try
            {
                string file = Path.Combine(dir, WordsFile);
                if (!File.Exists(file)) return;
                List<string> lines = File.ReadAllLines(file).ToList();
                string head = lines.Count > 0 ? lines[0].Trim() : "";
                if (head.StartsWith("for save:", StringComparison.OrdinalIgnoreCase))
                {
                    string want = head.Substring("for save:".Length).Trim();
                    if (!string.Equals(want, save, StringComparison.OrdinalIgnoreCase))
                    {
                        Diag.Event("lieutenant", "words at load wait for their save", new { want, loaded = save });
                        return;
                    }
                    lines.RemoveAt(0);
                }
                string text = string.Join("\n", lines).Trim();
                File.Move(file, Path.Combine(dir, "at-next-load.sent-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", Text.Inv) + ".txt"));
                if (text.Length == 0) return;
                Diag.Event("lieutenant", "words at load sent", new { save, chars = text.Length });
                OnPlayerSays(text, true);
            }
            catch (Exception e) { Diag.Error("sending the words left for the lieutenant at this load", e); }
        }
        /// <summary>One line of the conversation, kept for this save (and the window's own line, shown by the caller).</summary>
        internal static void Keep(string kind, string text, int n = -1, JArray orders = null, string say = null, Proposal whole = null, JObject gold = null, JObject grain = null)
        {
            if (_chatFile == null || Campaign.Current == null) return;
            var l = new JObject
            {
                ["load"] = Bridge.History?.Label, ["h"] = CampaignTime.Now.ToHours, ["w"] = DateTime.Now.ToString("o", Text.Inv), ["k"] = kind, ["t"] = text ?? ""
            };
            if (n >= 0) l["n"] = n;
            if (orders != null) l["o"] = orders.DeepClone();
            if (say != null) l["say"] = say;
            if (gold != null) l["g"] = gold;   // a gift paid from my purse (LieutenantGold)
            if (grain != null) l["grain"] = grain;   // grain sent from my inventory (LieutenantGrain)
            // a proposal's tools, diplomatic acts and letters (0.13), so a load puts the whole proposal back
            if (whole != null && (whole.Tools?.Count > 0 || whole.Diplomacy?.Count > 0 || whole.Letters?.Count > 0))
                l["x"] = new JObject { ["tools"] = whole.Tools?.DeepClone(), ["diplomacy"] = whole.Diplomacy?.DeepClone(), ["letters"] = whole.Letters?.DeepClone() };
            Thread.Add(l);
            string json = l.ToString(Newtonsoft.Json.Formatting.None), file = _chatFile;
            Background.Post("lieutenant conversation", () => Files.Append(file, json));
        }

        /// <summary>
        /// Whether the window shows what became of its orders, the call-backs and refusals (0.17.6, Nov 8: I just want to see my prompts and its answers):
        /// off, so the window holds the ruler's words and the lieutenant's answers. They are still kept in the conversation and told to the lieutenant
        /// with the ruler's next words, so its answers can say what went wrong.
        /// </summary>
        private static readonly bool ShowLog = false;

        /// <summary>How a kept line looks in the window (null: kept for the record only).</summary>
        internal static KeyValuePair<string, uint>? Shown(JObject l)
        {
            string t = (string)l["t"] ?? "";
            switch ((string)l["k"])
            {
                case "you": return new KeyValuePair<string, uint>("You: " + t, You);
                case "lt": return new KeyValuePair<string, uint>(Name + ": " + t, Voice);
                case "detail": return new KeyValuePair<string, uint>(t, Voice);
                case "approved": return new KeyValuePair<string, uint>(t.Length == 0 ? "You approved it." : "You approved:\n" + t, You);
                case "declined": return new KeyValuePair<string, uint>("You declined it.", You);
                case "aside": return new KeyValuePair<string, uint>(t, Aside);
                case "refused": return ShowLog ? new KeyValuePair<string, uint>("(" + t + ")", Refused) : (KeyValuePair<string, uint>?)null;
                case "heard": return ShowLog ? new KeyValuePair<string, uint>(Name + ": " + t, Aside) : (KeyValuePair<string, uint>?)null;
                case "letter": return new KeyValuePair<string, uint>(t, Post);
                case "battle": return l["say"] != null ? new KeyValuePair<string, uint>((string)l["say"], Aside) : (KeyValuePair<string, uint>?)null;   // Dec 25: the report itself is the lieutenant's
                // 0.31.0: what its watches turned up, and the watches it set or ended
                case "watch": return new KeyValuePair<string, uint>(t, Alarm);
                // Dec 30: a front in its hands: its reports, its cards and its end
                case "front":
                case "front_card": return new KeyValuePair<string, uint>(t, Front);
                case "front_ended": return new KeyValuePair<string, uint>("(" + t + ")", Aside);
                case "watch_set": return new KeyValuePair<string, uint>("(" + t + ")", (string)l["say"] == "refused" ? Refused : Aside);
                default: return null;
            }
        }

        /// <summary>A kept line for the lieutenant (null: not for it). Long texts are cut in the message, whole in conversation.txt.</summary>
        internal static string ForLieutenant(JObject l, bool whole)
        {
            string t = ((string)l["t"] ?? "").Trim();
            string date = l["h"] != null ? Text.When((double)l["h"]) : "";
            switch ((string)l["k"])
            {
                case "you": return date + " · Ruler: " + t;
                case "lt": return "  You: " + t;
                case "detail": return "  (your longer text) " + (whole || t.Length <= 500 ? t : t.Substring(0, 500) + " [cut; the rest is in conversation.txt]");
                case "proposal": return "  (you proposed: " + t.Replace("\n", "; ") + ")";
                case "approved": return "  (the ruler approved your proposal with the button" + (t.Length > 0 ? ": " + t.Replace("\n", "; ") : "") + ")";
                case "declined": return "  (the ruler declined your proposal with the button)";
                case "carried": return "  (you gave these orders on the ruler's word: " + t.Replace("\n", "; ") + ")";
                case "dropped": return "  (your proposal was dropped)";
                case "refused": return "  (an order was refused: " + t + ")";
                case "heard":
                    if (!(l["news"] is JObject)) return "  (what became of an order: " + t + ")";
                    OrderNews.Line said = NewsOf(l);
                    return Text.When(said.Hours) + " · (order news" + (said.Lord != null && !t.Contains(said.Lord) ? " of " + said.Lord : "") + (said.Watch != null ? ", for your watch \"" + said.Watch + "\"" : "") + ": " + t + ")";
                case "letter": return date + " · " + t;
                case "battle": return date + " · (what you were told of a battle: " + (whole || t.Length <= 500 ? t : t.Substring(0, 500) + " [cut; the rest is in conversation.txt]") + ")";
                // of a followed lord's news I saw the first lines (OnFollowed); all of it stands there as order news
                case "watch": return (string)l["say"] == "follow" ? null : date + " · (your watches: " + t + ")";
                case "front": return date + " · (the front in your hands reported: " + (whole || t.Length <= 500 ? t : t.Substring(0, 500) + " [cut; the rest is in conversation.txt]") + ")";
                case "front_card": return date + " · (" + ((string)l["say"] == "runs" ? "the card of the front in your hands, as it holds since" : "the card of a front, shown to the ruler for a yes") + ": " + t.Replace("\n", "; ") + ")";
                case "front_ended": return date + " · (" + t + ")";
                case "watch_set": return "  (" + t + ")";
                default: return null;
            }
        }

        // ---------- the player speaks ----------

        /// <summary>What the player sent in the lieutenant's window: shown, and written for the lieutenant. fromFile: words left for a load (WordsFile), sent as his but not typed by him. inBattle: I typed them, but in a battle (LieutenantBattle), so they are no yes to a proposal that waited here and give no gold.</summary>
        public static void OnPlayerSays(string text, bool fromFile = false, bool inBattle = false)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return;
            LieutenantWindow.Add("You: " + text, You, false, mine: true);
            RealmAgent ag = Agent;
            Kingdom realm = ag != null ? Bridge.SeatOf(ag.Realm) : null;
            if (ag == null || realm == null)
            {
                LieutenantWindow.Add("(No lieutenant serves your realm in this game.)", Aside, true);
                return;
            }
            if (_next < 0) _next = NextNumber(ag);
            int n = _next++;
            if (Unanswered.Count == 0) _unansweredFrom = Thread.Count;
            Unanswered.Add(text);
            Keep("you", text, n);
            Recorder.OnToLieutenant(n, text);
            if (inBattle) BattleWords[n] = _pending != null;
            Send(ag, realm, n, text, false, fromFile, inBattle);
            Diag.Count("lieutenant:said");
            Diag.Event("lieutenant", "said", new { chat = n, text, pending = _pending?.Chat });
        }

        /// <summary>
        /// One message for the lieutenant (game's thread): the ruler's words (said), or since 0.31.0 its watches' news alone (fromWatch, said empty). Either carries the watch news
        /// not yet answered and the watches as they stand (YOUR WATCHES, read on the helper's thread).
        /// </summary>
        private static void Send(RealmAgent ag, Kingdom realm, int n, string text, bool fromWatch, bool fromFile = false, bool inBattle = false)
        {
            double hours = CampaignTime.Now.ToHours;
            // the conversation of this save before the words and watch news not yet answered (0.11.1): its latest lines go with the message, all of it into conversation.txt
            int cut = Thread.Count;
            if (_unansweredFrom >= 0) cut = Math.Min(cut, _unansweredFrom);
            if (_newsFrom >= 0) cut = Math.Min(cut, _newsFrom);
            // order news isn't among them (Dec 30): it comes by itself, and in a war it had pushed my own words out of the last 60 lines
            // nor is what a front reported: that comes with my words until one is answered (FrontTalk.NotesFor)
            List<string> before = Thread.Take(cut).Where(l => !IsOrderNews(l) && (string)l["k"] != "front").Select(l => ForLieutenant(l, false)).Where(x => x != null).ToList();
            JObject[] whole = Thread.ToArray();   // put into words on the helper's thread: at high speed it grows by hundreds of lines a day
            foreach (OpenNews x in NewsOpen) if (x.Chat < 0) x.Chat = n;
            List<OrderNews.Line> since = NewsSince();
            List<KeyValuePair<string, OrderNews.Line>> followed = NewsOpen.Where(x => x.Line.Watch != null).Select(x => new KeyValuePair<string, OrderNews.Line>(x.Line.Watch, x.Line)).ToList();
            List<string> orderNews = since.Count > 0 ? new List<string>() : null;   // filled there as well, before the message is written
            string pac = null;
            try { pac = PacLink.Overview(realm); }
            catch (Exception e) { Diag.Error("reading Party AI Controls for the lieutenant", e); }
            foreach (WatchNote w in WatchNews) if (w.Chat < 0) w.Chat = n;
            List<string> news = WatchNews.Select(w => w.Text).ToList();   // and the news of followed lords, put into lines on the helper's thread
            List<string> refusals = RefusedFor(n);
            var chat = new
            {
                Number = n, Said = text, Earlier = Unanswered.Take(Math.Max(0, Unanswered.Count - (fromWatch ? 0 : 1))).ToList(), Notes = NotesFor(n), Letters = LettersFor(n), Hours = hours, Date = Text.When(hours),
                Campaign = Bridge.CampaignId, Realm = realm.StringId, RealmName = Names.Faction(realm), LoadId = Bridge.LoadId, Ruler = Names.Hero(Hero.MainHero),
                // the in-game hour of the save this load came from (0.18.2): a continuous lieutenant begins a new conversation when an earlier save is loaded
                LoadedAt = double.IsNaN(Bridge.LoadedAt) ? (double?)null : Bridge.LoadedAt,
                // the save's history, as each poke carries it (0.18.5): a continuous lieutenant's conversation goes back to its last answer within it at a load
                SaveHistory = Brain.History?.ForAgent(),
                Pending = _pending == null ? null : new { _pending.Chat, _pending.Say, _pending.Orders, _pending.Tools, _pending.Diplomacy, _pending.Letters, _pending.Hours },
                History = before.Skip(Math.Max(0, before.Count - HistoryLines)).ToList(), HistoryTotal = before.Count, Save = Bridge.History?.Save, PartyAi = pac,
                Run = RunTags.Id, Arm = RunTags.Arm, OrdersWaiting = WaitingOrders, AnswersWaiting = WaitingAnswers,
                // Dec 23: the last answer of the lieutenant's taken before these words (-1: none in this load); the war room tells it what an answer taken since gave
                AnswerTaken = _lastAnswered,
                // the orders the loaded save did not hold (0.19.2), until an answer to a message that said so is taken (LoadTold)
                NotInSave = _lostAtLoad > 0 ? new { Save = _lostSave, Orders = _lostAtLoad, Answers = _lostAnswersAtLoad } : null,
                // Dec 24: my purse as I write, for gifts of my gold, and those agreed to that wait for the clock (LieutenantGold)
                RulerGold = Hero.MainHero?.Gold, GoldWaiting = LieutenantGold.WaitingWords(), BuildingGold = LieutenantGold.BuildingWords(), GoldOnlyProposed = fromFile || inBattle || LieutenantGold.Book.FileWordsOpen(_lastAnswered) ? true : (bool?)null,
                // Dec 30: my grain as I write, for sending some of it, and the orders for it that wait for the clock (LieutenantGrain)
                Grain = LieutenantGrain.Words(), GrainWaiting = LieutenantGrain.WaitingWords(),
                // 0.31.0: who wrote it (words: the ruler; watch: its watches alone, the ruler said nothing) and its watches' news not yet answered
                InBattle = BattleWords.Keys.Any(k => k > _lastAnswered) ? true : (bool?)null, Kind = fromWatch ? "watch" : "words", WatchNews = news, Refused = refusals.Count > 0 ? refusals : null,
                // Dec 30: what the game said of orders since the last message it answered, drawn together, the gravest first (OrderNews.ForLieutenant)
                OrderNews = orderNews,
                // Dec 30: a front in its hands, or a card that waits for my yes: how it stands and all it did, reported and asked since the last message it answered (FrontTalk)
                Front = FrontTalk.NotesFor(n) is List<string> front && front.Count > 0 ? front : null,
                // Dec 30 (lieutenant.old-sieges): sieges the loaded save holds from before orders had a limit for pulling back, until an answer to a message that said so is taken (LoadTold)
                SiegesWithoutLimit = CarryOn.SiegesWithoutLimit() is List<string> old && old.Count > 0 ? old : null
            };
            Thinking = true;
            Sent(n, fromFile || inBattle);
            LieutenantWindow.Refresh();
            Channel ch = ag.Channel;
            // no hour copied since this load (the clock has not run since the save was loaded): copy one now and write the realm's report
            // first, so the lieutenant never answers from the report of the session or save before (0.13.9; Oct 29, chat 11 read the
            // report written before the load, which did not yet list Stein's army's lords)
            if (ag.Latest == null && Bridge.Running)
            {
                try
                {
                    Snapshot now = Capture.Take(Bridge.Seats, true);
                    string seat = realm.StringId;
                    Background.Post("lieutenant report on the spot", () => Brain.LieutenantReportNow(now, seat));
                }
                catch (Exception e) { Diag.Error("copying the hour for the lieutenant's report", e); }
            }
            // 0.29.4 (CatchUp): its report and look-ups brought up to the newest hour copied first, where a light round left them older (same lane, so before the words)
            RealmAgent lt = ag;
            Background.Post("the lieutenant's papers before your words", () => Brain.LieutenantPapersNow(lt));
            int load = _loads;
            Background.Post("lieutenant chat", () =>
            {
                orderNews?.AddRange(InLines(() => OrderNews.ForLieutenant(since), since.Count));
                if (followed.Count > 0) news.AddRange(InLines(() => OrderNews.Watched(followed), followed.Count));
                string logged = fromWatch ? (news.Count > 0 ? "(its watches) " + string.Join(" | ", news) : "") + (refusals.Count > 0 ? "(refused) " + string.Join(" | ", refusals) : "") : text;
                WriteConversation(Path.Combine(ch.Dir, "conversation.txt"), load, whole);
                ch.WriteChat(n, chat, logged, null, Watches.Section(lt.Watches, lt.Latest) + (BeforeFirstHour(lt) ? LieutenantWakes.BeforeTheFirstHour : ""));
            });
        }

        // conversation.txt as this load's messages have written it so far (helper's thread): which file, of which load, and how many lines of the conversation it holds
        private static string _wholeFile;
        private static int _wholeLoad = -1, _wholeLines;

        /// <summary>
        /// The whole conversation for my lieutenant to read (conversation.txt), brought up to this message: written anew with a load's first message, and from then on only what came since is added
        /// (Dec 30: with all order news in it, it can hold tens of thousands of lines, and every message wrote all of them again).
        /// </summary>
        private static void WriteConversation(string file, int load, JObject[] lines)
        {
            string Of(int from) => string.Concat(lines.Skip(from).Select(l => ForLieutenant(l, true)).Where(x => x != null).Select(x => x + "\n"));
            if (_wholeLoad == load && _wholeFile == file && _wholeLines <= lines.Length && File.Exists(file))
            {
                try
                {
                    string more = Of(_wholeLines);
                    if (more.Length > 0)
                        using (var fs = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                        using (var w = new StreamWriter(fs, new System.Text.UTF8Encoding(false))) w.Write(more);
                    _wholeLines = lines.Length;
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Diag.Swallowed("adding to conversation.txt", e); }   // then all of it anew
            }
            string all = Of(0);
            bool written = Files.Overwrite(file, "THE WHOLE CONVERSATION WITH YOUR RULER IN THIS SAVE (oldest first)\n" + (all.Length > 0 ? all : "(nothing yet)\n"));
            _wholeFile = file;
            _wholeLoad = written && all.Length > 0 ? load : -1;
            _wholeLines = lines.Length;
        }

        // ---------- its watches (0.31.0) ----------

        /// <summary>For the smoke test: takes what the watches turned up in place of the window.</summary>
        internal static Action<List<KeyValuePair<string, string>>> AlertedForTest;

        /// <summary>A watch's line as the ruler reads it (the war room's "Your watch" is the lieutenant's).</summary>
        internal static string ForRuler(string text)
        {
            text = (text ?? "").Trim();
            if (text.StartsWith("Your watch", StringComparison.Ordinal)) text = "Watch" + text.Substring("Your watch".Length);
            return text.Replace("Check-in on your watch", "Check-in on the watch").Replace("on your watch", "on the watch");
        }

        /// <summary>
        /// Worker (0.31.0): what the lieutenant's watches turned up this hour (kind, text): a condition turned true or a check-in come due ("watch", "check_in"), a watch ended
        /// ("watch_ended"). Shown to the ruler at once on the frame's queue; the first two wake the lieutenant to report. A followed lord's order news comes by itself (Heard, OnFollowed).
        /// </summary>
        public static void Alert(List<KeyValuePair<string, string>> found, string section)
        {
            if (found == null || found.Count == 0) return;
            Diag.Count("lieutenant:watch news", found.Count);
            if (AlertedForTest != null) { AlertedForTest(found); return; }
            ShowIfSameGame(Agent?.Latest?.LoadId, () => OnAlert(found));
        }

        private static void OnAlert(List<KeyValuePair<string, string>> found)
        {
            if (!Active || Campaign.Current == null) return;
            bool wakes = false;
            foreach (KeyValuePair<string, string> kv in found)
            {
                string shown = ForRuler(kv.Value);
                bool ended = kv.Key == "watch_ended";
                if (WatchNews.Count == 0 && _newsFrom < 0) _newsFrom = Thread.Count;
                LieutenantWindow.Add(ended ? "(" + shown + ")" : shown, ended ? Aside : Alarm, true);
                Keep("watch", shown);
                WatchNews.Add(new WatchNote { Text = kv.Value, Wakes = !ended });
                if (ended) continue;
                wakes = true;
                AtTheTop(shown);
            }
            Diag.Event("lieutenant", "watch news", new { lines = found.Select(f => f.Key + ": " + f.Value).ToList(), wakes, waiting = !Idle });
            if (wakes) SendWatchNews(false);
        }

        /// <summary>At the top of the screen as well, while the window is shut: the ruler asked to be told.</summary>
        private static void AtTheTop(string shown)
        {
            if (LieutenantWindow.IsOpen) return;
            string banner = (Name + ": " + shown).Replace('{', '(').Replace('}', ')');
            if (banner.Length > 220) banner = banner.Substring(0, 217) + "...";
            try { TaleWorlds.Core.MBInformationManager.AddQuickInformation(new TaleWorlds.Localization.TextObject(banner), 2000); }
            catch (Exception e) { Diag.Swallowed("the lieutenant's watch at the top of the screen", e); }
        }

        /// <summary>
        /// Order news of lords whom watches follow (Dec 30, lieutenant.news-watched), kept already (KeepNews): I see its first lines (mine), one of them at the top of the screen, and it wakes the
        /// lieutenant, whose message has all of it as its watches' news.
        /// </summary>
        private static void OnFollowed(List<string> mine)
        {
            if (!Active) return;
            foreach (string line in mine.Select(ForRuler))
            {
                LieutenantWindow.Add(line, Alarm, true);
                Keep("watch", line, say: "follow");
            }
            if (mine.Count > 0) AtTheTop(ForRuler(mine[0]));
            Diag.Event("lieutenant", "news of followed lords", new { lines = mine, waiting = !Idle });
            SendWatchNews(false);
        }

        /// <summary>No message for the lieutenant waits for its answer.</summary>
        private static bool Idle => _lastWritten < 0 || _lastAnswered >= _lastWritten;

        /// <summary>
        /// The watch news not yet sent, as a message of its own (game's thread), when it holds something that wakes the lieutenant and no message waits for an answer; otherwise
        /// it rides the next message (the ruler's words, or this once the answer comes). fix: it holds only a refusal of the lieutenant's own watches, sent back.
        /// </summary>
        private static void SendWatchNews(bool fix)
        {
            if (!Idle || !(WatchNews.Concat(RefusalNews).Any(w => w.Chat < 0 && w.Wakes) || NewsOpen.Any(x => x.Chat < 0 && x.Line.Watch != null))) return;
            RealmAgent ag = Agent;
            Kingdom realm = ag != null ? Bridge.SeatOf(ag.Realm) : null;
            if (ag == null || realm == null) return;
            if (_next < 0) _next = NextNumber(ag);
            int n = _next++;
            WatchMessages[n] = fix;
            Send(ag, realm, n, "", true);
            Diag.Count("lieutenant:woken by its watches");
            Diag.Event("lieutenant", "woken by its watches", new { chat = n, fix, news = WatchNews.Count, refused = RefusalNews.Count });
        }

        /// <summary>
        /// The last order of an answer has had its turn (Dec 25): when the game refused any, the lieutenant is woken once, to tell me in a line of its own. It says "done" before the game
        /// has agreed, and until now it learned otherwise only with my next words. While a message waits for its answer, this rides the next one, as a watch's news does.
        /// </summary>
        private static void AnswerDone(int chat, int load)
        {
            if (load != _loads) return;
            string refused = LieutenantWakes.Done(chat);
            if (refused == null || !Settings.LieutenantRefusals) return;
            RefusalNews.Add(new WatchNote { Text = refused, Wakes = true });
            Diag.Count("lieutenant:answers with refusals told");
            SendWatchNews(false);
        }

        /// <summary>Helper's thread: no hour has run since the load, or the save's watches, which that hour takes up first and in place of all others, still wait for it.</summary>
        private static bool BeforeFirstHour(RealmAgent ag) => ag.Latest == null || Watches.HasPending(ag.Realm);

        /// <summary>This load's number, for the watches held (LieutenantWakes).</summary>
        internal static int LoadNumber => _loads;

        /// <summary>Helper's thread, the first hour after a load: the watches an answer gave before it, now that their names can be checked.</summary>
        internal static void TakeHeldWatches(RealmAgent ag, Snapshot v, Dictionary<string, ViewParty> seen)
        {
            int load = _loads;
            foreach (LieutenantWakes.Held h in LieutenantWakes.TakeHeld(load, ag.Watches.Select(w => w.Name))) TakeOn(ag, v, seen, h.Watch, h.Chat, h.AfterFix, load);
        }

        /// <summary>Worker, at the first hour after a load: the watches kept at the save that carry on, and those that do not (with why), told in the window and to the lieutenant.</summary>
        public static void WatchesCarried(List<string> carried, List<string> not)
        {
            string text = (carried.Count > 0 ? "Your watches at the save carry on: " + string.Join(", ", carried) + "." : "")
                          + (not.Count > 0 ? (carried.Count > 0 ? " " : "") + "Not carried on: " + string.Join("; ", not) + "." : "");
            ShowIfSameGame(Agent?.Latest?.LoadId, () =>
            {
                if (!Active || Campaign.Current == null) return;
                LieutenantWindow.Add("(" + ForRuler(text) + ")", Aside, false);
                Keep("watch_set", ForRuler(text), say: not.Count > 0 ? "refused" : "kept");
                WatchNews.Add(new WatchNote { Text = text, Wakes = false });
                if (_newsFrom < 0) _newsFrom = Thread.Count - 1;
            });
        }

        /// <summary>
        /// An answer's "watch" list (game's thread): each watch kept, changed, ended or refused on the helper's thread (Watches.Take, as an agent's), then told in the window.
        /// A refused watch is sent back to the lieutenant at once to put right, unless the answer was itself to such a refusal: then it waits for the ruler's next words.
        /// </summary>
        private static void TakeWatches(JArray watch, int chat, bool afterFix)
        {
            RealmAgent ag = Agent;
            if (ag == null || watch == null || watch.Count == 0) return;
            int load = _loads;
            Background.PostFirst("the lieutenant's watches", () =>
            {
                if (load != _loads) return;   // a save was loaded since
                if (BeforeFirstHour(ag)) LieutenantWakes.Hold(watch, chat, afterFix, load);   // no hour yet to check its names on (Dec 25; refused until then, 4 of its first 9 refusals)
                else TakeOn(ag, ag.Latest, ag.Memory.LastSeen, watch, chat, afterFix, load);
            });
        }

        /// <summary>Helper's thread: an answer's watches taken on an hour of the realm, then told in the window.</summary>
        private static void TakeOn(RealmAgent ag, Snapshot hour, Dictionary<string, ViewParty> seen, JArray watch, int chat, bool afterFix, int load)
        {
            var taken = new List<Watches.Taken>();
            foreach (JToken t in watch)
            {
                Watches.Taken r;
                try { r = Watches.Take(ag.Watches, t as JObject, chat, hour, seen, ag.Realm); }
                catch (Exception e)
                {
                    Diag.Error("taking a watch of the lieutenant's", e);
                    r = new Watches.Taken { Name = (string)(t as JObject)?["name"], Status = "refused", Reason = "it could not be read (" + e.Message + ")" };
                }
                taken.Add(r);
            }
            Diag.Event("lieutenant", "watches", new { chat, taken = taken.Select(r => r.Name + ": " + r.Status).ToList(), now = ag.Watches.Count });
            Background.ToUi.Enqueue(() => { if (load == _loads) OnWatchesTaken(taken, chat, afterFix); });
        }

        private static void OnWatchesTaken(List<Watches.Taken> taken, int chat, bool afterFix)
        {
            if (Campaign.Current == null) return;
            bool sendBack = false;
            foreach (Watches.Taken r in taken)
            {
                string name = r.Name ?? "(no name)";
                if (r.Status == "refused")
                {
                    string shown = "Your lieutenant's watch \"" + name + "\" could not be set, so nothing is being watched for it yet: " + r.Reason;
                    LieutenantWindow.Add("(" + shown + ")", Refused, true);
                    Keep("watch_set", shown, chat, say: "refused");
                    if (_newsFrom < 0) _newsFrom = Thread.Count - 1;
                    WatchNews.Add(new WatchNote
                    {
                        Text = "Your watch \"" + name + "\" (from your answer to message #" + chat + ") was refused, so it is not watching: " + r.Reason
                               + (afterFix ? "" : ". Give it again, put right, and tell your ruler in a few words that it now stands."),
                        Wakes = !afterFix, Fix = true
                    });
                    sendBack |= !afterFix;
                    continue;
                }
                string what = r.Status == "ended" ? "Your lieutenant ended its watch \"" + name + "\"." : "Your lieutenant " + (r.Status == "changed" ? "changed" : "set") + " the watch \"" + name + "\".";
                LieutenantWindow.Add("(" + what + ")", Aside, false);
                Keep("watch_set", what, chat, say: r.Status);
            }
            if (sendBack) SendWatchNews(true);
        }

        /// <summary>The Approve button: the proposal waiting is carried out as it stands, and the lieutenant is told with the next words.</summary>
        public static void Approve()
        {
            Proposal p = _pending;
            if (p == null) return;
            if (p.Unshown != null)
            {
                LieutenantWindow.Add("(Your lieutenant's proposal could not be shown (" + p.Unshown + "), so nothing of it was given.)", Refused, true);
                LieutenantWindow.Refresh();
                return;
            }
            _pending = null;
            RealmAgent ag = Agent;
            // what was approved stays in the conversation, as the proposal's box empties
            LieutenantWindow.Add(string.IsNullOrEmpty(p.List) ? "You approved it." : "You approved:\n" + p.List, You, false, mine: true);
            Keep("approved", p.List, p.Chat);
            Recorder.OnLieutenantAnswered(p.Chat, true, p.List);
            Notes.Add("The ruler approved your proposal of message #" + p.Chat + " with the button, and its orders were given.");
            if (ag != null) { NoteCarried(p.Chat, Objects(p.Orders), Objects(p.Diplomacy), Objects(p.Letters)); Carry(p, p.Chat, ag.Realm); }
            LieutenantWindow.Refresh();
            Diag.Event("lieutenant", "approved", new { chat = p.Chat, orders = p.Orders?.Count, tools = p.Tools?.Count, diplomacy = p.Diplomacy?.Count, letters = p.Letters?.Count });
        }

        /// <summary>The Decline button: the proposal waiting is dropped, and the lieutenant is told with the next words.</summary>
        public static void Decline()
        {
            Proposal p = _pending;
            if (p == null) return;
            _pending = null;
            LieutenantWindow.Add("You declined it.", You, false, mine: true);
            Keep("declined", "", p.Chat);
            Recorder.OnLieutenantAnswered(p.Chat, false, null);
            Notes.Add("The ruler declined your proposal of message #" + p.Chat + " with the button; nothing was given.");
            LieutenantWindow.Refresh();
            Diag.Event("lieutenant", "declined", new { chat = p.Chat });
        }

        /// <summary>The proposal waiting, in words for the window (empty: none).</summary>
        public static string ProposalWords() => _pending == null ? "" : _pending.Words;

        // ---------- the lieutenant answers ----------

        /// <summary>Worker: one answer file (orders\chat-N.json), shown at once on the frame's queue (even with the game paused).</summary>
        public static bool ReadAnswer(string path, string realm, out string error)
        {
            error = null;
            JObject a;
            int? chat;
            try
            {
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs, System.Text.Encoding.UTF8)) text = sr.ReadToEnd();
                a = JObject.Parse(text);
                YesOrNo(a, "carry_out", "drop", "failed");
                chat = (int?)a["chat"];
            }
            // Dec 25: one that can be read but not understood too. Thrown past here, the file never moved, and every answer behind it stayed unread
            catch (Exception e) when (e is IOException || e is Newtonsoft.Json.JsonException || e is UnauthorizedAccessException || e is FormatException || e is InvalidCastException || e is ArgumentException || e is OverflowException)
            {
                error = e.Message;
                return false;
            }
            Diag.Event("lieutenant", "answer file", new { file = Path.GetFileName(path), chat, carry_out = (bool?)a["carry_out"], orders = (a["orders"] as JArray)?.Count, proposed = (a["propose"] as JArray)?.Count });
            Background.ToUi.Enqueue(() => OnAnswer(a, realm));
            return true;
        }

        private static void OnAnswer(JObject a, string realmId)
        {
            int n = (int?)a["chat"] ?? -1;
            if (!SentHere(n)) { LeaveBehind(a, n, realmId); return; }
            if (AnsweredNow.TryGetValue(n, out bool said))
            {
                if (!said) LeaveBehind(a, n, realmId, true);   // told once, however often the file is read
                AnsweredNow[n] = true;
                return;
            }
            AnsweredNow[n] = false;
            string Said(string key) => a[key] is JValue v && v.Type != JTokenType.Null ? v.ToString(Text.Inv) : null;
            string say = Said("say"), detail = Said("detail");
            JArray orders = a["orders"] as JArray, propose = a["propose"] as JArray;
            // 0.31.0: an answer to its watches' news alone, which the ruler did not write: whatever it would give waits for his yes, as a proposal
            bool fromWatch = WatchMessages.TryGetValue(n, out bool wasFix);
            WatchMessages.Remove(n);
            if (fromWatch)
            {
                propose = LieutenantRules.WatchProposal(orders, propose, (bool?)a["carry_out"] == true);
                orders = null;
            }
            else
            {
                LieutenantGrain.OnlyPropose(n, (bool?)a["carry_out"] == true, ref orders, ref propose);   // Dec 30: nor is my grain
                LieutenantGold.OnlyPropose(n, (bool?)a["carry_out"] == true, ref orders, ref propose);   // Dec 24: my gold is never given on words I did not type
            }
            // since 0.13 (B5): tools it would write, diplomatic acts and letters to allies, under the same yes rule as its orders
            JArray tools = Readable(a["tools"] as JArray), diplomacy = a["diplomacy"] as JArray, letters = a["letters"] as JArray;
            int extras = (tools?.Count ?? 0) + (diplomacy?.Count ?? 0) + (letters?.Count ?? 0);
            bool carry = (bool?)a["carry_out"] == true && !fromWatch, drop = (bool?)a["drop"] == true;
            int answered = (int?)a["pending_chat"] ?? -1;
            Unanswered.Clear();
            _unansweredFrom = -1;
            bool late = n < _lastAnswered;   // the answer to later words of his was taken before this one: a file held for a moment (a second answer to a message comes no further than AnsweredNow)
            // 0.31.0: still thinking while a newer message waits for its answer (a watch's news can go in while the ruler's words are answered, and the other way round)
            _lastAnswered = Math.Max(_lastAnswered, n);
            if ((bool?)a["failed"] != true) { LoadTold(n); Mail.RemoveAll(l => l.Chat >= 0 && l.Chat <= n); Battles.RemoveAll(l => l.Chat >= 0 && l.Chat <= n); RefusalNews.RemoveAll(l => l.Chat >= 0 && l.Chat <= n); NewsAnswered(n); FrontTalk.Read(n); }   // a call that failed read nothing
            Thinking = !Idle;
            if (!string.IsNullOrWhiteSpace(say))
            {
                LieutenantWindow.Add(Name + ": " + say.Trim(), Voice, true);
                Keep("lt", say.Trim(), n);
                // its report on what a watch turned up, at the top of the screen too while the window is shut
                if (fromWatch && !LieutenantWindow.IsOpen)
                {
                    string banner = (Name + ": " + say.Trim()).Replace('{', '(').Replace('}', ')');
                    if (banner.Length > 220) banner = banner.Substring(0, 217) + "...";
                    try { TaleWorlds.Core.MBInformationManager.AddQuickInformation(new TaleWorlds.Localization.TextObject(banner), 3000); }
                    catch (Exception e) { Diag.Swallowed("the lieutenant's report at the top of the screen", e); }
                }
            }
            if (!string.IsNullOrWhiteSpace(detail)) { LieutenantWindow.Add(detail.Trim(), Voice, false); Keep("detail", detail.Trim(), n); }
            FrontTalk.Coming(carry ? orders : null, n);   // Dec 30: whom its orders move, before a front is taken back or changed in the same answer
            FrontTalk.FromAnswer(a["task"], n, !fromWatch);   // Dec 30: a front it takes over, changes or gives back, before its orders, which may be for that front's lords
            double now = Campaign.Current != null ? CampaignTime.Now.ToHours : 0;
            // an answer to my words on a proposal I could not be shown: whatever it would give is shown anew and waits for my yes, for I hadn't seen what I was agreeing to (Dec 25)
            if (carry && _pending?.Unshown != null && answered == _pending.Chat)
            {
                propose = LieutenantRules.WatchProposal(orders, propose, true);
                orders = null;
                carry = false;
                LieutenantWindow.Add("(Your lieutenant's proposal before could not be shown (" + _pending.Unshown + "), so your words were no yes to it and nothing was given. What it would give now waits for your answer.)", Refused, true);
                Notes.Add("Your proposal of message #" + answered + " could not be shown to the ruler (" + _pending.Unshown + "), so his words were no yes to it: nothing of your answer to message #" + n + " was given. What it held is shown to him as a proposal and waits for his answer.");
            }
            drop = LieutenantRules.InBattle(BattleWords, n, _pending != null, extras, ref carry, drop, ref orders, ref propose, out bool heldBack);
            if (heldBack) LieutenantWindow.Add("(You wrote this in a battle, while a proposal waited here. So nothing was given: it waits for your answer.)", Aside, true);
            if (carry) orders = FrontTalk.WithoutYes(orders, n);   // Dec 30: my yes to what a front asked for, where its order is written out: it goes out as the front's own
            FrontTalk.Coming(carry ? orders : null, n);   // without those, and nothing when all of it only waits for my yes
            // Dec 30: gold, grain or another realm that a front in its hands had asked for, with my yes to it: from here on like its own orders and acts of that kind
            if (FrontTalk.HandedOn(out JArray handed, out JArray acts))
            {
                if (carry)
                {
                    orders = new JArray((orders ?? new JArray()).Concat(handed));
                    diplomacy = new JArray((diplomacy ?? new JArray()).Concat(acts));
                    extras += acts.Count;
                }
                else
                {
                    Proposal asked = Make(n, say, handed, now, diplomacy: acts);
                    NoteCarried(n, handed.Count, acts.Count);
                    Carry(asked, n, realmId, late);
                    Keep("carried", asked.List, n);
                }
            }
            string gate = LieutenantRules.Gate(carry, (orders?.Count ?? 0) + (carry ? extras : 0), (propose?.Count ?? 0) + (carry ? 0 : extras), drop);
            // the orders the player's words asked for or agreed to: given now (0.13.8: in words only, no buttons)
            if (gate == "carry" || gate == "carry+propose")
            {
                Proposal agreed = Make(n, say, orders ?? new JArray(), now, tools, diplomacy, letters);
                NoteCarried(n, Objects(agreed.Orders), Objects(agreed.Diplomacy), Objects(agreed.Letters));
                Carry(agreed, n, realmId, late);
                Keep("carried", agreed.List, n);
                Recorder.OnLieutenantAgreed(n, agreed.List);
                _pending = null;
            }
            // what waits for the player's next words: a proposal of its own, or what he wanted changed, changed (beside the orders given)
            if (gate == "propose" || gate == "carry+propose")
            {
                _pending = gate == "propose" ? Make(n, say, propose ?? new JArray(), now, tools, diplomacy, letters) : Make(n, say, propose ?? new JArray(), now, brought: tools);
                Keep("proposal", _pending.List, n, _pending.Orders, say, _pending);
            }
            if (gate == "drop")
            {
                if (_pending != null) Keep("dropped", "", _pending.Chat);
                _pending = null;
            }
            // 0.31.0: the watch news it has now answered; the watches it set, changed or ended; and news that came meanwhile, sent now that nothing waits
            WatchNews.RemoveAll(w => w.Chat >= 0 && w.Chat <= n);
            if (WatchNews.Count == 0) _newsFrom = -1;
            if (a["watch"] is JArray watch && watch.Count > 0) TakeWatches(watch, n, fromWatch && wasFix);
            SendWatchNews(false);
            LieutenantWindow.Refresh();
            Diag.Count("lieutenant:answers");
            Diag.Event("lieutenant", "answered", new { chat = n, gate, pending = _pending?.Chat, said = say, from_watch = fromWatch, watches = (a["watch"] as JArray)?.Count });
        }

        /// <summary>
        /// An answer's tools with their yes and no made plain: "keep": "yes" (a word where true belongs) stopped the whole answer, its orders and all, until Dec 25. What says neither is left
        /// out, so the tool is used once.
        /// </summary>
        internal static JArray Readable(JArray tools)
        {
            if (tools == null) return null;
            var all = (JArray)tools.DeepClone();
            foreach (JObject t in all.OfType<JObject>()) YesOrNo(t, "keep", "retire");
            return all;
        }

        /// <summary>A yes written as a word or a number made plain true; anything else that is neither true nor false is left out, which means no.</summary>
        private static void YesOrNo(JObject o, params string[] keys)
        {
            foreach (string k in keys)
            {
                if (o[k] == null || o[k].Type == JTokenType.Boolean) continue;
                string w = o[k] is JValue v ? v.ToString(Text.Inv).Trim().ToLowerInvariant() : "";
                if (w == "true" || w == "yes" || w == "1") o[k] = true;
                else o.Remove(k);
            }
        }

        private static Proposal Make(int chat, string say, JArray orders, double hours, JArray tools = null, JArray diplomacy = null, JArray letters = null, JArray brought = null)
            => new Proposal { Chat = chat, Say = say, Orders = orders, Tools = tools, Diplomacy = diplomacy, Letters = letters, Hours = hours, Brought = brought };

        /// <summary>The lieutenant's realm: its agent's, or before that is set up at a load, the one its folder is read for.</summary>
        private static string Realm => Agent?.Realm ?? Bridge.Configs.FirstOrDefault(c => c.IsLieutenant)?.Realm;

        private static string InWords(Proposal p)
        {
            var lines = new List<string>();
            // one part that can't be put into words stands there as written, and the rest as ever
            void Add(JObject written, Func<string> words)
            {
                try { lines.Add("- " + words()); }
                catch (Exception e) { Diag.Error("putting a part of the lieutenant's proposal into words", e); lines.Add("- " + written.ToString(Newtonsoft.Json.Formatting.None)); }
            }
            bool Yes(JToken t) => t != null && t.Type == JTokenType.Boolean && (bool)t;
            // a tool it writes is shown with what it does, its settings and the checker's result before you approve it (0.13, B5)
            foreach (JObject t in (p.Tools ?? new JArray()).OfType<JObject>())
            {
                if (Yes(t["retire"])) { lines.Add("- Retire your tool " + Str(t["name"]) + "."); continue; }
                Tools.ToolDef d = LieutenantWords.Definition(t, Realm);
                Add(t, () => (Yes(t["keep"]) ? "Keep" : "Use once") + " a tool of your own: " + d.Describe().TrimStart('-', ' ')
                          + (d.Valid ? " The checker: it passes." : " The checker: " + d.Problems.Count + " problem" + (d.Problems.Count == 1 ? "" : "s") + ", so it would be refused (" + string.Join("; ", d.Problems.Take(3)) + ")."));
            }
            foreach (JObject o in (p.Diplomacy ?? new JArray()).OfType<JObject>()) Add(o, () => "Diplomacy: " + ActFrom(o, "chat-" + p.Chat + ".json", 0, out _) + (Str(o["why"]) != null ? " (" + Str(o["why"]) + ")" : "") + ".");
            foreach (JObject o in (p.Letters ?? new JArray()).OfType<JObject>())
            {
                string text = Str(o["text"]) ?? "";
                Add(o, () => "A letter to " + (Str(o["to"]) ?? "?") + ": \"" + (text.Length > 300 ? text.Substring(0, 300) + "..." : text) + "\"" + (o["plan"] is JObject plan ? " (with a joint plan: " + Str(plan["what"]) + (Str(plan["where"]) != null ? " at " + Str(plan["where"]) : "") + ")" : o["plan_id"] != null ? " (plan " + Str(o["plan_id"]) + ": " + Str(o["state"]) + ")" : "") + ".");
            }
            Func<string, Tools.ToolDef> own = LieutenantWords.Own(Realm, p.Tools ?? p.Brought);
            foreach (JObject o in LieutenantGrain.AsGiven(p.Orders).OfType<JObject>()) Add(o, () => LieutenantWords.Line(o, own));
            return string.Join("\n", lines);
        }

        private static string Str(JToken t) => t == null || t.Type == JTokenType.Null || t is JContainer ? null : ((string)t)?.Trim().Trim('[', ']');

        /// <summary>
        /// What the player agreed to (game's thread): its orders through the door every agent's go through; its tools into your realm's library,
        /// its diplomatic acts through the agents' own diplomacy, its letters to your allies' agents (0.13). Each refusal is said in the window.
        /// </summary>
        // the orders agreed to and not yet given, by answer (0.15.2, counted to the last order since 0.19.2). The game gives them a few at a time and only while its clock
        // runs. Nov 6, test A1, the game paused from the load: the report kept saying no orders were in force, so the lieutenant took them for lost and wrote all 80 again in
        // every answer, 3.5 to 6.6 minutes each; told the game was paused, it took 33 s. Until 0.19.2 the count was of the orders agreed to since the clock last moved, so a
        // few ticks forgot them all: Nov 13, chat-119's 85 orders were read at 12:08:13, the clock ran for about a second (gold, wage caps, Górli's army broken up) and
        // stopped, the lieutenant was told nothing waited, the ruler saved at 12:14:45, and the other 78 started at 12:16:29, after the save, which held none of them.
        private static readonly object WaitLock = new object();
        // by kind since Dec 23: orders, diplomatic acts, letters, each counted until the clock has run and it is done
        private static readonly Dictionary<int, int[]> Waiting = new Dictionary<int, int[]>();
        internal const int AnOrder = 0, AnAct = 1, ALetter = 2;

        /// <summary>The parts of a list that can be read at all (each is an object).</summary>
        private static int Objects(JArray list) => (list ?? new JArray()).OfType<JObject>().Count();

        internal static void ForgetWaiting()
        {
            lock (WaitLock) Waiting.Clear();
        }

        /// <summary>Orders, acts and letters of answer chat agreed to (UI thread): they wait until each is given.</summary>
        internal static void NoteCarried(int chat, int orders, int acts = 0, int letters = 0)
        {
            if (orders + acts + letters <= 0) return;
            lock (WaitLock)
            {
                if (!Waiting.TryGetValue(chat, out int[] n)) Waiting[chat] = n = new int[3];
                n[AnOrder] += orders;
                n[AnAct] += acts;
                n[ALetter] += letters;
            }
        }

        /// <summary>n orders of answer chat (or its acts or letters: kind) given or refused (game's thread or the helper's): no longer waiting.</summary>
        internal static void Started(int chat, int n = 1, int kind = AnOrder)
        {
            if (n <= 0) return;
            lock (WaitLock)
            {
                if (!Waiting.TryGetValue(chat, out int[] left)) return;
                left[kind] = Math.Max(0, left[kind] - n);
                if (left.Sum() != 0) return;
                Waiting.Remove(chat);
            }
            int load = _loads;
            Background.ToUi.Enqueue(() => AnswerDone(chat, load));   // behind the words of its refusals (Carry's Say)
        }

        /// <summary>All that waits for the clock, its diplomatic acts and letters counted.</summary>
        internal static int WaitingOrders { get { lock (WaitLock) return Waiting.Values.Sum(w => w.Sum()); } }
        internal static int WaitingAnswers { get { lock (WaitLock) return Waiting.Count; } }
        /// <summary>The answers they are of, by the message each answers.</summary>
        internal static List<int> WaitingChats { get { lock (WaitLock) return Waiting.Keys.OrderBy(n => n).ToList(); } }

        /// <summary>The answers with orders waiting when each save was made, by its name (this game session's saves).</summary>
        private static readonly Dictionary<string, List<int>> WaitedAtSave = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        // what a save left out (0.19.2): the orders still waiting when the save loaded was made, told once to the lieutenant with the ruler's next words
        private static int _lostAtLoad, _lostAnswersAtLoad;
        private static List<int> _lostChats = new List<int>();
        private static string _lostSave;

        /// <summary>
        /// Game's thread, after a save was written while orders of the lieutenant's still waited: the save does not hold them (only orders in force are written
        /// down for it), so a load of it would find them gone. The ruler is told at once, in the window and the game's message log, to let the clock run and save again.
        /// </summary>
        /// <param name="front">How many orders of the front in its hands wait too (Dec 30, FrontTalk).</param>
        internal static void SavedWhileWaiting(string save, int orders, int answers, int front = 0)
        {
            if (orders + front <= 0) return;
            string what;
            lock (WaitLock)
            {
                WaitedAtSave[save ?? ""] = Waiting.Keys.ToList();
                what = orders > 0 ? LieutenantRules.HowMany(Waiting.Values) + " of your lieutenant's" : null;
            }
            if (front > 0) what = (what == null ? "" : what + " and ") + FrontReports.Count(front, "order") + " of the front in " + (what == null ? "your lieutenant's" : "its") + " hands";
            orders += front;
            string text = "(" + what + " still wait" + (orders == 1 ? "s" : "") + " for the clock: the game carries these out a few at a time, and only while it runs. "
                          + "The save " + save + " does not hold " + (orders == 1 ? "it" : "them") + ". Let the clock run until " + (orders == 1 ? "it is" : "they are") + " carried out, then save again.)";
            LieutenantWindow.Add(text, Refused, true);
            Diag.Alarm("save_lieutenant_waiting", "The save " + save + " was made while " + orders + " of the lieutenant's orders, diplomatic acts and letters counted, " + front + " of them of its front (from " + answers + " answer" + (answers == 1 ? "" : "s")
                                                  + ") had not started, so it does not hold them: a load of it finds them gone. The player was told to let the clock run and save again.");
        }

        /// <summary>
        /// Game's thread, at a load (CarryOn.AtLoad, after Restore): the save was made while orders of the lieutenant's still waited, so they are not in force. The ruler
        /// sees it in the window, and the lieutenant is told with his next words.
        /// </summary>
        internal static void NotInSave(string save, int orders, int answers, List<int> chats = null)
        {
            if (orders <= 0) return;
            _lostAtLoad = orders;
            _lostAnswersAtLoad = Math.Max(1, answers);
            _lostSave = save;
            _lostChats = chats ?? new List<int>();
            LieutenantGold.BeforeSave(Thread, _lostChats);   // of my gold, what those answers (chats) had given by then
            LieutenantGrain.BeforeSave(Thread, _lostChats);   // and of my grain
            // those the game that was left still had waiting are the same orders: told here, not a second time (LoadNotes)
            if (WaitedAtSave.TryGetValue(save ?? "", out List<int> same)) foreach (int answer in same) LeftWaiting.Remove(answer);
            LieutenantWindow.Add("(When the save " + save + " was made, " + orders + " of your lieutenant's orders (diplomatic acts and letters counted) had not started yet, so they are not in force now. "
                                 + "Your lieutenant is told with your next words; ask it to give them again if you still want them.)", Refused, true);
            Diag.Event("lieutenant", "orders not in the save", new { save, orders, answers });
        }

        /// <summary>A diplomatic act as written; one that cannot be read comes back bare, with why.</summary>
        private static DiploAct ActFrom(JObject o, string file, int index, out string why)
        {
            why = null;
            try { return DiploAct.From(o, -1, file, index); }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException)
            {
                why = "it could not be read (" + e.Message.TrimEnd('.') + ")";
                return new DiploAct { File = file, Index = index, Poke = -1, Raw = o, Act = Str(o["act"]) ?? Str(o["do"]) ?? "?" };
            }
        }

        /// <summary>For the smoke test: takes an order in place of the game.</summary>
        internal static Action<AgentChannel.AgentOrder> GivenForTest;

        /// <summary>
        /// The orders its answers to my words have handed in, in this game. The order itself is the key, as it is for my gold (LieutenantGold), to what only my lieutenant may order: garrisons and
        /// buildings (Dec 25, plans.who-orders). So no other agent has one, nor a file in its folder that answers no message of mine, nor a next order (then).
        /// </summary>
        private static ConditionalWeakTable<AgentChannel.AgentOrder, object> _handed = new ConditionalWeakTable<AgentChannel.AgentOrder, object>();
        internal static bool HandedIn(AgentChannel.AgentOrder a) => a != null && _handed.TryGetValue(a, out _);

        internal static void Carry(Proposal p, int chat, string realmId, bool late = false)
        {
            string file = "chat-" + chat + ".json";
            // At once, even while the clock stands still (Dec 23): its tools are the helper's, as every agent's are, and each order and act then waits for the clock by name, so that a
            // load leaves each with its game and says so in receipts.log (Background.GameQueue). Until then the whole answer waited as one. Its letters wait too: one sent while the clock
            // stood still would be gone after a load, and the last word on it would be that it was sent.
            int load = _loads;   // its lines in the window are this game's
            // about: whose order it is by its ids, as receipts.log has it, so that the lieutenant's message can bring the report's lines on them (WakeReport)
            // next: of an order's next one, which counts as one more of the answer's (lieutenant.refused-next)
            void Say(string text, uint colour, bool amiss = true, string about = null, bool next = false) => Background.ToUi.Enqueue(() => { if (load != _loads) return; if (colour == Refused && amiss) LieutenantWakes.Refused(chat, (about != null ? about + ": " : "") + text.Trim('(', ')'), next); if (ShowLog) LieutenantWindow.Add(text, colour, true); Keep(colour == Refused ? "refused" : "heard", text.Trim('(', ')'), chat); });
            string About(AgentChannel.AgentOrder order) => string.Join(" ", new[] { order.Lord, order.Do, order.Target ?? order.At }.Where(x => !string.IsNullOrWhiteSpace(x)));
            void Give(AgentChannel.AgentOrder order)
            {
                if (GivenForTest != null) { GivenForTest(order); return; }
                string lord = order.Lord, about = About(order);
                Orders.FromAgent(order, (status, reason) =>
                {
                    LieutenantGold.Over(order);
                    LieutenantGrain.Over(order);
                    FrontTalk.MyOrder(order, chat, status == "applied" || status == "posted");   // Dec 30: a lord of a front I order myself leaves it
                    if (status == "refused") Say("(" + (reason ?? "an order for " + lord + " was refused") + ")", Refused, !LieutenantGold.Changed(order) && !LieutenantGrain.Changed(order), about);
                    else if (status == "applied" && reason != null && reason.Contains(Garrisons.Projects.NoGold)) Say("(" + reason + ")", Refused, !LieutenantGold.Changed(order), about);
                    // gold of mine: kept in the call that paid it, so that no save falls between the two
                    else if (status == "applied" && LieutenantGold.Paid(order) is JObject gold) Keep("heard", reason, chat, gold: gold);
                    else if (status == "applied" && LieutenantGrain.Sent(order) is JObject grain) Keep("heard", reason, chat, grain: grain);
                }, refused => Say("(" + refused + ")", Refused, true, about, true));
            }
            // an answer with tools of its own (0.13.13): its tools first, on the helper's thread where the realm's library lives, then its
            // orders, so an order can name a tool written in the same answer, as an agent's answer does (AgentChannel, A8). Oct 30,
            // chat-18: recruit_pair was written and ordered in one answer; the orders were refused as unknown and the tool kept after them.
            // Since 0.15.2 an answer with no tools goes the same way, so answers land in the order they came. Nov 6, test A1, with the clock stopped: chat-78, with no tools, gave
            // its orders ahead of chat-76 and 77, whose orders waited for their tools, so the NOLDOR template 78 took off four lords came back on.
            int i = 0;
            var orders = new List<AgentChannel.AgentOrder>();
            var unread = new List<KeyValuePair<AgentChannel.AgentOrder, string>>();
            // next orders (then) that can't be given (Dec 25, LieutenantWords.Cut: orders for garrisons and buildings, what is written after an order that takes none, what nobody knows or can read):
            // left out here, where the answer is taken, so that the order they hang on is given all the same and the lieutenant hears of it now
            Func<string, Tools.ToolDef> own = LieutenantWords.Own(realmId, p.Tools);
            var chained = new List<(AgentChannel.AgentOrder Of, JToken Next, string Why)>();
            foreach (JObject written in (p.Orders ?? new JArray()).OfType<JObject>())
            {
                JObject o = LieutenantWords.Cut(LieutenantGrain.Settled(written), own, out JToken next, out string never);
                // one that cannot be read ("why" written as a list, say) is refused by itself: thrown here, it would leave the rest of the answer half taken
                AgentChannel.AgentOrder order;
                string why = null;
                try { order = AgentChannel.OrderFrom(o, null, -1, file); }
                catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidCastException || e is OverflowException)
                {
                    order = new AgentChannel.AgentOrder { File = file, Poke = -1, Received = DateTime.Now, Lord = Str(o["lord"]), Do = Str(o["do"]), Raw = o };
                    why = "it could not be read (" + e.Message.TrimEnd('.') + ")";
                }
                order.Index = ++i;
                order.Realm = realmId;
                if (why == null)
                {
                    if (next != null) chained.Add((order, next, never));
                    orders.Add(order);
                    _handed.Add(order, null);
                }
                else unread.Add(new KeyValuePair<AgentChannel.AgentOrder, string>(order, why));
            }
            LieutenantWakes.Given(chat, Objects(p.Orders) + Objects(p.Diplomacy) + Objects(p.Letters));
            foreach (AgentChannel.AgentOrder order in orders) order.Siblings = orders;   // Dec 7: a join beside the gather that forms its army
            LieutenantGold.Agree(chat, late, orders, realmId);   // Dec 24: gifts from my own purse, which only these orders can make
            LieutenantGrain.Agree(chat, late, orders, realmId);   // Dec 30: and grain from my own inventory
            Diag.Count("lieutenant:orders carried out", i);
            int d = 0;
            var acts = new List<KeyValuePair<DiploAct, string>>();
            foreach (JObject o in (p.Diplomacy ?? new JArray()).OfType<JObject>())
            {
                DiploAct act = ActFrom(o, file, ++d, out string why);
                act.Realm = realmId;
                acts.Add(new KeyValuePair<DiploAct, string>(act, why));
            }
            // tools and letters are the helper's: the realm's library and the allied channel live there. Its tools first in the helper's queue, one answer after another, so the
            // order they came in holds and no backlog of reports holds them up
            JArray tools = p.Tools, letters = p.Letters;
            Background.PostFirst("lieutenant's answer", () =>
            {
                RealmAgent ag = Agents.Of(realmId);
                var written = new Dictionary<string, Tools.ToolDef>(StringComparer.OrdinalIgnoreCase);
                var refused = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                int t = 0;
                foreach (JToken tool in tools ?? new JArray())
                {
                    t++;
                    Tools.OwnLibrary lib = Tools.OwnLibrary.For(realmId);
                    Tools.OwnLibrary.Taken r;
                    try
                    {
                        r = lib != null ? lib.Take(tool as JObject, -1, "lieutenant", file, Diag.Hours, false)
                                        : new Tools.OwnLibrary.Taken { Name = Str((tool as JObject)?["name"]), Status = "refused", Reason = "your realm has no library" };
                    }
                    catch (Exception e)
                    {
                        // one that cannot be read is refused by itself (Dec 25): thrown here, it would take the answer's orders and letters with it
                        Diag.Error("taking a tool of the lieutenant's", e);
                        r = new Tools.OwnLibrary.Taken { Name = Str((tool as JObject)?["name"]), Status = "refused", Reason = "it could not be read (" + e.Message.TrimEnd('.') + ")" };
                    }
                    ag?.Channel.ToolReceipt(-1, file, t, r, Diag.Hours);
                    if (r.Status == "kept" || r.Status == "changed" || r.Status == "retired") AgentChannel.WriteLibrary(realmId);
                    Say("(" + (r.Name ?? "a tool") + ": " + r.Status.Replace('_', ' ') + ". " + r.Reason + ")", r.Status == "refused" ? Refused : Aside);
                    if (r.Name == null) continue;
                    if (r.Usable) written[r.Name] = r.Def;
                    else if (r.Status == "refused") refused[r.Name] = r.Reason;
                }
                // from here on the library itself says which of them there are, for the list of what this answer proposed beside them
                if (t > 0) Background.ToUi.Enqueue(() => { if (load != _loads || _pending?.Brought == null || _pending.Chat != chat) return; _pending.Brought = null; LieutenantWindow.Refresh(); });
                // then its diplomatic acts and the orders that waited for its tools (0.13.13), to the game's thread
                foreach (KeyValuePair<DiploAct, string> x in acts)
                {
                    DiploAct act = x.Key;
                    if (x.Value != null)
                    {
                        AgentChannel.DiploReceipt(act, "refused", x.Value, Diag.Hours);
                        Say("(Refused: a diplomatic act: " + x.Value + ")", Refused);
                        Started(chat, 1, AnAct);
                        continue;
                    }
                    Background.ToMain.Enqueue(() =>
                    {
                        try { Diplomacy.FromAgent(act, (status, reason) => Say((status == "refused" ? "(Refused: " : "(") + act + ": " + reason + ")", status == "refused" ? Refused : Aside)); }
                        finally { Started(chat, 1, AnAct); }
                    }, act);
                }
                foreach ((AgentChannel.AgentOrder of, JToken next, string never) in chained)
                {
                    string what = LieutenantWords.Called(next), rest = (next as JObject)?["then"] is JContainer ? ", nor what was to follow it" : "";
                    // the receipt names the answer, so that the war room knows whose next order it was (LieutenantRoom.LastAnswer)
                    AgentChannel.Receipt(new AgentChannel.AgentOrder { File = "then", Index = of.Index, Poke = -1, Received = DateTime.Now, Realm = realmId, Lord = Str((next as JObject)?["lord"]) ?? of.Lord, Do = what, Raw = next as JObject },
                                         "refused", what + ", written as its next order in " + file + ", was not given" + rest + ": " + never, Diag.Hours);
                    Say("(" + what + ", written as its next order, was not given" + rest + ": " + never + ")", Refused, true, About(of), true);
                }
                foreach (KeyValuePair<AgentChannel.AgentOrder, string> x in unread)
                {
                    AgentChannel.Receipt(x.Key, "refused", x.Value, Diag.Hours);
                    Say("(An order was not given: " + x.Value + ")", Refused);
                    Started(chat);
                }
                // each order no longer waits once given, or refused with its tool (0.19.2)
                int given = GiveAfterTools(orders, written, refused, ag?.Channel, o => Background.ToMain.Enqueue(() => { try { Give(o); } finally { Started(chat); } }, o), s => Say(s, Refused));
                Started(chat, orders.Count - given);
                int l = 0;
                foreach (JToken letter in letters ?? new JArray())
                {
                    int index = ++l;
                    // it waits for the clock on the game's thread, and is written on the helper's
                    Background.ToMain.Enqueue(() => Background.PostFirst("lieutenant's letter", () =>
                    {
                        try
                        {
                            RealmAgent from = Agents.Of(realmId);
                            string status = "refused", reason;
                            // a load can pass while the helper is busy with something long: the letter belongs to the game that was left, as an order does (Dec 25)
                            if (load != _loads) reason = "it is of " + file + ", from before the game was loaded again, so it was not sent";
                            else if (!(letter is JObject)) reason = "it could not be read: a letter is an object with \"to\" and \"text\"";
                            else
                            {
                                try { reason = Allies.Send(from?.Latest, realmId, (JObject)letter, "lieutenant", -1, out status); }
                                catch (Exception e)
                                {
                                    Diag.Error("sending a letter of the lieutenant's", e);
                                    status = "refused";
                                    reason = "it could not be read (" + e.Message.TrimEnd('.') + ")";
                                }
                            }
                            from?.Channel.LetterReceipt(-1, file, index, Str((letter as JObject)?["to"]), status, reason, Diag.Hours);
                            Say("(" + (status == "sent" ? "Sent: " : "Not sent: ") + reason + ")", status == "sent" ? Aside : Refused);
                        }
                        finally { if (letter is JObject) Started(chat, 1, ALetter); }
                    }));
                }
            });
        }

        /// <summary>
        /// Worker (0.13.13): an answer's orders once its tools are taken. One naming a tool of the answer that was refused is refused for it
        /// (receipts.log, and said in the window); the others carry the answer's own definitions (a tool used once is in no library) and
        /// are given. Returns how many were given.
        /// </summary>
        internal static int GiveAfterTools(List<AgentChannel.AgentOrder> orders, Dictionary<string, Tools.ToolDef> written, Dictionary<string, string> refused,
                                           Channel channel, Action<AgentChannel.AgentOrder> give, Action<string> sayRefused)
        {
            int given = 0;
            // wage caps first (0.16), as an agent's answer: a recruiting order is checked against the cap the same answer sets
            foreach (AgentChannel.AgentOrder order in AgentChannel.WagesFirst(orders))
            {
                string verb = (order.Do ?? "").Trim();
                if (refused != null && refused.TryGetValue(verb, out string why))
                {
                    AgentChannel.Receipt(order, "refused", "its tool " + verb.ToLowerInvariant() + " was refused (" + why + ")", Diag.Hours);
                    sayRefused("(An order using " + verb.ToLowerInvariant() + " was not given: that tool was refused.)");
                    continue;
                }
                channel?.Attach(order, written);
                give(order);
                given++;
            }
            return given;
        }

        /// <summary>A letter from an ally's agent to your realm (0.13, B5): into the window, and told to the lieutenant with your next words.</summary>
        public static void Letter(Allies.Letter letter, Allies.Plan plan)
        {
            string text = "A letter from the ruler of " + letter.FromName + " (" + letter.Id + "): \"" + letter.Text + "\""
                          + (plan != null ? " " + Allies.PlanText(null, plan) : "") + (plan?.State == "proposed" && plan.To == letter.To ? " Tell your lieutenant whether to agree." : "");
            LieutenantWindow.Add(text, Post, true);
            Keep("letter", text);
            Mail.Add(new WatchNote { Text = text });
            Diag.Count("lieutenant:letters");
        }

        // ---------- what becomes of its orders ----------

        /// <summary>
        /// Worker: what the game said of the realm's orders in this hour, or on fast-forward in many (order news). All of it goes into the save's conversation and with every message to my lieutenant
        /// until it has answered one (Send); I am shown the grave kind (Dec 30, OrderNews; until then only the first six pieces were kept, and none was shown). It wakes nobody, except that of
        /// a lord whom a watch follows: that is the watch's news, and no other.
        /// </summary>
        public static void Heard(List<Trigger> triggers)
        {
            RealmAgent ag = Agent;
            Snapshot hour = ag?.Latest;
            List<OrderNews.Line> news = triggers.Where(t => (t.Kind == "tool" || t.Kind == "order_ended" || t.Kind == "order_arrived") && !string.IsNullOrWhiteSpace(t.Text)).Select(t => new OrderNews.Line
            {
                Hours = t.Hours, Kind = t.Kind, Text = t.Text.Trim(), Party = t.Party, Place = t.Place, News = KindOf(t), Lord = t.Party != null && hour != null && hour.PartyById.TryGetValue(t.Party, out PartyRow r) ? r.Name : null,
                Watch = t.Party == null ? null : ag?.Watches.FirstOrDefault(x => x.FollowParties.Contains(t.Party))?.Name
            }).ToList();
            if (news.Count == 0) return;
            NameOurs(news, hour, ag?.Realm);
            List<OrderNews.Line> others = news.Where(l => l.Watch == null).ToList();
            List<KeyValuePair<string, OrderNews.Line>> followed = news.Where(l => l.Watch != null).Select(l => new KeyValuePair<string, OrderNews.Line>(l.Watch, l)).ToList();
            List<string> mine = InLines(() => OrderNews.ForMe(others), others.Count), watched = followed.Count == 0 ? null : InLines(() => OrderNews.WatchedForMe(followed), followed.Count);
            // the smoke test's hook takes it in place of the window, all of it, as it takes a watch's other news
            Action<List<KeyValuePair<string, string>>> hook = watched == null ? null : AlertedForTest;
            hook?.Invoke(OrderNews.Watched(followed).Select(l => new KeyValuePair<string, string>("follow", l)).ToList());
            int load = _loads;
            ShowIfSameGame(hour?.LoadId, () =>
            {
                if (load != _loads || Campaign.Current == null) return;
                KeepNews(news);
                foreach (string line in mine) LieutenantWindow.Add(line, Alarm, true);
                if (watched != null && hook == null) OnFollowed(watched);
            });
        }

        /// <summary>What kind of message an order sent, where it says so itself (contract safer-orders); null: it goes by its text.</summary>
        private static string KindOf(Trigger t) => t.News;

        /// <summary>For the sentences nobody has sorted, of orders my lieutenant wrote itself: which of the lords and holdings they name are ours, so that a beaten enemy isn't taken for one of us.</summary>
        private static void NameOurs(List<OrderNews.Line> news, Snapshot hour, string realm)
        {
            if (hour == null || realm == null) return;
            List<string> ours = null;
            foreach (OrderNews.Line l in news.Where(l => l.News == null && !OrderNews.Knows(l.Text)))
            {
                ours = ours ?? hour.Parties.Where(p => p.Faction == realm && p.Kind == "lord").Select(p => p.Name).Concat(hour.Settlements.Where(s => s.Faction == realm).Select(s => s.Name))
                                   .Concat(hour.Captives.Where(c => c.Faction == realm).Select(c => c.Name)).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
                l.Ours = ours.Where(x => l.Text.IndexOf(x, StringComparison.Ordinal) >= 0).ToList();
            }
        }

        /// <summary>Order news put into lines; should that ever fail, a line says so: no message and no news stops for it.</summary>
        private static List<string> InLines(Func<List<string>> lines, int pieces)
        {
            try { return lines(); }
            catch (Exception e)
            {
                Diag.Error("drawing order news together", e);
                return new List<string> { pieces + " piece" + (pieces == 1 ? "" : "s") + " of order news could not be put into lines (" + e.Message.TrimEnd('.') + "). All of it stands word for word in conversation.txt." };
            }
        }

        /// <summary>What the game said of orders since the last message my lieutenant answered, oldest first; without the news of lords whom a watch follows, which is that watch's. Game's thread.</summary>
        internal static List<OrderNews.Line> NewsSince() => NewsOpen.Where(x => x.Line.Watch == null).Select(x => x.Line).ToList();

        /// <summary>Message n is answered: the order news it held is told, and the conversation keeps up to which piece, so that a load knows what is still to be told.</summary>
        private static void NewsAnswered(int n)
        {
            List<OpenNews> held = NewsOpen.Where(x => x.Chat >= 0 && x.Chat <= n).ToList();
            if (held.Count == 0) return;
            NewsOpen.RemoveAll(x => x.Chat >= 0 && x.Chat <= n);
            Keep(NewsRead, held.Max(x => x.Number).ToString(Text.Inv));
        }

        /// <summary>
        /// Order news that came, each piece a line of the conversation (kind heard) with what it is about beside it, and all of them written at once. A line has the hour the piece is of, not the one
        /// it arrives in: a save made in between has lived through it (LabelledLines).
        /// </summary>
        private static void KeepNews(List<OrderNews.Line> news)
        {
            if (_chatFile == null) return;
            string load = Bridge.History?.Label, wall = DateTime.Now.ToString("o", Text.Inv), file = _chatFile;
            var lines = new List<string>();
            foreach (OrderNews.Line n in news)
            {
                var about = new JObject { ["h"] = n.Hours, ["i"] = ++_newsNumber, ["k"] = n.Kind };
                if (n.Party != null) about["p"] = n.Party;
                if (n.Place != null) about["at"] = n.Place;
                if (n.Lord != null) about["lord"] = n.Lord;
                if (n.News != null) about["news"] = n.News;
                if (n.Ours != null) about["ours"] = new JArray(n.Ours);
                if (n.Watch != null) about["watch"] = n.Watch;
                var l = new JObject { ["load"] = load, ["h"] = n.Hours, ["w"] = wall, ["k"] = "heard", ["t"] = n.Text, ["news"] = about };
                Thread.Add(l);
                lines.Add(l.ToString(Newtonsoft.Json.Formatting.None));
                NewsOpen.Add(new OpenNews { Line = n, Number = _newsNumber });
            }
            Background.Post("lieutenant conversation", () => { foreach (string json in lines) Files.Append(file, json); });
        }

        /// <summary>Is a kept line about a front in its hands (FrontTalk)?</summary>
        private static bool IsFront(JObject l) => (string)l["k"] is string k && (k == "front" || k == "front_ended");

        /// <summary>The front that was in its hands when the loaded save was made, by its name; null for none.</summary>
        internal static string FrontAtSave()
        {
            int card = Thread.FindLastIndex(l => (string)l["k"] == "front_card" && (string)l["say"] == "runs"), over = Thread.FindLastIndex(l => (string)l["k"] == "front_ended");
            return card > over ? "\"" + ((string)Thread[card]["t"] ?? "").Split('\n')[0] + "\"" : null;
        }

        /// <summary>What of a front in its answer didn't go, told as the game's refusals are: with its next message, or (wakes) once this answer is taken, so that it can put it right.</summary>
        internal static void TellOfFront(string text, bool wakes) => RefusalNews.Add(new WatchNote { Text = text, Wakes = wakes });

        /// <summary>Is a kept line order news? Since Dec 30 it says so; before, it was a line of what was heard that belongs to no answer.</summary>
        internal static bool IsOrderNews(JObject l) => (string)l["k"] == "heard" && (l["news"] != null || (l["n"] == null && l["g"] == null));

        private static OrderNews.Line NewsOf(JObject l)
        {
            var about = l["news"] as JObject;
            return new OrderNews.Line
            {
                Hours = (double?)about?["h"] ?? (double?)l["h"] ?? 0, Kind = (string)about?["k"] ?? "tool", Text = (string)l["t"], Party = (string)about?["p"], Place = (string)about?["at"], Lord = (string)about?["lord"],
                News = (string)about?["news"], Ours = (about?["ours"] as JArray)?.Select(x => (string)x).ToList(), Watch = (string)about?["watch"]
            };
        }

        /// <summary>Is this the lieutenant's realm (its orders' endings go to its window, not the corner)?</summary>
        /// <summary>
        /// Does the lieutenant serve this realm? From the bridge's agents of this load (Bridge.Configs, set on the game's thread as the load begins),
        /// and the helper's (Agents, filled only once its reset has run): since 0.13.12 the first too, so at a load, before that reset, the lieutenant's
        /// carried-on orders are known as its own (Oct 29, 21:12: Theorin's and Himrion's recruiting rounds were refused at the load as if another
        /// agent's, for their Party AI Controls orders, which the lieutenant's replace).
        /// </summary>
        public static bool IsRealm(string fid) => fid != null && (Bridge.Configs.Any(c => c.IsLieutenant && c.Realm == fid) || Agents.All.Any(a => a.Config.IsLieutenant && a.Realm == fid));
    }

    /// <summary>The lieutenant's rules that need no game (the smoke test reads them).</summary>
    internal static class LieutenantRules
    {
        /// <summary>
        /// What the bridge does with an answer (since 0.13.8, Oct 29: approve in the chat only, some orders yes and others with
        /// comments): every answer is to the player's words, so its "carry_out" orders, the ones those words asked for or agreed to,
        /// are given ("carry"); its proposal waits for the next words, beside them or alone ("carry+propose", "propose"); "drop"
        /// forgets the proposal waiting; anything else leaves it as it is ("none"). (Until 0.13.7 orders were given only when the
        /// words answered a proposal still waiting, else they waited for a button: a ruler's "give those orders now" after a declined
        /// proposal was held, Oct 29.)
        /// </summary>
        public static string Gate(bool carry, int orders, int proposed, bool drop)
        {
            bool give = carry && orders > 0;
            if (give) return proposed > 0 ? "carry+propose" : "carry";
            if (proposed > 0) return "propose";
            return drop ? "drop" : "none";
        }

        /// <summary>The ruler's words among a conversation's lines that no answer has come to: those numbered after the last one answered (an answer answers all before it too).</summary>
        public static List<JObject> Unanswered(IEnumerable<JObject> lines)
        {
            List<JObject> all = lines.Where(l => l["n"] != null).ToList();
            int answered = all.Where(l => (string)l["k"] == "lt").Select(l => (int)l["n"]).DefaultIfEmpty(int.MinValue).Max();
            return all.Where(l => (string)l["k"] == "you" && (int)l["n"] > answered).ToList();
        }

        private static string Quoted(JObject words)
        {
            string t = ((string)words["t"] ?? "").Replace('\n', ' ').Trim();
            return "\"" + (t.Length > 80 ? t.Substring(0, 80).TrimEnd() + "..." : t) + "\"";
        }

        /// <summary>For the ruler, in the window: the save was made before his last words were answered (null: they were).</summary>
        public static string UnansweredForRuler(List<JObject> words) => words.Count == 0 ? null
            : "(This save was made before your lieutenant had answered " + string.Join(" and ", words.Select(Quoted)) + ". Any answer it gave after that does not count here, and nothing in it is in force. Say it again if you still want it.)";

        /// <summary>For the lieutenant, with the ruler's next words: what it was still answering at a load (null: nothing).</summary>
        public static string LeftAnswering(ICollection<int> awaited) => awaited.Count == 0 ? null
            : "Your ruler loaded a save while you were still answering message" + (awaited.Count == 1 ? "" : "s") + " " + string.Join(" and ", awaited.Select(n => "#" + n)) + ". "
              + (awaited.Count == 1 ? "That answer belongs to the game he left: nothing in it is" : "Those answers belong to the games he left: nothing in them is") + " in force here, no order, tool, letter or watch.";

        /// <summary>How many orders, diplomatic acts and letters, in words: "2 orders, 1 diplomatic act and 1 letter" (each entry: the three counts).</summary>
        public static string HowMany(IEnumerable<int[]> waiting)
        {
            List<int[]> all = waiting.ToList();
            string[] one = { "order", "diplomatic act", "letter" };
            List<string> parts = Enumerable.Range(0, one.Length).Select(k => new { k, n = all.Sum(w => w[k]) }).Where(x => x.n > 0).Select(x => x.n + " " + one[x.k] + (x.n == 1 ? "" : "s")).ToList();
            return parts.Count <= 1 ? string.Concat(parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }

        /// <summary>
        /// For the lieutenant: what of its answers waited for the clock when a save was loaded (answer: orders, acts, letters; null: none). Its answer was read and its conversation may
        /// well hold it, so without this it would go on waiting for them to start, or take a letter for sent.
        /// </summary>
        public static string LeftWaiting(IDictionary<int, int[]> waiting)
        {
            int all = waiting.Values.Sum(w => w.Sum());
            if (all <= 0) return null;
            bool one = all == 1;
            return HowMany(waiting.Values) + " of your answer" + (waiting.Count == 1 ? "" : "s") + " to message" + (waiting.Count == 1 ? "" : "s") + " " + string.Join(" and ", waiting.Keys.Select(n => "#" + n))
                   + " still waited for the clock when your ruler loaded a save. " + (one ? "It belongs" : "They belong") + " to the game he left and will not be carried out here, whatever this conversation says of "
                   + (one ? "it" : "them") + ". The report has the orders in force; he may have loaded to undo " + (one ? "it" : "them") + ", so give " + (one ? "it" : "them") + " again only if he asks.";
        }

        /// <summary>For the lieutenant, with the ruler's next words: the words this save holds that it had not answered yet when it was made (null: none).</summary>
        public static string UnansweredForLieutenant(List<JObject> words, string save)
        {
            if (words.Count > 0)
                return "Your ruler loaded a save" + (string.IsNullOrEmpty(save) ? "" : " (" + save + ")") + " made before you had answered " + string.Join(" and ", words.Select(w => "message #" + (int)w["n"] + ", " + Quoted(w)))
                       + ". Whatever you answered to that after the save, it is not in force in this game: no order, diplomatic act, letter or watch. A tool it kept is still in your library.";
            return null;
        }

        /// <summary>
        /// 0.31.0: an answer to its watches' news alone (the ruler wrote nothing) gives nothing: what it would give ("orders" with "carry_out") and what it proposes become one
        /// proposal, its orders first, waiting for the ruler's next words. Null when there is none.
        /// </summary>
        public static JArray WatchProposal(JArray orders, JArray propose, bool carry)
        {
            var all = new JArray();
            if (carry && orders != null) foreach (JToken o in orders) all.Add(o.DeepClone());
            if (propose != null) foreach (JToken o in propose) all.Add(o.DeepClone());
            return all.Count > 0 ? all : null;
        }

        /// <summary>
        /// An answer to words I wrote in a battle (Dec 25; battle-lieutenant.war-words). They inform, and what they ask for is given, but they are no yes to a proposal: I may have meant
        /// something of the battle, and had the proposal not before me. So when one waited here as they were sent, or waits now, nothing is given and all of it becomes the proposal; and
        /// they never take a waiting one back. battle: the messages with such words, and whether a proposal waited then. Gives whether the answer still drops the waiting proposal.
        /// </summary>
        public static bool InBattle(IDictionary<int, bool> battle, int n, bool waits, int extras, ref bool carry, bool drop, ref JArray orders, ref JArray propose, out bool heldBack)
        {
            heldBack = false;
            if (!battle.TryGetValue(n, out bool waited)) return drop;
            battle.Remove(n);
            if (!carry || !(waited || waits)) return false;
            heldBack = (orders?.Count ?? 0) + extras > 0;
            propose = WatchProposal(orders, propose, true);
            orders = null;
            carry = false;
            return false;
        }
    }

    /// <summary>
    /// Enter on the campaign map, for the lieutenant (0.10.2, Oct 23: Enter should open the lieutenant window, T should
    /// open the chat window). The game's chat box looks at its keys every frame (GauntletChatLogView.HandleInput, through the
    /// map's own keys); with a lieutenant on the campaign map and the chat box shut, Enter there opens the lieutenant's window
    /// instead, and T, and Enter while the chat box is open, stay the chat box's. While the window is open the chat box does not
    /// look at its keys, so it stays shut beneath. Missions and multiplayer are left as they are. Harmony, from GameHooks.
    /// (0.10.1 hooked the chat box's start of typing, MPChatVM.StartTyping: two lines, which the game folds into its callers,
    /// so the hook was never reached.)
    /// </summary>
    internal static class ChatHook
    {
        private const int ChatEnter = 8; // the chat keys' Enter (ChatLogHotKeyCategory.FinalizeChat)

        internal static bool InputPrefix(TaleWorlds.MountAndBlade.ViewModelCollection.Multiplayer.MPChatVM ____dataSource)
        {
            try
            {
                if (Campaign.Current == null || GameNetwork.IsMultiplayer) return true;
                if (Mission.Current != null) return !LieutenantBattleBox.TakesEnter(____dataSource != null && (____dataSource.IsTypingText || ____dataSource.IsInspectingMessages));   // Dec 25: in a battle, the lieutenant's box there
                if (!Lieutenant.Active) return true;
                if (LieutenantWindow.IsOpen) return false;
                if (____dataSource == null || ____dataSource.IsTypingText || ____dataSource.IsInspectingMessages) return true;
                TaleWorlds.ScreenSystem.ScreenBase top = TaleWorlds.ScreenSystem.ScreenManager.TopScreen;
                if (top == null || top.GetType().Name != "MapScreen") return true;
                TaleWorlds.InputSystem.InputContext keys = top.FindLayer<TaleWorlds.Engine.Screens.SceneLayer>()?.Input;
                if (keys == null) return true;
                // the chat box registers its keys on the map's the same way before it reads them
                TaleWorlds.InputSystem.GameKeyContext chatKeys = TaleWorlds.InputSystem.HotKeyManager.GetCategory("ChatLogHotKeyCategory");
                if (chatKeys == null) return true;
                if (!keys.IsCategoryRegistered(chatKeys)) keys.RegisterHotKeyCategory(chatKeys);
                if (!keys.IsGameKeyReleased(ChatEnter) && !keys.IsHotKeyReleased("FinalizeChatAlternative")) return true;
                LieutenantWindow.AskOpen();
                return false;
            }
            catch (Exception e)
            {
                Diag.Swallowed("the lieutenant's key", e);
                return true;
            }
        }
    }
}
