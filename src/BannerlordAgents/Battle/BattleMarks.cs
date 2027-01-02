using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace BannerlordAgents.Battle
{
    // What is marked on the field for me (contract battle-lieutenant, section 7): the spots a tool has found, the places it refused, and the sight lines of one spot. No game types in
    // this file; BattleMarksView draws it.

    /// <summary>One sight line on the map. Cut: where something stands in its way; null: it is free.</summary>
    internal sealed class MySight { public double[] From, To, Cut; }

    /// <summary>One place on the field with its numbers.</summary>
    internal sealed class MyMark
    {
        /// <summary>"spot 3", or a formation where it stands; null for a refused place.</summary>
        public string Name;
        public double[] At, Face;
        public double? Width;
        /// <summary>For its board: how high, what is seen from it, who sees it, the room and the way. Short: what stands there while I look at another one.</summary>
        public List<string> Lines = new List<string>();
        public string Short = "";
        /// <summary>Why it was refused.</summary>
        public string No;
        /// <summary>Where some of the men would stand.</summary>
        public List<double[]> Stands = new List<double[]>();
        /// <summary>What it was measured by; not written.</summary>
        [JsonIgnore] public SpotQuestion Asked;
        /// <summary>All that the game saw for that question.</summary>
        [JsonIgnore] public IReadOnlyList<SpotRow> Rows;
        /// <summary>The eyes of the men who would stand there, once they were looked up.</summary>
        [JsonIgnore] internal List<double[]> Eyes;
        [JsonIgnore] internal bool Spot => Name != null && No == null;
    }

    /// <summary>
    /// The places a battle's questions have brought, and which of them are marked now. It is told of every look at places (Looked) and puts the first and the second look of one
    /// question together: the first says what was refused, the second gives the spots their names.
    /// </summary>
    internal sealed class BattleMarkBook
    {
        internal const int SpotsMost = 8, RefusedMost = 12, FlagsMost = 96, SightsMost = 12;

        private readonly Dictionary<string, MyMark> _spots = new Dictionary<string, MyMark>(StringComparer.OrdinalIgnoreCase);
        private List<MyMark> _refused = new List<MyMark>();
        private SpotQuestion _first;

        /// <summary>What is marked now: spots first, then what was refused.</summary>
        internal List<MyMark> Shown { get; private set; } = new List<MyMark>();
        /// <summary>Goes up with each change of what is marked.</summary>
        internal int Version { get; private set; }
        /// <summary>The spots of the last question, in the order they were given; and the last question itself.</summary>
        internal List<MyMark> Last { get; private set; } = new List<MyMark>();
        internal SpotQuestion Question { get; private set; }
        /// <summary>The newest look of all, also a first one of which nothing could be used, and what the game saw in it: for a note.</summary>
        internal SpotQuestion Newest { get; private set; }
        internal IReadOnlyList<SpotRow> NewestRows { get; private set; }
        /// <summary>The first look of the newest question, by which its places were chosen or refused; null when it had none.</summary>
        internal SpotQuestion First { get; private set; }
        internal IReadOnlyList<SpotRow> FirstRows { get; private set; }

        /// <summary>The spot I look at, as the picture has it; and the sight lines of one spot, which are looked up in the battle's own turn.</summary>
        internal MyMark Chosen;
        internal MyMark SightsOf;
        internal List<MySight> Sights = new List<MySight>();

        internal MyMark By(string name) => name != null && _spots.TryGetValue(name.Trim(), out MyMark m) ? m : null;

        /// <summary>A look at places is done. A first look only chooses (keep is off): what it refused is remembered for the second one.</summary>
        internal void Looked(SpotQuestion q, IReadOnlyList<SpotRow> rows)
        {
            if (q == null || rows == null || rows.Count == 0) return;
            Newest = q;
            NewestRows = rows.ToList();
            if (!q.Keep)
            {
                _first = q;
                First = q;
                FirstRows = NewestRows;
                Last = new List<MyMark>();
                _refused = Pairs(q, rows).Select(p => Refused(q, p.Key, p.Value)).Where(m => m != null).Take(RefusedMost).ToList();
                return;
            }
            // of the same question, by whom it was asked for: else an older question's refusals would stand beside these spots
            if (q.One || _first == null || _first.Find != q.Find || _first.For != q.For) { _refused = new List<MyMark>(); First = null; FirstRows = null; }
            _first = null;
            Question = q;
            Last = new List<MyMark>();
            foreach (KeyValuePair<SpotTry, SpotRow> p in Pairs(q, rows))
            {
                if (p.Value.No != null) { _refused.Insert(0, new MyMark { At = p.Value.At, No = p.Value.No }); continue; }
                if (p.Value.Name == null || p.Value.At == null) continue;
                MyMark m = Measured(q, p.Key, p.Value);
                _spots[m.Name] = m;
                Last.Add(m);
                // with too little room for all, and still the best there was: once it has a name it is no refused place
                _refused.RemoveAll(x => Math.Abs(x.At[0] - m.At[0]) < 2 && Math.Abs(x.At[1] - m.At[1]) < 2 && Math.Abs(x.At[2] - m.At[2]) < 1.5);
            }
        }

        private int _lines;

        /// <summary>A line was only asked about: it gets its name and can be marked by it like a spot (battle-lieutenant.line-named).</summary>
        internal void Lined(BattleOrder o, BattleLineTold t)
        {
            List<double[]> stands = t?.Stands ?? new List<double[]>();
            if (stands.Count == 0) return;
            t.Name = "line " + ++_lines;
            string said = BattleLines.Words("", "", t).TrimStart(' ', ':');
            _spots[t.Name] = new MyMark { Name = t.Name, At = t.At ?? stands[stands.Count / 2], Face = t.Face, Width = t.Length, Stands = stands, Short = said, Lines = { BattleLines.Along(o?.Along, t.Length) + (o?.Shape == null ? "" : ", " + o.Shape), said } };
        }

        private static IEnumerable<KeyValuePair<SpotTry, SpotRow>> Pairs(SpotQuestion q, IReadOnlyList<SpotRow> rows)
            => rows.Take(q.Try.Count).Select((r, i) => new KeyValuePair<SpotTry, SpotRow>(q.Try[i], r));

        /// <summary>Null for a place that could be used, whether or not a better one was taken instead.</summary>
        private static MyMark Refused(SpotQuestion q, SpotTry t, SpotRow r)
        {
            string no = r.No ?? (r.See != null && r.See.Count > 0 && r.See.All(s => s.Free == 0) ? "the target can't be seen" : t.Room < q.Men ? "room for " + t.Room + " of " + q.Men : null);
            return no == null || r.At == null ? null : new MyMark { At = r.At, No = no };
        }

        private MyMark Measured(SpotQuestion q, SpotTry t, SpotRow r)
        {
            var m = new MyMark { Name = r.Name, At = r.At, Face = r.Face ?? t.Face, Width = r.Width ?? t.Width, Stands = t.Stands, Asked = q, Rows = NewestRows };
            SpotSeen see = r.See?.FirstOrDefault(), hidden = r.Hidden?.OrderByDescending(h => h.Free).FirstOrDefault();
            if (see != null)
            {
                m.Lines.Add(Math.Abs(see.Above) < 0.5 ? "as high as the target" : N(Math.Abs(see.Above)) + " m " + (see.Above > 0 ? "higher" : "lower"));
                m.Short = "sees " + Part(see.Free, see.Lines) + " of them" + (see.InRange < 0 || see.Free == 0 ? "" : ", " + Part(see.InRange, see.Lines) + " in bow range");
                m.Lines.Add(m.Short);
                m.Lines.Add(N(see.Near) + " to " + N(see.Far) + " m away" + (r.Way.HasValue ? ", " + N(r.Way.Value) + " m to walk" : ""));
            }
            if (hidden != null) m.Lines.Add("they see " + Part(hidden.Free, hidden.Lines) + " of you" + (hidden.InRange < 0 || hidden.Free == 0 ? "" : ", " + Part(hidden.InRange, hidden.Lines) + " in range"));
            if (t.Of == null && t.Room != null && q.Men != null) m.Lines.Add(t.Room >= q.Men ? "room for all " + q.Men : "room for " + t.Room + " of " + q.Men);
            return m;
        }

        /// <summary>A share in percent; nothing and everything only when it is that.</summary>
        private static string Part(int n, int of) => n <= 0 || of <= 0 ? "none" : n >= of ? "all" : Math.Max(1, Math.Min(99, (int)Math.Round(100.0 * n / of))) + "%";
        private static string N(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- what is marked

        /// <summary>
        /// The spots and refused places of my own question of this name. add: beside what is marked already. False: that question found nothing that can be marked.
        /// </summary>
        internal bool ShowFound(string find, bool add)
        {
            bool second = Question != null && Question.Find == find, first = _first != null && _first.Find == find;
            if (!second && !first) return false;
            if (Last.Count == 0 && _refused.Count == 0) return false;
            List<MyMark> was = add ? Shown : new List<MyMark>();
            Set(Last.Concat(was.Where(m => m.Spot && Last.All(l => l.Name != m.Name))), _refused.Concat(was.Where(m => !m.Spot)));
            return true;
        }

        /// <summary>
        /// These spots and crossings, by name. With the refused places when they belong to the same question. No names: the marks go. Gives back the names it doesn't know; when it knows none of those
        /// given, what is marked stays as it is.
        /// </summary>
        internal List<string> Show(IEnumerable<string> names)
        {
            List<string> all = (names ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList(), unknown = all.Where(n => By(n) == null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            List<MyMark> l = all.Select(By).Where(m => m != null).Distinct().ToList();
            if (l.Count > 0 || all.Count == 0) Set(l, l.Any(m => m.Asked != null && ReferenceEquals(m.Asked, Question)) ? _refused : new List<MyMark>());
            return unknown;
        }

        /// <summary>Places that no question brought, for instance the crossings of the field: known by name from now on, and marked only when somebody names them.</summary>
        internal void Keep(IEnumerable<MyMark> marks)
        {
            foreach (MyMark m in marks ?? Enumerable.Empty<MyMark>()) if (m?.Name != null && m.At != null && !_spots.ContainsKey(m.Name.Trim())) _spots[m.Name.Trim()] = m;
        }

        /// <summary>A crossing and its two ends as marks.</summary>
        internal static IEnumerable<MyMark> Of(BattleCrossing c)
            => c.Places().Select(p => new MyMark { Name = p.Key, At = p.Value, Face = c.Ahead, Width = p.Key == c.Name ? c.Width : null, Lines = c.Lines.ToList(), Short = c.Lines.FirstOrDefault() ?? "", Stands = new List<double[]> { p.Value } });

        /// <summary>What is marked now, a line each: for my lieutenant, who may be asked "why spot 2?". frame: its measure of the field.</summary>
        internal List<string> Said(BattleFrameOfReference frame)
            => Shown.Select(m => (m.Spot ? m.Name : "refused") + " at " + BattleText.At(frame.FromMap(m.At[0], m.At[1])) + ": " + (m.Spot ? string.Join("; ", m.Lines) : m.No)).ToList();

        internal void Clear() => Set(Enumerable.Empty<MyMark>(), Enumerable.Empty<MyMark>());

        private void Set(IEnumerable<MyMark> spots, IEnumerable<MyMark> refused)
        {
            var l = spots.Take(SpotsMost).ToList();
            l.AddRange(refused.Take(RefusedMost));
            if (l.Count == 0 && Shown.Count == 0) return;
            Shown = l;
            Version++;
        }

        /// <summary>The small flags: for each spot marked an equal share of what may stand at once.</summary>
        internal List<double[]> Flags()
        {
            List<MyMark> l = Shown.Where(m => m.Spot).ToList();
            return l.SelectMany(m => Spread(m.Stands, FlagsMost / Math.Max(1, l.Count))).ToList();
        }

        /// <summary>All of them, or so many taken evenly from first to last.</summary>
        private static IEnumerable<double[]> Spread(List<double[]> all, int most) => all.Count <= most ? all : Enumerable.Range(0, most).Select(i => all[(int)((long)i * all.Count / most)]);

        /// <summary>
        /// The sight lines of one spot, taken from all there are between its men and their targets so that they spread over both. free: how far a line gets from one point to another, by share of its length;
        /// 1 when nothing cuts it.
        /// </summary>
        internal static List<MySight> Between(IReadOnlyList<double[]> eyes, IReadOnlyList<double[]> breasts, Func<double[], double[], double> free)
        {
            var l = new List<MySight>();
            int all = eyes.Count * breasts.Count, n = Math.Min(SightsMost, all);
            for (int i = 0; i < n; i++)
            {
                double[] a = eyes[n == all ? i / breasts.Count : (int)((i + 0.5) * eyes.Count / n)], b = breasts[n == all ? i % breasts.Count : (int)((i + 0.5) * 0.6180339887 % 1 * breasts.Count)];
                double far = free(a, b);
                l.Add(new MySight { From = a, To = b, Cut = far >= 1 ? null : new[] { a[0] + (b[0] - a[0]) * far, a[1] + (b[1] - a[1]) * far, a[2] + (b[2] - a[2]) * far } });
            }
            return l;
        }
    }
}
