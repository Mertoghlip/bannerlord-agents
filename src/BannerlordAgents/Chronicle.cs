using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// The watched realm's chronicle (docs/MEMORY.md): everything it learned, dated, oldest first, so its memory of the
    /// war does not depend on any one conversation. It holds:
    /// - every notice that reached the realm, except the ones kept quiet: wars and peace, sieges begun and lifted, raids,
    ///   holdings won and lost, battles and who won, lords captured, killed or set free, armies formed and broken up,
    ///   and its orders' call-backs and endings;
    /// - every enemy army it saw come into view;
    /// - every order the agent gave, carried out or refused, with the reason;
    /// - at the first load, what the game's own history log still holds about the realm (GameHistory), for the time
    ///   before our own lines begin. The game keeps most events for only a week, so from then on these lines are the
    ///   only record.
    /// Kept per campaign and realm in the campaign's folder (chronicle_&lt;realm&gt;.jsonl) and mirrored into the agent
    /// channel: chronicle.txt to read, chronicle.jsonl for the war room. Since 0.9.1 each line is labelled with the game
    /// session that wrote it and none is cut: a load shows the lines of its save's history (History), so the realm never
    /// remembers what then did not happen, on any branch of play. Since Dec 28, 2026 a load reads them in pieces beside the game
    /// (NextStep), only the stretches of its save's sessions (ChronicleFile): no order waits for them, and the reports do
    /// (KNOWN-FAULTS 85). Worker thread; the console reads it under the lock.
    /// </summary>
    internal static class Chronicle
    {
        /// <summary>A realm's chronicle: its agent's (the first agent's for null or a realm without one; Agents, since 0.9).</summary>
        public static ChronicleBook For(string realm) => Agents.For(realm).Chronicle;

        /// <summary>The first agent's chronicle.</summary>
        public static ChronicleBook Primary => For(null);

        /// <summary>Does this realm keep a chronicle that has been read (the report's RECENT HISTORY comes from it)?</summary>
        public static bool Holds(string realm) => realm != null && Agents.All.Any(a => a.Chronicle.Open && a.Chronicle.Realm == realm);

        // ontology:begin chronicle-load
        /// <summary>
        /// Set by the game (BridgeBehavior): the chronicles are read in pieces on the helper's writes lane (NextStep). False, as in the smoke test: Ensure reads one there and then.
        /// </summary>
        public static volatile bool Aside;

        /// <summary>
        /// The next piece of the reading, or null when none is left to do now: first for a realm whose reports wait for it, then in the agents' order. Writes.Next gives it before
        /// any write, so an urgent job waits for one piece at most, and the war room's books and the reports come after the last.
        /// </summary>
        public static Action NextStep()
        {
            if (!Aside || Background.HelperBehind) return null;   // another game is up already: the reading for the one left goes with its reset
            Action later = null;
            foreach (RealmAgent a in Agents.All)
            {
                RealmAgent keeper = Agents.Of(a.Chronicle.Realm);
                if (keeper != null && !ReferenceEquals(keeper, a)) continue;   // a realm two folders share has one book
                Action piece = a.Chronicle.NextStep();
                if (piece == null) continue;
                if (a.Chronicle.Awaited) return piece;
                later = later ?? piece;
            }
            return later;
        }

        /// <summary>A realm's first hour has come and its history isn't whole yet: the reports, books and briefings wait (the orders never do).</summary>
        public static bool Awaited => Aside && Agents.All.Any(a => a.Chronicle.Awaited);

        /// <summary>
        /// All that is left to read of one realm's, now (worker): for the lieutenant's papers written on the spot, while the clock stands. A chronicle another program holds shut is
        /// tried once, and the papers go without it.
        /// </summary>
        public static void ReadNow(string realm, string realmName, double now)
        {
            Ensure(realm, realmName, now);
            Agents.Of(realm)?.Chronicle.ReadNow();
        }

        /// <summary>
        /// Game's thread, with the campaign left or the game closing (CarryOn.HoldForWrites, just before it waits for the helper): lines a history held shut could not take are tried
        /// once more, and the log says when they are lost.
        /// </summary>
        public static void BeforeExit()
        {
            if (Background.Running) Background.Post("the histories before the exit", () => { foreach (RealmAgent a in Agents.All) a.Chronicle.LastTry(); });
        }
        // ontology:end chronicle-load

        /// <summary>The realm is known (each hourly copy): its agent's chronicle is read the first time (Aside: it goes on being read, and opens once it is whole).</summary>
        public static void Ensure(string realm, string realmName, double now)
        {
            if (string.IsNullOrEmpty(realm)) return;
            // an agent configured without a realm (the stand-in: the smoke test's first copy) takes the realm its first copy names
            RealmAgent a = Agents.Of(realm) ?? Agents.All.FirstOrDefault(x => x.Realm == null && !x.Chronicle.Open);
            a?.Chronicle.Ensure(realm, realmName, now);
        }

        /// <summary>A notice (worker): into the chronicle of every agent's realm it reached, unless it is kept quiet.</summary>
        public static void FromNotice(Notice n) { foreach (RealmAgent a in Agents.All) a.Chronicle.FromNotice(n); }

        // the first agent's, for the console and the smoke test
        public static string Realm => Primary.Realm;
        public static int Count => Primary.Count;
        public static void Line(double hours, string kind, string text, string place = null, string party = null) => Primary.Line(hours, kind, text, place, party);
        public static List<string> Recent(double now, double withinHours, int max) => Primary.Recent(now, withinHours, max);
        public static string Last(int n) => Primary.Last(n);
    }

    /// <summary>One watched realm's chronicle (Chronicle).</summary>
    internal sealed class ChronicleBook
    {
        private readonly object Gate = new object();
        private readonly List<ChronicleEntry> Entries = new List<ChronicleEntry>();
        /// <summary>Notices and lines that came before the realm was known (its first hourly copy).</summary>
        private readonly List<Notice> WaitingNotices = new List<Notice>();
        private readonly List<ChronicleEntry> WaitingLines = new List<ChronicleEntry>();
        private string _dir, _realm, _realmName, _file, _seedRealm;
        private double _loadedAt = double.NaN;
        private List<ChronicleEntry> _fromGame;
        private bool _open;
        // ontology:begin chronicle-load
        /// <summary>
        /// Being read (Reading), read and waiting for the realm's first hour (Read), being put in order and mirrored (Opening). _open once it is whole.
        /// </summary>
        private enum Stage { None, Reading, Read, Opening }
        private Stage _stage;
        private IEnumerator _pieces;
        private ChronicleFile _reader;
        private int _how;
        /// <summary>The realm's first hour has come; that hour.</summary>
        private bool _known;
        private double _knownAt = double.NaN;
        /// <summary>How much of the file is read: what stood in it at the load (-1: not known, it could not be opened). What this session adds stands after it.</summary>
        private long _upTo = -1;
        private bool _cutOff, _held, _heldTold;
        private long _tryAt, _began, _longest;
        private int _taken;
        /// <summary>Lines that came since the first hour, before the history was whole: in the file already, but for those in Unwritten.</summary>
        private readonly List<ChronicleEntry> Meanwhile = new List<ChronicleEntry>();
        /// <summary>Lines the file could not take yet (another program holds it shut), in their order.</summary>
        private readonly Queue<ChronicleEntry> Unwritten = new Queue<ChronicleEntry>();
        private long _writeAt;
        /// <summary>Lines of the very hour of one of the game's own that may join: written once those stand in the file, so that the next load, which goes by the hour, finds them in their order. The lines after such a one wait with it.</summary>
        private readonly List<ChronicleEntry> Behind = new List<ChronicleEntry>();
        /// <summary>How often a file held shut is tried again (memory.try-again).</summary>
        private const int TryAgainMs = 5000;

        /// <summary>The first hour has come and the history isn't whole yet.</summary>
        public bool Awaited => _known && !_open;
        /// <summary>Lines the last reading took apart, and bytes it looked through to learn where the sessions stand.</summary>
        public int LinesRead { get; private set; }
        public long BytesSearched { get; private set; }
        /// <summary>How the places were had, for the log.</summary>
        internal string Places { get; private set; }
        // ontology:end chronicle-load

        /// <summary>Which lines are this game's history (since 0.9.1 lines are labelled and never cut).</summary>
        private History _history = History.Unmarked("", double.NaN);

        public ChronicleBook(string realm) { _realm = realm; }

        /// <summary>The realm whose chronicle this is (null until a planless one is read).</summary>
        public string Realm => _realm;
        /// <summary>Read from its file, whole (after the realm's first hourly copy came).</summary>
        public bool Open => _open;
        public int Count { get { lock (Gate) return Entries.Count; } }

        /// <summary>Is this realm's agent's channel on (each agent has its own mode)?</summary>
        private bool ChannelOn => AgentChannel.For(_realm).On;
        private string ChannelText => Path.Combine(AgentChannel.For(_realm).Dir, "chronicle.txt");
        private string ChannelData => Path.Combine(AgentChannel.For(_realm).Dir, "chronicle.jsonl");

        /// <summary>Replaced by a new campaign's: its file is let go, and what is left of its reading dropped.</summary>
        public void Close()
        {
            DropReading();
            lock (Gate)
            {
                if (_file == null) return;
                LastTry();
                Files.Close(_file);
            }
        }

        // ontology:begin chronicle-load
        /// <summary>
        /// A campaign was loaded (worker): the realm's lines are read from now on (NextStep; at Ensure in one go unless Chronicle.Aside). loadedAt is the
        /// in-game hour of the save; fromGame, the game's own history lines about seedRealm (GameHistory, game's thread).
        /// </summary>
        public void Reset(string dataDir, double loadedAt, string seedRealm, List<ChronicleEntry> fromGame, History history = null)
        {
            Close();
            lock (Gate)
            {
                _history = history ?? History.Unmarked("", loadedAt);
                Entries.Clear();
                WaitingNotices.Clear();
                WaitingLines.Clear();
                Meanwhile.Clear();
                _dir = dataDir;
                if (seedRealm != null) _realm = seedRealm;
                _realmName = _file = null;
                _open = _known = false;
                _loadedAt = loadedAt;
                _seedRealm = seedRealm;
                _fromGame = fromGame;
                _stage = Stage.None;
            }
            if (_realm != null) Begin(_realm);
        }

        private void DropReading()
        {
            IEnumerator pieces = _pieces;
            _pieces = null;
            try { (pieces as IDisposable)?.Dispose(); }   // lets go of the files it holds
            catch (Exception e) { Diag.Swallowed("dropping the reading of the chronicle", e); }
        }

        /// <summary>The reading of a realm's file begins: nothing is read yet, but how far it goes is settled, before this session adds a line.</summary>
        private void Begin(string realm)
        {
            Close();
            lock (Gate)
            {
                Entries.Clear();
                Meanwhile.Clear();
                _realm = realm;
                _file = Path.Combine(_dir ?? Paths.Data("unknown"), "chronicle_" + realm + ".jsonl");
                _open = false;
                _stage = Stage.Reading;
            }
            _reader = null;
            _how = ChronicleFile.Noted;
            _held = _heldTold = _cutOff = false;
            _tryAt = _writeAt = _longest = 0;
            _taken = 0;
            Unwritten.Clear();
            Behind.Clear();
            _upTo = -1;
            _began = Stopwatch.GetTimestamp();
            try { Look(); }
            catch (Exception e) { Diag.Swallowed("opening the chronicle", e); }   // tried again with the first piece
        }

        /// <summary>How far the file goes now. Throws, and leaves that unknown, when it can't be opened.</summary>
        private void Look()
        {
            ChronicleFile.Look(_file, out long length, out bool cutOff);
            _upTo = length;
            _cutOff = cutOff;
        }

        /// <summary>
        /// The realm is known (each hourly copy; only a new realm does anything). What came before is written down and joins the history once that is whole; in the game the reading
        /// goes on in pieces beside the hour's work, which never waits for it.
        /// </summary>
        public void Ensure(string realm, string realmName, double now)
        {
            if (string.IsNullOrEmpty(realm) || ((_open || _known) && realm == _realm)) return;
            if (_stage == Stage.None || _open || _known || realm != _realm) Begin(realm);
            _realmName = realmName;
            _knownAt = now;
            _known = true;
            List<Notice> notices = WaitingNotices.ToList();
            List<ChronicleEntry> lines = WaitingLines.ToList();
            WaitingNotices.Clear();
            WaitingLines.Clear();
            foreach (Notice n in notices) FromNotice(n);
            foreach (ChronicleEntry e in lines) Add(e);
            if (!Chronicle.Aside) ReadNow();
        }

        /// <summary>The next piece of the reading; null when there is none now (whole; read, and the realm's first hour not come; or the file held shut and not yet to be tried again).</summary>
        public Action NextStep()
        {
            if (_open && Unwritten.Count > 0 && Stopwatch.GetTimestamp() >= _writeAt) return WriteDown;
            if (_stage == Stage.None || _open || (_stage == Stage.Read && !_known)) return null;
            if (_tryAt != 0 && Stopwatch.GetTimestamp() < _tryAt) return null;
            return Piece;
        }

        /// <summary>All that is left, now. A file held shut is tried once: without Chronicle.Aside the history then counts as empty, otherwise it goes on being tried.</summary>
        internal void ReadNow()
        {
            _tryAt = 0;
            while (_known && !_open)
            {
                Piece();
                if (!_held) continue;
                if (Chronicle.Aside) return;
                OpenWith(new List<ChronicleEntry>(), new List<ChronicleEntry>());
            }
        }

        private void Piece()
        {
            long began = Stopwatch.GetTimestamp();
            try
            {
                if (_stage == Stage.Reading)
                {
                    if (_pieces == null)
                    {
                        if (_upTo < 0) Look();
                        _reader = new ChronicleFile(_file);
                        _pieces = _reader.Pieces(_history, _upTo, _how).GetEnumerator();
                    }
                    bool more = _pieces.MoveNext();
                    if (_held) LetGo();
                    if (more) return;
                    DropReading();
                    _stage = Stage.Read;
                }
                else if (_known && _stage != Stage.None && !_open)
                {
                    if (_stage == Stage.Read)
                    {
                        _stage = Stage.Opening;
                        _pieces = Opening().GetEnumerator();
                    }
                    if (!_pieces.MoveNext()) DropReading();
                }
            }
            catch (Exception e) { Failed(e); }
            finally
            {
                _taken++;
                _longest = Math.Max(_longest, Stopwatch.GetTimestamp() - began);
            }
        }

        /// <summary>
        /// A piece failed. A file that can't be opened or read now is tried again. Places that don't fit are found anew, and if that fails too every line is taken apart, as before
        /// Dec 28. Nothing keeps the history from opening for good but the file itself.
        /// </summary>
        private void Failed(Exception e)
        {
            DropReading();
            if (_stage == Stage.Opening)
            {
                Diag.Error("opening the chronicle of " + _realm, e);
                try
                {
                    Settle(out List<ChronicleEntry> lines, out List<ChronicleEntry> older);
                    if (ChannelOn)
                    {
                        // in one go then, in place if need be: the agent's files must not keep the lines of the save before
                        Files.Close(ChannelText);
                        Files.Close(ChannelData);
                        Files.Overwrite(ChannelText, string.Concat(Told(lines)));
                        Files.Overwrite(ChannelData, string.Concat(Rows(lines)));
                    }
                    OpenWith(lines, older);
                }
                finally { _open = true; }   // the realm's reports never wait for good
                return;
            }
            if (e is IOException || e is UnauthorizedAccessException)
            {
                _held = true;
                _tryAt = Later();
                if (_heldTold) return;
                _heldTold = true;
                Diag.Error("reading the chronicle", e);
                Diag.Alarm("history_unreadable", "(" + _realm + ") The realm's history can't be read (" + e.Message.TrimEnd('.') + "). It is tried again every " + TryAgainMs / 1000
                                                 + " s. Until then no agent gets a report; the orders go on.", true, new { realm = _realm, file = _file });
                return;
            }
            if (e is ChronicleFile.MisfitException) Diag.Event("chronicle", "places don't fit", new { realm = _realm, why = e.Message });
            else Diag.Error("reading the chronicle", e);
            if (_how < ChronicleFile.Whole) { _how++; return; }
            _stage = Stage.Read;   // with what was read, as ever
        }

        /// <summary>The file can be read (again): what came while it was held shut is written down.</summary>
        private void LetGo()
        {
            _held = false;
            _tryAt = 0;
            WriteDown();
        }

        private static long Later() => Stopwatch.GetTimestamp() + TryAgainMs * Stopwatch.Frequency / 1000;

        /// <summary>A record of the game's from before the save (of a new game: the first hour); no other joins the history.</summary>
        private bool BeforeLoad(ChronicleEntry e) => e.Hours <= (double.IsNaN(_loadedAt) ? _knownAt : _loadedAt) + 0.01;

        /// <summary>The save's lines with the game's own for the time before them, oldest first.</summary>
        private void Settle(out List<ChronicleEntry> lines, out List<ChronicleEntry> older)
        {
            var all = new List<ChronicleEntry>(_reader?.Lines ?? new List<ChronicleEntry>());
            older = new List<ChronicleEntry>();
            if (_fromGame != null && _realm == _seedRealm)
            {
                // the game's own lines only for the time before ours begin, so nothing is told twice
                double first = all.Count > 0 ? all.Min(e => e.Hours) : double.MaxValue;
                older = _fromGame.Where(e => e.Hours < first - 0.01 && BeforeLoad(e)).ToList();
                foreach (ChronicleEntry e in older) e.Load = _history.Label;
                all.AddRange(older);
            }
            lines = all.OrderBy(e => e.Hours).ToList();
            foreach (ChronicleEntry e in lines) if (string.IsNullOrEmpty(e.Date)) e.Date = Text.When(e.Hours);
        }

        private IEnumerable Opening()
        {
            Settle(out List<ChronicleEntry> lines, out List<ChronicleEntry> older);
            yield return null;
            if (ChannelOn)
            {
                foreach (object piece in WriteBeside(lines)) yield return piece;
                // both in the piece that opens the history: until then the agent's files are the old ones, both
                foreach (string file in new[] { ChannelText, ChannelData })
                {
                    Files.Close(file);
                    if (!Files.SwapIn(file)) throw new IOException(Path.GetFileName(file) + " could not be swapped in");
                }
            }
            OpenWith(lines, older);
        }

        /// <summary>The history is whole: shown from here on, with what came meanwhile after it.</summary>
        private void OpenWith(List<ChronicleEntry> lines, List<ChronicleEntry> older)
        {
            List<ChronicleEntry> since = Meanwhile.ToList();
            Meanwhile.Clear();
            lock (Gate)
            {
                Entries.Clear();
                Entries.AddRange(lines);
                // the game's own lines join the file, labelled with this session; nothing in it is rewritten or cut
                _fromGame = null;
                foreach (ChronicleEntry e in older) Write(e);
                foreach (ChronicleEntry e in Behind) Write(e);
                Behind.Clear();
                _open = true;
                foreach (ChronicleEntry e in since)
                {
                    Entries.Add(e);
                    Mirror(e);
                }
            }
            int cut = Math.Max(0, (_reader?.InAll ?? 0) - (lines.Count - older.Count));
            LinesRead = _reader?.Read ?? 0;
            BytesSearched = _reader?.Searched ?? 0;
            Places = _reader?.Places;
            _reader = null;
            Diag.Event("chronicle", "loaded", new
            {
                realm = _realm, lines = lines.Count, other_histories = cut, seeded_from_game = older.Count, history = _history.ToString(), lines_read = LinesRead, places = Places,
                bytes_searched = BytesSearched, pieces = _taken, longest_piece_ms = Math.Round(_longest * 1000.0 / Stopwatch.Frequency, 1), meanwhile = since.Count,
                wall_ms = Math.Round((Stopwatch.GetTimestamp() - _began) * 1000.0 / Stopwatch.Frequency, 1)
            });
            if (cut > 0)
                Log.Line("chronicle of " + (_realmName ?? _realm) + ": " + lines.Count + " lines are this save's history; " + cut + " lines of other saves' histories are left aside (kept in the file).");
            if (older.Count > 0) Log.Line("chronicle: " + older.Count + " lines from the game's own history log, for the time before our own records.");
        }

        /// <summary>A line into the file, behind all that stands there; kept while another program holds the file shut.</summary>
        private void Write(ChronicleEntry e)
        {
            if (!_open && _fromGame != null && _realm == _seedRealm && (Behind.Count > 0 || _fromGame.Any(g => g.Hours == e.Hours && BeforeLoad(g)))) { Behind.Add(e); return; }
            Unwritten.Enqueue(e);
            if (_upTo >= 0 && !_held && Stopwatch.GetTimestamp() >= _writeAt) WriteDown();
        }

        private void WriteDown()
        {
            while (Unwritten.Count > 0)
            {
                // a last line cut off by a crash gets its end first, so it doesn't take the next one with it
                if (_cutOff && Files.Append(_file, "")) _cutOff = false;
                if (_cutOff || !Files.Append(_file, Json.Line(Unwritten.Peek()))) { _writeAt = Later(); return; }
                Unwritten.Dequeue();
            }
            _writeAt = 0;
        }

        /// <summary>The game is left or closing: lines the file could not take yet are tried once more; the log says when they are lost.</summary>
        internal void LastTry()
        {
            foreach (ChronicleEntry e in Behind) Unwritten.Enqueue(e);
            Behind.Clear();
            if (Unwritten.Count == 0) return;
            if (_upTo < 0)
            {
                // held shut since the load, and perhaps let go since the last try
                try { Look(); }
                catch (Exception x) { Diag.Swallowed("opening the chronicle", x); }
            }
            if (_upTo >= 0) WriteDown();
            if (Unwritten.Count == 0) return;
            Diag.Alarm("history_lines_lost", "(" + _realm + ") " + Unwritten.Count + " lines of the realm's history could not be written down before the game was left: another program held " + _file + " shut.",
                       true, new { realm = _realm, lines = Unwritten.Count });
            Unwritten.Clear();
        }

        /// <summary>A line into the agent's channel.</summary>
        private void Mirror(ChronicleEntry e)
        {
            if (!ChannelOn) return;
            Files.Append(ChannelData, Json.Line(new { e.Hours, e.Date, e.Kind, e.Text }));
            Files.Append(ChannelText, Show(e));
        }

        /// <summary>chronicle.txt, to read: its heading, then a line each.</summary>
        private IEnumerable<string> Told(List<ChronicleEntry> lines)
        {
            yield return "THE CHRONICLE OF " + (_realmName ?? _realm ?? "YOUR REALM").ToUpperInvariant() + "\n"
                         + "Everything your realm has learned, oldest first: wars and peace, sieges, raids, holdings won and lost, battles and who won, "
                         + "lords captured, killed or set free, armies formed and broken up, enemy armies sighted, and your orders with what became of them. "
                         + "Lines marked (from the game's records) come from the game's own history, from before this chronicle was kept.\n\n";
            foreach (ChronicleEntry e in lines) yield return Show(e) + "\n";
        }

        /// <summary>chronicle.jsonl, for the war room.</summary>
        private static IEnumerable<string> Rows(List<ChronicleEntry> lines) => lines.Select(e => Json.Line(new { e.Hours, e.Date, e.Kind, e.Text }) + "\n");

        /// <summary>The whole chronicle for the agent channel, a piece at a time, each file beside the old one.</summary>
        private IEnumerable WriteBeside(List<ChronicleEntry> lines)
        {
            foreach (KeyValuePair<string, IEnumerable<string>> file in new[] { new KeyValuePair<string, IEnumerable<string>>(ChannelText, Told(lines)), new KeyValuePair<string, IEnumerable<string>>(ChannelData, Rows(lines)) })
            {
                using (StreamWriter w = Files.Beside(file.Key))
                {
                    long began = Stopwatch.GetTimestamp();
                    foreach (string line in file.Value)
                    {
                        w.Write(line);
                        if (Within(began)) continue;
                        yield return null;
                        began = Stopwatch.GetTimestamp();
                    }
                }
                yield return null;
            }
        }

        private static bool Within(long began) => (Stopwatch.GetTimestamp() - began) * 1000 <= ChronicleFile.PieceMs * Stopwatch.Frequency;
        // ontology:end chronicle-load

        /// <summary>A notice (worker): into the chronicle of the realm it reached, unless it is kept quiet.</summary>
        public void FromNotice(Notice n)
        {
            if (n == null || n.Quiet != null || string.IsNullOrEmpty(n.Text)) return;
            if (!_open && !_known) { WaitingNotices.Add(n); return; }
            if (!n.Factions.Contains(_realm)) return;
            Add(new ChronicleEntry { Hours = n.Hours, Kind = n.Kind, Text = n.Text, Place = n.Place, Party = n.Party });
        }

        /// <summary>A line of our own (worker): an enemy army sighted, an order given or refused.</summary>
        public void Line(double hours, string kind, string text, string place = null, string party = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            var e = new ChronicleEntry { Hours = hours, Kind = kind, Text = text, Place = place, Party = party };
            if (!_open && !_known) { WaitingLines.Add(e); return; }
            Add(e);
        }

        private void Add(ChronicleEntry e)
        {
            // a line whose hour is not known yet (the game's clock not read) takes the latest hour copied
            if (double.IsNaN(e.Hours) || e.Hours < 0) e.Hours = Brain.Latest?.Hours ?? (double.IsNaN(_knownAt) ? 0 : _knownAt);
            lock (Gate)
            {
                e.Date = Text.When(e.Hours);
                if (e.Load == null) e.Load = _history.Label;
                Write(e);
                // its history isn't whole yet: it comes after that (OpenWith)
                if (!_open) Meanwhile.Add(e);
                else
                {
                    Entries.Add(e);
                    Mirror(e);
                }
            }
            Diag.Count("chronicle:lines");
        }

        /// <summary>The lines of the last hours (the report's RECENT HISTORY), newest last: the news first, the orders' own lines in what room is left of max (Common.RecentHistory, 0.13.16).</summary>
        public List<string> Recent(double now, double withinHours, int max)
        {
            lock (Gate)
            {
                List<int> shown = Common.RecentHistory.Pick(Entries.Select(e => e.Hours).ToList(), Entries.Select(e => e.Kind).ToList(), now, withinHours, max);
                return shown.Select(i => Show(Entries[i])).ToList();
            }
        }

        /// <summary>The last lines that name a party or a lord (0.17.3: what the realm saw the human player do), newest last.</summary>
        public List<string> Mentioning(IEnumerable<string> words, int max)
        {
            List<string> w = words.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            if (w.Count == 0) return new List<string>();
            lock (Gate) return Entries.Where(e => e.Text != null && w.Any(x => e.Text.IndexOf(x, StringComparison.Ordinal) >= 0)).Skip(0).Reverse().Take(max).Reverse().Select(Show).ToList();
        }

        /// <summary>For the console: the last lines, and where the whole chronicle is.</summary>
        public string Last(int n)
        {
            lock (Gate)
            {
                if (Awaited) return "The chronicle of " + _realmName + " is still being read; ask again in a moment.";
                if (!_open) return "No chronicle yet: it starts at the first in-game hour after a campaign is loaded.";
                if (Entries.Count == 0) return "The chronicle of " + _realmName + " is empty so far. It is kept in " + _file;
                IEnumerable<string> lines = Entries.Skip(Math.Max(0, Entries.Count - n)).Select(Show);
                return string.Join("\n", lines) + "\n(" + Entries.Count + " lines in all, " + Entries.Count(e => e.From == "game") + " of them from the game's own history log; kept in " + _file
                       + (ChannelOn ? " and the agent's chronicle.txt" : "") + ")";
            }
        }

        private static string Show(ChronicleEntry e) => (e.Date ?? Text.When(e.Hours)) + " · " + e.Text + (e.From == "game" ? " (from the game's records)" : "");
    }
}
