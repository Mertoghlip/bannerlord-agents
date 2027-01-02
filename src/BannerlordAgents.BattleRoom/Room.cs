using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;
using BannerlordAgents.WarRoom;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>Whether the game runs, and since when. Looked at every few seconds, since asking Windows for all programs costs something.</summary>
    internal sealed class GameWatch
    {
        /// <summary>The game under any of its programs: Bannerlord, Bannerlord.Native, Bannerlord.BLSE.Standalone ...</summary>
        private static readonly Regex Game = new Regex(@"^Bannerlord", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private DateTime _at = DateTime.MinValue;
        private bool _runs;
        private DateTime? _since;
        /// <summary>For tests: stands in for the look at the programs.</summary>
        internal Func<(bool runs, DateTime? sinceUtc)> Look;

        public bool Runs { get { Refresh(); return _runs; } }
        public DateTime? SinceUtc { get { Refresh(); return _since; } }

        private void Refresh()
        {
            if (Look != null) { (_runs, _since) = Look(); return; }
            if ((DateTime.UtcNow - _at).TotalSeconds < 3) return;
            _at = DateTime.UtcNow;
            Process[] all;
            try { all = Process.GetProcesses(); }
            catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception) { return; }
            bool runs = false;
            DateTime? since = null;
            foreach (Process p in all)
            {
                try
                {
                    if (!Game.IsMatch(p.ProcessName)) continue;
                    runs = true;
                    DateTime t = p.StartTime.ToUniversalTime();
                    if (since == null || t < since) since = t;
                }
                catch (Exception e) when (e is InvalidOperationException || e is System.ComponentModel.Win32Exception || e is NotSupportedException) { }
                finally { p.Dispose(); }
            }
            _runs = runs;
            _since = since;
        }
    }

    /// <summary>
    /// The battle room: looks into the battle folder, answers each wake the module puts there through one conversation with the model for each battle, and holds the session after it.
    /// Whatever goes wrong with a wake ends in an answer that says so, and the module then leaves the army to the game's own AI.
    /// </summary>
    internal sealed class Room
    {
        /// <summary>How long the plan waits for the few words of the opening before that turn is cut short.</summary>
        internal static double OpeningGrace = 3;
        /// <summary>How long after the battle's end its session begins, so that the recording is whole; and at how many failed attempts a battle stays without one.</summary>
        internal static double SessionDelay = 8;
        internal const int SessionMost = 2;
        /// <summary>So often a session is begun for one battle at most, attempts broken off by the next battle included.</summary>
        internal const int SessionBegunMost = 4;
        internal static double EndAfterMinutes = 20;
        /// <summary>How often the program looks whether the game it was started for has closed (seconds), and after how long without a new file it ends whatever else is the matter (hours).</summary>
        internal static double GameEvery = 60, EndHours = 3;

        private readonly string _root;
        private readonly Role _role;
        private readonly GameWatch _game;
        private readonly Action<string> _echo;
        private readonly object _gate = new object();
        private readonly Dictionary<string, string> _unwritten = new Dictionary<string, string>();   // answers Windows refused to take, by path
        /// <summary>A session may be tried: once after the program's start and once after each battle's end.</summary>
        private bool _due;
        /// <summary>A usage limit or a sign-in that ran out, in Claude Code's own words: no session until the next start. A new battle may try one call.</summary>
        private string _blocked;
        /// <summary>The calls under way, also those given up, so that the program's end waits for them to be stopped.</summary>
        private readonly List<Task> _tasks = new List<Task>();
        private Settings _c;
        private string _exe;
        private Battle _battle;
        private Talk _talk;
        private volatile Job _job;
        private int _wakesSeen;
        private DateTime _lastSign = DateTime.UtcNow, _planSeen = DateTime.MinValue, _overSeen = DateTime.MinValue;
        private int _planWake;
        private bool _gameSeen;
        private DateTime _gameLooked = DateTime.MinValue;
        /// <summary>The battles this run has had, and when the present one's folder was made.</summary>
        private readonly HashSet<string> _had = new HashSet<string>(StringComparer.Ordinal);
        private DateTime _born;
        private readonly object _beat = new object();
        private bool _ended;
        private readonly Finds _finds;
        private readonly CancellationTokenSource _ending = new CancellationTokenSource();
        private Task<Prepared> _ready;
        private int _readyFor;

        /// <summary>One piece of work with the model: a wake's answer, or a session. Dead: what it still brings is thrown away.</summary>
        private sealed class Job
        {
            public Battle Battle;
            public Talk Talk;
            public int Wake;
            public string Kind;
            public bool Session, Dead;
            /// <summary>After this message the crossings are still owed to the conversation.</summary>
            public bool Owes;
            public Task Task;
            public readonly CancellationTokenSource Cancel = new CancellationTokenSource();
            public readonly Stopwatch Clock = Stopwatch.StartNew();
        }

        private sealed class Prepared
        {
            public FieldMap Map;
            public CrossingsNow Crossings = new CrossingsNow();
            public List<byte[]> Pictures = new List<byte[]>();
        }

        public Room(string root, Settings c, GameWatch game = null, Action<string> echo = null, Role role = null)
        {
            _root = Path.GetFullPath(root);   // Claude Code, the game and this program each see a short path from another folder
            _role = role ?? Role.Enemy;
            _c = c;
            _game = game ?? new GameWatch();
            _echo = echo;
            _exe = Claude.Find(c.ClaudePath);
            _finds = new Finds(Say);
        }

        public static string DefaultRoot()
        {
            string over = Environment.GetEnvironmentVariable("BANNERLORD_AGENTS_ROOT");
            return Path.Combine(!string.IsNullOrWhiteSpace(over) ? over.Trim() : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BannerlordAgents"), "battle");
        }

        internal bool Busy => _job != null;
        /// <summary>A session is still to be tried in this run.</summary>
        internal bool Waits => NextSession(out _, out _) != null;
        /// <summary>The usage limit or lost sign-in that was met, in words; null when none was.</summary>
        internal string Blocked => _blocked;

        // ---------- the loop ----------

        /// <summary>Runs until nothing is left to do. room.json has a thread of its own, so that it is written every second whatever else goes on.</summary>
        public void Run(CancellationToken stop)
        {
            // above the rest of this program: a room.json that is some seconds old means to the module that nobody is here
            var beat = new Thread(() => { while (!stop.IsCancellationRequested) { Beat(); Thread.Sleep(900); } }) { IsBackground = true, Name = "room.json", Priority = ThreadPriority.Highest };
            beat.Start();
            Say("the battle room " + Program.Version + " begins" + (_role == Role.Enemy ? "" : " for my " + _role.Name) + "; Claude Code: " + _exe + ", " + _c.Model + ", effort " + _c.Effort);
            Task.Run(Warm);
            string last = null;
            while (!stop.IsCancellationRequested)
            {
                try { if (!Step()) break; last = null; }
                catch (Exception e)
                {
                    if (e.Message != last) Say("a look into the folder failed: " + e);   // once, not twice a second
                    last = e.Message;
                }
                Thread.Sleep(_battle != null && On() ? 150 : 500);
            }
            _ending.Cancel();
            // no Claude Code is left behind
            _job?.Cancel.Cancel();
            try { Task.WaitAll(_tasks.ToArray(), 5000); }
            catch (AggregateException) { }
            Gone();
            Say("the battle room ends");
        }

        /// <summary>One picture and one page of an empty field, so that the first real ones, for which a loading picture waits, don't pay for this program's own start.</summary>
        private static void Warm()
        {
            try
            {
                JObject row(string name, double ahead) => new JObject { ["name"] = name, ["kind"] = "infantry", ["men"] = 1, ["at"] = new JArray(ahead, 0), ["facing"] = new JArray(1, 0), ["width"] = 20, ["depth"] = 5, ["speed"] = 1, ["heading"] = new JArray(1, 0) };
                var b = new Battle("warm");
                var wake = new JObject
                {
                    ["kind"] = "fight", ["frame"] = new JObject { ["x"] = 0, ["y"] = 0, ["ax"] = 1, ["ay"] = 0 },
                    ["ground"] = new JObject { ["edge"] = new JArray(-200, -200, 200, -200, 200, 200, -200, 200), ["things"] = new JArray(new JObject { ["name"] = "a gate", ["kind"] = "gate", ["x"] = 50, ["y"] = 50 }) },
                    ["moment"] = new JObject { ["t"] = 0, ["own"] = new JArray(row("a", 0)), ["theirs"] = new JArray(row("their a", 80)) }
                };
                b.Take(1, wake);
                Page.Compose(b, 1, wake, new Page.Extra { First = true, Picture = true });
                BattlePictures.Field(b.Whole(wake), (JObject)wake["moment"], null, 1008);
            }
            catch (Exception) { /* only a head start is lost */ }
        }

        internal void Beat()
        {
            lock (_beat)
            {
                if (_ended) return;
                try
                {
                    Directory.CreateDirectory(_root);
                    Disk.Replace(Path.Combine(_root, "room.json"), new JObject { ["at"] = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture), ["version"] = Program.Version, ["busy"] = Busy }.ToString(Formatting.None), Disk.Brief);
                }
                catch (Exception e) when (Disk.Refused(e)) { /* the next one is a second away */ }
            }
        }

        /// <summary>The sign of life goes with the program, so that a battle that opens in the next seconds starts it anew instead of waiting for it.</summary>
        internal void Gone()
        {
            lock (_beat)
            {
                _ended = true;
                try { File.Delete(Path.Combine(_root, "room.json")); }
                catch (Exception e) when (Disk.Refused(e)) { /* it grows old by itself */ }
            }
        }

        /// <summary>One look into the folder. False when the program may end.</summary>
        internal bool Step()
        {
            WriteAgain();
            if (_job != null && _job.Task.IsCompleted) _job = null;
            Newest();
            if (_job == null || _job.Session) Stopped();   // that of a call under way is told as it ends (Finish, Refuse)
            if (_battle == null) return Stay(false);

            (List<int> all, List<int> open) = Battle.Numbers(_battle.Folder);
            open = open.Where(n => !_unwritten.ContainsKey(_battle.AnswerPath(n))).ToList();
            if (all.Count != _wakesSeen) { _wakesSeen = all.Count; _lastSign = DateTime.UtcNow; }
            bool over = _battle.IsOver;
            if (over)
            {
                if (_job != null && !_job.Session) Cut("the battle is over");
                foreach (int n in open.Where(n => !Answered(n))) Refuse(_battle, n, "the battle is over");
                Over();
            }
            else
            {
                Early();
                if (open.Count > 0) Wakes(open);
                if (_role.Finds && _finds.Look(_battle, _c, _ending.Token)) _lastSign = DateTime.UtcNow;
            }
            bool on = !over && On();
            if (_job is { Session: true } && (on || !_game.Runs)) Cut(on ? "a battle opened" : "the game closed");
            if (_job == null && !on && open.Count == 0) Sit();
            return Stay(on);
        }

        /// <summary>Is there a battle the module may still wake for? Not when it is over, nor when it was opened by a game that has closed since; a silent one counts for three hours.</summary>
        private bool On()
        {
            if (_battle == null || _battle.IsOver || !_game.Runs) return false;
            if (_game.SinceUtc is DateTime since && Directory.GetCreationTimeUtc(_battle.Folder) < since.AddSeconds(-5)) return false;
            return (DateTime.UtcNow - _lastSign).TotalHours < EndHours;
        }

        private bool Stay(bool on)
        {
            if ((DateTime.UtcNow - _lastSign).TotalHours >= EndHours) { Say("nothing new for " + Js.N(EndHours, 1) + " hours"); if (_job != null) Cut("the battle room ends"); return false; }
            bool gone = GameGone();
            if (_job != null || on || _unwritten.Count > 0) return true;
            bool waits = NextSession(out _, out _) != null;
            if (_game.Runs && waits) return true;
            if (gone && !waits) { Say("the game has closed"); return false; }   // its files would lie locked in the module's folder when the next version is installed
            return (DateTime.UtcNow - _lastSign).TotalMinutes < EndAfterMinutes;
        }

        /// <summary>The game was there and is no more, looked at once a minute. Where it never ran (a trial on another computer) nothing ends by it.</summary>
        private bool GameGone()
        {
            if ((DateTime.UtcNow - _gameLooked).TotalSeconds < GameEvery) return false;
            _gameLooked = DateTime.UtcNow;
            if (_game.Runs) { _gameSeen = true; return false; }
            return _gameSeen;
        }

        private static readonly Regex Named = new Regex(@"^\d{8}-\d{6}", RegexOptions.Compiled);

        /// <summary>The newest battle's folder is the one that counts; when a newer one appears, the one before it is closed.</summary>
        private void Newest()
        {
            if (!Directory.Exists(_root)) return;
            // the newest one that isn't over and in which something was written in the last ten minutes, also when this program was started while it was under way; else the newest
            List<string> newer = Newer();
            if (newer.Count == 0) return;
            string newest = newer.FirstOrDefault(n => !File.Exists(Path.Combine(_root, n, "over.json")) && Alive(Path.Combine(_root, n)));
            if (newest == null && _battle != null && !_battle.IsOver) return;
            newest ??= newer[0];
            bool first = _battle == null;
            if (_battle != null)
            {
                if (_job != null) Cut("another battle opened");
                foreach (int n in Battle.Numbers(_battle.Folder).open.Where(n => !Answered(n))) Refuse(_battle, n, "another battle opened");
                if (_battle.IsOver) Over();
            }
            _battle = new Battle(Path.Combine(_root, newest));
            _had.Add(newest);
            _born = Directory.GetCreationTimeUtc(_battle.Folder);
            _talk = Talk.Load(_battle.Folder);
            _wakesSeen = 0; _planWake = 0; _ready = null; _overSeen = DateTime.MinValue; _early = false; _earlyFaults = 0;
            _planSeen = DateTime.MinValue;
            if (!first) { _c = Settings.Load(_root, Say, _role.Fresh()); _exe = Claude.Find(_c.ClaudePath); }   // settings changed since count from this battle on
            _lastSign = DateTime.UtcNow;
            if (!first) return;
            _due = true;
            // what happened while this program wasn't running: a wake of long ago is answered for good, and a battle that ended then waits for its session
            if (!Alive(_battle.Folder)) foreach (int n in Battle.Numbers(_battle.Folder).open) Refuse(_battle, n, "the battle room was not running");
            foreach (string name in Directory.EnumerateDirectories(_root).Select(Path.GetFileName).Where(d => Named.IsMatch(d) && d != newest).OrderBy(d => d, StringComparer.Ordinal).TakeLast(5))
            {
                var old = new Battle(Path.Combine(_root, name));
                Talk talk = old.IsOver && File.Exists(Path.Combine(old.Folder, "talk.json")) ? Talk.Load(old.Folder) : null;
                if (talk == null || talk.Over) continue;
                if (talk.Answers > 0) Kept(() => { var m = new BattleMemory(Path.Combine(_root, "memory", SafeName(talk.Campaign))); KeepWritten(m, old); if (_role.LooksBack) m.BattleOver(name); });
                talk.Over = true;
                talk.Save();
            }
        }

        /// <summary>
        /// Battles newer than the present one, the newest first. A folder's name is the time its battle opened; but this computer's clock can be set back (another time zone), and then a
        /// new battle has an earlier name than the last one. One that was made after all the others, isn't over and is being written in is the newest whatever its name says.
        /// </summary>
        private List<string> Newer()
        {
            List<DirectoryInfo> all = new DirectoryInfo(_root).EnumerateDirectories().Where(d => Named.IsMatch(d.Name) && !_had.Contains(d.Name)).ToList();
            List<DirectoryInfo> l = all.Where(d => _battle == null || string.CompareOrdinal(d.Name, _battle.Name) > 0).OrderByDescending(d => d.Name, StringComparer.Ordinal).Take(5).ToList();
            DateTime last = l.Select(d => d.CreationTimeUtc).Append(_battle == null ? DateTime.MinValue : _born).Max();
            DirectoryInfo late = all.Except(l).Where(d => d.CreationTimeUtc > last).OrderByDescending(d => d.CreationTimeUtc).FirstOrDefault();
            if (late != null && !File.Exists(Path.Combine(late.FullName, "over.json")) && Alive(late.FullName)) l.Insert(0, late);
            return l.Select(d => d.Name).ToList();
        }

        /// <summary>Something was written in this battle's folder in the last ten minutes.</summary>
        private static bool Alive(string folder)
        {
            try { return Directory.EnumerateFiles(folder).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max() > DateTime.UtcNow.AddMinutes(-10); }
            catch (Exception e) when (Disk.Refused(e)) { return false; }
        }

        private bool Answered(int n) => File.Exists(_battle.AnswerPath(n)) || _unwritten.ContainsKey(_battle.AnswerPath(n));

        private void Wakes(List<int> open)
        {
            open = open.Where(n => !Answered(n)).ToList();
            if (open.Count == 0) return;
            int n = open[open.Count - 1];
            if (_job is { Session: true }) Cut("a battle opened");
            if (_job != null && _job.Wake < n && _role.Overtakes(_job.Kind)) Cut("overtaken");   // the message that comes now tells the older words too
            if (_job != null)
            {
                if (_job.Wake >= n || _job.Kind != "opening") return;   // one wake at a time
                // the plan is asked for while the opening's few words are still being written: they get a moment, in which the pictures are drawn, and then the plan goes first
                if (_planWake != n) { _planWake = n; _planSeen = DateTime.UtcNow; Prepare(n); }
                if ((DateTime.UtcNow - _planSeen).TotalSeconds < OpeningGrace) return;
                Cut("overtaken");
                _talk.Renew();   // the cut turn is left behind with its conversation; the plan's message tells everything itself
                _talk.Save();
            }
            foreach (int k in open.Take(open.Count - 1).Where(k => !Answered(k))) Refuse(_battle, k, "overtaken");
            if (NoMore(_talk) is string no) { Refuse(_battle, n, no); return; }
            Start(n);
        }

        /// <summary>Why no further call may be made in this battle, or null. What stops them is kept with the battle, so that a new start of the program doesn't begin to count again.</summary>
        private string NoMore(Talk talk)
        {
            if (talk.Stopped == null && talk.Calls >= _c.CallsMost) Stop(talk, BattleStop.CallsReached);
            return talk.Stopped;
        }

        private void Stop(Talk talk, string why)
        {
            if (talk.Stopped != null) return;
            talk.Stopped = why;
            talk.Save();
            Say("no further call is made in this battle: " + why);
        }

        /// <summary>
        /// The game hears that no further answer comes the moment it is known, not only when it asks for the next one (contract battle-stops). Written before the answer of the call that
        /// brought the news, so that nobody finds that answer without it.
        /// </summary>
        private void Stopped()
        {
            lock (_gate)
            {
                Talk talk = _talk;
                if (_battle == null || talk == null || talk.StopTold || _battle.IsOver || NoMore(talk) is not string why) return;
                talk.StopTold = true;
                talk.Save();
                Put(Path.Combine(_battle.Folder, BattleStop.File), new JObject { ["kind"] = BattleStop.Of(why).Kind, ["why"] = why, ["at"] = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz") }.ToString(Formatting.None));
            }
        }

        /// <summary>One more call of this battle brought nothing that could be used; after a few in a row no further one is made in it.</summary>
        private void Failed(Talk talk, string why)
        {
            lock (_gate)
            {
                talk.Fails++;
                if (talk.Fails >= _c.FailsMost) Stop(talk, "the limit of failed calls in a row is reached (" + talk.Fails + "; the last: " + why + ")");
                talk.Save();
            }
        }

        private static readonly Regex UsageLimit = new Regex(@"hit your [^""\n]{0,40}limit|\b(usage|session|weekly|daily|hourly|hour|opus|sonnet) limit\b|\blimit reached\b|out of (extra )?usage|credit balance is too low", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SignedOut = new Regex(@"/login\b|log ?in again|sign ?in again|not (logged|signed) in|invalid (api key|bearer token)|oauth (access )?(token|session)[^""\n]{0,40}(expired|revoked|invalid)|authentication_error|failed to authenticate", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>A usage limit or a sign-in that ran out, told in plain words with Claude Code's own beside them; null for anything else. An answer that is one is never taken for it.</summary>
        internal static string Barred(CallResult r)
        {
            string said = r.Ok ? (r.Text != null && r.Text.Length < 400 && !r.Text.Contains('{') ? r.Text : "") : string.Join("\n", r.Error, r.Text, r.ErrorOutput);
            string plain = UsageLimit.IsMatch(said) ? BattleStop.LimitReached : SignedOut.IsMatch(said) ? BattleStop.IsSignedOut + " and needs a new sign-in" : null;
            if (plain == null) return null;
            string words = said.Split('\n').Select(l => l.Trim()).First(l => UsageLimit.IsMatch(l) || SignedOut.IsMatch(l)).Replace("Claude Code reported an error: ", "");
            return plain + " (" + (words.Length > 200 ? words.Substring(0, 200) + "..." : words) + ")";
        }

        /// <summary>
        /// How full my plan is, by Claude Code's own report, which comes with each call (rate_limit_event, seen in version 2.1.357 and in the records of the war rooms' calls). Words when the
        /// plan is used up, when a call is charged as extra usage, or when one of its windows is as full as the setting allows; else null. Its word "allowed_warning" alone says nothing: it
        /// also comes at 26 percent of a week, when the week's first days take more than their share.
        /// </summary>
        internal static string Near(string raw, int most)
        {
            if (raw == null || !raw.Contains("\"rate_limit_event\"")) return null;
            string why = null;
            foreach (string line in raw.Split('\n'))
            {
                if (!line.Contains("\"rate_limit_event\"") || Js.Parse(line) is not JObject o || Js.Str(o["type"]) != "rate_limit_event" || o["rate_limit_info"] is not JObject i) continue;
                if (Js.Yes(i["isUsingOverage"])) return BattleStop.UsedUp + " up, and further calls would be charged as extra usage";
                if (Js.Str(i["status"]) == "rejected") return BattleStop.LimitReached + " (" + Window(Js.Str(i["rateLimitType"])) + ")";
                var full = new List<(string name, double share)> { (Js.Str(i["rateLimitType"]), Js.Num(i["utilization"])) };
                if (i["unifiedWindows"] is JObject w) full.AddRange(w.Properties().Select(p => (p.Name, Js.Num((p.Value as JObject)?["utilization"]))));
                if ((i["usageScopes"] as JObject)?["claimed"] is JObject c) full.Add(("this model's", Js.Yes(c["at_limit"]) ? 1 : Js.Num(c["utilization"])));
                (string name, double share) top = full.Where(f => double.IsFinite(f.share)).OrderByDescending(f => f.share).FirstOrDefault();
                // the last report of a call counts
                why = top.share * 100 >= most - 1e-6 ? BattleStop.UsedUp + " to " + Js.N(top.share * 100) + " percent (" + Window(top.name) + "), and the agent stops at " + most : null;
            }
            return why;
        }

        private static string Window(string type) => type switch { "five_hour" => "its five hours", "seven_day" => "its week", null => "which part isn't told", _ => type.Replace('_', ' ') };

        private void Start(int n)
        {
            var job = new Job { Battle = _battle, Talk = _talk, Wake = n, Kind = "" };
            JObject w = _battle.ReadTo(n, out _);
            job.Kind = Js.Str(w?["kind"]) ?? "";
            job.Task = new Task(() => Guard(job, () => Answer(job)), TaskCreationOptions.LongRunning);
            Begin(job);
        }

        private void Begin(Job job)
        {
            _tasks.RemoveAll(t => t.IsCompleted);
            _tasks.Add(job.Task);
            _job = job;
            job.Task.Start();
        }

        /// <summary>Every error of a job ends in its answer file and the log.</summary>
        private void Guard(Job job, Action act)
        {
            try { act(); }
            catch (Exception e)
            {
                lock (_gate)
                {
                    if (job.Dead) return;
                    Say((job.Session ? "the session" : "wake " + job.Wake) + " failed: " + e);
                    job.Talk.Dirty = true;
                    if (!job.Session) Refuse(job.Battle, job.Wake, "the battle room failed: " + e.Message);
                }
            }
        }

        /// <summary>The work under way is given up: its call is stopped, its wake is answered at once, and what it still brings is thrown away.</summary>
        private void Cut(string why)
        {
            Job job = _job;
            if (job == null) return;
            lock (_gate)
            {
                if (!job.Dead && !job.Task.IsCompleted)
                {
                    job.Dead = true;
                    job.Talk.Dirty = true;
                    job.Talk.Save();
                    if (job.Session) Say("the session is broken off (" + why + "); it is held later");
                    else if (!File.Exists(job.Battle.AnswerPath(job.Wake))) Refuse(job.Battle, job.Wake, why);
                }
            }
            job.Cancel.Cancel();
            _job = null;
        }

        // ---------- one wake ----------

        /// <summary>The map read and the pictures drawn, begun while the opening's words are awaited.</summary>
        private void Prepare(int n)
        {
            Battle b = _battle;
            Settings c = _c;
            JObject wake = b.ReadTo(n, out _);
            if (wake == null) return;
            _readyFor = n;
            _ready = Task.Run(() => Draw(b, c, wake));
        }

        /// <summary>What the map's files don't allow in this battle is written down once for the module, which says it to me (battle-safety.missing-files).</summary>
        private void Troubled(Battle b)
        {
            if (b.Trouble is not { } t) return;
            string path = Path.Combine(b.Folder, "trouble.json");
            if (File.Exists(path)) return;
            Say(t.what == "map" ? "this battle has no map: " + t.why : "no places can be looked for in this battle: " + t.why);
            Put(path, new JObject { ["what"] = t.what, ["why"] = t.why }.ToString(Formatting.None));
        }

        private bool _early;
        private int _earlyFaults;
        private readonly object _crossing = new object();

        /// <summary>
        /// Where nobody is asked while the battle loads, the field comes in a file of its own, and its crossings are measured at once: else my first words to my lieutenant would wait for them,
        /// perhaps in the middle of the fight (battle-picture.crossing-room).
        /// </summary>
        private void Early()
        {
            Battle b = _battle;
            if (_early) return;
            string path = Path.Combine(b.Folder, BattleCrossings.Field);
            if (!File.Exists(path)) return;
            JObject field = Js.ReadFile(path, out string fault);
            if (field == null && ++_earlyFaults < 20) return;   // it may be locked for a moment
            _early = true;
            if (field == null) { Say(BattleCrossings.Field + " of " + b.Name + " could not be read: " + fault); return; }
            lock (b.Wakes) if (b.Ground == null) b.Learn(field);
            Task.Run(() => { try { lock (_crossing) { Mapped(b); Measured(b); } } catch (Exception e) { Say("the crossings of " + b.Name + " could not be measured beforehand: " + e.Message); } });
        }

        /// <summary>The map, and a line in the log when it was read just now.</summary>
        private FieldMap Mapped(Battle b)
        {
            string was = b.MapWhy;
            FieldMap map = b.Map();
            if (b.MapWhy != was) Say("the map of " + b.Name + ": " + (b.MapWhy == "" ? "read from its files" : b.MapWhy));
            return map;
        }

        /// <summary>The crossings of this field are measured once, and written down for the game before any message tells of them (contract battle-crossings, section 2).</summary>
        private CrossingsNow Crossed(Battle b) { lock (_crossing) return Measured(b); }

        private CrossingsNow Measured(Battle b)
        {
            if (b.Siege || b.Ground == null || b.Frame == null) return new CrossingsNow();
            b.Measures = _c;
            CrossingsNow now = b.CrossingsNow();
            if (!now.Searching) { Found(b, now.Found); return now; }
            if (b.CrossingsLate) return now;
            b.CrossingsLate = true;
            Say("the search for the crossings of " + b.Name + " isn't over after " + Js.N(_c.CrossingSeconds) + " s (crossing_seconds): it goes on, and what it finds is told with a later message");
            b.Search().ContinueWith(t => { try { Crossed(b); } catch (Exception e) { Say("the crossings of " + b.Name + " could not be written down: " + e.Message); } }, TaskScheduler.Default);
            return now;
        }

        private void Found(Battle b, FieldCrossings c)
        {
            if (b.CrossingsSaid) return;
            string path = Path.Combine(b.Folder, "crossings.json");
            if (c == null) { b.CrossingsSaid = true; Say("the crossings of " + b.Name + " aren't known: " + b.CrossingsWhy); return; }
            if (File.Exists(path)) { b.CrossingsSaid = true; return; }
            string took = "; " + c.Ways + (c.Ways == 1 ? " narrow way" : " narrow ways") + " looked at in " + Js.N(c.Took, 1) + " s";
            Say("the crossings of " + b.Name + ": " + (c.Told.Count == 0 ? "none" : string.Join("; ", c.Told.Select(x => x.Name + ", " + Crossings.Size(x)))) + (c.LeftOut > 0 ? "; " + c.LeftOut + " more" : "") + (c.CutOff ? "; part of the field is cut off" : "") + took);
            Put(path, Crossings.ForTheGame(c, b.Standing).ToString(Formatting.None));
            b.CrossingsSaid = true;   // only now: what went wrong is tried again with the next message
        }

        /// <summary>An earlier message of this battle that showed the field got an answer.</summary>
        private static bool Shown(Battle b, int before)
            => b.Between(-1, before).Any(w => w.Value["moment"] is JObject && Js.ReadFile(b.AnswerPath(w.Key), out _) is JObject a && Js.Yes(a["ok"]));

        private Prepared Draw(Battle b, Settings c, JObject wake)
        {
            var p = new Prepared();
            string kind = Js.Str(wake["kind"]) ?? "event";
            if (kind == "opening") return p;
            lock (_crossing) p.Map = Mapped(b);
            Troubled(b);
            p.Crossings = Crossed(b);
            FieldCrossings known = p.Crossings.Found;
            if (wake["moment"] is not JObject moment) return p;
            JObject whole = b.Whole(wake);
            try
            {
                // the first message with the field of a castle has the large pictures whatever wakes it: on them stand the names of its places, by which orders go
                bool large = c.LargePictureAt.Contains(kind) || (b.Siege && !Shown(b, (int)Js.Num(wake["n"])));
                int side = large ? c.Large : c.Small;
                Picture near = b.Siege && c.SiegeNear ? BattlePictures.Near(whole, moment, p.Map, side, large, known) : null;
                p.Pictures.Add(BattlePictures.Field(whole, moment, p.Map, side, large && near == null, known).Png);
                if (near != null) p.Pictures.Add(near.Png);
            }
            catch (Exception e) { Say("the picture of wake " + Js.Str(wake["n"]) + " could not be drawn, the words go alone: " + e); }
            return p;
        }

        private void Answer(Job job)
        {
            Battle b = job.Battle;
            Talk talk = job.Talk;
            int n = job.Wake;
            JObject wake = b.ReadTo(n, out string fault);
            if (wake == null) { Finish(job, null, "the wake could not be read: " + fault, null); return; }
            string kind = Js.Str(wake["kind"]) ?? "event";
            BattleMemory memory = Memory(b);
            if (!talk.Begun)
            {
                // an earlier save may be played: battles that don't stand in it are undone first, then the memory is kept as it stands before this one
                Kept(() => { if (Js.Lines(b.About["undone"]) is { Count: > 0 } undone) { memory.Undone(undone); Say("undone by an earlier save: " + string.Join(", ", undone)); } memory.BattleBegins(b.Name, b.Hours, Js.Str(b.About["load"])); });
                talk.Begun = true;
                talk.Campaign = b.Campaign;
                talk.Save();
            }
            Prepared ready = _readyFor == n && _ready != null ? _ready.Result : Draw(b, _c, wake);
            CallResult r = null;
            JObject answer = null;
            string why = null;
            bool again = false;   // whatever goes wrong with a wake is asked again at most once
            if (talk.Started && talk.Tokens > _c.TokensMost)
            {
                Say("the conversation has grown to " + talk.Tokens + " tokens; a new one begins");
                lock (_gate) { if (job.Dead) return; talk.Renew(); talk.LastTold = b.Between(0, n).Select(w => w.Key).DefaultIfEmpty(0).Max(); talk.Save(); }
            }
            string plan = null;   // read once for a message, and only for one that has it
            while (true)
            {
                bool first = !talk.Started;
                if (plan == null && (first || kind == "opening" || b.FreshPlan(n))) plan = Plan(b);
                var extra = new Page.Extra
                {
                    Crossings = ready.Crossings, Owed = talk.CrossingsOwed, LastTold = talk.LastTold, First = first, Memory = first ? Opening(memory) : null, Plan = plan, Missed = b.Between(talk.LastTold, n).Where(w => Js.Str(w.Value["kind"]) != "opening").TakeLast(3).ToList(),
                    Map = ready.Map, Picture = ready.Pictures.Count > 0, Notes = first ? Notes(b, n) : new List<string>(),
                    Written = first ? WrittenIn(b, n).Where(w => OrderFault(new[] { w.Value }, _role == LieutenantRole.One)(w.Value["definition"]?.ToString(Formatting.None) ?? "") == null).Select(w => w.Key + ": " + w.Value["definition"].ToString(Formatting.None)).ToList() : new List<string>()
                };
                string message = _role.Compose(b, n, wake, extra);
                job.Owes = extra.Owes;
                int cap = Js.Str(wake["asks"]) == "plan" ? _c.PlanThinkingCap : _c.ThinkingCap;
                r = Call(job, n.ToString("000"), message, ready.Pictures, cap, Js.Str(wake["asks"]) == "plan" ? Math.Max(_c.PlanSeconds, _c.LongestSeconds) : _c.LongestSeconds, () => _role.NotNow(kind, b));
                if (job.Dead) return;
                // a conversation that Claude Code can't carry on (its record is gone) is begun anew, once
                if (!r.Ok && !first && !again && talk.Stopped == null && !r.Stalled && !r.Runaway && !Reached(r) && r.Seconds < 20)
                {
                    again = true;
                    Say("wake " + n + ": the conversation could not be carried on (" + r.Error + "); a new one begins");
                    lock (_gate) { talk.Renew(); talk.Save(); }
                    continue;
                }
                break;
            }
            if (!r.Ok) { Finish(job, null, talk.Stopped ?? Why(r), r); return; }
            answer = Reply.Read(r.Text, out fault);
            if (answer == null && kind == "opening") answer = new JObject { ["wake"] = n, ["note"] = r.Text.Trim() };   // nothing was asked but a few words
            if (answer == null) Failed(talk, "the answer could not be read");
            if (answer == null && (again || talk.Stopped != null)) why = talk.Stopped ?? "the answer could not be read: " + fault;
            else if (answer == null)
            {
                Say("wake " + n + ": the answer could not be read (" + fault + "); asked once more");
                r = Call(job, n.ToString("000") + "b", "Your answer to wake " + n + " could not be read: " + fault + ". Nothing of it was carried out. Write it again: one JSON object and nothing else, \"wake\": " + n + ".", null, _c.ThinkingCap, _c.LongestSeconds,
                    () => b.IsOver ? "The battle is over." : null);
                if (job.Dead) return;
                if (!r.Ok) why = talk.Stopped ?? Why(r);
                else
                {
                    answer = Reply.Read(r.Text, out fault);
                    if (answer == null) { Failed(talk, "the answer could not be read"); why = talk.Stopped ?? "the answer could not be read twice: " + fault; }
                }
            }
            if (answer != null) lock (_gate) { talk.Fails = 0; talk.Save(); }
            Finish(job, answer, why, r);
        }

        /// <summary>What it wrote for itself in its last answers of this battle, for a conversation that begins in the middle of it.</summary>
        private static List<string> Notes(Battle b, int before)
        {
            var notes = new List<string>();
            foreach (KeyValuePair<int, JObject> w in b.Between(0, before))
                if (Js.ReadFile(b.AnswerPath(w.Key), out _)?["answer"] is JObject a && Js.Str(a["note"]) is string note && note.Trim().Length > 0) notes.Add("wake " + w.Key + ": " + note.Trim());
            return notes.TakeLast(5).ToList();
        }

        private static string Why(CallResult r) => (r.Error ?? "no answer").Replace("stalled: ", "");

        /// <summary>Did the message reach the model?</summary>
        private static bool Reached(CallResult r) => r.Ok || (r.Raw != null && r.Raw.Contains("\"type\":\"assistant\""));

        /// <summary>The answer file, unless the job was given up meanwhile.</summary>
        private void Finish(Job job, JObject answer, string why, CallResult r)
        {
            lock (_gate)
            {
                if (job.Dead) return;
                if (answer == null) { Refuse(job.Battle, job.Wake, why ?? "no answer"); return; }
                if (job.Battle == _battle) Stopped();
                double s = job.Clock.Elapsed.TotalSeconds;
                Put(job.Battle.AnswerPath(job.Wake), new JObject { ["n"] = job.Wake, ["ok"] = true, ["seconds"] = Math.Round(s, 1), ["answer"] = answer }.ToString(Formatting.None));
                // read as the module will read it, for the log
                BattleAnswer a = _role.Read(answer.ToString(Formatting.None));
                Say("wake " + job.Wake + " (" + job.Kind + ") answered in " + Js.N(s, 1) + " s: " + a.Orders.Count + " orders, " + a.Place.Count + " places, " + a.Men.Count + " moves of men, " + a.Write.Count + " written orders" + (a.Engines.Count > 0 ? ", " + a.Engines.Count + " orders for engines" : "")
                    + (a.Faults.Count > 0 ? "; not understood: " + string.Join("; ", a.Faults) : ""));
                _lastSign = DateTime.UtcNow;
            }
        }

        /// <summary>A wake without an answer: the module then leaves the army to the game's own AI.</summary>
        private void Refuse(Battle b, int n, string why)
        {
            if (b == _battle) Stopped();
            var no = new JObject { ["n"] = n, ["ok"] = false, ["why"] = why };
            if (b == _battle && _talk?.Stopped != null) no["last"] = true;   // no further answer comes in this battle: the module needn't wait for a second lost one
            Put(b.AnswerPath(n), no.ToString(Formatting.None));
            Say("wake " + n + " of " + b.Name + " not answered: " + why);
        }

        /// <summary>An answer written; one that Windows refuses is kept and written at the next looks.</summary>
        private void Put(string path, string text)
        {
            try { Disk.Replace(path, text); }
            catch (Exception e) when (Disk.Refused(e)) { lock (_gate) _unwritten[path] = text; Say(Path.GetFileName(path) + " could not be written yet (" + e.Message + ")"); }
        }

        private void WriteAgain()
        {
            lock (_gate)
                foreach (KeyValuePair<string, string> u in _unwritten.ToList())
                {
                    if (!Directory.Exists(Path.GetDirectoryName(u.Key))) { _unwritten.Remove(u.Key); continue; }
                    try { Disk.Replace(u.Key, u.Value, Disk.Once); _unwritten.Remove(u.Key); }
                    catch (Exception e) when (Disk.Refused(e)) { }
                }
        }

        // ---------- one call ----------

        /// <summary>The settings every call of a conversation carries: the one-hour cache, and Claude Code's own compaction off.</summary>
        private static readonly Dictionary<string, string> Env = new Dictionary<string, string> { ["CLAUDE_CODE_PROMPT_CACHE_TTL"] = "1h", ["DISABLE_AUTO_COMPACT"] = "1" };

        /// <summary>
        /// What a text says only to some agents, within one line: {{retreat:...}} to those that may retreat, {{no retreat:...}} to those that fight to the end, and of these {{garrison:...}} to
        /// the one in a stormed castle, {{storm:...}} to the one that storms it, and {{in the open:...}} to the others. {{retreat or storm:...}}: to either.
        /// </summary>
        private static readonly Regex ForSome = new Regex(@"\{\{(retreat or storm|retreat|no retreat|garrison|storm|in the open):(.*?)\}\}");

        private static string For(bool garrison, bool retreat, bool storm, string text)
            => string.Join("\n", text.Split('\n').Select(l => (was: l, now: ForSome.Replace(l, m => (m.Groups[1].Value switch { "retreat" => retreat, "retreat or storm" => retreat || storm, "no retreat" => !retreat, "garrison" => garrison, "storm" => storm, _ => !retreat && !garrison && !storm }) ? m.Groups[2].Value : ""))).Where(l => l.now.Length > 0 || l.was.Length == 0).Select(l => l.now));

        /// <summary>Lines that hold for one way of new men alone begin with {{behind}} or {{old way}}: those of the way of this battle stay, without the mark.</summary>
        internal static string OneWay(string text, bool behind)
        {
            string stays = behind ? "{{behind}}" : "{{old way}}", goes = behind ? "{{old way}}" : "{{behind}}";
            return string.Join("\n", text.Split('\n').Where(l => !l.StartsWith(goes, StringComparison.Ordinal)).Select(l => l.StartsWith(stays, StringComparison.Ordinal) ? l.Substring(stays.Length) : l));
        }

        /// <summary>garrison: it commands a stormed castle's garrison, which fights to the end (battle-siege.told-to-the-end). retreat: it may retreat (battle-retreat.where-allowed); a garrison never may.</summary>
        /// <remarks>attack: the numbers of what is asked of an attacker (about.attack, contract battle-attack); null when nothing is, and then not a word of it stands there.</remarks>
        /// <remarks>newMen: they come behind their formation (contract battle-new-men), else the game's old way.</remarks>
        /// <remarks>storm: it storms a castle or town, which is fought to the end too (battle-retreat.every-battle); then retreat counts for nothing.</remarks>
        internal static string Instructions(string language, bool garrison = false, bool retreat = true, JObject attack = null, bool newMen = false, bool storm = false)
        {
            storm &= !garrison; retreat &= !garrison && !storm;
            using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("BannerlordAgents.BattleRoom.Instructions.md");
            using var r = new StreamReader(s, Encoding.UTF8);
            string text = For(garrison, retreat, storm, OneWay(r.ReadToEnd().Replace("\r\n", "\n").Trim(), newMen))
                .Replace("\n{{attacker}}", attack == null ? "" : "\n\n" + Attacker(attack, retreat)).Replace("\n{{a wait}}", attack == null ? "" : "\n \"waits\": {\"for\": \"<what you wait for>\", \"seconds\": <how long>},")
                .Replace("{{our orders}}", OurOrders()).Replace("{{spot near}}", Js.N(BattleSpotWait.Near)) + "\n";
            return string.Equals(language, "English", StringComparison.OrdinalIgnoreCase) ? text : text + "\nWrite \"note\", \"why\", \"notes\" and \"summary\" in " + language + ". Everything else in an answer stays as it is described here.\n";
        }

        /// <summary>What is asked of an attacker, with the numbers of this battle: facts and the rule, and no word on how to attack.</summary>
        private static string Attacker(JObject n, bool retreat)
        {
            string N(string k, double usual) => Js.N(Js.Num(n[k]) is double v && !double.IsNaN(v) ? v : usual);
            var usually = new BattleAttackNumbers();
            string after = N("idle_after", usually.IdleAfter), lost = N("idle_losses", usually.IdleLosses), men = N("enough_men", usually.EnoughMen), run = N("retreat_men", usually.RetreatMen), near = N("nearer", usually.Nearer),
                most = N("wait_most", usually.WaitMost), waits = N("waits_most", usually.WaitsMost), again = N("asks_again", usually.AsksAgain);
            string or = retreat ? " or a retreat" : "", neither = retreat ? "neither an attack nor a retreat" : "no attack", does = retreat ? "attacks or retreats" : "attacks";
            return "You are the attacker\n"
                + "- Your side came to fight, and the other side needn't come to you. Waiting takes no field. You attack and try to take it" + (retreat ? ", or you retreat" : "") + ". What you do before an attack, such as gathering men, falling back or shooting, is there to prepare one. Pulling back and standing until they come counts as standing idle, not as preparing an attack.\n"
                + "- You stand idle when for " + after + " s no attack was under way with at least " + men + "% of your men on the field, and the other side lost less than " + lost + "% of all its men in that time. An attack is under way in a formation that is in contact, "
                + "whose order is a charge, an advance, a \"storm\" or a \"strike\", or that takes a ram or a tower along. In a written order the step it is in counts. A march to a place at least " + near + " m nearer to their closest formation than it stands is no attack: "
                + "it only stops the count while it lasts" + (retreat ? ", and so does a retreat of at least " + run + "% of your men" : "") + ".\n"
                + "- When you stand idle, you are woken and asked for an attack" + or + ". " + (retreat ? "An answer retreats when after it at least " + run + "% of your men on the field are on a \"retreat\"; the others can cover them. " : "")
                + (waits == "0" ? "" : "Instead you can wait: \"waits\" says what for and for how many seconds, " + most + " at most, and when they are over you are asked again. There can be " + (waits == "1" ? "one such wait" : waits + " such waits") + " until you attack again, or until the other side has lost as much as said above. "
                    + "An answer to such a question that only marches nearer counts as " + (waits == "1" ? "it." : "one of them.")) + "\n"
                + "- An answer to such a question that brings none of this is told so, and " + again + " s later you are asked once more. If that answer brings " + neither + ", the game's own AI takes your army over. It leads until an answer of yours " + does + ".";
        }

        /// <summary>The written orders that are always there, from the module's own code: what each needs, does and can be set to.</summary>
        internal static string OurOrders() => OurOrders(BattleWritten.OurNames);
        internal static string OurOrders(IEnumerable<string> names)
        {
            var sb = new StringBuilder();
            foreach (string name in names)
            {
                BattleWritten w = BattleWritten.Ours(name);
                sb.Append(sb.Length > 0 ? "\n" : "").Append("- \"").Append(w.Name).Append("\"").Append(w.Needs.Count > 0 ? ", with " + string.Join(" and ", w.Needs.Select(n => "\"" + n + "\"")) : "").Append(": ").Append(w.Does).Append('.');
                foreach (KeyValuePair<string, BattleSetting> s in w.Settings)
                    sb.Append("\n  - ").Append(s.Key).Append(": ").Append(Js.N(s.Value.Value, 2)).Append(" (").Append(Js.N(s.Value.Min, 2)).Append(" to ").Append(Js.N(s.Value.Max, 2)).Append(") ").Append(s.Value.Says);
            }
            return sb.ToString();
        }

        /// <summary>
        /// One message of a battle's conversation and what came back. The conversation goes on from its last answer: a message that got none is left out of it (a fork from just after that
        /// answer), and one that never had an answer is begun anew.
        /// </summary>
        private CallResult Call(Job job, string name, string message, List<byte[]> pictures, int thinkingCap, int longest, Func<string> notNow)
        {
            Talk talk = job.Talk;
            string session, forkAt = null, forkTo = null;
            bool resume;
            lock (_gate)
            {
                if (job.Dead) return new CallResult { Error = "cancelled" };
                if (!job.Session)
                {
                    if (NoMore(talk) is string no) return new CallResult { Error = no };
                    talk.Calls++;
                }
                if (talk.SystemFile == null || !File.Exists(talk.SystemFile))
                {
                    string text = _role.Instructions(_c.Language, job.Battle), path = Path.Combine(job.Battle.Folder, "instructions.md");
                    Disk.Replace(path, text);
                    talk.SystemFile = path;
                }
                if (!talk.Started || (talk.Dirty && talk.LastUuid == null)) { talk.SessionId = Guid.NewGuid().ToString(); talk.Started = false; }
                resume = talk.Started;
                session = talk.SessionId;
                if (resume && talk.Dirty) { forkAt = talk.LastUuid; forkTo = Guid.NewGuid().ToString(); }
                talk.Dirty = true;
                talk.Save();
            }
            string dir = Path.Combine(job.Battle.Folder, "talk");
            Disk.Keep("The call's folder", () => Directory.CreateDirectory(dir));
            Disk.Record(Path.Combine(dir, name + "-message.txt"), message);
            for (int i = 0; pictures != null && i < pictures.Count; i++) { byte[] png = pictures[i]; Disk.Keep("The call's picture", () => File.WriteAllBytes(Path.Combine(dir, name + "-picture" + (i == 0 ? "" : (i + 1).ToString()) + ".png"), png)); }
            var tools = new BattleTools(job.Battle, _c, () => job.Battle.Map(), notNow, Say, job.Cancel.Token) { Keep = Path.Combine(dir, name + "-questions.txt") };
            double before = job.Clock.Elapsed.TotalSeconds;
            CallResult r = Claude.Run(_exe, talk.SystemFile, message, _c.Model, _c.Effort, _root, false, longest, thinkingCap, session, resume, job.Cancel.Token, tools, Env, _c.StallSeconds, forkAt, forkTo, pictures);
            string barred = Barred(r), near = barred == null ? Near(r.Raw, _c.UsageMost) : null;
            lock (_gate)
            {
                double cost = r.Cost;
                if (barred != null)
                {
                    // neither the next wake nor a session can do better, and each try would only knock at the same door
                    _blocked = barred;
                    if (r.Ok) { r.Ok = false; r.Error = barred; }
                    if (job.Session) Say(barred); else Stop(talk, barred);
                }
                else if (near != null)
                {
                    // an answer that has come is paid for and counts; no further call follows it
                    _blocked = near;
                    if (job.Session) Say(near); else Stop(talk, near);
                }
                if (!r.Ok && !job.Dead && !job.Session) Failed(talk, Why(r));
                if (!job.Dead)
                {
                    if (r.Ok)
                    {
                        // what a carried-on session reports as its cost is the whole session's
                        cost = resume ? Math.Max(0, r.Cost - talk.CostSoFar) : r.Cost;
                        talk.CostSoFar = Math.Max(r.Cost, talk.CostSoFar);
                        double api = r.ApiMs;
                        if (resume && r.ApiMs >= talk.ApiMsSoFar) r.ApiMs -= talk.ApiMsSoFar;
                        talk.ApiMsSoFar = Math.Max(api, talk.ApiMsSoFar);
                        if (forkTo != null) talk.SessionId = forkTo;
                        talk.Started = true;
                        talk.Dirty = false;
                        talk.LastUuid = r.LastUuid ?? talk.LastUuid;
                        talk.Tokens = r.LastContext;
                        if (!job.Session) { talk.Answers++; talk.LastTold = Math.Max(talk.LastTold, job.Wake); talk.CrossingsOwed = job.Owes; }
                    }
                    talk.Save();
                }
                LogCall(job, name, message.Length, pictures?.Count ?? 0, tools.Asked, r, cost, before, resume, forkTo != null);
            }
            if (!string.IsNullOrEmpty(r.Text)) Disk.Record(Path.Combine(dir, name + "-reply.txt"), r.Text);
            if (!string.IsNullOrEmpty(r.ThinkingText)) Disk.Record(Path.Combine(dir, name + "-thinking.txt"), r.ThinkingText);
            if (!r.Ok) Disk.Record(Path.Combine(dir, name + "-failed.txt"), (r.Error ?? "") + "\n\n" + r.ErrorOutput + "\n\n" + r.Raw);
            return r;
        }

        private void LogCall(Job job, string name, int chars, int pictures, int looks, CallResult r, double cost, double before, bool resumed, bool forked)
        {
            var line = new JObject
            {
                ["at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), ["battle"] = job.Battle.Name, ["campaign"] = job.Talk.Campaign, ["kind"] = job.Session ? "session" : job.Kind, ["call"] = name, ["wake"] = job.Session ? null : (JToken)job.Wake,
                ["ok"] = r.Ok, ["problem"] = r.Error, ["given_up"] = job.Dead ? true : null, ["model"] = _c.Model, ["effort"] = _c.Effort, ["seconds"] = Math.Round(r.Seconds, 2), ["waited_before"] = Math.Round(before, 2), ["api_ms"] = r.ApiMs, ["ttft_ms"] = r.TtftMs,
                ["answer_began_ms"] = Math.Round(r.FirstTextMs), ["turns"] = r.Turns, ["looks"] = looks, ["tokens_in"] = r.InTokens, ["tokens_out"] = r.OutTokens, ["thinking"] = r.Thinking, ["cache_read"] = r.CacheRead, ["cache_write"] = r.CacheWrite,
                ["cache_write_1h"] = r.CacheWrite1h, ["context_tokens"] = r.LastContext, ["cost_usd_list"] = Math.Round(cost, 5), ["message_chars"] = chars, ["pictures"] = pictures, ["session"] = job.Talk.SessionId, ["resumed"] = resumed, ["forked"] = forked ? true : null
            };
            foreach (JProperty p in line.Properties().Where(p => p.Value is JValue { Value: null }).ToList()) p.Remove();
            Disk.Keep("The calls' record", () => Disk.Append(Path.Combine(_root, "calls.jsonl"), line.ToString(Formatting.None) + "\n"));
        }

        /// <summary>
        /// The plan of the realm's agent, out of the folder the module names (contract battle-word, section 1): what it has really written, or that there is none. Null where the realm has no
        /// agent. A wake from before 0.45.0 names a file in that folder instead.
        /// </summary>
        private string Plan(Battle b)
        {
            string folder = Js.Str(b.About["plan_folder"]), file = Js.Str(b.About["plan_file"]);
            if (string.IsNullOrWhiteSpace(folder)) folder = string.IsNullOrWhiteSpace(file) ? null : Path.GetDirectoryName(file.Trim());
            if (string.IsNullOrWhiteSpace(folder)) return null;
            if (!Path.IsPathFullyQualified(folder)) { Say("the realm's plan isn't read: \"" + folder + "\" is no full path"); return null; }
            Dictionary<string, string> names = (b.About["names"] as JObject)?.Properties().Where(p => Js.Str(p.Value) != null).ToDictionary(p => p.Name, p => Js.Str(p.Value));
            string plan = BattlePlan.Read(folder, b.Hours, Js.Str(b.About["load"]), new[] { "place", "place_id", "leader", "leader_id" }.Select(k => Js.Str(b.About[k])), names);
            if (plan == BattlePlan.Unreadable) Say("the plan of the realm's agent can't be read: " + folder);
            return plan;
        }

        // ---------- the memory, and the session after a battle ----------

        internal static string SafeName(string campaign)
        {
            string s = new string((campaign ?? "").Trim().Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' ? c : '_').ToArray()).Trim();
            return s.Length == 0 ? "test" : s.Length > 80 ? s.Substring(0, 80) : s;
        }

        private BattleMemory Memory(Battle b) => new BattleMemory(Path.Combine(_root, "memory", SafeName(b.About["campaign"] != null || _talk?.Campaign == null ? b.Campaign : _talk.Campaign)));

        private string Opening(BattleMemory m)
        {
            string text = "";
            Kept(() => text = _role.Opening(m));
            return text;
        }

        private void Kept(Action act)
        {
            try { act(); }
            catch (Exception e) { Say("the memory could not be read or written: " + e.Message); }
        }

        /// <summary>The battle is over: if the agent answered in it at least once, it now waits for its session.</summary>
        private void Over()
        {
            if (_talk.Over) return;
            _overSeen = _lastSign = DateTime.UtcNow;
            _battle.ReadTo(int.MaxValue, out _);
            // one that was left while it was loading has nothing to look back at
            bool seen = _battle.Between(-1, int.MaxValue).Any(w => Js.Str(w.Value["kind"]) != "opening");
            if (_talk.Answers > 0 && seen) Kept(() => { BattleMemory m = Memory(_battle); KeepWritten(m, _battle); if (_role.LooksBack) m.BattleOver(_battle.Name); });
            _talk.Over = true;
            _talk.Save();
            _due = true;
            Say("battle " + _battle.Name + " is over" + (!_role.LooksBack ? "" : !seen ? "; the agent was out of it before the armies stood on the field, or it was left while it was loading, so there is no session" : _talk.Answers > 0 ? "" : "; the agent never answered in it, so there is no session"));
        }

        /// <summary>The written orders of its answers in this battle go into its folder now that the battle is over, the last of each name.</summary>
        private void KeepWritten(BattleMemory m, Battle b)
        {
            List<JObject> last = _role.Keeps(WrittenIn(b, int.MaxValue), Answers(b, int.MaxValue)).ToList();
            if (last.Count == 0) return;
            Say("written in battle " + b.Name + ": " + string.Join("; ", m.KeepOrders(last, OrderFault(last, _role == LieutenantRole.One))));
        }

        /// <summary>The written orders of its answers to the wakes before one, the last of each name.</summary>
        private static Dictionary<string, JObject> WrittenIn(Battle b, int before)
        {
            var last = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            foreach (JObject said in Answers(b, before))
                foreach (JObject w in said["write"] is JObject one ? new[] { one } : Js.Rows(said["write"]))
                    last[(Js.Str(w["name"]) ?? "").Trim()] = WithName(w);
            return last;
        }

        /// <summary>A written order whose name stands only beside its definition gets it into the definition, too: so it is read the same wherever it goes from here (battle-written.name-beside).</summary>
        private static JObject WithName(JObject w)
        {
            if (w["definition"] is not JObject d || Js.Str(d["name"]) != null || Js.Str(w["name"]) is not string name) return w;
            var with = (JObject)w.DeepClone();
            d = (JObject)with["definition"];
            d.Remove("name");
            d.AddFirst(new JProperty("name", name.Trim()));
            return with;
        }

        /// <summary>Its answers to the wakes before one, in their order.</summary>
        private static IEnumerable<JObject> Answers(Battle b, int before)
            => Battle.Numbers(b.Folder).all.Where(k => k < before).Select(n => Js.ReadFile(b.AnswerPath(n), out _)).Where(a => a != null && Js.Yes(a["ok"])).Select(a => a["answer"] as JObject).Where(a => a != null);

        /// <summary>
        /// The battles that wait, when a session for them may still be tried in this run: one attempt after the program's start and one after each battle's end, and none once a usage
        /// limit or a lost sign-in was met. Null when there is none.
        /// </summary>
        private List<string> NextSession(out BattleMemory memory, out bool now)
        {
            memory = null;
            now = false;
            if (_battle == null || !_due || _blocked != null || !_role.LooksBack) return null;
            List<string> waiting = null;
            BattleMemory m = Memory(_battle);
            Kept(() => waiting = m.Waiting.ToList());
            if (waiting == null || waiting.Count == 0) return null;
            memory = m;
            now = (DateTime.UtcNow - _overSeen).TotalSeconds >= SessionDelay;
            return waiting;
        }

        /// <summary>The session for all battles that had none, in the newest one's conversation, while the player is back on the map.</summary>
        private void Sit()
        {
            if (!_game.Runs) return;
            List<string> waiting = NextSession(out BattleMemory memory, out bool now);
            if (waiting == null || !now) return;
            List<Battle> battles = waiting.Select(w => new Battle(Path.Combine(_root, w))).Where(b => Directory.Exists(b.Folder)).ToList();
            _due = false;
            if (battles.Count == 0) { Kept(() => memory.SessionDone(waiting, new JObject(), null)); return; }   // their folders are gone: there is nothing to look back at
            // counted before the call: one broken off by the next battle has cost its call all the same
            Dictionary<string, Talk> talks = battles.ToDictionary(b => b.Name, b => b.Name == _battle.Name ? _talk : Talk.Load(b.Folder));
            List<string> worn = battles.Where(b => talks[b.Name].SessionBegun >= SessionBegunMost).Select(b => b.Name).ToList();
            if (worn.Count > 0)
            {
                Kept(() => memory.SessionDone(worn, new JObject(), null));
                Say("without a session after " + SessionBegunMost + " that were begun, and no longer waiting: " + string.Join(", ", worn));
                battles.RemoveAll(b => worn.Contains(b.Name));
                waiting = waiting.Except(worn).ToList();
                if (battles.Count == 0) return;
            }
            lock (_gate) foreach (Battle b in battles) { talks[b.Name].SessionBegun++; talks[b.Name].Save(); }
            Battle last = battles[battles.Count - 1];
            var job = new Job { Battle = last, Talk = talks[last.Name], Session = true, Kind = "session" };
            job.Task = new Task(() => Guard(job, () =>
            {
                bool held = false;
                try { held = Session(job, waiting, battles, memory); }
                finally { if (!held) lock (_gate) if (!job.Dead) NotHeld(job, battles, memory); }
            }), TaskCreationOptions.LongRunning);
            Begin(job);
        }

        /// <summary>An attempt that failed counts for each of its battles; at the second one a battle stays without a session and no longer waits. One broken off by a battle doesn't count here, and one that met a usage limit not at all.</summary>
        private void NotHeld(Job job, List<Battle> battles, BattleMemory memory)
        {
            var leave = new List<string>();
            foreach (Battle b in battles)
            {
                Talk t = b.Name == job.Battle.Name ? job.Talk : Talk.Load(b.Folder);
                if (_blocked != null) { t.SessionBegun--; t.Save(); continue; }
                t.SessionTries++;
                t.Save();
                if (t.SessionTries >= SessionMost) leave.Add(b.Name);
            }
            if (_blocked != null) { Say("the session waits for the next start: " + _blocked); return; }
            if (leave.Count == 0) { Say("one more attempt at this session is made after the next battle or the next start"); return; }
            Kept(() => memory.SessionDone(leave, new JObject(), null));
            Say("without a session after " + SessionMost + " attempts, and no longer waiting: " + string.Join(", ", leave));
        }

        private bool Session(Job job, List<string> waiting, List<Battle> battles, BattleMemory memory)
        {
            foreach (Battle b in battles) b.ReadTo(int.MaxValue, out _);
            string message = After.Compose(battles, job.Battle, !job.Talk.Started ? Opening(memory) : null, job.Talk.Started);
            Say("the session for " + string.Join(", ", waiting) + " begins");
            CallResult r = Call(job, "session", message, null, _c.PlanThinkingCap, _c.SessionSeconds, () => "The battle is over.");
            if (job.Dead) return false;
            if (!r.Ok) { Say("the session failed: " + Why(r)); return false; }
            JObject answer = Reply.Read(r.Text, out string fault);
            if (answer == null && _blocked != null) return false;
            if (answer == null)
            {
                r = Call(job, "session-b", "Your answer could not be read: " + fault + ". Write it again: one JSON object and nothing else.", null, _c.ThinkingCap, _c.SessionSeconds, () => "The battle is over.");
                if (job.Dead) return false;
                answer = r.Ok ? Reply.Read(r.Text, out fault) : null;
                if (answer == null) { Say("the session failed: " + (r.Ok ? "its answer could not be read twice: " + fault : Why(r))); return false; }
            }
            lock (_gate)
            {
                if (job.Dead) return false;
                if (answer["orders"] == null && answer["write"] != null) answer["orders"] = answer["write"];   // the name a battle's answer has for the same thing
                if (answer["orders"] is JObject single) answer["orders"] = new JArray(single);
                if (answer["orders"] is JArray list) answer["orders"] = new JArray(list.Select(o => o is JObject w ? WithName(w) : o.DeepClone()));
                // first the words for the realm's agent: once the session counts as done nobody asks for them again
                List<ReportWords> words = Reports.Read(answer, Reports.Of(battles));
                foreach (ReportWords w in words) Put(Path.Combine(battles.First(b => b.Name == w.Battle).Folder, "report.json"), ReportFile(w));
                if (words.Count > 0) Say("words for the realm's agent on " + string.Join(", ", words.Select(w => w.Battle)));
                List<string> lines = memory.SessionDone(waiting, answer, OrderFault(Js.Rows(answer["orders"])));
                Say("the session for " + string.Join(", ", waiting) + " is done in " + Js.N(job.Clock.Elapsed.TotalSeconds) + " s" + (lines.Count > 0 ? ": " + string.Join("; ", lines) : ""));
                _lastSign = DateTime.UtcNow;
                return true;
            }
        }

        private static string ReportFile(ReportWords w)
        {
            var o = new JObject { ["battle"] = w.Battle };
            if (w.Why != null) o["why"] = w.Why;
            if (w.Next != null) o["next"] = w.Next;
            o["at"] = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
            return o.ToString(Formatting.None);
        }

        /// <summary>
        /// The check of a written order: the module's own, which will read it again when a battle opens, and with it that the definition bears the name it is given under and takes none
        /// of the names that are always there. Null for no fault.
        /// </summary>
        internal static Func<string, string> OrderFault(IEnumerable<JObject> given, bool mine = false)
        {
            List<JObject> left = given.ToList();   // asked about in their order, so the same definition under two names is told apart
            return text =>
            {
                JObject d = Js.Parse(text), entry = left.FirstOrDefault(g => JToken.DeepEquals(g["definition"], d));
                if (entry != null) left.Remove(entry);
                BattleWritten w = BattleWritten.Read(text, out List<string> faults);
                if (mine) faults.AddRange(BattleWritten.NotOnMySide(w));
                if (w == null || faults.Count > 0) return string.Join("; ", faults);
                if (BattleWritten.Ours(w.Name) != null) return "one of the orders that are always there has that name";
                return entry == null || BattleText.Same(Js.Str(entry["name"]), w.Name) ? null : "its definition calls it \"" + w.Name + "\"";
            };
        }

        // ---------- one wake by hand, and the log ----------

        /// <summary>Answers one wake file and ends: for trying things by hand.</summary>
        internal JObject Once(string wakeFile)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(wakeFile));
            Match m = Regex.Match(Path.GetFileName(wakeFile), @"^wake-(\d+)\.json$", RegexOptions.IgnoreCase);
            if (!m.Success) throw new ArgumentException("the file is no wake-<n>.json");
            _battle = new Battle(folder);
            _talk = Talk.Load(folder);
            int n = int.Parse(m.Groups[1].Value);
            Start(n);
            _job.Task.Wait();
            _job = null;
            return Js.ReadFile(_battle.AnswerPath(n), out _);
        }

        /// <summary>For tests: waits until the work under way is done.</summary>
        internal bool Settle(double seconds) { Job j = _job; return j == null || j.Task.Wait(TimeSpan.FromSeconds(seconds)); }

        internal void Say(string line)
        {
            _echo?.Invoke(line);
            byte[] b = new UTF8Encoding(false).GetBytes(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " room: " + line.Replace("\r", "").Replace("\n", "\n    ") + "\r\n");
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    Directory.CreateDirectory(_root);
                    using var fs = new FileStream(Path.Combine(_root, "log.txt"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);   // the module writes its own lines into it
                    fs.Write(b, 0, b.Length);
                    return;
                }
                catch (Exception e) when (Disk.Refused(e)) { Thread.Sleep(20 * (i + 1)); }
            }
        }
    }
}
