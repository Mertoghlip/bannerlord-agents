using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.Battle
{
    /// <summary>A question the agent asks while it writes its answer: the field as it is now, one formation man by man, or what can be seen from some spots.</summary>
    internal sealed class BattleAsk
    {
        public string Id, What, Name;
        public SpotQuestion Spots;
        /// <summary>A line that is only asked about (contract battle-lines, section 4), as the order that would give it; or why it can't be read.</summary>
        public BattleOrder Line;
        public string LineFault;
        /// <summary>When it was read: one that is older than the room waits is worth nothing any more.</summary>
        public DateTime At = DateTime.UtcNow;
    }

    /// <summary>What a look file brings back about spots (contract battle-spots).</summary>
    internal sealed class BattleSpotsTold
    {
        public string Id, Why;
        public BattleMoment Moment;
        public BattleSpotMen For, From;
        /// <summary>How far the formations asked about can shoot (m), by name.</summary>
        public Dictionary<string, double> Reach;
        public List<SpotRow> Spots;
        public int Lines, Frames;
        public double Ms;
    }

    /// <summary>The formation that shall stand on a spot: its men, the room one takes in a rank and from rank to rank, how far they shoot, how fast they march in line, how high their eyes stand.</summary>
    internal sealed class BattleSpotMen
    {
        public int Men;
        public double File, Rank, Range, Pace, Eye, Width;
        public double[] At;
    }

    internal sealed class BattleOver
    {
        public double T;
        public string Result, Recording;
        /// <summary>What became of the retreat of its whole army, for the look back; null without one.</summary>
        public string Retreat;
        /// <summary>What is left of its army on the map after a retreat in the open; null when none was made there.</summary>
        public string Saved;
        public BattleMoment Moment;
    }

    /// <summary>
    /// The way between the game and the battle room: files in one folder (ontology/contracts/battle-talk.md). A thread of its own, below the game's in rank, writes and reads
    /// them; the game's thread only puts finished records in a queue and takes finished answers out of one, so a slow disk or a missing room never holds a frame.
    /// </summary>
    internal sealed class BattleChannel
    {
        private readonly ConcurrentQueue<Action> _out = new ConcurrentQueue<Action>();
        private readonly ConcurrentQueue<BattleReply> _replies = new ConcurrentQueue<BattleReply>();
        private readonly ConcurrentQueue<BattleAsk> _asks = new ConcurrentQueue<BattleAsk>();
        private readonly ConcurrentQueue<KeyValuePair<string, string>> _found = new ConcurrentQueue<KeyValuePair<string, string>>();
        private readonly HashSet<string> _finds = new HashSet<string>();
        private readonly HashSet<string> _asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> _open = new HashSet<int>();
        private readonly List<Action> _again = new List<Action>();
        private readonly string _room, _start;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly BattlePost _post;
        private volatile bool _closing, _alive, _met, _late;
        private readonly double _fresh;
        private double _nextRoom, _startedAt = -1;
        private int _failed, _tries;
        /// <summary>Why nothing will come any more; null while all is well. Read by the game's thread.</summary>
        internal volatile string Dead;

        internal readonly string Battle, Folder;
        /// <summary>The battle room gave a sign of life in the last seconds.</summary>
        internal bool RoomAlive => _alive;
        /// <summary>It can't be started, it doesn't show itself in time, or it was there and is there no more.</summary>
        internal bool RoomGone => Dead != null || (!_alive && (_met || _late));

        /// <summary>root: the folder in which this side's battles lie. room: the program, null for the one beside the module. start: the words it is started with. read: how its answers are read.</summary>
        internal BattleChannel(string battle, string room, double roomFresh, string root, string start, Func<string, BattleAnswer> read = null)
        {
            _fresh = roomFresh;
            _post = new BattlePost(root, roomFresh, read);
            Battle = battle;
            Folder = Path.Combine(root, battle);
            _room = room;
            _start = start;
            new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "battle channel" }.Start();
        }

        // ---------------------------------------------------------------- the game's thread

        /// <summary>The record is written as it is now: nobody may change it afterwards.</summary>
        internal void Send(BattleWake w)
        {
            _out.Enqueue(() =>
            {
                Put(BattlePost.Name("wake", w.N), Json.Line(w));
                if (w.Asks != "nothing") _open.Add(w.N);
            });
        }

        /// <summary>Written now, or tried again at the next turns for a while: a file can be locked for a moment.</summary>
        private void Put(string name, string text, int tried = 0)
        {
            if (_post.Write(Battle, name, text)) return;
            if (tried < 40) _again.Add(() => Put(name, text, tried + 1));
            else Log.Line("the battle agent: " + name + " could not be written");
        }

        /// <summary>A look at the field (null) or at one formation, by its name, is answered: from then on the agent knows of what it shows. On the game's thread.</summary>
        internal Action<string> Showed;

        internal void Send(BattleAsk ask, BattleMoment moment, List<double[]> men)
        {
            Showed?.Invoke(ask.What == "formation" ? ask.Name ?? "" : null);
            _out.Enqueue(() => Put("look-" + ask.Id + ".out.json", Json.Line(new { ask.Id, Moment = moment, Men = men })));
        }

        internal void Send(BattleLineTold told) => _out.Enqueue(() => Put("look-" + told.Id + ".out.json", Json.Line(told)));

        internal void Send(BattleSpotsTold told) => _out.Enqueue(() => Put("look-" + told.Id + ".out.json", Json.Line(told)));

        /// <summary>A question for spots by a key of mine; what comes back is taken with Found.</summary>
        internal void Find(string id, object question) => _out.Enqueue(() => { Put("find-" + id + ".json", Json.Line(question)); _finds.Add(id); });
        internal bool Found(out string id, out string text)
        {
            bool any = _found.TryDequeue(out KeyValuePair<string, string> f);
            id = f.Key; text = f.Value;
            return any;
        }

        /// <summary>A file of its own in the battle's folder.</summary>
        internal void Keep(string name, string text) => _out.Enqueue(() => Put(name, text));

        internal void Send(BattleOver over) => _out.Enqueue(() => Put("over.json", Json.Line(over)));

        /// <summary>What the battle room can't do in this battle, in words for me: once (battle-safety.missing-files).</summary>
        internal string TakeTrouble() => _troubles.TryDequeue(out string t) ? t : null;
        private readonly ConcurrentQueue<string> _troubles = new ConcurrentQueue<string>();
        private bool _troubled;

        /// <summary>No further answer comes in this battle, and why: once, as soon as the battle room knows it (contract battle-stops). What came with it lies in CameWith, not in Take.</summary>
        internal BattleStop TakeStopped()
        {
            if (!_stops.TryDequeue(out KeyValuePair<BattleStop, List<BattleReply>> s)) return null;
            CameWith = s.Value;
            return s.Key;
        }
        /// <summary>The answers that came with the stop, oldest first. Only on the game's own thread, after TakeStopped.</summary>
        internal List<BattleReply> CameWith { get; private set; } = new List<BattleReply>();
        private readonly ConcurrentQueue<KeyValuePair<BattleStop, List<BattleReply>>> _stops = new ConcurrentQueue<KeyValuePair<BattleStop, List<BattleReply>>>();
        private readonly BattleStopHold _hold = new BattleStopHold();
        private bool _stopped;

        internal bool Take(out BattleReply r) => _replies.TryDequeue(out r);
        internal bool Take(out BattleAsk a) => _asks.TryDequeue(out a);
        /// <summary>The crossings of this field, once, as soon as the battle room has measured them: before any answer that could name one.</summary>
        internal bool Take(out List<BattleCrossing> l) => _crossings.TryDequeue(out l);
        private readonly ConcurrentQueue<List<BattleCrossing>> _crossings = new ConcurrentQueue<List<BattleCrossing>>();
        private bool _crossed;

        /// <summary>What is still queued is written, then the thread ends.</summary>
        internal void Close() => _closing = true;

        // ---------------------------------------------------------------- the channel's thread

        private void Run()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                while (true)
                {
                    bool last = _closing;
                    var again = new List<Action>(_again);
                    _again.Clear();
                    foreach (Action a in again) Try("writing for the battle room", a);
                    while (_out.TryDequeue(out Action a)) Try("writing for the battle room", a);
                    if (last) return;
                    Try("reading the battle room's answers", Read);
                    if (_clock.Elapsed.TotalSeconds >= _nextRoom) { _nextRoom = _clock.Elapsed.TotalSeconds + 1; Try("looking after the battle room", Room); }
                    Thread.Sleep(50);
                }
            }
            catch (Exception e) { Dead = "the way to the battle room broke: " + e.Message; Diag.Error("the battle agent's channel", e, true); }
        }

        private void Try(string what, Action a)
        {
            try { a(); _failed = 0; }
            catch (Exception e)
            {
                if (++_failed == 1) Diag.Swallowed("the battle agent: " + what, e);   // the same trouble is tried again twenty times a second
                if (_failed >= 200) throw;   // ten seconds of nothing but failures
            }
        }

        private BattleStop StopFile()
        {
            string path = Path.Combine(Folder, BattleStop.File);
            try { return File.Exists(path) ? BattleStop.Read(File.ReadAllText(path)) : null; }
            catch (Exception) { return null; }   // locked for a moment: looked at again at the next turn
        }

        private void Read()
        {
            // before the answers, which can name them
            if (!_crossed && File.Exists(Path.Combine(Folder, BattleCrossings.File)))
            {
                _crossings.Enqueue(BattleCrossings.Read(File.ReadAllText(Path.Combine(Folder, BattleCrossings.File))));
                _crossed = true;
            }
            var came = new List<BattleReply>();
            if (_open.Count > 0)
                foreach (int n in new List<int>(_open))
                {
                    BattleReply r = _post.Answer(Battle, n, DateTime.UtcNow);
                    if (r == null) continue;
                    _open.Remove(n);
                    came.Add(r);
                }
            bool there = !_stopped && File.Exists(Path.Combine(Folder, BattleStop.File));
            came = _hold.Turn(came, there, there ? StopFile() : null, _open.Count > 0, _clock.Elapsed.TotalSeconds, out BattleStop stop, out List<BattleReply> with);
            if (stop != null) { _stopped = true; _stops.Enqueue(new KeyValuePair<BattleStop, List<BattleReply>>(stop, with)); }
            foreach (BattleReply r in came) _replies.Enqueue(r);
            if (_finds.Count > 0)
                foreach (string id in new List<string>(_finds))
                {
                    string told = Path.Combine(Folder, "find-" + id + ".out.json");
                    if (!File.Exists(told)) continue;
                    _finds.Remove(id);
                    _found.Enqueue(new KeyValuePair<string, string>(id, (string)JObject.Parse(File.ReadAllText(told))["text"]));
                }
            if (!_troubled && File.Exists(Path.Combine(Folder, "trouble.json")))
            {
                JObject t = JObject.Parse(File.ReadAllText(Path.Combine(Folder, "trouble.json")));
                _troubled = true;
                _troubles.Enqueue(((string)t["what"] == "spots" ? "The walking ground of this battlefield can't be read, so no spots can be looked for: " : "The map of this battlefield can't be read, so no heights, woods or spots are known: ") + (string)t["why"]);
            }
            foreach (string path in Directory.GetFiles(Folder, "look-*.json"))
            {
                string name = Path.GetFileName(path);
                if (name.EndsWith(".out.json", StringComparison.OrdinalIgnoreCase) || !_asked.Add(name)) continue;
                JObject o = JObject.Parse(File.ReadAllText(path));
                var ask = new BattleAsk { Id = (string)o["id"], What = (string)o["what"], Name = (string)o["name"], Spots = (string)o["what"] == "spots" ? SpotQuestion.Read(o) : null };
                if (ask.What == "line") ask.Line = BattleLines.Asked(o["order"] as JObject, out ask.LineFault);
                _asks.Enqueue(ask);
            }
        }

        /// <summary>Is the room there? If not, it is started; as long as it gives no sign of life, twice more, half a minute apart.</summary>
        private void Room()
        {
            _alive = _post.RoomAlive(DateTime.UtcNow);
            double now = _clock.Elapsed.TotalSeconds;
            if (_alive) _met = true;
            else if (_startedAt >= 0 && now - _startedAt > _fresh) _late = true;   // started, and no sign of it yet
            if (_alive) { Dead = null; _tries = 0; return; }
            if (_startedAt >= 0 && now - _startedAt < 30) return;
            if (_tries >= 3) { Dead = Dead ?? "the battle room doesn't start"; return; }   // it is still looked for: started by hand, it counts again
            _startedAt = now;
            _tries++;
            string exe = string.IsNullOrWhiteSpace(_room) ? Beside() : _room.Trim();
            if (exe == null || !File.Exists(exe)) { Dead = "the battle room's program is missing" + (exe == null ? "" : " (" + exe + ")"); return; }
            Dead = null;
            // through the shell, so that it inherits none of the game's open files and can outlive the game
            Process.Start(new ProcessStartInfo(exe, _start) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(exe) })?.Dispose();
            Diag.Event("battle", "the battle room was started", new { exe, start = _start });
        }

        /// <summary>The program's place in the installed module: BattleRoom\BattleRoom.exe in the module's own folder.</summary>
        private static string Beside()
        {
            string bin = Path.GetDirectoryName(typeof(BattleChannel).Assembly.Location);
            string module = bin == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(bin));
            return module == null ? null : Path.Combine(module, "BattleRoom", "BattleRoom.exe");
        }
    }
}
