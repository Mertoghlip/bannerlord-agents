using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// One campaign at a time (Dec 25). An agent's folder serves whatever campaign the game has loaded, each with its own memory and conversation. When another was loaded, the one
    /// before stayed up until the new one's first wake was answered, and a strategy review more than 12 in-game hours overdue went even ahead of that wake: held in the old campaign's
    /// conversation, briefed on the new game, its orders given to it. Now:
    /// - a wake's own campaign is taken up before anything is asked (MemoryUp), and what the war room itself remembered of the one before goes with it (LetGo);
    /// - while the game has another campaign loaded than the one up, nothing of that conversation's own begins: no review, handover, chronicle, council or question about lords;
    /// - an answer that comes back after another campaign was loaded is not given to the game, and a wake of a campaign the game has left is passed by.
    /// Which campaign the game has loaded: its newest wake's (poke.json), or that of a load written down since (data\(campaign)\loads.jsonl, before its first wake comes).
    /// </summary>
    internal sealed partial class Room
    {
        private readonly object _gameGate = new object();
        private DateTime _pokeAt, _loadAt;
        private string _pokeOf, _loadOf;
        private long _loadsLookAt;

        /// <summary>The campaign the game has loaded, when it is another than the one whose memory is up; null when it is the same, or no file says. now: the loads looked at this moment, not at most a second ago.</summary>
        internal string OtherCampaign(bool now = false)
        {
            string mine = _mem?.Campaign;
            if (mine == null || mine == "unknown") return null;
            string on = LoadedSincePoke(now) ?? _pokeOf;
            return string.IsNullOrEmpty(on) || SameCampaign(on, mine) ? null : on;
        }

        private static bool SameCampaign(string a, string b) => string.Equals(Memory.Safe(a ?? ""), Memory.Safe(b ?? ""), StringComparison.OrdinalIgnoreCase);

        /// <summary>The campaign of a load the game wrote down after its newest wake; null when there was none.</summary>
        private string LoadedSincePoke(bool now)
        {
            lock (_gameGate)
            {
                try
                {
                    DateTime at = File.GetLastWriteTimeUtc(Path.Combine(_c.ChannelDir, "poke.json"));
                    // its time first, then its words: one written in between is read again the next time
                    if (at != _pokeAt && ReadMeta(-1) is PokeMeta m) { _pokeAt = at; _pokeOf = m.Campaign; }
                    LookAtLoads(now);
                }
                catch (Exception e) when (Disk.Refused(e)) { }   // what was read before stands
                return _loadOf != null && _loadAt > _pokeAt ? _loadOf : null;
            }
        }

        /// <summary>The newest load the game wrote down, when this agent plays in it: each campaign's loads.jsonl has a line for each, with its agents' folders.</summary>
        private void LookAtLoads(bool now)
        {
            if (!now && Environment.TickCount64 < _loadsLookAt) return;
            _loadsLookAt = Environment.TickCount64 + 1000;
            string data = Path.Combine(Root, "data"), newest = null;
            if (!Directory.Exists(data)) return;
            DateTime at = DateTime.MinValue;
            foreach (string dir in Directory.EnumerateDirectories(data))
            {
                string file = Path.Combine(dir, "loads.jsonl");
                DateTime t = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
                if (t > at) { at = t; newest = file; }
            }
            if (newest == null || at == _loadAt || at <= _pokeAt) return;   // older than the newest wake, it says nothing new
            string line;
            using (var fs = new FileStream(newest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.Position = Math.Max(0, fs.Length - 1_000_000);   // its last line: a load's history can be long
                using var sr = new StreamReader(fs, Encoding.UTF8);
                line = sr.ReadToEnd().Split('\n').LastOrDefault(l => l.Trim().Length > 0);
            }
            string of = null;
            try
            {
                foreach (JsonNode a in (JsonNode.Parse(line ?? "")?["agents"] as JsonArray) ?? new JsonArray())
                    if (SameFolder((string)a?["workspace"], _c.AgentDir)) of = Path.GetFileName(Path.GetDirectoryName(newest));
            }
            catch (Exception e) when (e is JsonException || e is InvalidOperationException) { return; }   // still being written: looked at again
            _loadAt = at;
            _loadOf = of;
        }

        private static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            static string Plain(string p) => Path.GetFullPath(p.Trim()).TrimEnd('\\', '/');
            try { return string.Equals(Plain(a), Plain(b), StringComparison.OrdinalIgnoreCase); }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException) { return false; }
        }

        private int _unsure = -1;
        private long _unsureSince;
        private bool _unsureSaid;
        /// <summary>How long a wake waits for its own details before it is answered with those of the wake before it (ms).</summary>
        internal static int UnsureMs = 60_000;

        /// <summary>
        /// Before a waiting wake (or poke) is asked: is it known whose it is, and does the game still have that campaign? poke.json is written just before poke.txt, so for a moment, or
        /// while it cannot be read, it tells of no wake or of another one: then the wake waits (it went to the campaign up, or to one named "unknown", with empty notes). A wake of a
        /// campaign the game has left since is passed by: its answer would reach another game. After a minute its details will not come any more (the game could write poke.txt and not
        /// poke.json): when the wake before it was of the campaign up and nothing was loaded since, it is answered with that one's, the hour and the load.
        /// meta: the wake's details, handed on from here, since poke.json read once more may already be another wake's; null when the game writes none.
        /// </summary>
        private bool WakeStands(string what, int number, out PokeMeta meta)
        {
            meta = ReadMeta(number);
            if (meta == null && File.Exists(Path.Combine(_c.ChannelDir, "poke.json")))
            {
                PokeMeta other = ReadMeta(-1);
                if (other == null || other.Number >= 0)
                {
                    if (_unsure != number) { _unsure = number; _unsureSince = Environment.TickCount64; _unsureSaid = false; }
                    long waited = Environment.TickCount64 - _unsureSince;
                    if (waited > UnsureMs && other != null && _mem != null && !string.IsNullOrEmpty(other.Campaign) && SameCampaign(other.Campaign, _mem.Campaign) && LoadedSincePoke(true) == null)
                    {
                        Say(what + ": poke.json still tells of #" + other.Number + ", so it is answered with the hour and the load of that one, which was of the campaign up.");
                        other.Number = number;
                        other.Book = other.Recipe = null;   // its own book is found by its number, and nothing is cut to that one's names
                        other.SinceLast.Clear();   // that one's, told or kept already
                        meta = other;
                        return true;
                    }
                    if (!_unsureSaid && waited > 5000)
                    {
                        Say(what + ": it waits, since poke.json " + (other == null ? "cannot be read" : "tells of #" + other.Number) + ", so its campaign is not known yet.");
                        _unsureSaid = true;
                    }
                    _readAgainAt = Environment.TickCount64 + 100;
                    return false;
                }
            }
            if (LoadedSincePoke(true) is string loaded && !string.IsNullOrEmpty(meta?.Campaign) && !SameCampaign(loaded, meta.Campaign))
            {
                Say(what + ": passed by. It is of campaign " + meta.Campaign + ", and the game has loaded campaign " + loaded + " since.");
                _lastAnswered = number;
                return false;
            }
            return true;
        }

        /// <summary>Memories (and conversations) let go while their last save was refused: newer than their files, so kept until they are written, and taken up again as they are.</summary>
        private readonly List<(Memory mem, Talk talk)> _notWritten = new List<(Memory, Talk)>();

        /// <summary>
        /// A campaign's memory taken up, a continuous agent's conversation with it: all of it or none (Dec 23), so with one file refused the next wake has neither, and the campaign's before
        /// does not stay up meanwhile. Throws when a file of it is there and cannot be read.
        /// </summary>
        private void TakeUp(string campaign, double hours)
        {
            LetGo();
            int kept = _notWritten.FindIndex(x => x.mem.Campaign == campaign);
            Memory mem = kept >= 0 ? _notWritten[kept].mem : Memory.Open(_c, campaign, Say, hours);
            Talk talk = kept >= 0 && _notWritten[kept].talk != null ? _notWritten[kept].talk : _c.Continuous ? Talk.Load(mem.Dir) : null;
            _left = ReadLeft(mem.Dir);
            _leftDir = mem.Dir;
            if (kept >= 0) _notWritten.RemoveAt(kept);
            _talk = talk;
            _mem = mem;
        }

        /// <summary>
        /// The campaign up is let go for another: its memory and conversation written (or kept until they can be), its chronicler and council stopped, and all the war room itself held of
        /// it forgotten, so that nothing of it is told, asked or ordered in the next one's game.
        /// </summary>
        private void LetGo()
        {
            if (_mem == null) return;
            if (_mem.Unsaved) _mem.Save();
            if (_talk?.Unsaved == true) _talk.Save();
            if (_mem.Unsaved || _talk?.Unsaved == true) _notWritten.Add((_mem, _talk));
            _storyStop?.Cancel();
            _councilStop?.Cancel();
            _mem = null;
            _talk = null;
            _carried = null;
            _reviewFailedAt = _handoverFailedAt = _storyFailedAt = _lastOrdersAt = DateTime.MinValue;
            _lastOrdersFile = _freshPath = null;
            _lastView = null;
            _shelf = null;
            _missedUnordered = _digestUnordered = _reviewUnordered = null;
            _lastWriteNotes.Clear();
            _ownRefusals.Clear();
            _watchEnded.Clear();
            _orderedAt.Clear();
            _orderedWall.Clear();
            _askedAt.Clear();
            _askedAgain.Clear();
            // the receipts so far are of its orders
            _refusalMark = -1;
            MarkRefusals();
            _shelfReceiptsMark = -1;
            // and the clock's last word may be of its hours: the next one written is the new game's
            _clockDate = null;
            try { _clockSeen = File.GetLastWriteTimeUtc(Path.Combine(_c.ChannelDir, "clock.txt")); } catch (Exception e) when (Disk.Refused(e)) { }
            ChronicleNext(double.NaN);
            lock (_councilGate)
            {
                _councilDue = _councilNote = _newsNote = _toolsWanted = null;
                _councilFirstLook = false;
                _lastCouncilHours = _nextCouncilHours = _lastSpareHours = double.NaN;
                _councilFailedAt = DateTime.MinValue;
                _recentOrders.Clear();
                _orderedMeanwhile.Clear();
            }
        }

        /// <summary>What the agent is told, when its own campaign is loaded again, of an answer that came after another one was.</summary>
        internal static string OtherGameNote(string what) =>
            "Your answer to " + what + " never reached the game: another campaign had been loaded by then. So nothing of it was carried out or kept: no order, tool, diplomatic act, letter or watch, and no change to your notes.";
    }
}
