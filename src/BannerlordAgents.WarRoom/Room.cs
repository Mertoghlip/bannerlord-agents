using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace BannerlordAgents.WarRoom
{
    /// <summary>What poke.json says about a poke: its in-game hour, the campaign and realm, and this load of the game.</summary>
    internal sealed class PokeMeta
    {
        public int Number = -1;
        public double Hours = double.NaN, LoadedAt = double.NaN;
        public string Date = "", Campaign, Realm, RealmName, LoadId, LoadedAtDate = "";
        /// <summary>The save's history, as the bridge found it (since 0.9.1): the game sessions its world lived through, each up to the hour it was saved at; null from an older bridge.</summary>
        public List<KeyValuePair<string, double>> Before;
        public string HistoryFound = "";
        /// <summary>The test run the poke belongs to, and its arm (0.13, the training record's tags); null outside a run or from an older bridge.</summary>
        public string Run, Arm;
        /// <summary>
        /// A news wake (0.14, docs/PLAN-news.md): the bridge's news mode for the agent (full, shadow, theatre), the theatre's recipe (theatre,
        /// whole, realm), the names and ids in it (the notes on enemies and the chronicle lines are cut to them), and its question book.
        /// </summary>
        public string NewsMode = "full", Recipe, Book;
        public List<string> Names = new List<string>();
        /// <summary>The realms at war with it and its allies: a note on a whole realm is kept in every news wake.</summary>
        public List<string> Realms = new List<string>();
        /// <summary>
        /// The big quiet news since the realm's previous poke (contract d, war room 0.22.0): every capture of one of its lords, every holding of its lost or taken, every battle of
        /// its with more than 500 of its men lost, each a plain line; empty when none (or from an older bridge).
        /// </summary>
        public List<string> SinceLast = new List<string>();
        /// <summary>The game's process that wrote the poke (module of Dec 7, KNOWN-FAULTS 55); 0 from an older bridge.</summary>
        public int Pid;
        public bool Theatre => NewsMode == "theatre";
        /// <summary>Only what bears on the news is shown: the notes and the chronicle lines are cut to it too.</summary>
        public bool Focused => Theatre && Recipe == "theatre";
    }

    /// <summary>
    /// The live loop. The bridge writes each poke into the channel (poke.json, poke.txt, and a line in pokes.log). When a
    /// poke is newer than the last one answered and no call is running, the war room answers the newest poke with one
    /// call: the agent's instructions and the order library as the system prompt (the same every time, so it stays
    /// cached), and as the message the realm's memory (docs/MEMORY.md) and the poke. Pokes that come while a call runs
    /// are not lost: the next poke says what changed since the last answer. The answer's orders go into
    /// orders\poke-N.json, its plan, enemies and lessons into the notes, and every call is logged with its time and tokens.
    ///
    /// Memory, "written" (the default): every call is fresh, and its message starts with the story so far, the agent's
    /// notes, and the chronicle lines the story does not cover yet (the last two days are in the report itself). In a
    /// quiet moment, once enough new lines have come, the chronicler rewrites the story so far, beside the answers and
    /// never in their way. "conversation": one long conversation, resumed every poke, which starts again from the notes
    /// when it grows past conversation_limit; kept to compare the two. With no new pokes it does nothing at all.
    /// </summary>
    internal sealed partial class Room
    {
        private readonly Config _c;
        private readonly string _claude;
        private readonly string _logDir;
        private int _lastAnswered = -1;
        private string _systemFile, _systemHash, _chroniclerFile, _chroniclerHash;
        private Memory _mem;
        private Task _story;
        private CancellationTokenSource _storyStop;
        private DateTime _storyFailedAt = DateTime.MinValue, _lastCallEnded = DateTime.MinValue, _storyLooked = DateTime.MinValue;
        private double _pokeHours = double.NaN;
        // the game's hour between pokes (0.15, clock.txt): with the wake rule pokes are fewer, and a council's time must not wait for one
        private DateTime _clockSeen = DateTime.MinValue;
        private string _clockDate;
        private static readonly object LogGate = new object();
        private readonly object _systemGate = new object();

        // the council of war: its thread, why the next one is due, when the last one sat, and the lords the fast answers
        // ordered while it sat (their orders win over the council's)
        private Task _council;
        private CancellationTokenSource _councilStop;
        private string _councilDue;
        private bool _councilFirstLook;
        private double _lastCouncilHours = double.NaN, _nextCouncilHours = double.NaN;
        private DateTime _councilFailedAt = DateTime.MinValue;
        private readonly object _councilGate = new object();
        private bool _councilSitting;
        // the extra council as the player's own battle begins (0.15.1): the game's spare.txt, the hour the last extra one read, and how long the game's word holds
        private DateTime _spareSeen = DateTime.MinValue;
        private double _lastSpareHours = double.NaN;
        internal const double SpareFreshSeconds = 120;
        /// <summary>An extra council's reason. It says nothing of why there is time for it: the agent is not told what the player is doing.</summary>
        internal const string SpareWhy = "an extra look over the whole realm, beside your regular councils. They keep their times; \"council_in\" here can only bring the next one sooner";
        private readonly HashSet<string> _orderedMeanwhile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // the lords the fast answers ordered in the last minute (0.12.4): a council that sits right after one is briefed on a world
        // that may not have its orders in it yet (run 20261025-1831-C2: the first answer sent Aragorn to sell at Mount Gundabad the
        // second the first council sat; the council, briefed on him free, sent him to Hithaegrist and turned him back 75 from the town)
        private readonly List<KeyValuePair<DateTime, List<string>>> _recentOrders = new List<KeyValuePair<DateTime, List<string>>>();
        private const double RecentOrderSeconds = 60;
        private string _councilNote;
        // a news wake's tools, not kept (0.14): told to the next fast answer, and to the next council, where tools are written
        private string _newsNote, _toolsWanted;

        /// <summary>The most chronicle lines put before the poke; older ones wait for the story, or are read in chronicle.txt.</summary>
        private const int MaxGapLines = 80;

        private static readonly Regex PokeHead = new Regex(@"^POKE #(\d+), (.*)$", RegexOptions.Multiline | RegexOptions.Compiled);

        public Room(Config c, string logDir = null)
        {
            _c = c;
            _claude = Claude.Find(c.ClaudePath);
            _logDir = logDir ?? (!string.IsNullOrWhiteSpace(c.LogDir) ? c.LogDir.Trim() : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BannerlordAgents", "logs", "warroom"));
            Directory.CreateDirectory(_logDir);
            Disk.Say = Say;
        }

        public string ClaudePath => _claude;
        public Memory Mem => _mem;

        // ---------- the loop ----------

        public int Run(CancellationToken stop)
        {
            Say("War room " + typeof(Room).Assembly.GetName().Version + ": answering pokes in " + _c.ChannelDir);
            Say("Model " + _c.Model + ", effort " + _c.Effort + " (urgent " + _c.UrgentEffort + "), Claude Code at " + _claude);
            Say("Memory: " + (_c.Conversation ? "one long conversation (kept to compare), starting again from the notes past " + _c.ConversationLimit.ToString("N0", CultureInfo.InvariantCulture) + " tokens"
                                              : "written: the story so far, the notes and the chronicle, with a fresh call each poke") + ".");
            Say("It waits for the game; with no pokes it does nothing. Ctrl+C stops it.");
            _lastAnswered = LastAnsweredOnDisk();
            int waitingSaid = -2;
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    int newest = NewestPoke(out string text, out string when);
                    // war room 0.22.0 (item 36): the run has ended: no call of any kind
                    if (RunFinished())
                    {
                        if (newest > _lastAnswered) _lastAnswered = newest;
                        stop.WaitHandle.WaitOne(1000);
                        continue;
                    }
                    if (newest > _lastAnswered && text != null && WaitsForMemory(stop)) continue;
                    if (newest > _lastAnswered && text != null && MayAsk())
                    {
                        if (!WakeStands("Poke #" + newest, newest, out PokeMeta meta)) continue;
                        int calls = _calls, noted = _noted;
                        try
                        {
                            if (!MemoryUp("Poke #" + newest, () => EnsureMemory(meta))) continue;
                            Answer(newest, when, text, details: meta);
                        }
                        catch (Exception e) { SayFailed("Poke #" + newest, newest, e, calls, noted); }
                        _lastAnswered = newest;
                        // a council due sits now, beside the next answers: a realm whose pokes never stop never has a quiet moment
                        // (0.11.4, run C2: the kingdom's council asked for in 12 hours sat 8.7 days later, after the victory at Lasgalor)
                        CouncilIfDue(stop);
                        continue;
                    }
                    StoryIfDue(stop);
                    CouncilIfDue(stop);
                    if (waitingSaid != _lastAnswered) { Say("Waiting for the next poke (last answered #" + _lastAnswered + ")."); waitingSaid = _lastAnswered; }
                    SaveAgain();
                    stop.WaitHandle.WaitOne(250);
                }
                catch (Exception e) { GoOn(e, stop); }
            }
            _savedAgain = DateTime.MinValue;
            SaveAgain();   // the last chance of what could not be written
            _storyStop?.Cancel();
            _councilStop?.Cancel();
            try { _story?.Wait(5000); } catch (AggregateException) { }
            try { _council?.Wait(5000); } catch (AggregateException) { }
            Say("Stopped.");
            return 0;
        }

        // ---------- a file refused (Dec 23, Disk): no war room ends of it ----------

        /// <summary>The newest wake or poke whose answer is out (its orders file written).</summary>
        private int _given = -1;

        /// <summary>
        /// An answer broke off: whether it had reached the game or not. True when it had. Of any kind since Jan 1, 2027 (memory.goes-on): until then only errors of files, and of reading an answer,
        /// were caught, and any other ended the program. calls, noted: _calls and _noted before it was asked; one paid for that never came to being handed over counts as lost (memory.rests), so a
        /// fault that comes back at every message isn't paid for again and again.
        /// </summary>
        private bool SayFailed(string what, int number, Exception e, int calls, int noted)
        {
            bool given = _given == number;
            Say(what + (given ? ": its answer reached the game, but not all that follows it was done (" : ": it could not be answered (") + Fault(e) + ").");
            if (!given && _calls != calls && _noted == noted) NoteHanded(false);
            return given;
        }

        /// <summary>The calls made, and the answers noted as handed over or lost (NoteHanded).</summary>
        private volatile int _calls, _noted;

        /// <summary>An error for the log: of files, of reading an answer and those of our own wording by what they say; any other with its kind and where it came from, or nobody could find it.</summary>
        internal static string Fault(Exception e)
        {
            if (Disk.Refused(e) || e is JsonException || e.GetType() == typeof(InvalidOperationException)) return e.Message;
            string from = (e.StackTrace ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains("WarRoom", StringComparison.Ordinal));
            return e.GetType().Name + ": " + e.Message + (from != null ? " " + from : "");
        }

        private string _wentOn;
        private long _wentOnAt;

        /// <summary>An error outside any answer: said, the same one once a minute at most, and the loop goes on a second later.</summary>
        private void GoOn(Exception e, CancellationToken stop)
        {
            string said = (Disk.Refused(e) ? "A file was refused (" : "Something went wrong (") + Fault(e) + "); the war room goes on.";
            if (said != _wentOn || Environment.TickCount64 - _wentOnAt >= 60_000)
            {
                _wentOn = said;
                _wentOnAt = Environment.TickCount64;
                Say(said);
            }
            stop.WaitHandle.WaitOne(1000);
        }

        // ---------- nothing is asked before the campaign's memory is read (Dec 25) ----------

        /// <summary>How often a memory that cannot be read is looked at again (ms).</summary>
        internal static int ReadAgainMs = 5000;
        private long _readAgainAt;
        private string _unread;

        /// <summary>
        /// The campaign's memory taken up before its wake (or poke) is asked. False when a file of it is there and cannot be read: until Dec 25 it counted as empty, and the next save wrote
        /// that over the notes and the handover. Now nothing is asked, nothing is written, the log says so once for each wake, and it is looked at again until it can be read; the newest
        /// wake is answered then.
        /// </summary>
        private bool MemoryUp(string what, Action takeUp)
        {
            try { takeUp(); }
            catch (Exception e) when (Disk.Refused(e))
            {
                _readAgainAt = Environment.TickCount64 + ReadAgainMs;
                if (_unread != what)
                    Say(what + ": it could not be taken up yet, since a file of the campaign's memory cannot be read (" + e.Message.TrimEnd('.') + "). THE AGENT IS NOT ASKED, and nothing is written over what is there; it is looked at again every "
                        + Math.Max(1, ReadAgainMs / 1000) + " s.");
                _unread = what;
                return false;
            }
            if (_unread != null) Say("The campaign's memory can be read now.");
            _unread = null;
            return true;
        }

        /// <summary>A wake waits for a memory that could not be read a moment ago: a short rest, with nothing else begun meanwhile (what is up may be another game's, or an earlier load's).</summary>
        private bool WaitsForMemory(CancellationToken stop)
        {
            if (Environment.TickCount64 >= _readAgainAt) return false;
            SaveAgain();
            stop.WaitHandle.WaitOne(250);
            return true;
        }

        // ---------- no call is paid for whose answer could not be handed over (Dec 23) ----------

        private readonly object _askGate = new object();
        private int _lostInRow;
        private bool _notAsking;
        /// <summary>No call before this (UTC: the laptop's own hour may change).</summary>
        private DateTime _askAgainAt = DateTime.MinValue;
        /// <summary>Answers lost in a row before the pauses begin, and the longest pause (minutes); the first is a minute, and each further loss doubles it. Ten since Dec 25: an hour is about 22 in-game days.</summary>
        internal const int LostBeforePause = 3, LongestPause = 10;
        /// <summary>The last answer that was lost, its place and its text: in a pause they are tried again every PlaceLookMs, as a test under another name.</summary>
        private string _lostFile, _lostText;
        internal static int PlaceLookMs = 5000;
        private long _placeLookAt;
        /// <summary>In this pause: that test was refused too, so it shows the trouble, and its end. And: a pause it ended was followed by another loss, so it is not gone by any more.</summary>
        private bool _pausing, _placeRefused, _endedByTest, _testMisled;

        /// <summary>
        /// May a call be made whose answer goes to the game? Not while nothing can be written into the orders folder (looked at again every five seconds: the wake or review waits,
        /// and the newest is answered once it can), nor in the pause after answers lost in a row although the folder could be written; that pause ends before its time once the last lost
        /// answer's own file, refused until then, could be put in its place (Dec 25: it ran on, an hour at most, with the trouble long over). Said in the log as it stops and as it goes on.
        /// </summary>
        internal bool MayAsk()
        {
            lock (_askGate)
            {
                if (DateTime.UtcNow < _askAgainAt && !TroubleOver()) return false;
                _pausing = false;
                string why = Disk.CannotWriteIn(Path.Combine(_c.ChannelDir, "orders"));
                if (why == null)
                {
                    if (_notAsking) Say("ASKING AGAIN: answers can be handed to the game again, as far as a test shows.");
                    _notAsking = false;
                    return true;
                }
                if (!_notAsking) Say("NOT ASKING: nothing can be written into the orders folder (" + why.TrimEnd('.') + "), so no answer would reach the game. The agent is not asked, and nothing is paid for, until it can be written.");
                _notAsking = true;
                _askAgainAt = DateTime.UtcNow.AddSeconds(5);
                return false;
            }
        }

        /// <summary>In the pause (under _askGate): has what stood in the way of the last lost answer gone? Only when a test of its own file was refused before and is let through now.</summary>
        private bool TroubleOver()
        {
            if (!_pausing || _testMisled || _lostFile == null || Environment.TickCount64 < _placeLookAt) return false;
            _placeLookAt = Environment.TickCount64 + PlaceLookMs;
            if (Disk.CannotPut(_lostFile, _lostText) != null) { _placeRefused = true; return false; }
            if (!_placeRefused) return false;
            _askAgainAt = DateTime.MinValue;
            _endedByTest = true;
            return true;
        }

        /// <summary>An answer was handed over, or could not be: after LostBeforePause lost in a row the next call waits, twice as long after each further one.</summary>
        private void NoteHanded(bool handed)
        {
            lock (_askGate)
            {
                _noted++;
                if (handed) { _lostInRow = 0; _lostFile = _lostText = null; _endedByTest = _testMisled = false; return; }
                if (_endedByTest) _testMisled = true;
                _endedByTest = false;
                if (++_lostInRow < LostBeforePause) return;
                int minutes = Math.Min(LongestPause, 1 << Math.Min(6, _lostInRow - LostBeforePause));
                _askAgainAt = DateTime.UtcNow.AddMinutes(minutes);
                _notAsking = _pausing = true;
                _placeRefused = _lostFile != null && Disk.CannotPut(_lostFile, _lostText) != null;
                _placeLookAt = Environment.TickCount64 + PlaceLookMs;
                Say("NOT ASKING: " + _lostInRow + " answers in a row were paid for and could not be handed to the game. The agent is asked again in " + minutes + (minutes == 1 ? " minute" : " minutes")
                    + (_placeRefused && !_testMisled ? ", or as soon as a test shows that the last one's file could be put in its place." : "."));
            }
        }

        private DateTime _savedAgain = DateTime.MinValue;

        /// <summary>In a quiet moment: the memory and the conversation's state, when their last save was refused, written again (every five seconds at most).</summary>
        private void SaveAgain()
        {
            bool memory = _mem?.Unsaved == true, talk = _talk?.Unsaved == true;
            if ((!memory && !talk && _notWritten.Count == 0) || (DateTime.Now - _savedAgain).TotalMilliseconds < Disk.SaveAgainMs) return;
            _savedAgain = DateTime.Now;
            if (memory) _mem.Save();
            if (talk) _talk.Save();
            // those of a campaign let go meanwhile (Dec 25)
            foreach ((Memory mem, Talk talk) x in _notWritten.ToList())
            {
                if (x.mem.Unsaved) x.mem.Save();
                if (x.talk?.Unsaved == true) x.talk.Save();
                if (!x.mem.Unsaved && x.talk?.Unsaved != true) _notWritten.Remove(x);
            }
            if (_mem?.Unsaved != true && _talk?.Unsaved != true && _notWritten.Count == 0) Say("What could not be written before is written now.");
        }

        /// <summary>Answers one poke now (the loop, "once" and the replays). write: the orders and the memory are kept; details: poke.json's, when they were read already.</summary>
        public CallResult Answer(int number, string when, string pokeText, bool write = true, string effort = null, string tag = null, int? thinkingCap = null, PokeMeta details = null)
        {
            DateTime noticed = DateTime.Now;
            PokeMeta meta = details ?? ReadMeta(number);
            if (meta != null && !double.IsNaN(meta.Hours)) _pokeHours = meta.Hours;
            EnsureMemory(meta);
            if (meta != null) { _mem.Run = meta.Run; _mem.Arm = meta.Arm; }
            string why = Section(pokeText, "WHY YOU ARE ASKED NOW");
            bool urgent = _c.Urgent.Any(u => why.IndexOf(u, StringComparison.OrdinalIgnoreCase) >= 0);
            effort ??= urgent ? _c.UrgentEffort : _c.Effort;
            // a news wake in theatre mode (0.14): the news instructions, the question book instead of the look-up files, no tool writing
            bool news = meta != null && meta.Theatre;
            RouteTool routes = Routes(meta, number, "answer", write, news ? BookFor(meta, number) : null);
            if (routes != null && news) routes.NoCheck = true;
            bool read = !news && _c.Lookups;
            string system = SystemFile(routes != null && !routes.BookOnly, news, routes?.BookPath != null, read);
            bool conversation = _c.Conversation;
            string sessionId = null;
            bool resume = false;
            if (conversation)
            {
                if (string.IsNullOrEmpty(_mem.SessionId)) { _mem.SessionId = Guid.NewGuid().ToString(); _mem.SessionStarted = false; _mem.SessionTokens = 0; }
                sessionId = _mem.SessionId;
                resume = _mem.SessionStarted;
            }
            string prompt = Message(pokeText, meta, conversation, !resume, out int gapLines, out int storyWords, write ? Join(TakeCouncilNote(), TakeNewsNote()) : null);
            string folder = Path.Combine(_logDir, "calls", DateTime.Now.ToString("yyyyMMdd"), DateTime.Now.ToString("HHmmss") + "-poke-" + number + (tag != null ? "-" + tag : ""));
            Directory.CreateDirectory(folder);
            Disk.Record(Path.Combine(folder, "prompt.txt"), prompt);

            int cap = thinkingCap ?? (urgent ? _c.UrgentThinkingCap : _c.ThinkingCap);
            Say("Poke #" + number + " (" + when + ")" + (urgent ? ", urgent" : "") + ": asking " + _c.Model + " at effort " + effort + ", thinking up to " + cap + " tokens"
                + (conversation ? (resume ? ", in its conversation (" + _mem.SessionTokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens so far)" : ", in a new conversation") : "") + "...");
            // the first look since a load reads the realm whole, often with no story yet: it gets the council's time (0.11.3: the kingdom's first answer was stopped at 122 s of 120)
            int timeout = why.IndexOf("First look", StringComparison.OrdinalIgnoreCase) >= 0 ? Math.Max(_c.TimeoutSeconds, _c.CouncilTimeoutSeconds) : _c.TimeoutSeconds;
            CallResult r = Guarded("wake", () => Claude.Run(_claude, system, prompt, _c.Model, effort, _c.ChannelDir, read, timeout, cap, sessionId, resume, tools: routes));
            if (r.HandshakeLate) Say("Poke #" + number + ": Claude Code took over 30 s to answer the tools' handshake; the message went anyway.");
            bool stallRetry = false;
            if (!r.Ok && (r.Stalled || r.Runaway))
            {
                // a call that goes quiet is asked once more; the time lost is counted
                Disk.Record(Path.Combine(folder, "raw-stalled.jsonl"), r.Raw ?? "");
                Say("Poke #" + number + ": the call " + (r.Runaway ? "ran away" : "stalled") + " after " + r.Seconds.ToString("0", CultureInfo.InvariantCulture) + " s; asking again.");
                double lost = r.Seconds;
                stallRetry = true;
                if (conversation && !resume) sessionId = _mem.SessionId = Guid.NewGuid().ToString();   // the first call of a conversation is begun again under a new id
                r = Guarded("wake", () => Claude.Run(_claude, system, prompt, _c.Model, effort, _c.ChannelDir, read, timeout, cap, sessionId, resume, tools: routes));
                r.Seconds += lost;
            }
            if (conversation && r.Ok)
            {
                _mem.SessionStarted = true;
                _mem.SessionTokens = r.InTokens + r.CacheRead + r.CacheWrite + r.OutTokens;
            }
            Disk.Record(Path.Combine(folder, "raw.jsonl"), r.Raw ?? "");
            JsonObject answer = null;
            string problem = r.Ok ? Extract(r.Text, number, out answer) : r.Error;
            bool retried = false;
            if (answer == null && r.Ok)
            {
                // one retry, outside any conversation: show it its own answer and the problem, at the lowest effort
                retried = true;
                string fix = "Your answer to poke #" + number + " could not be read: " + problem + ".\nHere it is:\n" + r.Text
                             + "\n\nReply again with ONLY the JSON object, nothing before or after it.";
                CallResult r2 = Guarded("wake", () => Claude.Run(_claude, system, fix, _c.Model, "low", _c.ChannelDir, false, _c.TimeoutSeconds, 1000, tools: routes));
                Disk.Record(Path.Combine(folder, "raw-retry.jsonl"), r2.Raw ?? "");
                problem = r2.Ok ? Extract(r2.Text, number, out answer) : r2.Error;
                r.Seconds += r2.Seconds;
                r.OutTokens += r2.OutTokens;
                r.Thinking += r2.Thinking;
            }
            // a fast answer that ran out of time: the news is too big for one, so a council takes it up (0.15: both of the study's replays that hit the limit were lords caught up in one siege)
            if (answer == null && write && !_c.Conversation && (problem ?? "").Contains("took over"))
                lock (_councilGate) _councilDue ??= "your fast answer to poke #" + number + " ran out of time, so this news needs a council";
            int orders = answer?["orders"] is JsonArray arr ? arr.Count : 0;
            // tools are written at a council of war only (0.14, decision 3): a news wake's are not kept, and it and the next council are told
            List<string> toolsDropped = news && answer?["tools"] is JsonArray wrote && wrote.Count > 0 ? ToolNamesOf(wrote) : null;
            if (toolsDropped != null)
            {
                answer.Remove("tools");
                if (write) lock (_councilGate)
                {
                    _newsNote = "Your answer to poke #" + number + " wrote " + (toolsDropped.Count == 1 ? "a tool" : toolsDropped.Count + " tools") + " (" + string.Join(", ", toolsDropped)
                                + "): tools are written at a council of war only, so " + (toolsDropped.Count == 1 ? "it was" : "they were") + " not kept. Write it at your next council.";
                    _toolsWanted = "YOUR NEWS ANSWERS WANTED NEW TOOLS: poke #" + number + " wrote " + string.Join(", ", toolsDropped) + ", which were not kept, since tools are written at a council. Write them now if they are still needed.";
                }
            }
            string changed = "";
            if (answer != null && write && !Give(number, answer, "poke #" + number, null, folder, ref problem, out _)) answer = null;
            if (answer != null && write)
            {
                changed = Remember(answer, number, when, meta);
                AfterAnswer(pokeText, answer);
            }
            KeepThinking(folder, r);
            long context = r.InTokens + r.CacheRead + r.CacheWrite;
            if (write)
            {
                if (conversation && _mem.SessionTokens > _c.ConversationLimit)
                {
                    Say("Memory: the conversation reached " + _mem.SessionTokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens; the next poke starts a new one from the notes.");
                    _mem.SessionId = null;
                    _mem.SessionStarted = false;
                }
                _mem.Save();
            }
            if (answer != null) Disk.Record(Path.Combine(folder, "answer.json"), answer.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            double seconds = (DateTime.Now - noticed).TotalSeconds;
            Log(new
            {
                kind = "answer", at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), poke = number, when, urgent, model = _c.Model, effort, thinking_cap = cap,
                ok = answer != null, problem, retried, stall_retry = stallRetry,
                seconds = Math.Round(seconds, 2), call_seconds = Math.Round(r.Seconds, 2), api_ms = r.ApiMs, ttft_ms = r.TtftMs, turns = r.Turns,
                tokens_in = r.InTokens, tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite, cache_write_1h = r.CacheWrite1h, cost_usd_list = r.Cost,
                answer_began_ms = Math.Round(r.FirstTextMs), memory = _c.MemoryMode, context_tokens = context, story_words = storyWords, gap_lines = gapLines,
                notes_chars = _mem.Notes.Length, notes_changed = changed, session = sessionId, campaign = _mem.Campaign,
                orders, denied = r.Denied, folder, written = write && answer != null, ways_asked = routes?.Asked ?? 0, way_tool = routes != null,
                run = RunTag(meta, out string aArm), arm = aArm, realm = meta?.Realm, system_hash = _systemHash, library_hash = LibraryHash(), thinking_chars = r.ThinkingText.Length,
                tools = Count(answer, "tools"), diplomacy = Count(answer, "diplomacy"), letters = Count(answer, "letters"),
                news_mode = meta?.NewsMode, recipe = meta?.Recipe, message_chars = prompt.Length, read_tool = read, book_asked = routes?.AskedBook ?? 0,
                tools_offered = routes?.Tools.Count() ?? 0, tools_dropped = toolsDropped
            });
            if (answer != null)
                Say("Poke #" + number + ": " + orders + " order" + (orders == 1 ? "" : "s") + " in " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s ("
                    + r.OutTokens.ToString("N0", CultureInfo.InvariantCulture) + " tokens written, " + r.Thinking.ToString("N0", CultureInfo.InvariantCulture) + " of them thinking; "
                    + r.Turns + " step" + (r.Turns == 1 ? "" : "s") + ")" + (retried ? " after one retry" : "") + "."
                    + (routes != null && routes.Asked > 0 ? " Asked the way " + routes.Asked + (routes.Asked == 1 ? " time." : " times.") : "")
                    + (routes != null && routes.AskedBook > 0 ? " Asked its book " + routes.AskedBook + (routes.AskedBook == 1 ? " time." : " times.") : "")
                    + (toolsDropped != null ? " Its tools were not kept (councils write tools)." : "")
                    + (changed.Length > 0 ? " Notes: " + changed + "." : ""));
            else Say("Poke #" + number + ": NO ANSWER (" + problem + ") after " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s.");
            _lastCallEnded = DateTime.Now;
            return r;
        }

        /// <summary>The message: the memory (the story so far, the notes, the chronicle not in the story yet), then the poke.
        /// before: a line for this message only, such as what became of the last council's orders.</summary>
        internal string Message(string pokeText, PokeMeta meta, bool conversation, bool newConversation, out int gapLines, out int storyWords, string before = null)
        {
            gapLines = storyWords = 0;
            Memory mem = _mem ?? throw new InvalidOperationException("no campaign's memory is up");   // a council asks from its own thread
            mem.View(out string story, out double storyHours, out string storyDate, out string notes, out _);
            var sb = new StringBuilder();
            if (conversation)
            {
                if (newConversation)
                {
                    sb.AppendLine("YOUR NOTES (from before this conversation; change them with \"plan\", \"enemies\" and \"lessons\" in your answers)");
                    sb.AppendLine(notes);
                    sb.AppendLine();
                    sb.AppendLine("This conversation is your memory from now on: every poke comes into it.");
                    sb.AppendLine();
                }
            }
            else if (ReplayMemory != null)
            {
                // a replay of a recorded call (0.14): the memory that call read, cut to the news when it is replayed as a news wake
                sb.Append(meta != null && meta.Focused ? FocusMemory(ReplayMemory, meta.Names, meta.Realms) : ReplayMemory.Replace("\r", ""));
            }
            else
            {
                storyWords = Words(story);
                sb.AppendLine("THE STORY SO FAR" + (story.Length > 0 ? " (as of " + storyDate + ", written by your chronicler from your chronicle)" : ""));
                sb.AppendLine(story.Length > 0 ? story.Trim()
                    : "(Not written yet: your chronicler writes it in a quiet moment. Until then, your notes, the chronicle lines below and the report's recent history are your memory.)");
                sb.AppendLine();
                // a news wake in theatre mode (0.14): the plan and the lessons whole, the notes on the enemies in this news only, and the chronicle's
                // lines about it; the rest is a question away (list notes, chronicle)
                bool focused = meta != null && meta.Focused;
                int hidden = 0;
                sb.AppendLine("YOUR NOTES (only you change them, with \"plan\", \"enemies\" and \"lessons\" in your answer)");
                sb.AppendLine(focused ? FocusNotes(notes, meta.Names.Concat(meta.Realms).ToList(), out hidden) : notes);
                if (hidden > 0) sb.AppendLine("(Your notes on " + hidden + " other " + (hidden == 1 ? "enemy" : "enemies") + ", not in this news, are kept as they are: list notes shows them all.)");
                sb.AppendLine();
                List<ChronicleLine> gap = Gap(storyHours, meta);
                gapLines = gap.Count;
                int elsewhere = 0;
                if (focused)
                {
                    List<ChronicleLine> here = gap.Where(l => meta.Names.Any(n => n.Length >= 4 && (l.Text.IndexOf("[" + n + "]", StringComparison.OrdinalIgnoreCase) >= 0 || Mentions(l.Text, n)))).ToList();
                    elsewhere = gap.Count - here.Count;
                    gap = here;
                }
                if (gap.Count > 0 || elsewhere > 0)
                {
                    sb.AppendLine("YOUR CHRONICLE SINCE THE STORY, BEFORE THE REPORT'S RECENT HISTORY (" + gap.Count + " lines" + (focused ? " about this news" : "") + ", oldest first)");
                    int skip = Math.Max(0, gap.Count - MaxGapLines);
                    if (skip > 0) sb.AppendLine("- (" + skip + " earlier lines are in " + (focused ? "your chronicle: ask chronicle" : "chronicle.txt") + ")");
                    foreach (ChronicleLine l in gap.Skip(skip)) sb.AppendLine("- " + l.Date + " · " + l.Text);
                    if (elsewhere > 0) sb.AppendLine("- (" + elsewhere + " more lines from elsewhere in your realm: ask chronicle about a lord, holding or realm)");
                    sb.AppendLine();
                }
            }
            if (!string.IsNullOrEmpty(before)) sb.AppendLine(before.TrimEnd()).AppendLine();
            sb.AppendLine(_lastAnswered >= 0 ? "Your last answer was to poke #" + _lastAnswered + "." : "You have not answered any poke yet in this run.");
            sb.AppendLine();
            sb.Append(pokeText);
            return sb.ToString();
        }

        /// <summary>The chronicle lines the story does not cover yet, less the ones the report's RECENT HISTORY already shows.</summary>
        internal List<ChronicleLine> Gap(double storyHours, PokeMeta meta)
        {
            if (meta == null || double.IsNaN(meta.Hours)) return new List<ChronicleLine>();
            List<ChronicleLine> all = Memory.ReadChronicle(_c.ChannelDir).Where(l => l.Hours <= meta.Hours + 1).ToList();
            // the lines the report's RECENT HISTORY shows, by the bridge's own rule (Common.RecentHistory, 0.13.16)
            var recent = new HashSet<ChronicleLine>(BannerlordAgents.Common.RecentHistory.Pick(all.Select(l => l.Hours).ToList(), all.Select(l => l.Kind).ToList(), meta.Hours).Select(i => all[i]));
            return all.Where(l => (double.IsNaN(storyHours) || l.Hours > storyHours + 1e-6) && !recent.Contains(l)).ToList();
        }

        /// <summary>The answer into the notes (mem: of the campaign it was asked in, when that may not be the one up any more); a snapshot when they changed. Returns what changed, in a few words.</summary>
        private string Remember(JsonObject answer, int number, string when, PokeMeta meta, Memory mem = null)
        {
            mem ??= _mem;
            string changed;
            if (_c.Files)
            {
                // a files agent's pages (war room 0.20): each kept with when and why, the old one into its history; the receipts told on its shelf
                List<string> notes = mem.ApplyPages(answer, meta?.Hours ?? _pokeHours, meta?.Date ?? when);
                _lastWriteNotes = notes;
                changed = string.Join(", ", notes);
            }
            else changed = mem.Apply(answer);
            mem.LastPoke = number;
            if (meta != null && !double.IsNaN(meta.Hours)) mem.LastHours = meta.Hours;
            mem.Save();
            if (changed.Length > 0) mem.Snapshot(mem.LastHours, meta?.Date ?? when, number, "answer");
            return changed;
        }

        // ---------- memory: which campaign, and a reload ----------

        /// <summary>
        /// The memory of the poke's campaign; and on a new load of the game from an earlier date than the memory reaches,
        /// the memory goes back to that date (the bridge cuts its chronicle back the same way).
        /// </summary>
        internal void EnsureMemory(PokeMeta meta)
        {
            // poke.json may already hold the next poke; its campaign is still this one
            string campaign = meta?.Campaign ?? LatestCampaign() ?? _mem?.Campaign ?? "unknown";
            if (_mem == null || _mem.Campaign != campaign)
            {
                TakeUp(campaign, meta?.Hours ?? double.NaN);
                Say("Memory of campaign " + campaign + ": " + _mem.Dir + (_mem.Story.Length > 0 ? "; the story so far reaches " + _mem.StoryDate : "") + ".");
            }
            if (meta == null || string.IsNullOrEmpty(meta.LoadId) || meta.LoadId == _mem.LoadId) return;
            if (meta.Before != null)
            {
                // since 0.9.1 the bridge says which sessions this save's world lived through: the memory is as it was in that history
                string back = _mem.Restore(meta.Before, meta.LoadedAt);
                Say("Memory: a save was loaded (" + meta.LoadedAtDate + (meta.HistoryFound == "marked" ? ", its history from its note" : meta.HistoryFound == "new" ? ", a new game" : ", with no history note") + "), so the realm's memory is as it was " + (back.Length > 0 ? "at " + back : "at its beginning") + ".");
            }
            else if (!double.IsNaN(meta.LoadedAt) && !double.IsNaN(_mem.LastHours) && meta.LoadedAt < _mem.LastHours - 0.5)
            {
                string back = _mem.CutBack(meta.LoadedAt);
                Say("Memory: an earlier save was loaded (" + meta.LoadedAtDate + "), so the realm's memory went back to " + (back.Length > 0 ? back : "its beginning") + ".");
            }
            _mem.LoadId = meta.LoadId;
            _mem.Save();
        }

        private string LatestCampaign()
        {
            try { return JsonNode.Parse(ReadShared(Path.Combine(_c.ChannelDir, "poke.json")) ?? "") is JsonObject o ? (string)o["campaign"] : null; }
            catch (Exception e) when (e is JsonException || e is InvalidOperationException || e is FormatException) { return null; }
        }

        /// <summary>For the self-test: what poke.json says about a poke.</summary>
        internal PokeMeta ReadMetaForTest(int number) => ReadMeta(number);

        private PokeMeta ReadMeta(int number)
        {
            string text = ReadShared(Path.Combine(_c.ChannelDir, "poke.json"));
            if (string.IsNullOrWhiteSpace(text)) return null;
            try
            {
                if (JsonNode.Parse(text) is not JsonObject o) return null;
                var m = new PokeMeta
                {
                    Number = (int?)o["number"] ?? -1, Hours = Num(o["hours"]), Date = (string)o["date"] ?? "", Campaign = (string)o["campaign"], Realm = (string)o["realm"],
                    RealmName = (string)o["realm_name"], LoadId = (string)o["load_id"], LoadedAt = Num(o["loaded_at"]), LoadedAtDate = (string)o["loaded_at_date"] ?? "",
                    Run = (string)o["run"], Arm = (string)o["arm"], Pid = (int?)o["pid"] ?? 0
                };
                if (o["news"] is JsonObject nw)
                {
                    m.NewsMode = (string)nw["mode"] ?? "full";
                    m.Recipe = (string)nw["recipe"];
                    m.Book = (string)nw["book"];
                    if (nw["names"] is JsonArray na) m.Names = na.Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                    if (nw["realms"] is JsonArray ra) m.Realms = ra.Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
                }
                if (o["since_last"] is JsonArray sl) m.SinceLast = sl.Select(x => x is JsonValue xv && xv.TryGetValue(out string s) ? s : null).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
                if (o["history"] is JsonObject h && h["before"] is JsonArray steps)
                {
                    m.HistoryFound = (string)h["found"] ?? "";
                    m.Before = new List<KeyValuePair<string, double>>();
                    foreach (JsonNode st in steps) m.Before.Add(new KeyValuePair<string, double>((string)st?["load"], Num(st?["until"])));
                }
                return number < 0 || m.Number == number ? m : null;   // -1: whatever poke.json holds (the council)
            }
            catch (Exception e) when (e is JsonException || e is InvalidOperationException || e is FormatException) { return null; }
        }

        // ---------- the chronicler ----------

        /// <summary>
        /// In a quiet moment, once enough new chronicle lines have come (story_every), or the oldest of them is a day and a
        /// half older than the newest poke: the story so far is rewritten on its own thread, beside the answers. A failed
        /// attempt waits five minutes.
        /// </summary>
        private void StoryIfDue(CancellationToken stop)
        {
            if (_c.Conversation || _mem == null || (_story != null && !_story.IsCompleted) || OtherCampaign() != null) return;
            if ((DateTime.Now - _storyFailedAt).TotalMinutes < 5 || (DateTime.Now - _lastCallEnded).TotalSeconds < 2) return;
            if ((DateTime.Now - _storyLooked).TotalSeconds < 5) return;   // the chronicle is read every few seconds at most
            _storyLooked = DateTime.Now;
            List<ChronicleLine> fresh = DueStory(_pokeHours);
            if (fresh == null) return;
            _storyStop = CancellationTokenSource.CreateLinkedTokenSource(stop);
            CancellationToken token = _storyStop.Token;
            Memory m = _mem;
            _story = Task.Run(() =>
            {
                try { WriteStory(m, fresh, token); }
                catch (Exception e)
                {
                    if (token.IsCancellationRequested) return;   // let go with its campaign
                    _storyFailedAt = DateTime.Now;
                    Say("Memory: the story so far was not rewritten (" + Fault(e) + "); it is tried again in five minutes.");
                }
            });
        }

        /// <summary>The chronicle lines for a new story so far, when one is due (nowHours: the newest poke's hour); else null.</summary>
        public List<ChronicleLine> DueStory(double nowHours)
        {
            if (_c.Conversation || _mem == null) return null;
            _mem.View(out _, out double storyHours, out _, out _, out _);
            List<ChronicleLine> fresh = Memory.ReadChronicle(_c.ChannelDir).Where(l => double.IsNaN(storyHours) || l.Hours > storyHours + 1e-6).ToList();
            if (fresh.Count == 0) return null;
            bool due = fresh.Count >= _c.StoryEvery || (!double.IsNaN(nowHours) && nowHours - fresh[0].Hours >= 36);
            return due ? fresh.Take(400).ToList() : null;
        }

        /// <summary>The chronicler's call: the story so far, the notes for context and the new lines, to one new story so far.</summary>
        public bool WriteStory(Memory m, List<ChronicleLine> fresh, CancellationToken cancel = default, string tag = null)
        {
            DateTime began = DateTime.Now;
            m.View(out string story, out _, out string storyDate, out string notes, out int generation);
            List<string> given = m.Lessons();
            bool merge = given.Count > _c.MaxLessons;
            var sb = new StringBuilder();
            sb.AppendLine("THE STORY SO FAR" + (story.Length > 0 ? " (as of " + storyDate + ")" : ""));
            sb.AppendLine(story.Length > 0 ? story.Trim() : "(none yet: this is the first)");
            sb.AppendLine();
            sb.AppendLine("THE RULER'S NOTES (for context only: do not rewrite them)");
            sb.AppendLine(notes);
            sb.AppendLine();
            sb.AppendLine("NEW IN THE CHRONICLE SINCE THEN (" + fresh.Count + " lines, oldest first)");
            foreach (ChronicleLine l in fresh) sb.AppendLine("- " + l.Date + " · " + l.Text);
            sb.AppendLine();
            sb.AppendLine("Write the new story so far, at most " + _c.StoryWords + " words."
                          + (merge ? " The ruler's lessons have grown to " + given.Count + ": also give \"lessons\", the ones still worth keeping, merged and shortened, at most " + _c.MaxLessons + "." : ""));
            sb.AppendLine("Reply with ONLY one JSON object: {\"story\": \"...\"" + (merge ? ", \"lessons\": [\"...\"]" : "") + "}");
            string model = string.IsNullOrWhiteSpace(_c.StoryModel) ? _c.Model : _c.StoryModel;
            string folder = Path.Combine(_logDir, "calls", DateTime.Now.ToString("yyyyMMdd"), DateTime.Now.ToString("HHmmss") + "-story" + (tag != null ? "-" + tag : ""));
            Directory.CreateDirectory(folder);
            Disk.Record(Path.Combine(folder, "prompt.txt"), sb.ToString());
            Say("Memory: the chronicler is rewriting the story so far (" + fresh.Count + " new lines)...");
            CallResult r = Guarded("chronicle", () => Claude.Run(_claude, ChroniclerFile(), sb.ToString(), model, _c.StoryEffort, _c.ChannelDir, false, Math.Max(_c.TimeoutSeconds, 240), _c.StoryThinkingCap, cancel: cancel));
            Disk.Record(Path.Combine(folder, "raw.jsonl"), r.Raw ?? "");
            string newStory = null;
            List<string> lessons = null;
            string problem = r.Ok ? null : r.Error;
            if (r.Ok)
            {
                foreach (string candidate in Objects(r.Text).Reverse())
                {
                    try
                    {
                        if (ReadWhole(candidate) is JsonObject o && o["story"] is JsonValue sv && sv.TryGetValue(out string s) && s.Trim().Length > 0)
                        {
                            newStory = s.Trim();
                            if (o["lessons"] is JsonArray la) lessons = la.Select(x => x?.ToString() ?? "").Where(x => x.Trim().Length > 0).ToList();
                            break;
                        }
                    }
                    catch (JsonException) { }
                }
                if (newStory == null) problem = "no story in its answer";
                else if (Words(newStory) > _c.StoryWords * 2) { problem = "the story ran to " + Words(newStory) + " words"; newStory = null; }
            }
            bool kept = false;
            if (newStory != null)
            {
                ChronicleLine last = fresh[fresh.Count - 1];
                kept = m.SetStory(newStory, last.Hours, last.Date, generation);
                if (kept)
                {
                    if (merge && lessons != null && lessons.Count > 0) m.ReplaceLessons(given, lessons);
                    m.Save();
                    m.Snapshot(double.IsNaN(m.LastHours) ? last.Hours : Math.Max(m.LastHours, last.Hours), last.Date, m.LastPoke, "story");
                    Disk.Record(Path.Combine(folder, "story.md"), newStory);
                }
                else problem = "the memory was cut back while it wrote, so this story was thrown away";
            }
            double seconds = (DateTime.Now - began).TotalSeconds;
            Log(new
            {
                kind = "story", at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), model, effort = _c.StoryEffort, thinking_cap = _c.StoryThinkingCap,
                ok = kept, problem, lines = fresh.Count, words = newStory != null ? Words(newStory) : 0, lessons_merged = merge && lessons != null ? lessons.Count : (int?)null,
                seconds = Math.Round(seconds, 2), tokens_in = r.InTokens, tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite, cache_write_1h = r.CacheWrite1h,
                cost_usd_list = r.Cost, campaign = m.Campaign, folder
            });
            if (kept)
                Say("Memory: the story so far was rewritten in " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s (" + Words(newStory) + " words, up to " + fresh[fresh.Count - 1].Date
                    + (merge && lessons != null ? "; lessons merged from " + given.Count + " to " + lessons.Count : "") + ").");
            else if (!cancel.IsCancellationRequested)
            {
                _storyFailedAt = DateTime.Now;
                Say("Memory: the story so far was not rewritten (" + problem + "); it is tried again in five minutes.");
            }
            return kept;
        }

        // ---------- the council of war ----------

        /// <summary>
        /// After each fast answer: a poke whose reasons hold one of council_after's words calls a council; and while a council
        /// sits, the lords this answer ordered are noted, so the council's older view does not undo a newer order.
        /// </summary>
        internal void AfterAnswer(string pokeText, JsonObject answer)
        {
            lock (_councilGate)
            {
                if (_councilSitting && answer?["orders"] is JsonArray list)
                    foreach (string lord in OrderedLords(list)) _orderedMeanwhile.Add(lord);
                if (answer?["orders"] is JsonArray given)
                {
                    List<string> lords = OrderedLords(given).ToList();
                    if (lords.Count > 0) _recentOrders.Add(new KeyValuePair<DateTime, List<string>>(DateTime.Now, lords));
                }
                _recentOrders.RemoveAll(x => (DateTime.Now - x.Key).TotalSeconds > RecentOrderSeconds);
                if (!_c.Council || _c.Conversation) return;
                string reasons = WithoutReports(Section(pokeText, "WHY YOU ARE ASKED NOW") + "\n" + Section(pokeText, "WHAT CHANGED SINCE YOUR LAST ANSWER"));
                foreach (string w in _c.CouncilAfter)
                {
                    int i = reasons.IndexOf(w, StringComparison.OrdinalIgnoreCase);
                    if (i < 0) continue;
                    string line = reasons.Substring(reasons.LastIndexOf('\n', i) + 1);
                    int end = line.IndexOf('\n');
                    _councilDue = (end > 0 ? line.Substring(0, end) : line).Trim().TrimStart('-', ' ');
                    if (w.StartsWith("First look", StringComparison.OrdinalIgnoreCase)) _councilFirstLook = true;
                    break;
                }
                // many lords caught up in one big event (0.15): the decision is the whole front's, not one wake's
                if (_councilDue == null)
                {
                    int stuck = reasons.Split('\n').Count(l => l.IndexOf(StuckWords, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (stuck >= StuckForCouncil) _councilDue = stuck + " of your lords have not moved for hours, in the same news";
                }
            }
        }

        private const string StuckWords = "has not moved for";
        private const int StuckForCouncil = 3;

        /// <summary>
        /// The game's newest hour between pokes (0.15): clock.txt, written every reported hour. Its hour and date, as a new poke's would be, are what a council's time is
        /// reckoned from, so that fewer pokes do not make councils late.
        /// </summary>
        internal void ReadClock()
        {
            string file = Path.Combine(_c.ChannelDir, "clock.txt");
            try
            {
                if (!File.Exists(file)) return;
                DateTime written = File.GetLastWriteTimeUtc(file);
                if (written == _clockSeen) return;
                _clockSeen = written;
                string[] lines = File.ReadAllText(file).Split('\n');
                if (lines.Length > 0 && double.TryParse(lines[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double hours))
                {
                    _pokeHours = hours;
                    _clockDate = lines.Length > 1 ? lines[1].Trim() : null;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>The lords an answer's orders name: each order's lord, and the lords it calls (gather, add).</summary>
        internal static IEnumerable<string> OrderedLords(JsonArray orders)
        {
            foreach (JsonNode n in orders)
            {
                if (n is not JsonObject o) continue;
                if (o["lord"] is JsonValue lv && lv.TryGetValue(out string lord) && lord.Trim().Length > 0) yield return lord.Trim();
                if (o["lords"] is JsonArray ls)
                    foreach (JsonNode l in ls)
                        if (l is JsonValue v && v.TryGetValue(out string s) && s.Trim().Length > 0) yield return s.Trim();
            }
        }

        /// <summary>
        /// Why a council of war should sit now, or null: after the first look (at once), after a big event, or when its time
        /// has come (council_every_hours after the last, or the hour the last council asked for); never within council_gap_hours
        /// of the last one, except for the first look, and not while one sits. nowHours: the newest poke's in-game hour.
        /// </summary>
        internal string CouncilDue(double nowHours)
        {
            if (!_c.Council || _c.Conversation || double.IsNaN(nowHours)) return null;
            lock (_councilGate)
            {
                if (_councilSitting) return null;
                bool gapOk = double.IsNaN(_lastCouncilHours) || nowHours - _lastCouncilHours >= _c.CouncilGapHours - 1e-6;
                if (_councilDue != null && (_councilFirstLook || gapOk)) return _councilDue;
                if (!gapOk) return null;
                if (double.IsNaN(_lastCouncilHours)) return "no council has sat yet in this run of the war room";
                if (!double.IsNaN(_nextCouncilHours) && nowHours >= _nextCouncilHours - 1e-6)
                    return Math.Round(nowHours - _lastCouncilHours) + " hours have passed since the last council";
                return null;
            }
        }

        /// <summary>
        /// The game has just said the player's own battle began (0.15.1, spare.txt): true once for each time it says so. A word older than two minutes, from before this
        /// war room started or while it was busy, is let go: most of the stillness is gone by then.
        /// </summary>
        internal bool SpareOffered()
        {
            if (!_c.CouncilAtBattle) return false;
            string file = Path.Combine(_c.ChannelDir, "spare.txt");
            try
            {
                if (!File.Exists(file)) return false;
                DateTime written = File.GetLastWriteTimeUtc(file);
                if (written == _spareSeen) return false;
                _spareSeen = written;
                return (DateTime.UtcNow - written).TotalSeconds <= SpareFreshSeconds;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>
        /// Why an extra council should sit at this hour, or null: not while a council sits, and not when the last council of either kind read this same in-game hour's
        /// report, which also keeps a reload after a crash from paying for the same battle twice. The regular councils' times and gap do not come into it.
        /// </summary>
        internal string SpareDue(double nowHours)
        {
            if (!_c.Council || _c.Conversation || !_c.CouncilAtBattle || double.IsNaN(nowHours)) return null;
            lock (_councilGate)
            {
                if (_councilSitting || SameHour(nowHours, _lastCouncilHours) || SameHour(nowHours, _lastSpareHours)) return null;
                return SpareWhy;
            }
        }

        private static bool SameHour(double now, double last) => !double.IsNaN(last) && Math.Abs(now - last) < 1 - 1e-6;

        private void CouncilIfDue(CancellationToken stop)
        {
            bool offered = SpareOffered();   // seen once, even when no extra council comes of it
            if (_mem == null || (_council != null && !_council.IsCompleted) || OtherCampaign() != null) return;
            if ((DateTime.Now - _councilFailedAt).TotalMinutes < 5) return;
            ReadClock();
            string why = CouncilDue(_pokeHours);
            // a regular council due sits as itself; only otherwise is this one extra
            bool extra = why == null && offered && (why = SpareDue(_pokeHours)) != null;
            if (why == null || !Fresh(out _) || !MayAsk()) return;
            _councilStop = CancellationTokenSource.CreateLinkedTokenSource(stop);
            CancellationToken token = _councilStop.Token;
            lock (_councilGate) BeginSitting();
            _council = Task.Run(() =>
            {
                try { SitCouncil(why, token, extra ? "extra" : null, true, extra); }
                catch (Exception e)
                {
                    if (extra) { Say("Extra council: it could not sit (" + Fault(e) + ")."); return; }   // it holds up no regular council
                    if (token.IsCancellationRequested) return;   // let go with its campaign
                    _councilFailedAt = DateTime.Now;
                    Say("Council of war: it could not sit (" + Fault(e) + "); tried again in five minutes.");
                }
                finally { lock (_councilGate) _councilSitting = false; }
            });
        }

        /// <summary>"WarRoom council": a council sits now, by hand (the game must be running: its briefing fresh).</summary>
        public int CouncilNow(string why)
        {
            PokeMeta meta = ReadMeta(-1);
            if (meta == null) { Say("No poke.json in " + _c.ChannelDir + " yet: load the campaign first."); return 1; }
            if (!Fresh(out string stale)) { Say("Council of war: not now: " + stale + "."); return 1; }
            _lastAnswered = Math.Max(_lastAnswered, LastAnsweredOnDisk());
            EnsureMemory(meta);
            return SitCouncil(why) ? 0 : 1;
        }

        /// <summary>The game is running: its latest poke was written within the last ten minutes (0.12.0: the briefing is written only when asked for).</summary>
        private bool Fresh(out string why)
        {
            string poke = Path.Combine(_c.ChannelDir, "poke.json"), clock = Path.Combine(_c.ChannelDir, "clock.txt");
            why = !File.Exists(poke) ? "no poke from the game yet (poke.json)" : null;
            if (why != null) return false;
            // the game's clock counts too (0.15): with the wake rule a quiet realm goes longer between pokes
            DateTime latest = File.GetLastWriteTime(poke);
            if (File.Exists(clock) && File.GetLastWriteTime(clock) > latest) latest = File.GetLastWriteTime(clock);
            // the player's battle beginning says so too (0.15.1): the clock may have stood still for long in the menu before it
            string spare = Path.Combine(_c.ChannelDir, "spare.txt");
            if (File.Exists(spare) && File.GetLastWriteTime(spare) > latest) latest = File.GetLastWriteTime(spare);
            double age = (DateTime.Now - latest).TotalMinutes;
            if (age > 10) { why = "the latest poke is " + Math.Round(age) + " minutes old: the game is closed or long paused"; return false; }
            return true;
        }

        /// <summary>The name the bridge looks for in the orders folder (its Channel.BriefingRequest), and how long a council waits for the briefing.</summary>
        internal const string BriefingRequest = "council-request";
        internal static TimeSpan BriefingWait = TimeSpan.FromSeconds(20);

        /// <summary>
        /// Asks the bridge for the council's briefing and situation report from its newest hour (0.12.0: it wrote both every in-game
        /// hour for every agent, a large part of what made it fall behind the game), and waits for council.txt to be written. True
        /// when it came; false after BriefingWait, when the last one written is used, if any.
        /// </summary>
        internal bool RequestBriefing(out string note)
        {
            note = null;
            string orders = Path.Combine(_c.ChannelDir, "orders"), briefing = Path.Combine(_c.ChannelDir, "council.txt");
            Directory.CreateDirectory(orders);
            DateTime asked = DateTime.UtcNow;
            string name = BriefingRequest + "-" + asked.ToString("HHmmssfff", CultureInfo.InvariantCulture) + ".json";
            string tmp = Path.Combine(_c.ChannelDir, name + ".part");
            File.WriteAllText(tmp, "{\"asked\":\"" + asked.ToString("o", CultureInfo.InvariantCulture) + "\"}");
            asked = File.GetLastWriteTimeUtc(tmp);   // by the clock files are stamped with, up to 16 ms behind: a briefing written just after could look older than its asking (Dec 25)
            Disk.Move(tmp, Path.Combine(orders, name));
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (wait.Elapsed < BriefingWait)
            {
                if (File.Exists(briefing) && File.GetLastWriteTimeUtc(briefing) >= asked) return true;
                Thread.Sleep(100);
            }
            note = "the game did not write a fresh briefing within " + (int)BriefingWait.TotalSeconds + " s";
            try { File.Delete(Path.Combine(orders, name)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return false;
        }

        /// <summary>
        /// Asks for the council's briefing; false when it cannot sit. A regular council that gets none in time reads the last one written, if any. An extra one does not sit
        /// (0.15.1): it is there to read the newest hour, and the last one written could be days old.
        /// </summary>
        internal bool BriefingFor(bool extra)
        {
            if (RequestBriefing(out string late)) return true;
            if (extra) { Say("Extra council: " + late + ", so it does not sit."); return false; }
            if (!File.Exists(Path.Combine(_c.ChannelDir, "council.txt"))) { Say("Council of war: " + late + ", and there is none from before, so it waits."); return false; }
            Say("Council of war: " + late + "; the last one written is used.");
            return true;
        }

        /// <summary>
        /// A council sits now (also "WarRoom council"): the reason given; true when its answer was read and written. extra: it sits beside the regular councils and leaves their times
        /// alone (0.15.1, SpareSat), and if it fails it holds none of them up.
        /// </summary>
        public bool SitCouncil(string why, CancellationToken cancel = default, string tag = null, bool write = true, bool extra = false)
        {
            DateTime began = DateTime.Now;
            PokeMeta meta = ReadMeta(-1);
            Memory mem = _mem;   // its campaign's to the end, whatever the answers beside it take up meanwhile
            if (meta == null || mem == null) { Say("Council of war: no poke yet in this run, so it waits."); return false; }
            int number = meta.Number;
            // between pokes (0.15): the hour and the date are the game's clock's, not the last poke's
            if (!double.IsNaN(_pokeHours) && _pokeHours > meta.Hours && _clockDate != null)
            {
                meta.Hours = _pokeHours;
                meta.Date = _clockDate;
            }
            // the briefing from the game's newest hour, written for this council (0.12.0)
            if (!BriefingFor(extra)) return false;
            string briefing = ReadShared(Path.Combine(_c.ChannelDir, "council.txt")) ?? "";
            string situation = ReadShared(Path.Combine(_c.ChannelDir, "report.txt")) ?? "";
            string council = CouncilText(why, meta, number, briefing, situation);
            string prompt = Message(council, meta, false, true, out int gapLines, out int storyWords, write ? TakeToolsWanted() : null);
            if (_mem != mem) { Say("Council of war: not held. Another campaign has been loaded since it was called."); return false; }
            string folder = Path.Combine(_logDir, "calls", DateTime.Now.ToString("yyyyMMdd"), DateTime.Now.ToString("HHmmss") + "-council-" + number + (tag != null ? "-" + tag : ""));
            Directory.CreateDirectory(folder);
            Disk.Record(Path.Combine(folder, "prompt.txt"), prompt);
            Say((extra ? "Extra council" : "Council of war") + " (after poke #" + number + ", " + meta.Date + "): " + why + ". Asking " + _c.Model + " at effort " + _c.CouncilEffort + ", thinking up to " + _c.CouncilThinkingCap + " tokens...");
            RouteTool routes = Routes(meta, number, "council", write);
            CallResult r = Guarded("review", () => Claude.Run(_claude, SystemFile(routes != null), prompt, _c.Model, _c.CouncilEffort, _c.ChannelDir, _c.Lookups, _c.CouncilTimeoutSeconds, _c.CouncilThinkingCap, cancel: cancel, tools: routes));
            Disk.Record(Path.Combine(folder, "raw.jsonl"), r.Raw ?? "");
            JsonObject answer = null;
            string problem = r.Ok ? Extract(r.Text, number, out answer) : r.Error;
            var dropped = new List<string>();
            int orders = 0;
            double? councilIn = null;
            string changed = "";
            // Dec 25: the campaign it sat for is no longer the game's, and what it decided is not for another
            if (answer != null && write && _mem != mem) { answer = null; problem = "another campaign was loaded while it sat, so nothing of it is given to that game"; }
            if (answer != null)
            {
                lock (_councilGate)
                {
                    // a fast answer that ordered a lord while the council sat saw a newer world: its order stands
                    answer["orders"] = DropOrdered(answer["orders"] as JsonArray ?? new JsonArray(), _orderedMeanwhile, out dropped);
                }
                orders = ((JsonArray)answer["orders"]).Count;
                if (answer["council_in"] is JsonValue ci && ci.TryGetValue(out double h)) councilIn = Math.Max(4, Math.Min(72, h));
                answer["kind"] = "council";
                if (write && !Give(number, answer, "your council of war", "council", folder, ref problem, out _)) answer = null;
            }
            if (answer != null)
            {
                // it has sat from here on, whatever becomes of its records: until Dec 23 an error among them had it sit again in five minutes, and its orders given twice
                if (extra) SpareSat(meta.Hours, councilIn);
                else CouncilSat(meta.Hours, councilIn);
                if (write) changed = Remember(answer, number, meta.Date, meta, mem);
                Disk.Record(Path.Combine(folder, "answer.json"), answer.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            KeepThinking(folder, r);
            double seconds = (DateTime.Now - began).TotalSeconds;
            if (answer != null)
            {
                if (dropped.Count > 0 && write)
                    lock (_councilGate)
                        _councilNote = "YOUR COUNCIL OF WAR (" + meta.Date + ") gave " + (orders + dropped.Count) + " orders; " + dropped.Count + " of them did not go out, because a faster answer of yours ordered those lords while it sat: "
                                       + string.Join("; ", dropped) + ".";
            }
            else if (!extra && _mem == mem) _councilFailedAt = DateTime.Now;
            Log(new
            {
                kind = "council", extra, at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), poke = number, when = meta.Date, why, model = _c.Model, effort = _c.CouncilEffort,
                thinking_cap = _c.CouncilThinkingCap, ok = answer != null, problem, seconds = Math.Round(seconds, 2), call_seconds = Math.Round(r.Seconds, 2), api_ms = r.ApiMs, ttft_ms = r.TtftMs, turns = r.Turns,
                tokens_in = r.InTokens, tokens_out = r.OutTokens, thinking = r.Thinking, cache_read = r.CacheRead, cache_write = r.CacheWrite, cache_write_1h = r.CacheWrite1h, cost_usd_list = r.Cost,
                context_tokens = r.InTokens + r.CacheRead + r.CacheWrite, story_words = storyWords, gap_lines = gapLines, briefing_chars = briefing.Length, situation_chars = situation.Length,
                orders, dropped, council_in = councilIn, notes_changed = changed, campaign = mem.Campaign, denied = r.Denied, folder, written = write && answer != null, ways_asked = routes?.Asked ?? 0, way_tool = routes != null,
                run = meta.Run, arm = meta.Arm, realm = meta.Realm, system_hash = _systemHash, library_hash = LibraryHash(), thinking_chars = r.ThinkingText.Length,
                tools = Count(answer, "tools"), diplomacy = Count(answer, "diplomacy"), letters = Count(answer, "letters")
            });
            if (answer != null)
                Say("Council of war: " + orders + " order" + (orders == 1 ? "" : "s") + " in " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s ("
                    + r.Thinking.ToString("N0", CultureInfo.InvariantCulture) + " tokens of thinking)" + (dropped.Count > 0 ? "; " + dropped.Count + " left out, the lords ordered meanwhile" : "")
                    + (changed.Length > 0 ? ". Notes: " + changed : "") + ". Next council by " + Program.When(_nextCouncilHours) + " at the latest.");
            else if (!cancel.IsCancellationRequested) Say("Council of war: NO ANSWER (" + problem + ") after " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s" + (_mem == mem ? "; tried again in five minutes." : "."));
            return answer != null;
        }

        /// <summary>The council's part of the message: why it sits, then the bridge's whole-realm briefing, then the hourly situation report.</summary>
        internal static string CouncilText(string why, PokeMeta meta, int number, string briefing, string situation)
        {
            var sb = new StringBuilder();
            sb.AppendLine("COUNCIL OF WAR, " + meta.Date);
            sb.AppendLine("Why it sits now: " + why.TrimEnd('.') + ".");
            sb.AppendLine("This is not a poke: it is your council of war (see \"The council of war\" in your instructions). Answer with one JSON object that says \"poke\": " + number + ".");
            sb.AppendLine();
            sb.AppendLine(briefing.Trim());
            sb.AppendLine();
            sb.Append(situation.Trim());
            sb.AppendLine();
            return sb.ToString();
        }

        /// <summary>The council's orders, less those for lords a faster answer ordered meanwhile (and those lords taken out of gather's and add's lists).</summary>
        internal static JsonArray DropOrdered(JsonArray orders, ISet<string> ordered, out List<string> dropped)
        {
            dropped = new List<string>();
            var kept = new JsonArray();
            foreach (JsonNode n in orders)
            {
                if (n is not JsonObject o) continue;
                string lord = o["lord"] is JsonValue lv && lv.TryGetValue(out string s) ? s.Trim() : "";
                if (ordered.Contains(lord)) { dropped.Add(lord + " " + (MapView.S(o["do"]) ?? "?")); continue; }
                if (o["lords"] is JsonArray ls)
                {
                    var keep = new JsonArray();
                    foreach (JsonNode l in ls)
                    {
                        string id = l is JsonValue v && v.TryGetValue(out string x) ? x.Trim() : "";
                        if (ordered.Contains(id)) dropped.Add(id + " (called by " + lord + ")");
                        else keep.Add(id);
                    }
                    if (keep.Count == 0 && ls.Count > 0) { dropped.Add(lord + " " + (MapView.S(o["do"]) ?? "?") + ", every lord it called was ordered meanwhile"); continue; }
                    o["lords"] = keep;
                }
                kept.Add(o.DeepClone());
            }
            return kept;
        }

        /// <summary>A council sat at this in-game hour: the next one is due council_in hours later (its own choice, 4 to 72), else council_every_hours.</summary>
        internal void CouncilSat(double hours, double? councilIn)
        {
            lock (_councilGate)
            {
                _lastCouncilHours = hours;
                _nextCouncilHours = hours + (councilIn ?? _c.CouncilEveryHours);
                _councilDue = null;
                _councilFirstLook = false;
            }
        }

        /// <summary>An extra council sat at this in-game hour (0.15.1): the regular councils keep their times and their gap; its council_in can only bring the next one sooner.</summary>
        internal void SpareSat(double hours, double? councilIn)
        {
            lock (_councilGate)
            {
                _lastSpareHours = hours;
                if (councilIn != null && hours + councilIn.Value < _nextCouncilHours) _nextCouncilHours = hours + councilIn.Value;
            }
        }

        internal double NextCouncilHours { get { lock (_councilGate) return _nextCouncilHours; } }
        /// <summary>For the self-test: the newest in-game hour the war room knows.</summary>
        internal double CouncilHoursNow => _pokeHours;

        /// <summary>For the self-test: a council sitting (fast answers' lords are then noted), and the note for the next fast message.</summary>
        internal void CouncilSitting(bool sitting) { lock (_councilGate) { if (sitting) BeginSitting(); else _councilSitting = false; } }

        /// <summary>A council sits (under _councilGate): the lords ordered meanwhile start as those the fast answers ordered in the last minute.</summary>
        private void BeginSitting()
        {
            _councilSitting = true;
            _orderedMeanwhile.Clear();
            foreach (KeyValuePair<DateTime, List<string>> r in _recentOrders)
                if ((DateTime.Now - r.Key).TotalSeconds <= RecentOrderSeconds)
                    foreach (string lord in r.Value) _orderedMeanwhile.Add(lord);
        }
        internal HashSet<string> OrderedMeanwhile { get { lock (_councilGate) return new HashSet<string>(_orderedMeanwhile, StringComparer.OrdinalIgnoreCase); } }

        private string TakeCouncilNote()
        {
            lock (_councilGate)
            {
                string note = _councilNote;
                _councilNote = null;
                return note;
            }
        }

        /// <summary>The agent's notes as they stand, for the book questions (list notes; a look-up of an enemy it has a note on).</summary>
        private string NotesNow()
        {
            Memory mem = _mem;
            if (mem == null) return "";
            mem.View(out _, out _, out _, out string notes, out _);
            return notes;
        }

        private string TakeNewsNote() { lock (_councilGate) { string n = _newsNote; _newsNote = null; return n; } }
        private string TakeToolsWanted() { lock (_councilGate) { string n = _toolsWanted; _toolsWanted = null; return n; } }

        private static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b : string.IsNullOrEmpty(b) ? a : a.TrimEnd() + "\n\n" + b;

        /// <summary>The names of the tools an answer wrote.</summary>
        private static List<string> ToolNamesOf(JsonArray tools)
            => tools.Select(t => t is JsonObject o ? MapView.S(o["name"]) : null).Select(n => string.IsNullOrWhiteSpace(n) ? "(unnamed)" : n.Trim()).ToList();

        /// <summary>A name in a text, as a whole word, whatever its case.</summary>
        internal static bool Mentions(string text, string name)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(name)) return false;
            int i = text.IndexOf(name, StringComparison.OrdinalIgnoreCase);
            while (i >= 0)
            {
                bool before = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
                int end = i + name.Length;
                bool after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
                if (before && after) return true;
                i = text.IndexOf(name, i + 1, StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        /// <summary>
        /// The notes for a news wake (0.14): the plan and the lessons whole, and the notes on the enemies (lords or realms) the news names or
        /// its theatre holds; hidden: how many were left out.
        /// </summary>
        internal static string FocusNotes(string notes, List<string> names, out int hidden)
        {
            hidden = 0;
            Dictionary<string, string> s = Memory.Sections(notes ?? "");
            List<KeyValuePair<string, string>> enemies = RouteTool.EnemyNotes(notes);
            var keep = enemies.Where(e => names.Any(n => n.Length >= 3 && (string.Equals(e.Key, n, StringComparison.OrdinalIgnoreCase) || Mentions(e.Key, n) || Mentions(n, e.Key)))).ToList();
            hidden = enemies.Count - keep.Count;
            var sb = new StringBuilder();
            sb.Append("## Plan\n").Append(s.TryGetValue("Plan", out string plan) && plan.Length > 0 ? plan : "(not set yet)").Append("\n\n## Enemies (in this news)\n");
            if (keep.Count == 0) sb.Append(enemies.Count == 0 ? "(none noted yet)\n" : "(none of your notes is on an enemy in this news)\n");
            foreach (KeyValuePair<string, string> e in keep) sb.Append("- ").Append(e.Key).Append(": ").Append(e.Value).Append('\n');
            sb.Append("\n## Lessons\n").Append(s.TryGetValue("Lessons", out string lessons) && lessons.Length > 0 ? lessons : "(none yet)");
            return sb.ToString().TrimEnd();
        }

        /// <summary>A replay's memory: the original call's message up to its poke, read in place of this room's own (0.14, replay --calls).</summary>
        internal string ReplayMemory;

        /// <summary>
        /// A recorded call's memory cut to a news wake's (0.14): its notes cut to the enemies of the news, and its chronicle lines since the story
        /// to those about it, as a news wake in theatre mode has them.
        /// </summary>
        internal static string FocusMemory(string memory, List<string> names, List<string> realms)
        {
            string text = memory.Replace("\r", "");
            const string NotesHead = "YOUR NOTES (", GapHead = "YOUR CHRONICLE SINCE THE STORY";
            int n = text.IndexOf(NotesHead, StringComparison.Ordinal);
            if (n >= 0)
            {
                int body = text.IndexOf('\n', n) + 1;
                int end = text.IndexOf("\n\n" + GapHead, body, StringComparison.Ordinal);
                if (end < 0) end = text.TrimEnd().Length;
                string cut = FocusNotes(text.Substring(body, end - body), names.Concat(realms ?? new List<string>()).ToList(), out int hidden);
                text = text.Substring(0, body) + cut + (hidden > 0 ? "\n(Your notes on " + hidden + " other " + (hidden == 1 ? "enemy" : "enemies") + ", not in this news, are kept as they are: list notes shows them all.)" : "")
                       + text.Substring(end);
            }
            int g = text.IndexOf(GapHead, StringComparison.Ordinal);
            if (g >= 0)
            {
                int body = text.IndexOf('\n', g) + 1;
                int end = text.IndexOf("\n\n", body, StringComparison.Ordinal);
                if (end < 0) end = text.Length;
                List<string> lines = text.Substring(body, end - body).Split('\n').ToList();
                List<string> here = lines.Where(l => !l.StartsWith("- ", StringComparison.Ordinal) || names.Any(nm => nm.Length >= 4 && (l.IndexOf("[" + nm + "]", StringComparison.OrdinalIgnoreCase) >= 0 || Mentions(l, nm)))).ToList();
                int elsewhere = lines.Count - here.Count;
                if (elsewhere > 0) here.Add("- (" + elsewhere + " more lines from elsewhere in your realm: ask chronicle about a lord, holding or realm)");
                text = text.Substring(0, body) + string.Join("\n", here) + text.Substring(end);
            }
            return text;
        }

        /// <summary>A poke's question book in the channel (0.14), or null when there is none.</summary>
        private string BookFor(PokeMeta meta, int number)
        {
            string path = Path.Combine(_c.ChannelDir, meta?.Book ?? Path.Combine("book", "poke-" + number + ".json"));
            return File.Exists(path) ? path : null;
        }

        // ---------- reading the channel ----------

        /// <summary>The newest poke: its number from pokes.log, its text from poke.txt (when poke.txt already holds it).</summary>
        private int NewestPoke(out string text, out string when)
        {
            text = when = null;
            int fromLog = LastLogNumber(Path.Combine(_c.ChannelDir, "pokes.log"));
            if (fromLog <= _lastAnswered) return fromLog;
            string poke = ReadShared(Path.Combine(_c.ChannelDir, "poke.txt"));
            if (poke == null) return -1;
            Match m = PokeHead.Match(poke);
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out int n) || n < fromLog) return -1;   // poke.txt is written before its line; wait for it
            text = poke;
            when = m.Groups[2].Value.Trim();
            return n;
        }

        private static int LastLogNumber(string path)
        {
            string all = ReadShared(path);
            if (string.IsNullOrEmpty(all)) return -1;
            int best = -1;
            foreach (string line in all.Split('\n'))
            {
                string l = line.Trim();
                if (!l.StartsWith("#")) continue;
                int sp = l.IndexOf(' ');
                if (sp > 1 && int.TryParse(l.Substring(1, sp - 1), out int n) && n > best) best = n;
            }
            return best;
        }

        /// <summary>The newest poke already answered in the channel (orders\ and orders\done\), so a restart does not answer it twice.</summary>
        private int LastAnsweredOnDisk()
        {
            int best = -1;
            foreach (string dir in new[] { Path.Combine(_c.ChannelDir, "orders"), Path.Combine(_c.ChannelDir, "orders", "done") })
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string f in Directory.GetFiles(dir, "poke-*.json"))
                {
                    string n = Path.GetFileNameWithoutExtension(f).Substring(5);
                    int dash = n.IndexOf('-');
                    if (dash > 0) n = n.Substring(0, dash);
                    if (int.TryParse(n, out int v) && v > best) best = v;
                }
            }
            // a poke left from before this run is answered only if it is fresh (the game is running and waiting); an old one
            // answers a game that has moved on, so the war room starts with the next one
            int logged = LastLogNumber(Path.Combine(_c.ChannelDir, "pokes.log"));
            string poke = Path.Combine(_c.ChannelDir, "poke.txt");
            bool fresh = File.Exists(poke) && (DateTime.Now - File.GetLastWriteTime(poke)).TotalSeconds < 120;
            // Dec 7 (KNOWN-FAULTS 55): nor is one the game wrote before it closed (doctrine run day 78: a war room started by hand during the restart opened on wake #21550,
            // posted 8 s before the restart's save)
            if (fresh && PokeSessionGone(ReadMeta(-1), File.GetLastWriteTime(poke)))
            {
                Say("The last wake on disk was written by a game that has closed since: the war room starts with the next one.");
                fresh = false;
            }
            return fresh ? best : Math.Max(best, logged);
        }

        /// <summary>For the self-test: the last wake taken as answered at the war room's start.</summary>
        internal int LastAnsweredOnDiskForTest() => LastAnsweredOnDisk();

        /// <summary>
        /// Has the game that wrote this poke closed since (Dec 7, KNOWN-FAULTS 55)? Its process is gone, or that number now belongs to a process started after the poke. False when
        /// the poke names no process (an older bridge) or it cannot be told.
        /// </summary>
        internal static bool PokeSessionGone(PokeMeta meta, DateTime written)
        {
            if (meta == null || meta.Pid <= 0) return false;
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById(meta.Pid);
                return p.HasExited || p.StartTime > written;
            }
            catch (ArgumentException) { return true; }
            catch (InvalidOperationException) { return true; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        public static string ReadShared(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                return sr.ReadToEnd();
            }
            catch (Exception e) when (Disk.Refused(e)) { return null; }
        }

        /// <summary>
        /// A section of a report, from its heading to the blank line that ends it. The bridge's reports end their lines in \r\n (0.14.1: this
        /// looked for \n\n, never found one, and read every section to the end of the report; so in run 20261029-1903-A all of Dol Guldur's
        /// 375 answers and 280 of the orcs' 394 counted as urgent, on any word anywhere in the report, and old chronicle lines called councils).
        /// </summary>
        internal static string Section(string text, string head)
        {
            int i = text.IndexOf(head, StringComparison.Ordinal);
            if (i < 0) return "";
            string rest = text.Substring(i).Replace("\r", "");
            int end = rest.IndexOf("\n\n", StringComparison.Ordinal);
            return end < 0 ? rest : rest.Substring(0, end);
        }

        // ---------- the system prompts ----------

        /// <summary>
        /// The system prompt: the agent's instructions and the order library, rewritten only when either changes (so it
        /// stays cached). The memory section says how this memory works (written or conversation); without reading, the
        /// look-ups section goes.
        /// </summary>
        internal string SystemFile(bool routes = false, bool news = false, bool book = false, bool? read = null)
        {
            lock (_systemGate) return SystemFileLocked(routes, news, book, read ?? _c.Lookups);   // the council's thread asks for it too
        }

        /// <summary>
        /// The "ask the way" tool for one call (RouteTool), or null when it cannot be offered: switched off, no map copied yet, or
        /// no view file for the realm. Without it, its section of the instructions goes too.
        /// </summary>
        internal RouteTool Routes(PokeMeta meta, int number, string call, bool live, string book = null)
        {
            if (meta == null) return null;
            // a news wake's questions on its book need no map (0.14): offered alone when the way-finding cannot be
            RouteTool BookOnly() => book == null ? null : new RouteTool(RouteTool.DefaultRoot(), live ? _logDir : Path.Combine(_logDir, "replays"), meta.Campaign, meta.Realm, number, call)
            {
                BookOnly = true, BookPath = book, ChronicleDir = _c.ChannelDir, Notes = NotesNow, PageRequest = live ? PageNow : null
            };
            if (!_c.RouteTool) return BookOnly();
            string root = RouteTool.DefaultRoot();
            // a live call's tool can ask the bridge for a try of a tool being written (0.13, check_tool); a replay's cannot
            var tool = new RouteTool(root, live ? _logDir : Path.Combine(_logDir, "replays"), meta.Campaign, meta.Realm, number, call) { ChannelDir = live ? _c.ChannelDir : null };
            if (!tool.Ready(out string why))
            {
                if (_routesWhy != why) { Say("The \"ask the way\" tool is not offered: " + why + "."); _routesWhy = why; }
                return BookOnly();
            }
            tool.BookPath = book;
            tool.ChronicleDir = _c.ChannelDir;
            tool.Notes = NotesNow;
            if (live) tool.PageRequest = PageNow;   // war room 0.26.0: an enemy's whole page asked of the game
            tool.EdgeFile = EdgeFile();
            tool.LagHours = UsualLag;
            tool.MapsOn = _c.MapTool;   // 0.25.0: "show me the map" (docs/MAPS.md)
            if (_routesWhy != "ready") { Say("The \"ask the way\" tool is offered in every answer and council."); _routesWhy = "ready"; }
            if ((DateTime.Now - _rulesWritten).TotalMinutes >= 10)
            {
                RouteTool.WriteRules(root, _c.ChannelDir);
                _rulesWritten = DateTime.Now;
            }
            if (live) AtlasIfMissing(tool.MapDir);
            return tool;
        }

        private string _routesWhy;
        private DateTime _rulesWritten = DateTime.MinValue;
        private Thread _atlas;

        /// <summary>
        /// The crossing atlas, worked out in the background when the map has none and the dashboard is not at it, so the tool can
        /// say what closing a crossing would cost. Until then it says that is not worked out yet.
        /// </summary>
        private void AtlasIfMissing(string mapDir)
        {
            if (mapDir == null || File.Exists(BannerlordAgents.Routes.Atlas.PathIn(mapDir)) || (_atlas != null && _atlas.IsAlive)) return;
            _atlas = new Thread(() =>
            {
                try
                {
                    Say("Working out the crossing atlas for the walking map (once per map, in the background)...");
                    bool ok = BannerlordAgents.Routes.Atlas.BuildIfMissing(BannerlordAgents.Routes.WalkMap.Load(mapDir), null, out string said);
                    Say(ok ? "Crossing atlas ready: " + said + "." : "Crossing atlas: " + said + ".");
                }
                catch (Exception e) { Say("The crossing atlas failed: " + e.Message); }
            }) { IsBackground = true, Name = "atlas", Priority = ThreadPriority.Lowest };
            _atlas.Start();
        }

        private readonly Dictionary<string, string> _systemFiles = new Dictionary<string, string>();

        /// <summary>
        /// One of the system prompts, each kept in its own file by its fingerprint (so each stays cached: a news wake's and a council's
        /// differ since 0.14). routes: the way-finding questions are offered; news: a news wake in theatre mode, whose instructions take the
        /// sections of warroom-news.md in place of the same ones (tool writing at a council only, the questions in place of the look-up files);
        /// book: its questions on the book are offered; read: the Read tool (the look-up files).
        /// </summary>
        private string SystemFileLocked(bool routes, bool news, bool book, bool read)
        {
            string template = File.Exists(_c.SystemTemplate) ? File.ReadAllText(_c.SystemTemplate) : "You command a realm in Mount & Blade II: Bannerlord. Answer each poke with one JSON object of orders.";
            // a continuous agent (0.18): each section of warroom-continuous.md takes the place of the same section (wakes, watches, reviews, the handover, the questions on the book)
            if (_c.Continuous) template = ContinuousInstructions(template);
            else if (news) template = NewsInstructions(template);
            // a files agent (war room 0.20): its files' instructions over those, and its order library is its Orders file
            if (_c.Files) template = FilesInstructions(template);
            // never promise a tool the call does not have ("check a tool" is served beside "ask the way", 0.13)
            if (!routes)
            {
                template = ReplaceSection(template, "## Asking the way", null);
                template = ReplaceSection(template, "## Checking a tool", null);
            }
            if (_c.Conversation && !_c.Continuous) template = ReplaceSection(template, "## Your memory", ConversationMemory);
            // 0.25.0 (docs/MAPS.md): the maps this call has, and how to read them; nothing about a map it has not
            string mapsSection = MapsSection(routes);
            if (mapsSection != null) template = template.TrimEnd() + "\n\n" + mapsSection.TrimEnd() + "\n";
            // nobody plays in person (the C runs, war room 0.20.2): no human player to study, fear or leave alone
            if (!_c.HumanPlayer) template = NoHumanPlayer(template);
            // war room 0.27.1: the ground of his field battles is the map's only in a game with the generated battlefields
            else if (!_c.MapBattlefields) template = NoMapBattlefields(template);
            // a news wake's "## Look-ups" are its questions on the book; anyone else's, the Read tool's files
            if (news || _c.Continuous ? !book : !read) template = ReplaceSection(template, "## Look-ups", null);
            // never promise a tool the call does not have: the model would type tool calls as text instead
            if (!read && !routes && !book) template = template.TrimEnd() + "\n\nYou have no tools in this call: answer from the message alone.\n";
            string tools = _c.Files ? FilesOrdersPointer : ReadShared(Path.Combine(_c.ChannelDir, "tools.txt")) ?? "(the order library appears once the game has loaded a campaign)";
            string text = template.TrimEnd() + "\n\n" + tools.Trim() + "\n";
            string hash = Hash(text);
            _systemHash = hash;
            if (_systemFiles.TryGetValue(hash, out string known) && File.Exists(known)) return _systemFile = known;
            _systemFile = Path.Combine(_logDir, "system-" + hash + ".md");
            Disk.Write(_systemFile, text);
            _systemFiles[hash] = _systemFile;
            Say("System prompt " + hash + (news ? " (news wakes)" : "") + ": " + text.Length.ToString("N0", CultureInfo.InvariantCulture) + " characters.");
            return _systemFile;
        }

        /// <summary>
        /// The instructions for a news wake (0.14): each "## " section of warroom-news.md in the agent's folder takes the place of the same section
        /// of the instructions ("(removed)": the section goes; a section they lack is added at the end). Without that file, the tool-writing
        /// manual and the tool check go, since a news wake writes no tools.
        /// </summary>
        internal string NewsInstructions(string template)
        {
            string file = File.Exists(_c.NewsTemplate) ? File.ReadAllText(_c.NewsTemplate) : null;
            if (file == null)
            {
                template = ReplaceSection(template, "## Writing your own tools", "## Writing your own tools\n\nYou write and change tools of your own only at a council of war; in a poke, order the tools you have.");
                return ReplaceSection(template, "## Checking a tool", null);
            }
            foreach (KeyValuePair<string, string> s in NewsSections(file))
                template = ReplaceSection(template, s.Key, s.Value.Trim() == "(removed)" ? null : s.Key + "\n\n" + s.Value.Trim());
            return template;
        }

        /// <summary>
        /// A continuous agent's instructions (0.18): each "## " section of warroom-continuous.md in the agent's folder takes the place of the same section of the instructions
        /// ("(removed)": the section goes). "## Old => New" puts a section named New in Old's place. A section the instructions lack goes right after the one placed before it
        /// in that file (at the end when none was). Without that file the instructions stay as they are, and the war room says so.
        /// </summary>
        internal string ContinuousInstructions(string template)
        {
            if (!File.Exists(_c.ContinuousTemplate))
            {
                if (!_continuousMissingSaid) { Say("No warroom-continuous.md in " + _c.AgentDir + ": the instructions say nothing of wakes, watches, reviews or the handover (scripts\\setup-agent.ps1 installs it)."); _continuousMissingSaid = true; }
                return template;
            }
            return Overlay(template.Replace("\r", ""), File.ReadAllText(_c.ContinuousTemplate));
        }

        /// <summary>Sections of one instructions file put over another's, as ContinuousInstructions says.</summary>
        internal static string Overlay(string template, string overlay)
        {
            string after = null;
            foreach (KeyValuePair<string, string> s in NewsSections(overlay))
            {
                string head = s.Key, shown = s.Key;
                int arrow = head.IndexOf("=>", StringComparison.Ordinal);
                if (arrow > 0) { shown = "## " + head.Substring(arrow + 2).Trim(); head = head.Substring(0, arrow).Trim(); }
                string body = s.Value.Trim();
                string with = body == "(removed)" ? null : shown + "\n\n" + body;
                if (HasSection(template, head)) template = ReplaceSection(template, head + "\n", with);
                else if (with != null)
                {
                    int a = after == null ? -1 : SectionAt(template, after);
                    int b = a < 0 ? -1 : template.IndexOf("\n## ", a + 3, StringComparison.Ordinal);
                    template = b < 0 ? template.TrimEnd() + "\n\n" + with + "\n" : template.Substring(0, b + 1) + with + "\n\n" + template.Substring(b + 1);
                }
                if (with != null) after = shown;
            }
            return template;
        }

        private static bool HasSection(string text, string heading) => SectionAt(text, heading) >= 0;

        /// <summary>Where a "## heading" line is, as a whole line (-1: none).</summary>
        private static int SectionAt(string text, string heading)
        {
            int i = text.StartsWith(heading + "\n", StringComparison.Ordinal) ? 0 : text.IndexOf("\n" + heading + "\n", StringComparison.Ordinal);
            return i <= 0 ? i : i + 1;
        }

        private bool _continuousMissingSaid;

        /// <summary>The "## " sections of the news instructions, in order, heading to body (anything before the first heading is the file's own note).</summary>
        internal static List<KeyValuePair<string, string>> NewsSections(string text)
        {
            var list = new List<KeyValuePair<string, string>>();
            string head = null;
            var body = new StringBuilder();
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                if (raw.StartsWith("## ", StringComparison.Ordinal))
                {
                    if (head != null) list.Add(new KeyValuePair<string, string>(head, body.ToString()));
                    head = raw.TrimEnd();
                    body.Clear();
                    continue;
                }
                if (head != null) body.Append(raw).Append('\n');
            }
            if (head != null) list.Add(new KeyValuePair<string, string>(head, body.ToString()));
            return list;
        }

        private string ChroniclerFile()
        {
            string text = File.Exists(_c.ChroniclerTemplate) ? File.ReadAllText(_c.ChroniclerTemplate) : DefaultChronicler;
            string hash = Hash(text);
            if (hash == _chroniclerHash && _chroniclerFile != null && File.Exists(_chroniclerFile)) return _chroniclerFile;
            _chroniclerHash = hash;
            _chroniclerFile = Path.Combine(_logDir, "chronicler-" + hash + ".md");
            Disk.Write(_chroniclerFile, text);
            return _chroniclerFile;
        }

        /// <summary>A "## heading" section replaced by other text (null: removed), up to the next heading.</summary>
        private static string ReplaceSection(string text, string heading, string with)
        {
            int a = text.IndexOf(heading, StringComparison.Ordinal);
            if (a < 0) return with == null ? text : text.TrimEnd() + "\n\n" + with.TrimEnd() + "\n";
            int b = text.IndexOf("\n## ", a + 3, StringComparison.Ordinal);
            return text.Substring(0, a) + (with != null ? with.TrimEnd() + "\n\n" : "") + (b >= 0 ? text.Substring(b + 1) : "");
        }

        /// <summary>
        /// The instructions for a game nobody plays in person (war room 0.20.2, Nov 24: in a C2 run the kingdom's agent took its own ruler, Aragorn, for the human
        /// player and left his army unordered): "## The human player" gives way to "## No human player", and the lines that point at him lose those words.
        /// </summary>
        /// <summary>War room 0.27.1 (Dec 16): the line of "## The human player" on the ground of his field battles (made from the campaign map), kept only with human_battlefields = map.</summary>
        internal const string MapBattlefieldsLine = "- When he fights a field battle out on the battlefield himself";

        /// <summary>The instructions without the line on the ground of his field battles, the rest untouched.</summary>
        internal static string NoMapBattlefields(string template)
        {
            int i = template.IndexOf("\n" + MapBattlefieldsLine, StringComparison.Ordinal);
            if (i < 0) return template;
            int end = template.IndexOf('\n', i + 1);
            return end < 0 ? template.Substring(0, i) : template.Remove(i, end - i);
        }

        internal static string NoHumanPlayer(string template)
        {
            template = ReplaceSection(template, "## The human player", NoHumanSection);
            foreach ((string from, string to) in NoHumanEdits) template = template.Replace(from, to);
            return template;
        }

        /// <summary>
        /// The lines that point at the human player, and what each becomes when nobody plays in person. War room 0.20.3 (Nov 24) adds those of the continuous and files
        /// instructions (the kingdom's agent became a files agent): where its attention goes, when its handover is asked for, what it watches for moves worth copying, and
        /// its files' human player's record, which the shelf no longer keeps then. The rules' "in the human player's battles" lines stay: they never apply, and the section
        /// above says so.
        /// </summary>
        internal static readonly (string from, string to)[] NoHumanEdits =
        {
            (" (the human player's, up to five sentences: The human player)", ""),
            (" (the human player's own battles are the exception, above)", ""),
            (", an enemy's or the human player's", " or an enemy's"),
            (" or the human player's", ""),
            ("What did your enemies, your allies and the human player do that worked?", "What did your enemies and your allies do that worked?"),
            ("3. **The human player**: where he is, where he is going, and what he can reach.", "3. **The enemy's main armies**: where they are, where they are going, and what they can reach."),
            (" (while a battle of the human player's holds the clock still, or as the game closes)", " (as the game closes)"),
            ("Watch your enemies and the human player for this most of all", "Watch your enemies for this most of all"),
            ("enemy-holdings, human-player-record and chances-to-strike", "enemy-holdings and chances-to-strike"),
            ("enemy-holdings and human-player-record, kept by the game", "enemy-holdings, kept by the game"),   // the facts-only instructions (war room 0.20.5)
            ("YOUR ENEMY, THE HUMAN PLAYER is intelligence/human-player-record; ", ""),
            ("; where your commander led it: The human player", ""),
            ("; for the human player, your record of battles with him, the bar you judge him by and how sure you are of it, and his habits", ""),
        };

        internal const string NoHumanSection =
            "## No human player\n\n"
            + "Nobody plays this game in person. Every lord of every realm, your own ruler and his party among them, is led by the game's own AI or by your orders, and every "
            + "battle is joined by the game's own rules below. A lord of yours holding no order of yours follows the game's AI until you give him one; your ruler's party "
            + "takes your orders like any other.\n";

        internal static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).Substring(0, 12);

        private const string ConversationMemory =
            "## Your memory\n\n"
            + "Your memory is this conversation: every poke comes into it, with your answers. When it grows too long, a new one begins from your notes, "
            + "so keep in your notes, through \"plan\", \"enemies\" and \"lessons\", what you will need later.\n";

        private const string DefaultChronicler =
            "# The chronicler\n\n"
            + "You keep the chronicle of a realm at war in a live game of Mount & Blade II: Bannerlord. Its ruler, another model, decides; you only remember. "
            + "You write the story so far: the one account of the war the ruler reads before every decision.\n\n"
            + "You get the story so far, the ruler's notes (for context), and the chronicle's new lines since the story was last written. Write the new story so far:\n"
            + "- One account of the whole war, within the words you are given: the oldest events most compressed, the last days in most detail.\n"
            + "- Keep the dates (season, day, year) of the turning points.\n"
            + "- Keep what a ruler needs to decide well: who the enemies are, where they strike from and how strong they are; holdings won, lost, besieged or raided, and how each siege ended; "
            + "lords captured, killed or freed; armies formed and broken; which orders worked and which failed, and why; the threats still open.\n"
            + "- Only facts from the story so far and the chronicle. Never invent, never guess numbers, never give advice.\n"
            + "- Plain sentences. Names as they appear, with their realm the first time.\n\n"
            + "Reply with ONLY one JSON object: {\"story\": \"...\"}. When asked, also \"lessons\": the ruler's lessons still worth keeping, merged and shortened, in the ruler's own words.\n";

        // ---------- the answer ----------

        /// <summary>What an answer tells the commander of the realm's army for battles against the human player (contract battle-word, section 2).</summary>
        internal const string BattleWordKey = "battle_word";

        /// <summary>
        /// JSON out of an agent's words, read whole. An object with the same name twice shows only when it is first looked into, as an ArgumentException nobody waits for (Dec 26: past every catch, or once
        /// the orders were given, so that it could end the war room). Here it is a JsonException like any other text that is no JSON.
        /// </summary>
        internal static JsonNode ReadWhole(string json)
        {
            JsonNode n = JsonNode.Parse(json);
            try { Whole(n); }
            catch (ArgumentException e) { throw new JsonException("an object in it has the same name twice: " + e.Message, e); }
            return n;
        }

        private static void Whole(JsonNode n)
        {
            if (n is JsonObject o) foreach (KeyValuePair<string, JsonNode> kv in o) Whole(kv.Value);
            else if (n is JsonArray a) foreach (JsonNode x in a) Whole(x);
        }

        /// <summary>The JSON object in the answer, checked: an object with an orders list whose orders name a lord and an order.</summary>
        internal static string Extract(string text, int number, out JsonObject answer)
        {
            answer = null;
            if (string.IsNullOrWhiteSpace(text)) return "the answer was empty";
            // every complete top-level object in the text; the last one that reads (an answer may correct itself) wins. One that has nothing but words for a battle
            // never wins over one with orders before it: its words are put behind that one's, where a second for the same realm, lord or place replaces the first
            JsonObject o = null, word = null;
            string lastError = "there is no JSON object in it";
            foreach (string candidate in Objects(text).Reverse())
            {
                try
                {
                    if (ReadWhole(candidate) is JsonObject found)
                    {
                        if (found["orders"] != null || found["poke"] != null) { o = found; break; }
                        if (found[BattleWordKey] != null) word ??= found;
                    }
                }
                catch (JsonException e) { lastError = "it is not valid JSON (" + e.Message + ")"; }
            }
            if (o == null) o = word;
            else if (word != null)
            {
                var words = new JsonArray();
                foreach (JsonNode n in new[] { o[BattleWordKey], word[BattleWordKey] })
                    if (n is JsonArray some) foreach (JsonNode x in some) words.Add(x?.DeepClone());
                    else if (n != null) words.Add(n.DeepClone());
                o[BattleWordKey] = words;
            }
            if (o == null) return lastError == "there is no JSON object in it" ? Unbalanced(text) ?? lastError : lastError;
            // one order written straight into the answer (Dec 26: it counted as an answer with no orders, and nobody was told)
            if (o["orders"] == null && o["lord"] != null && o["do"] != null)
            {
                var alone = (JsonObject)o.DeepClone();
                foreach (string k in new[] { "poke", "review_in", "council_in", BattleWordKey }) alone.Remove(k);   // the answer's own numbers, none of the order's
                o["orders"] = new JsonArray(alone);
            }
            if (o["orders"] == null) o["orders"] = new JsonArray();
            if (o["orders"] is JsonObject single) o["orders"] = new JsonArray(single.DeepClone());   // one order without its list (Dec 26)
            if (o["orders"] is not JsonArray list) return "\"orders\" is not a list";
            // one tool, act, letter or watch written without its list is a list of one (a watch since 0.18, the others since Dec 26: they were dropped without a word)
            foreach (string k in new[] { "tools", "diplomacy", "letters", "watch", BattleWordKey })
                if (o[k] is JsonObject { Count: > 0 } || o[k] is JsonValue v && v.ToString().Trim().Length > 0) o[k] = new JsonArray(o[k].DeepClone());
            int i = 0;
            foreach (JsonNode n in list)
            {
                i++;
                if (n is not JsonObject ord) return "order " + i + " is not an object";
                if (ord["lord"] == null || ord["do"] == null) return "order " + i + " needs \"lord\" and \"do\"";
            }
            o["poke"] = number;
            answer = o;
            return null;
        }

        /// <summary>
        /// Why an answer that opens a JSON object never closes it, in words the agent can act on (war room 0.22.4, Nov 28, run 20261127-1453-C2: from day 167
        /// five answers carrying a tool of the agent's own were each one closing bracket short deep inside, so no object ever closed; it was told only "there is
        /// no JSON object in it", tried again four times, and wrote that answers carrying tools are lost, and stopped writing tools): how many of each bracket
        /// open and close outside strings, and where the JSON reader stops, with the text around that place. Null when the text opens no object.
        /// </summary>
        internal static string Unbalanced(string text)
        {
            int first = text?.IndexOf('{') ?? -1;
            if (first < 0) return null;
            int last = text.LastIndexOf('}');
            string span = last > first ? text.Substring(first, last - first + 1) : text.Substring(first);
            int openC = 0, closeC = 0, openS = 0, closeS = 0;
            bool inString = false, escape = false;
            foreach (char c in span)
            {
                if (inString)
                {
                    if (escape) escape = false;
                    else if (c == '\\') escape = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') inString = true;
                else if (c == '{') openC++;
                else if (c == '}') closeC++;
                else if (c == '[') openS++;
                else if (c == ']') closeS++;
            }
            var parts = new List<string>();
            if (openC != closeC) parts.Add("{ opens " + openC + " times and } closes " + closeC + (openC > closeC ? " (" + (openC - closeC) + " } missing)" : " (" + (closeC - openC) + " } too many)"));
            if (openS != closeS) parts.Add("[ opens " + openS + " times and ] closes " + closeS + (openS > closeS ? " (" + (openS - closeS) + " ] missing)" : " (" + (closeS - openS) + " ] too many)"));
            string where = "";
            try { JsonNode.Parse(EscapeBreaks(span)); }
            catch (JsonException e)
            {
                // the reader's place: its line and the byte in that line, turned into the text around it
                string[] lines = span.Split('\n');
                long line = e.LineNumber ?? 0, bytePos = e.BytePositionInLine ?? 0;
                if (line >= 0 && line < lines.Length)
                {
                    string l = lines[line];
                    int ch = 0, bytes = 0;
                    while (ch < l.Length && bytes < bytePos) { bytes += Encoding.UTF8.GetByteCount(l[ch].ToString()); ch++; }
                    int at = 0;
                    for (int i = 0; i < line; i++) at += lines[i].Length + 1;
                    at = Math.Min(span.Length, at + ch);
                    int from = Math.Max(0, at - 120), to = Math.Min(span.Length, at + 40);
                    string before = span.Substring(from, at - from).Replace("\n", " "), after = span.Substring(at, to - at).Replace("\n", " ");
                    where = "; the JSON reader stops at line " + (line + 1) + ", character " + (ch + 1) + " of it, here: \"" + (from > 0 ? "..." : "") + before + " <<HERE>> " + after + (to < span.Length ? "..." : "") + "\"";
                }
            }
            if (parts.Count == 0 && where.Length == 0) return null;
            return "it is not valid JSON: " + (parts.Count > 0 ? "its brackets do not balance (" + string.Join("; ", parts) + ")" : "it does not read") + where
                   + ". Close every { and [ where it belongs (a state's rules, the states, the tool, the tools list) and send the whole answer again";
        }

        /// <summary>
        /// Line breaks and tabs typed raw inside a JSON string, which the reader refuses, written as escapes (0.11.3: the orcs'
        /// chronicler put six real line breaks into its story's text, and the whole story was thrown away; an answer's orders
        /// would go the same way).
        /// </summary>
        internal static string EscapeBreaks(string json)
        {
            if (json.IndexOf('\n') < 0 && json.IndexOf('\r') < 0 && json.IndexOf('\t') < 0) return json;
            var sb = new StringBuilder(json.Length + 16);
            bool inString = false, escape = false;
            foreach (char c in json)
            {
                if (inString)
                {
                    if (escape) { escape = false; sb.Append(c); continue; }
                    if (c == '\\') { escape = true; sb.Append(c); continue; }
                    if (c == '"') { inString = false; sb.Append(c); continue; }
                    if (c == '\n') { sb.Append("\\n"); continue; }
                    if (c == '\r') { sb.Append("\\r"); continue; }
                    if (c == '\t') { sb.Append("\\t"); continue; }
                    sb.Append(c);
                    continue;
                }
                if (c == '"') inString = true;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>The balanced { ... } spans at the top level of a text, quotes and escapes respected.</summary>
        private static IEnumerable<string> Objects(string text)
        {
            int depth = 0, start = -1;
            bool inString = false, escape = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escape) escape = false;
                    else if (c == '\\') escape = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"' && depth > 0) { inString = true; continue; }
                if (c == '{') { if (depth == 0) start = i; depth++; }
                else if (c == '}' && depth > 0)
                {
                    depth--;
                    if (depth == 0 && start >= 0) { yield return Room.EscapeBreaks(text.Substring(start, i - start + 1)); start = -1; }
                }
            }
        }

        /// <summary>
        /// A text's first JSON object that never closes, closed where the text ends (war room 0.20.1): the brackets still open are added, when the text does not end
        /// inside a string. Null when every object closes or none begins.
        /// </summary>
        internal static string CloseOpen(string text)
        {
            int depth = 0, start = -1;
            bool inString = false, escape = false;
            var open = new Stack<char>();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escape) escape = false;
                    else if (c == '\\') escape = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"' && depth > 0) { inString = true; continue; }
                if (c == '{' || c == '[' && depth > 0) { if (depth == 0) start = i; depth++; open.Push(c == '{' ? '}' : ']'); }
                else if ((c == '}' || c == ']') && depth > 0)
                {
                    depth--;
                    open.Pop();
                    if (depth == 0) start = -1;
                }
            }
            if (start < 0 || depth == 0 || inString) return null;
            return Room.EscapeBreaks(text.Substring(start).TrimEnd() + string.Concat(open));
        }

        /// <summary>
        /// The answer's orders into orders\poke-N.json (a council's: poke-N-council.json), swapped in whole for the bridge to read; since
        /// 0.13 with its tools, diplomatic acts and letters, and the folder of the call that wrote it (the episode index names it).
        /// </summary>
        private void WriteOrders(int number, JsonObject answer, string suffix = null, string call = null)
        {
            string dir = Path.Combine(_c.ChannelDir, "orders");
            Directory.CreateDirectory(dir);
            var file = new JsonObject { ["poke"] = number, ["orders"] = answer["orders"]?.DeepClone() ?? new JsonArray() };
            if (suffix != null) file["kind"] = suffix;
            if (call != null) file["call"] = call;
            foreach (string k in new[] { "tools", "diplomacy", "letters", "watch", BattleWordKey })
                if (answer[k] is JsonArray list && list.Count > 0) file[k] = list.DeepClone();
            if (answer["note"] != null) file["note"] = answer["note"].DeepClone();
            else if (answer["plan"] != null) file["note"] = answer["plan"].DeepClone();
            string name = "poke-" + number + (suffix != null ? "-" + suffix + "-" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture) : "");
            string final = Path.Combine(dir, name + ".json");
            // 0.19: where the game's receipts stood as this answer went out, so a review right after it can find what became of it (AnswerFate)
            string receipts = Path.Combine(_c.ChannelDir, "receipts.log");
            try { _receiptsMark = File.Exists(receipts) ? new FileInfo(receipts).Length : 0; } catch (IOException) { _receiptsMark = 0; }
            string text = file.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            lock (_askGate) { _lostFile = final; _lostText = text; }   // until it is there (NoteHanded)
            Disk.Replace(final, text);
            if (suffix == null) _given = number;
            _lastOrdersFile = name + ".json";
            _lastOrdersAt = DateTime.Now;
        }

        /// <summary>
        /// An answer given to the game: its file written (WriteOrders). One for a campaign the game has left meanwhile is not (Dec 25). One that stays refused was not given (Dec 23): nothing of it counts, not its orders nor what it changes in the
        /// notes, the log says so, and lost holds what the conversation's next message tells the agent. what: the wake or review it answered.
        /// </summary>
        private bool Give(int number, JsonObject answer, string what, string suffix, string call, ref string problem, out string lost)
        {
            lost = null;
            if (OtherCampaign(true) is string other)
            {
                problem = "the game has loaded another campaign (" + other + ") since, so nothing of its answer is given to it";
                lost = OtherGameNote(what);
                _lastUuid = null;   // no checkpoint of it: its own campaign, loaded again, goes on from the answer before
                return false;
            }
            try
            {
                WriteOrders(number, answer, suffix, call);
                NoteHanded(true);
                return true;
            }
            catch (Exception e) when (Disk.Refused(e))
            {
                NoteHanded(false);
                problem = "its answer could not be handed to the game: " + e.Message;
                lost = NotGivenNote(what, e.Message);
                return false;
            }
        }

        /// <summary>What the agent is told of an answer whose file could not be written.</summary>
        internal static string NotGivenNote(string what, string problem) =>
            "Your answer to " + what + " never reached the game: its file could not be written (" + (problem ?? "").Trim().TrimEnd('.') + "). So nothing of it was carried out or kept: no order, tool, diplomatic act, letter or "
            + "watch, and no change to your notes. Give again what still stands.";

        // the last answer written, when, and the receipts' length then (0.19)
        private string _lastOrdersFile;
        private DateTime _lastOrdersAt = DateTime.MinValue;
        private long _receiptsMark;

        /// <summary>
        /// What became of an answer's file, as the game's receipts tell it (0.19): every receipt line naming the file, written after it went out. Waits up to waitMs for the first,
        /// then a second and a half more for the rest of its lines (the game answers an answer's orders together); null when none came. Nov 12: Dol Guldur's strategy review read a
        /// briefing written one second before its wake's four orders were applied, decided they had been dropped, and sent them all again.
        /// </summary>
        internal string AnswerFate(string file, long mark, int waitMs)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string path = Path.Combine(_c.ChannelDir, "receipts.log");
            string needle = ", " + file + " ";
            string needle2 = ", " + file + ":";
            List<string> Lines()
            {
                try
                {
                    if (!File.Exists(path)) return new List<string>();
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (mark > 0 && mark <= fs.Length) fs.Position = mark;
                    using var sr = new StreamReader(fs, new UTF8Encoding(false));
                    return sr.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Contains(needle) || l.Contains(needle2)).ToList();
                }
                catch (Exception e) when (Disk.Refused(e)) { return new List<string>(); }
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            List<string> got = Lines();
            while (got.Count == 0 && sw.ElapsedMilliseconds < waitMs) { Thread.Sleep(250); got = Lines(); }
            if (got.Count == 0) return null;
            Thread.Sleep(1500);
            got = Lines();
            return string.Join("\n", got.Select(l => "- " + l.Trim()));
        }

        // ---------- helpers and logs ----------

        /// <summary>The thinking's summary of a call (0.13), kept beside its prompt and answer as thinking.txt.</summary>
        internal static void KeepThinking(string folder, CallResult r)
        {
            if (folder == null || r == null || string.IsNullOrWhiteSpace(r.ThinkingText)) return;
            try { Disk.Record(Path.Combine(folder, "thinking.txt"), r.ThinkingText.Trim() + "\n", new UTF8Encoding(false)); }
            catch (Exception e) when (Disk.Refused(e)) { }
        }

        /// <summary>The order library's fingerprint as the call read it (tools.txt; 0.13: which tools a call had, the realm's own among them).</summary>
        private string LibraryHash()
        {
            string tools = ReadShared(Path.Combine(_c.ChannelDir, "tools.txt"));
            return tools == null ? null : Hash(tools);
        }

        private static int Count(JsonObject answer, string list) => answer?[list] is JsonArray a ? a.Count : 0;

        public static int Words(string text) => string.IsNullOrWhiteSpace(text) ? 0 : text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;

        private static double Num(JsonNode n)
        {
            if (n is JsonValue v)
            {
                if (v.TryGetValue(out double d)) return d;
                if (v.TryGetValue(out long l)) return l;
            }
            return double.NaN;
        }

        private void Log(object record)
        {
            string line = JsonSerializer.Serialize(record);
            lock (LogGate) Disk.Keep("The calls' record", () => Disk.Append(Path.Combine(_logDir, "calls.jsonl"), line + "\n"));
        }

        public void Say(string text)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + text;
            lock (LogGate)
            {
                Console.WriteLine(line);
                try { Disk.Append(Path.Combine(_logDir, "warroom-" + DateTime.Now.ToString("yyyyMMdd") + ".log"), line + Environment.NewLine, Disk.Brief); }
                catch (Exception e) when (Disk.Refused(e)) { }
            }
        }
    }
}
