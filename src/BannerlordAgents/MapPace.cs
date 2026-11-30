using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace BannerlordAgents
{
    /// <summary>
    /// Module 0.26.0 (Nov 28): the map's pace while the agents sleep. In a test run with nobody playing (C0, C1, C2) the campaign map runs at map_speed_asleep
    /// (4: the game's own fast-forward) while no agent is awake, and at map_speed (0.5) from the moment one is until its answer is carried out. So an answer takes the
    /// same in-game hours as at the steady pace, the agent's pictures are as fresh, and only the hours in which no agent would act go by faster.
    ///
    /// The map keeps the steady pace while any of these holds (Decide, in this order):
    /// 1. the newest hour copied is not yet through the helper's order rules and its reports (a wake is decided in the reports, and its poke written there);
    /// 2. orders handed to the game's thread wait to be carried out;
    /// 3. the helper is writing something for a war room (a review's briefing, a fresh book);
    /// 4. a live agent's poke waits for its answer (unless no war room has been at work for two minutes since: it is stopped, and nothing will answer);
    /// 5. a war room is at work (its busy mark; since war room 0.22.5 held from the moment it takes up a wake, review or chronicle until its answer file is written);
    /// 6. an answer file waits in a live agent's orders folder;
    /// 7. the hour a war room set for its next strategy review or chronicle has come (autopilot\due\(realm).json, war room 0.22.5).
    /// 1 to 4 are read live on the game's thread every frame; 5 to 7 by a watcher thread ten times a second, from the war rooms of this load's live agents only (a war room
    /// of an agent switched off for the run keeps running, with its old review hours). The chronicler counts in 5 and 7 unless chronicler_awake is off.
    /// The fast pace never moves the map more than a quarter of an in-game hour in one frame (a hitch then runs at the steady pace's share of it at least).
    ///
    /// Module 0.27.8 (Nov 30, run 20261130-0840-C2: even at the steady pace the helper fell ten in-game hours behind the game with 1,165 jobs waiting, so orders and
    /// wakes came from hours long gone, and the run's stop save lost its orders): in any test run nobody plays (Brakes) the map holds still while the helper is
    /// BrakeOn in-game hours or more behind with its order rules or its reports, until it is back within BrakeOff (HoldFor).
    /// </summary>
    internal static class MapPace
    {
        // ---------- why the map keeps the steady pace ----------

        public const int Asleep = 0, HourReport = 1, OrdersIn = 2, Writing = 3, PokeOut = 4, WarRoomAtWork = 5, AnswerWaiting = 6, HourDue = 7, HeldForHelper = 8;

        /// <summary>Each reason in words, by its number (the run's day lines, the autopilot's status).</summary>
        public static readonly string[] Why =
        {
            "asleep", "the hour's report", "orders going in", "a write for a war room", "a poke waiting for its answer", "a war room at work", "an answer waiting to be read",
            "a review or chronicle hour come", "held for the helper"
        };

        /// <summary>Game's thread, every hour (Run): a test run is going with nobody playing; the map then waits for the helper (0.27.8).</summary>
        public static volatile bool Brakes;

        /// <summary>The helper's lag, in in-game hours, at which the map holds still, and the lag it holds until (0.27.8).</summary>
        internal const double BrakeOn = 2, BrakeOff = 0.5;

        /// <summary>Is the map held for the helper, given whether it was and how far behind the helper is (pure, for the smoke test).</summary>
        internal static bool HoldFor(bool held, double behind) => held ? behind > BrakeOff : behind >= BrakeOn;

        private static bool _held;
        private static double _heldBehind;

        /// <summary>The game's own pace moves the map 0.3 in-game hours a real second (18 a minute); the fast pace's most in one frame is a quarter of an hour.</summary>
        internal const double HoursPerRealSecond = 0.3, MostHoursInAFrame = 0.25;

        /// <summary>A poke no war room takes up for this long (its war room stopped) no longer holds the map at the steady pace.</summary>
        internal static readonly long LostAfterTicks = Stopwatch.Frequency * 120;

        /// <summary>Game's thread, every hour (Run): a test run is going with nobody playing, and map_speed_asleep is above map_speed.</summary>
        public static volatile bool Allowed;

        /// <summary>
        /// The reason the map keeps the steady pace now, or Asleep. Pure (the smoke test checks it); Awake feeds it the live values. posted, decided and published are the
        /// helper's hours (Background); reports: the helper has a reporting lane (always in the game); due: the earliest hour a war room set (NaN: none); now: the in-game hour.
        /// </summary>
        internal static int Decide(double posted, double decided, double published, bool reports, bool ordersIn, int writes, int pokesOut, bool pokeLost, bool busy, bool answerWaiting,
                                   double due, double now)
        {
            if (!double.IsNaN(posted))
            {
                if (double.IsNaN(decided) || decided < posted - 1e-6) return HourReport;
                if (reports && (double.IsNaN(published) || published < posted - 1e-6)) return HourReport;
            }
            if (ordersIn) return OrdersIn;
            if (writes > 0) return Writing;
            if (pokesOut > 0 && !pokeLost) return PokeOut;
            if (busy) return WarRoomAtWork;
            if (answerWaiting) return AnswerWaiting;
            if (!double.IsNaN(due) && !double.IsNaN(now) && now >= due - 1e-6) return HourDue;
            return Asleep;
        }

        /// <summary>The share of the game's own pace for one frame: steady, or fast held to the most hours a frame (pure, for the smoke test).</summary>
        internal static double Share(int why, double steady, double fast, float realDt)
        {
            if (why != Asleep || !(fast > steady)) return steady;
            double k = fast;
            if (realDt > 0) k = Math.Min(k, Math.Max(steady, MostHoursInAFrame / HoursPerRealSecond / realDt));
            return k;
        }

        /// <summary>The live reason, game's thread (no allocation).</summary>
        private static int Awake(double nowHours) =>
            Decide(Background.PostedHours, Background.DecidedHours, Background.PublishedHours, Background.Publisher != null, !Background.ToMain.IsEmpty || Background.UrgentBusy, Writes.Open,
                   _pokesOut, _pokeLost, _busy, _answerWaiting, BitConverter.Int64BitsToDouble(Interlocked.Read(ref _dueBits)), nowHours);

        /// <summary>
        /// Game's thread, every map frame (GameHooks.MapSpeedPatch, in front of the game's map clock): the share of the game's own pace for this frame. playing: the clock
        /// is in one of the play modes (at fast-forward the game's own fast-forward stays as it is); running: it moves this frame. No allocation.
        /// </summary>
        public static double Factor(float realDt, double nowHours, bool playing, bool running)
        {
            double steady = Settings.MapSpeed, fast = Settings.MapSpeedAsleep;
            // 0.27.8: the map waits for the helper
            if (Brakes && playing)
            {
                double behind = Math.Max(Background.OrdersBehind, Background.ReportsBehind);
                bool was = _held;
                _held = HoldFor(_held, behind);
                if (_held != was)
                {
                    if (_held) { _dayHolds++; Diag.Count("pace:held for the helper"); }
                    Diag.Event("pace", _held ? "held for the helper" : "going again", new { behind = Math.Round(behind, 2) });
                }
                if (_held)
                {
                    _heldBehind = behind;
                    if (realDt > 0 && realDt < 5) _dayHeldS += realDt;
                    _now = HeldForHelper;
                    return 0;
                }
            }
            else _held = false;
            if (!Allowed || !playing || !(fast > steady))
            {
                _now = -1;
                return steady;
            }
            int why = Awake(nowHours);
            double k = Share(why, steady, fast, realDt);
            if (running && realDt > 0 && realDt < 5)
            {
                double h = HoursPerRealSecond * realDt * k;
                if (why == Asleep) { _dayFastS += realDt; _dayFastH += h; }
                else { _daySteadyS += realDt; _daySteadyH += h; _dayWhyS[why] += realDt; }
                if ((why == Asleep) != _wasFast) { _daySwitches++; _wasFast = why == Asleep; }
            }
            _now = why;
            return k;
        }

        // ---------- what the helper tells it ----------

        private static volatile int _pokesOut;
        private static long _pokeTicks;
        private static volatile string[] _ordersDirs = new string[0];
        // the live agents' realms: only their war rooms' marks count (a war room of an agent switched off for this run keeps running, with its old review hours)
        private static volatile HashSet<string> _liveRealms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Helper thread, after a poke is written (newPoke), an agent's orders folder is read, or a load: how many live agents' pokes wait for their answer, and the live
        /// agents' orders folders the watcher looks into.
        /// </summary>
        public static void NotePokes(bool newPoke = false)
        {
            int n = 0;
            var dirs = new List<string>();
            var realms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RealmAgent a in Agents.All)
            {
                if (a == null || a.Realm == null || !a.On || a.Config.IsLieutenant) continue;
                if (a.Channel.AwaitingAnswer) n++;
                realms.Add(a.Realm);
                if (!string.IsNullOrEmpty(a.Config.ChannelDir)) dirs.Add(Path.Combine(a.Config.ChannelDir, "orders"));
            }
            if (newPoke) Interlocked.Exchange(ref _pokeTicks, Stopwatch.GetTimestamp());
            _ordersDirs = dirs.ToArray();
            _liveRealms = realms;
            _pokesOut = n;
        }

        // ---------- the watcher: the war rooms' marks ----------

        private static volatile bool _busy, _answerWaiting, _pokeLost;
        private static long _dueBits = BitConverter.DoubleToInt64Bits(double.NaN);
        private static Thread _watcher;
        private static long _lastBusy;
        private static bool _lostSaid;

        internal sealed class Mark
        {
            public long Written;
            public int Pid;
            public string Realm;
            public bool Chronicle, Other;
            public double Review = double.NaN, Chron = double.NaN;
        }

        private static readonly Dictionary<string, Mark> Marks = new Dictionary<string, Mark>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, KeyValuePair<long, bool>> AliveSeen = new Dictionary<int, KeyValuePair<long, bool>>();

        /// <summary>Starts the watcher once (game's thread, when a run allows the fast pace).</summary>
        public static void EnsureWatcher()
        {
            if (_watcher != null) return;
            _watcher = new Thread(Watch) { IsBackground = true, Name = "Bannerlord Agents pace watcher", Priority = ThreadPriority.BelowNormal };
            _watcher.Start();
        }

        private static void Watch()
        {
            try { Cpu.MakeCurrentThreadBackground(); }
            catch (Exception e) { Diag.Swallowed("the pace watcher's thread placement", e); }
            while (true)
            {
                try { if (Allowed) Look(); }
                catch (Exception e) { Diag.Swallowed("the pace watcher's look at the war rooms", e); }
                Thread.Sleep(100);
            }
        }

        /// <summary>
        /// One look (watcher thread): the due hours first, then the busy marks, then the orders folders, so a war room's steps (busy mark, next due hour, answer file, busy
        /// mark gone) are never all missed between two of them.
        /// </summary>
        internal static void Look()
        {
            long now = Stopwatch.GetTimestamp();
            string root = Paths.Root;
            double due = double.NaN;
            HashSet<string> live = _liveRealms;
            foreach (Mark m in Read(Path.Combine(root, "autopilot", "due")))
            {
                if (!live.Contains(m.Realm) || !IsAlive(m.Pid, now)) continue;
                due = Earlier(due, m.Review);
                if (Settings.ChroniclerAwake) due = Earlier(due, m.Chron);
            }
            bool busy = false;
            foreach (Mark m in Read(Path.Combine(root, "autopilot", "busy")))
                if (live.Contains(m.Realm) && IsAlive(m.Pid, now) && (m.Other || (m.Chronicle && Settings.ChroniclerAwake))) busy = true;
            bool waiting = false;
            foreach (string d in _ordersDirs)
            {
                try
                {
                    if (Directory.Exists(d) && Directory.EnumerateFiles(d, "*.json").Any()) { waiting = true; break; }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (busy) _lastBusy = now;
            bool lost = false;
            if (_pokesOut > 0)
            {
                long since = Math.Max(Interlocked.Read(ref _pokeTicks), _lastBusy);
                lost = since > 0 && now - since > LostAfterTicks;
                if (lost && !_lostSaid)
                {
                    _lostSaid = true;
                    Diag.Alarm("pace_poke_untaken", "A poke has waited two minutes with no war room at work: the map no longer keeps the steady pace for it (is the war room running?).");
                }
            }
            if (!lost) _lostSaid = false;
            Interlocked.Exchange(ref _dueBits, BitConverter.DoubleToInt64Bits(due));
            _answerWaiting = waiting;
            _busy = busy;
            _pokeLost = lost;
        }

        /// <summary>What the last look and the helper found (the smoke test reads them).</summary>
        internal static bool BusyNow => _busy;
        internal static bool AnswerWaitingNow => _answerWaiting;
        internal static bool PokeLostNow => _pokeLost;
        internal static double DueNow => BitConverter.Int64BitsToDouble(Interlocked.Read(ref _dueBits));
        internal static int PokesOut => _pokesOut;

        private static double Earlier(double a, double b) => double.IsNaN(b) ? a : double.IsNaN(a) ? b : Math.Min(a, b);

        /// <summary>The marks in one folder, each read again only when its file changed.</summary>
        private static List<Mark> Read(string dir)
        {
            var list = new List<Mark>();
            string[] files;
            try { files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.json") : new string[0]; }
            catch (IOException) { return list; }
            catch (UnauthorizedAccessException) { return list; }
            foreach (string f in files)
            {
                long written;
                try { written = File.GetLastWriteTimeUtc(f).Ticks; }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                if (!Marks.TryGetValue(f, out Mark m) || m.Written != written)
                {
                    m = Parse(f, written);
                    if (m == null) continue;
                    Marks[f] = m;
                }
                list.Add(m);
            }
            if (Marks.Count > 64) foreach (string gone in Marks.Keys.Where(k => !File.Exists(k)).ToList()) Marks.Remove(gone);
            return list;
        }

        /// <summary>A busy mark ({"pid","kind","kinds"}) or a due mark ({"pid","review","chronicle"}); null when it cannot be read now (it is being swapped in).</summary>
        internal static Mark Parse(string file, long written)
        {
            string text;
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs)) text = r.ReadToEnd();
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            Newtonsoft.Json.Linq.JObject o;
            try { o = Newtonsoft.Json.Linq.JObject.Parse(text); }
            catch (Newtonsoft.Json.JsonException) { return null; }
            // the realm is the file's name, as the war room names it (its poke's realm)
            var m = new Mark { Written = written, Pid = (int?)o["pid"] ?? 0, Realm = Path.GetFileNameWithoutExtension(file) };
            var kinds = new List<string>();
            if (o["kinds"] is Newtonsoft.Json.Linq.JArray ks) kinds.AddRange(ks.Select(k => (string)k ?? ""));
            else if (o["kind"] != null) kinds.Add((string)o["kind"] ?? "");
            m.Chronicle = kinds.Any(k => k == "chronicle");
            m.Other = kinds.Any(k => k != "chronicle");
            m.Review = Hours(o["review"]);
            m.Chron = Hours(o["chronicle"]);
            return m;
        }

        private static double Hours(Newtonsoft.Json.Linq.JToken t) =>
            t == null || t.Type == Newtonsoft.Json.Linq.JTokenType.Null ? double.NaN : t.Type == Newtonsoft.Json.Linq.JTokenType.Float || t.Type == Newtonsoft.Json.Linq.JTokenType.Integer ? (double)t : double.NaN;

        /// <summary>Is the process that wrote a mark still running? Asked again every two seconds at most.</summary>
        private static bool IsAlive(int pid, long now)
        {
            if (pid <= 0) return false;
            if (AliveSeen.TryGetValue(pid, out KeyValuePair<long, bool> seen) && now - seen.Key < Stopwatch.Frequency * 2) return seen.Value;
            bool alive;
            try
            {
                using (Process p = Process.GetProcessById(pid)) alive = !p.HasExited;
            }
            catch (ArgumentException) { alive = false; }
            catch (InvalidOperationException) { alive = false; }
            catch (System.ComponentModel.Win32Exception) { alive = true; }
            AliveSeen[pid] = new KeyValuePair<long, bool>(now, alive);
            return alive;
        }

        // ---------- the day's tally (game's thread) ----------

        private static double _dayFastS, _daySteadyS, _dayFastH, _daySteadyH, _dayHeldS;
        private static int _daySwitches, _dayHolds;
        private static bool _wasFast;
        private static readonly double[] _dayWhyS = new double[9];
        private static int _now = -1;

        /// <summary>The pace now, in words (the autopilot's status).</summary>
        public static string Status => _now == HeldForHelper ? "held: the helper is " + Text.D((float)_heldBehind) + " in-game hours behind"
                                      : _now < 0 ? (Settings.MapSpeedAsleep > Settings.MapSpeed ? "steady (no run with nobody playing)" : "steady (map_speed_asleep off)")
                                      : _now == Asleep ? "fast" : "steady: " + Why[_now];

        /// <summary>The day so far, and a fresh one (game's thread, at the run's day line); null when the fast pace is off.</summary>
        public static PaceDay TakeDay()
        {
            PaceDay d = null;
            if (Settings.MapSpeedAsleep > Settings.MapSpeed || _dayHeldS > 0)
            {
                d = new PaceDay
                {
                    Allowed = Allowed, Steady = Settings.MapSpeed, Fast = Settings.MapSpeedAsleep, ChroniclerAwake = Settings.ChroniclerAwake,
                    FastSeconds = Math.Round(_dayFastS, 1), SteadySeconds = Math.Round(_daySteadyS, 1), FastHours = Math.Round(_dayFastH, 2), SteadyHours = Math.Round(_daySteadyH, 2),
                    Switches = _daySwitches, HeldSeconds = Math.Round(_dayHeldS, 1), Holds = _dayHolds
                };
                for (int i = 1; i < _dayWhyS.Length; i++) if (_dayWhyS[i] > 0) d.SteadyBecause[Why[i]] = Math.Round(_dayWhyS[i], 1);
            }
            _dayFastS = _daySteadyS = _dayFastH = _daySteadyH = 0;
            _daySwitches = _dayHolds = 0;
            _dayHeldS = 0;
            Array.Clear(_dayWhyS, 0, _dayWhyS.Length);
            return d;
        }

        /// <summary>The run's setup line for the pace.</summary>
        public static string SetupText() =>
            Settings.MapSpeedAsleep > Settings.MapSpeed
                ? "dynamic: the map at " + Settings.MapSpeed.ToString("0.###", Text.Inv) + " of the game's own pace while an agent is awake, at " + Settings.MapSpeedAsleep.ToString("0.###", Text.Inv)
                  + " while every agent sleeps (nobody playing only); the chronicler " + (Settings.ChroniclerAwake ? "counts as awake" : "does not count")
                : "steady: the map at " + Settings.MapSpeed.ToString("0.###", Text.Inv) + " of the game's own pace";
    }

    /// <summary>The map's pace over a run's day (0.26.0): real seconds and in-game hours at each pace, the switches between them, and why it stayed steady.</summary>
    internal sealed class PaceDay
    {
        public bool Allowed, ChroniclerAwake;
        public double Steady, Fast, FastSeconds, SteadySeconds, FastHours, SteadyHours;
        public int Switches;
        /// <summary>0.27.8: real seconds the map held still for the helper, and how many times.</summary>
        public double HeldSeconds;
        public int Holds;
        public Dictionary<string, double> SteadyBecause = new Dictionary<string, double>();
    }
}
