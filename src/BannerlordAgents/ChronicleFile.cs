using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents
{
    /// <summary>
    /// A realm's history file read back in pieces, only the stretches written by the sessions a save lived through (Dec 28, 2026, KNOWN-FAULTS 85: my realm's 730,000 lines were
    /// read one by one at every load, 717,000 of them other saves', and no order moved meanwhile). A session writes its lines in one go, so the file is a row of stretches, one
    /// session each; where they stand is kept beside it (chronicle_&lt;realm&gt;.index.json). The history itself is the truth: places that are missing, unreadable or don't fit it are
    /// found anew by looking through it, and lines added since are looked through alone. Read gives one piece at a time (about PieceMs); worker only.
    /// Built from the ontology's unit chronicle-load.
    /// </summary>
    internal sealed class ChronicleFile
    {
        /// <summary>After how long a piece lets go. A single read or write of the disk can make one longer (memory.piece-most is what an order may wait).</summary>
        internal const int PieceMs = 20;
        /// <summary>How the places are had: those noted, found anew, or none at all (every line is taken apart, as before Dec 28).</summary>
        internal const int Noted = 0, Anew = 1, Whole = 2;
        private const int Version = 1, Sample = 256;

        /// <summary>One session's lines, standing together.</summary>
        private sealed class Stretch
        {
            public string Load;
            public long From, Bytes;
            public int Lines;
            /// <summary>A fingerprint of its session's name, its number of lines and its first, middle and last bytes.</summary>
            public string Mark;
            /// <summary>Whose lines it holds isn't known: all are read, and each says it for itself.</summary>
            public bool Any;
        }

        /// <summary>The noted places don't fit the history.</summary>
        internal sealed class MisfitException : Exception { public MisfitException(string why) : base(why) { } }

        private readonly string _path;
        private byte[] _buffer = new byte[1 << 20];
        private long _pieceBegan;

        public ChronicleFile(string path) { _path = path; }

        /// <summary>The lines of the save's history, in the file's order.</summary>
        public readonly List<ChronicleEntry> Lines = new List<ChronicleEntry>();
        /// <summary>Lines in the whole file, and those taken apart.</summary>
        public int InAll, Read;
        /// <summary>Bytes looked through to learn where the sessions stand.</summary>
        public long Searched;
        /// <summary>For the log: how the places were had.</summary>
        public string Places = "no file";

        public static string IndexFile(string path) => Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + ".index.json");

        /// <summary>The file's length, and whether its last line was cut off (no line end). Throws when it can't be opened.</summary>
        public static void Look(string path, out long length, out bool cutOff)
        {
            length = 0;
            cutOff = false;
            if (!File.Exists(path)) return;
            using (FileStream fs = Open(path))
            {
                length = fs.Length;
                if (length == 0) return;
                fs.Position = length - 1;
                cutOff = fs.ReadByte() != '\n';
            }
        }

        private static FileStream Open(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        /// <summary>The first upTo bytes of the history read, a piece at each step; how: Noted, Anew or Whole.</summary>
        public IEnumerable Pieces(History history, long upTo, int how)
        {
            _pieceBegan = Stopwatch.GetTimestamp();
            if (upTo <= 0 || !File.Exists(_path)) yield break;
            using (FileStream fs = Open(_path))
            {
                if (fs.Length < upTo) upTo = fs.Length;   // changed by hand since the load: what is there
                List<Stretch> places;
                if (how == Whole)
                {
                    places = new List<Stretch> { new Stretch { Any = true, Bytes = upTo } };
                    Places = "not used";
                }
                else
                {
                    places = how == Noted ? Kept(upTo) : null;
                    if (places != null)
                        for (int i = 0; i < places.Count; i++)
                        {
                            if (MarkOf(fs, places[i]) != places[i].Mark)
                            {
                                Diag.Event("chronicle", "places don't fit", new { file = Path.GetFileName(_path), load = places[i].Load, from = places[i].From });
                                places = null;
                                break;
                            }
                            if (Over()) { yield return null; Begin(); }
                        }
                    Places = places == null ? "found anew" : "as noted";
                    places = places ?? new List<Stretch>();
                    int before = places.Count;
                    long covered = before == 0 ? 0 : places[before - 1].From + places[before - 1].Bytes, ends = covered;
                    int changedFrom = before;
                    // the lines added since the places were noted (all of them, when none were)
                    var added = new LineWalk(fs, this, covered, upTo);
                    byte[] label = null;
                    while (added.Next())
                    {
                        if (!added.Ended) break;   // cut off by a crash: read below, and looked through again next time
                        Stretch last = places.Count > 0 ? places[places.Count - 1] : null;
                        if (last != null && label == null) label = Encoding.UTF8.GetBytes(last.Load ?? "");
                        string load = null;
                        if (last == null) load = SessionOf(added, null);
                        if (last == null || !SameSession(added, last, label, out load))
                        {
                            last = new Stretch { Load = load, From = ends };
                            places.Add(last);
                            label = null;
                        }
                        if (places.Count - 1 < changedFrom) changedFrom = places.Count - 1;
                        last.Bytes += added.After - ends;
                        if (!added.Blank) last.Lines++;
                        ends = added.After;
                        if (Over()) { Searched = ends - covered; yield return null; Begin(); }
                    }
                    Searched = upTo - covered;
                    if (ends > covered)
                    {
                        if (Places == "as noted") Places = "noted, and those added since";
                        for (int i = changedFrom; i < places.Count; i++)
                        {
                            places[i].Mark = MarkOf(fs, places[i]);
                            if (Over()) { yield return null; Begin(); }
                        }
                        Note(places, ends);
                        yield return null;
                        Begin();
                    }
                    if (ends < upTo) places.Add(new Stretch { Any = true, From = ends, Bytes = upTo - ends, Lines = 1 });
                }
                bool told = false;
                foreach (Stretch p in places)
                {
                    InAll += p.Lines;
                    if (!p.Any && !history.Through(p.Load)) continue;
                    int lines = 0;
                    var walk = new LineWalk(fs, this, p.From, p.From + p.Bytes);
                    while (walk.Next())
                    {
                        if (walk.Blank) continue;
                        foreach (string line in walk.Text())
                        {
                            if (line.Trim().Length == 0) continue;
                            Read++;
                            ChronicleEntry e = null;
                            try { e = Entry(line); }
                            catch (Exception x)
                            {
                                // a line half-written when the game closed: passed over, and said so once
                                if (!told) { told = true; Diag.Swallowed("reading a line of the chronicle", x); }
                            }
                            if (e == null) continue;
                            if (!p.Any && !History.Same(e.Load, p.Load)) throw new MisfitException("a line of session " + (e.Load ?? "(none)") + " stands among those of " + (p.Load ?? "(none)"));
                            if (history.Holds(e.Load, e.Hours)) Lines.Add(e);
                        }
                        lines++;
                        if (Over()) { yield return null; Begin(); }
                    }
                    if (how == Whole) InAll += lines;
                    else if (!p.Any && lines != p.Lines) throw new MisfitException(lines + " lines of session " + (p.Load ?? "(none)") + " where " + p.Lines + " are noted");
                }
            }
        }

        private void Begin() => _pieceBegan = Stopwatch.GetTimestamp();
        private bool Over() => (Stopwatch.GetTimestamp() - _pieceBegan) * 1000 > PieceMs * Stopwatch.Frequency;

        /// <summary>A line as it was written. Throws for one that is no whole object.</summary>
        private static ChronicleEntry Entry(string line)
        {
            JObject o = JObject.Parse(line);
            return new ChronicleEntry
            {
                Hours = (double?)o["hours"] ?? 0, Date = (string)o["date"], Kind = (string)o["kind"], Text = (string)o["text"],
                Place = (string)o["place"], Party = (string)o["party"], From = (string)o["from"], Load = (string)o["load"]
            };
        }

        // ---------- whose line it is ----------

        private static readonly byte[] LoadKey = Encoding.UTF8.GetBytes(",\"load\":\"");

        /// <summary>Is the line of the last stretch's session (label: its name in bytes)? A blank line, and one that can't be read, stays with it. load: the line's own session.</summary>
        private static bool SameSession(LineWalk line, Stretch last, byte[] label, out string load)
        {
            load = last.Load;
            if (line.Blank) return true;
            if (Ends(line, out int from, out int count))
            {
                if (count == label.Length && count > 0)
                {
                    byte[] b = line.Bytes;
                    int i = 0;
                    while (i < count && b[from + i] == label[i]) i++;
                    if (i == count) return true;
                }
                load = Encoding.UTF8.GetString(line.Bytes, from, count);
            }
            else load = SessionOf(line, last.Load);
            return History.Same(load, last.Load);
        }

        /// <summary>The session of a line, otherwise for a line that can't be read.</summary>
        private static string SessionOf(LineWalk line, string otherwise)
        {
            if (line.Blank) return otherwise;
            if (Ends(line, out int from, out int count)) return Encoding.UTF8.GetString(line.Bytes, from, count);
            try { return Entry(line.Text()[0]).Load; }
            catch (Exception) { return otherwise; }   // told where it is read
        }

        /// <summary>
        /// Does the line end with its session, as every line of ours does: ,"load":"..."}? Then its place, without taking the line apart: a quote inside a text is always written
        /// with a backslash before it, so these bytes can't stand in one.
        /// </summary>
        private static bool Ends(LineWalk line, out int from, out int count)
        {
            from = count = 0;
            byte[] b = line.Bytes;
            int s = line.Start, e = line.End;
            if (e - s < LoadKey.Length + 3 || b[e - 1] != '}' || b[e - 2] != '"') return false;
            int q = e - 3;
            while (q > s && b[q] != '"') { if (b[q] == '\\') return false; q--; }
            int k = q - LoadKey.Length + 1;
            if (k <= s) return false;
            for (int i = 0; i < LoadKey.Length; i++) if (b[k + i] != LoadKey[i]) return false;
            from = q + 1;
            count = e - 2 - from;
            return true;
        }

        // ---------- the places, beside the history ----------

        /// <summary>The noted places, when they are whole and lie within the history; null otherwise.</summary>
        private List<Stretch> Kept(long length)
        {
            string file = IndexFile(_path);
            try
            {
                if (!File.Exists(file)) return null;
                JObject o;
                using (FileStream fs = Open(file))
                using (var sr = new StreamReader(fs, Encoding.UTF8)) o = Json.Raw(sr.ReadToEnd());
                if ((int?)o["version"] != Version || !(o["stretches"] is JArray rows)) return null;
                var list = new List<Stretch>();
                long at = 0;
                foreach (JToken r in rows)
                {
                    var p = new Stretch { Load = (string)r["load"], From = (long)r["from"], Bytes = (long)r["bytes"], Lines = (int)r["lines"], Mark = (string)r["mark"] };
                    if (p.From != at || p.Bytes <= 0 || p.Lines < 0 || p.Mark == null) return null;
                    at += p.Bytes;
                    list.Add(p);
                }
                return at == (long)o["covers"] && at <= length ? list : null;
            }
            catch (Exception e)
            {
                Diag.Swallowed("reading " + Path.GetFileName(file), e);
                return null;
            }
        }

        private void Note(List<Stretch> places, long covers)
            => Files.Overwrite(IndexFile(_path), Json.Line(new { Version, Covers = covers, Stretches = places.Select(p => new { p.Load, p.From, p.Bytes, p.Lines, p.Mark }).ToList() }));

        /// <summary>The fingerprint of a stretch: its session's name, its number of lines, and its first, middle and last bytes, all of a short one (64-bit FNV-1a).</summary>
        private string MarkOf(FileStream fs, Stretch p)
        {
            ulong h = 14695981039346656037UL;
            foreach (byte b in Encoding.UTF8.GetBytes((p.Load ?? "(none)") + "|" + p.Lines.ToString(BannerlordAgents.Text.Inv) + "|")) h = unchecked((h ^ b) * 1099511628211UL);
            void Part(long from, int count)
            {
                fs.Position = from;
                int have = 0;
                while (have < count)
                {
                    int n = fs.Read(_buffer, have, count - have);
                    if (n <= 0) throw new EndOfStreamException("the history ended before its time");
                    have += n;
                }
                for (int i = 0; i < count; i++) h = unchecked((h ^ _buffer[i]) * 1099511628211UL);
            }
            if (p.Bytes <= 3 * Sample) Part(p.From, (int)p.Bytes);
            else
            {
                Part(p.From, Sample);
                Part(p.From + p.Bytes / 2, Sample);
                Part(p.From + p.Bytes - Sample, Sample);
            }
            return h.ToString("x16", BannerlordAgents.Text.Inv);
        }

        /// <summary>Walks the lines of a part of the file, without making texts of them.</summary>
        private sealed class LineWalk
        {
            private readonly FileStream _fs;
            private readonly ChronicleFile _of;
            private long _at, _left;
            private int _start, _scan, _have;
            private readonly bool _fromTop;

            public LineWalk(FileStream fs, ChronicleFile of, long from, long to)
            {
                _fs = fs;
                _of = of;
                _at = from;
                _left = to - from;
                _fromTop = from == 0;
                fs.Position = from;
            }

            public byte[] Bytes => _of._buffer;
            /// <summary>The line, without its end.</summary>
            public int Start, End;
            /// <summary>It has a line end; where in the file the next one begins.</summary>
            public bool Ended;
            public long After;

            public bool Blank
            {
                get
                {
                    for (int i = Start; i < End; i++) if (Bytes[i] != ' ' && Bytes[i] != '\t') return false;
                    return true;
                }
            }

            /// <summary>The line's text; more than one where a bare carriage return stands in it, which ends a line too.</summary>
            public string[] Text()
            {
                int s = Start;
                if (_fromTop && _at + s == 0 && End - s >= 3 && Bytes[s] == 0xEF && Bytes[s + 1] == 0xBB && Bytes[s + 2] == 0xBF) s += 3;
                string t = Encoding.UTF8.GetString(Bytes, s, End - s);
                return t.IndexOf('\r') < 0 ? new[] { t } : t.Split('\r');
            }

            public bool Next()
            {
                while (true)
                {
                    int end = _scan < _have ? Array.IndexOf(_of._buffer, (byte)'\n', _scan, _have - _scan) : -1;
                    if (end >= 0 || (_left == 0 && _have > _start))
                    {
                        Ended = end >= 0;
                        Start = _start;
                        End = Ended ? end : _have;
                        _start = _scan = Ended ? end + 1 : _have;
                        After = _at + _start;
                        if (End > Start && Bytes[End - 1] == '\r') End--;
                        return true;
                    }
                    if (_left == 0) return false;
                    _scan = _have;
                    if (_start > 0)
                    {
                        Buffer.BlockCopy(_of._buffer, _start, _of._buffer, 0, _have - _start);
                        _at += _start;
                        _have -= _start;
                        _scan = _have;
                        _start = 0;
                    }
                    else if (_have == _of._buffer.Length) Array.Resize(ref _of._buffer, _of._buffer.Length * 2);
                    int n = _fs.Read(_of._buffer, _have, (int)Math.Min(_left, _of._buffer.Length - _have));
                    if (n <= 0) throw new EndOfStreamException("the history ended before its time");
                    _have += n;
                    _left -= n;
                }
            }
        }
    }
}
