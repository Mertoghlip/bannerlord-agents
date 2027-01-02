using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace BannerlordAgents.Common
{
    /// <summary>A narrow way with ground nobody can cross on both sides: a bridge, a ford, a gap between rocks (ontology battle-picture.crossing). Places are metres on the map.</summary>
    public sealed class FieldCrossing
    {
        /// <summary>"crossing 1".</summary>
        public string Name;
        /// <summary>Its two ends. Near: the one fewer metres on foot from the start; where neither can be reached from there, the one nearer in a straight line.</summary>
        public double[] Near, Far;
        /// <summary>On it, halfway between the ends; and where it is narrowest.</summary>
        public double[] Middle, Narrow;
        /// <summary>Metres along it from end to end, and across it at its narrowest.</summary>
        public double Length, Width;
        /// <summary>From Near to Far, every few metres: x, y, and half the width there.</summary>
        public List<double[]> Path = new List<double[]>();
        /// <summary>The names of the other crossings told that lead to the same ground, and how many more do that aren't told.</summary>
        public List<string> Others = new List<string>();
        public int OthersLeftOut;
        /// <summary>Metres on foot from end to end over no crossing at all; null when there is no such way.</summary>
        public double? Round;
        /// <summary>No other way at all.</summary>
        public bool Only => Others.Count == 0 && OthersLeftOut == 0 && Round == null;
    }

    /// <summary>
    /// The crossings of a field, found and measured on its walking ground (contract battle-crossings, section 1). No game types, and nothing here throws on a field without walking ground.
    ///
    /// How: ground at least as wide as `narrow` is what a disc of that width can lie on. What is left over are the narrow pieces. One that touches the wide ground at two places that aren't the
    /// same bank is a way through; where the way through it that stays widest is narrowest, it is measured. A piece counts only when men would have to go a good deal farther without it.
    /// A single rock makes no crossing, and a pillar in one only takes its own width off. But what splits a way over more than half its length leaves two: the water between two bridges that lie
    /// close together is no rock. No more width is ever told than there is ground to stand on.
    /// </summary>
    public sealed class FieldCrossings
    {
        /// <summary>The nearest to the line straight ahead of the start first.</summary>
        public List<FieldCrossing> Told = new List<FieldCrossing>();
        public int LeftOut;
        /// <summary>At least a twentieth of the walking ground can't be reached on foot from the start.</summary>
        public bool CutOff;
        /// <summary>For the log: how many narrow ways were gone into, whether they count or not, and how long all of it took (seconds).</summary>
        public int Ways;
        public double Took;

        /// <summary>An end lies where the way is at most so much wider than at its narrowest (metres).</summary>
        private const double Opens = 5;
        /// <summary>More ways than these through one narrow piece are no ground I can tell crossings on: then they aren't known.</summary>
        private const int LanesMost = 200;

        /// <summary>
        /// walk: nx * ny, row by row (y outer), 0 where nobody can stand. edge: the corners of the field; what lies outside counts as ground nobody can cross. start: where the army of the one who is
        /// told stood at the start; ahead: which way it looks. seconds: the longest it may take, 0 for no limit. Null when that wasn't enough: then nothing is known, for half a search would tell
        /// of a way round that leads over a crossing nobody has looked at yet.
        /// </summary>
        public static FieldCrossings Find(byte[] walk, int nx, int ny, double x0, double y0, double step, IList<double[]> edge, double[] start, double[] ahead,
            double narrow = 40, double rocks = 30, double detour = 150, int most = 5, double seconds = 0)
        {
            var r = new FieldCrossings();
            if (walk == null || nx < 3 || ny < 3 || walk.Length < nx * ny || !(step > 0) || start == null || start.Length < 2 || ahead == null || ahead.Length < 2) return r;
            Stopwatch clock = Stopwatch.StartNew();
            try { new Finder(walk, nx, ny, x0, y0, step, edge, clock, seconds).Run(r, start, ahead, narrow, rocks, detour, Math.Max(0, most)); }
            catch (Late) { return null; }
            r.Took = clock.Elapsed.TotalSeconds;
            return r;
        }

        /// <summary>How far men can stand side by side through this point, across the way (dx, dy) they look, up to `most` metres; 0 where nobody can stand.</summary>
        public static double Beside(byte[] walk, int nx, int ny, double x0, double y0, double step, double x, double y, double dx, double dy, double most = 200)
        {
            double l = Math.Sqrt(dx * dx + dy * dy);
            if (walk == null || walk.Length < nx * ny || !(step > 0) || !(l > 1e-9)) return 0;
            bool Free(double px, double py)
            {
                int ix = (int)Math.Round((px - x0) / step), iy = (int)Math.Round((py - y0) / step);
                return ix >= 0 && iy >= 0 && ix < nx && iy < ny && walk[iy * nx + ix] != 0;
            }
            if (!Free(x, y)) return 0;
            double ux = -dy / l, uy = dx / l, go = step / 2, far = 0;
            foreach (int side in new[] { 1, -1 })
                for (double t = go; far < most && Free(x + side * ux * t, y + side * uy * t); t += go) far += go;
            return Math.Min(most, far);
        }

        // ---------------------------------------------------------------- the work

        /// <summary>It took longer than it may.</summary>
        private sealed class Late : Exception { }

        private sealed class Finder
        {
            // the grid with one row of ground nobody can cross all round it, so that no neighbour is ever off it
            private readonly int _w, _h, _n;
            private readonly double _x0, _y0, _step;
            // what somebody can stand on as the map has it; the same with single rocks filled; and which cells were filled
            private readonly bool[] _real;
            private bool[] _free;
            private readonly bool[] _stone;
            private readonly int[] _four, _eight;
            private readonly Stopwatch _clock;
            private readonly double _seconds;
            // used again and again, and left as they were found: the walk in Between and where it goes; and in Through each cell's side (from 1), the cell it was taken in from, and what is done
            private readonly int[] _walk, _side, _back;
            private readonly bool[] _goal, _done;
            private readonly List<int> _seen = new List<int>();

            private void InTime() { if (_seconds > 0 && _clock.Elapsed.TotalSeconds > _seconds) throw new Late(); }

            internal Finder(byte[] walk, int nx, int ny, double x0, double y0, double step, IList<double[]> edge, Stopwatch clock, double seconds)
            {
                _clock = clock; _seconds = seconds;
                _w = nx + 2; _h = ny + 2; _n = _w * _h;
                _x0 = x0 - step; _y0 = y0 - step; _step = step;
                _real = new bool[_n];
                _free = _real;
                _stone = new bool[_n];
                _walk = new int[_n]; _side = new int[_n]; _back = new int[_n];
                _goal = new bool[_n]; _done = new bool[_n];
                for (int i = 0; i < _n; i++) _walk[i] = -1;
                _four = new[] { 1, -1, _w, -_w };
                _eight = new[] { 1, -1, _w, -_w, _w + 1, _w - 1, -_w + 1, -_w - 1 };
                bool bounded = edge != null && edge.Count >= 3;
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                        if (walk[y * nx + x] != 0 && (!bounded || Inside(edge, x0 + x * step, y0 + y * step))) _real[(y + 1) * _w + x + 1] = true;
            }

            private double X(int i) => _x0 + i % _w * _step;
            private double Y(int i) => _y0 + i / _w * _step;
            private double[] P(int i) => new[] { X(i), Y(i) };
            private double Apart(int a, int b) { double dx = a % _w - b % _w, dy = a / _w - b / _w; return Math.Sqrt(dx * dx + dy * dy) * _step; }

            private static bool Inside(IList<double[]> edge, double x, double y)
            {
                bool inside = false;
                for (int i = 0, j = edge.Count - 1; i < edge.Count; j = i++)
                    if (edge[i][1] > y != edge[j][1] > y && x < (edge[j][0] - edge[i][0]) * (y - edge[i][1]) / (edge[j][1] - edge[i][1]) + edge[i][0]) inside = !inside;
                return inside;
            }

            /// <summary>A way through a narrow piece, from the wide ground on one side to that on the other.</summary>
            private sealed class Piece
            {
                internal int Part;                       // which narrow piece it goes through
                internal List<int> SideA, SideB;         // cells of the wide ground where it begins and ends
                internal List<int> Way;                  // cell by cell; it may reach into the wide ground on either side, for that reaches into the mouth of a wide way
                internal List<double> Wide;              // for each of them, metres across it with what stands in it
                internal double Width, Off;              // at its narrowest; how far from the line straight ahead
                internal int Narrowest, From, To;        // places in Way; From and To: its ends
                internal int Begin, End, Cut;            // and where the narrow piece begins and ends, and is narrowest
                internal FieldCrossing Told;
            }

            // what the last search found: the narrow pieces, and how far each cell is from ground nobody can cross
            private int[] _part;
            private List<List<int>> _parts;
            private float[] _d;

            internal void Run(FieldCrossings r, double[] start, double[] ahead, double narrow, double rocks, double detour, int most)
            {
                FillRocks(rocks, narrow);
                int from = Nearest(start, _free);
                if (from < 0) return;
                int[] walked = Ways(new List<int> { from }, i => _free[i]);
                int all = 0, cut = 0;
                for (int i = 0; i < _n; i++) if (_free[i]) { all++; if (walked[i] < 0) cut++; }
                r.CutOff = cut * 20L >= all;

                List<Piece> pieces = Search(narrow);
                double l = Math.Sqrt(ahead[0] * ahead[0] + ahead[1] * ahead[1]);
                foreach (Piece p in pieces) p.Off = Off(P(p.Way[p.Narrowest]), start, l > 1e-9 ? ahead[0] / l : 1, l > 1e-9 ? ahead[1] / l : 0);
                pieces = pieces.OrderBy(p => p.Off).ToList();
                r.Ways = pieces.Count;
                List<List<int>> parts = _parts;
                int[] part = _part;

                // without all of them: how much farther would men have to go? Every one is asked, for a piece nobody looked at would pass for open ground. No walk goes farther than what decides it.
                var closed = new bool[parts.Count + 1];
                foreach (Piece p in pieces) closed[p.Part] = true;
                var count = new List<Piece>();
                // from end to end, as it is told: an end may lie before the narrow piece begins, or within it
                bool Counts(Piece p)
                {
                    double length = Along(p.Way, p.From, p.To), on = Beyond(p), round = Between(p.SideA, p.SideB, i => _free[i] && !closed[part[i]], length + detour - on);
                    return double.IsInfinity(round) || round + on - length >= detour;
                }
                foreach (Piece p in pieces) if (Counts(p)) count.Add(p);
                // and what then turns out to be none is open ground for the others: no man has to go round it
                for (int had = -1; had != count.Count && count.Count > 0;)
                {
                    had = count.Count;
                    closed = new bool[parts.Count + 1];
                    foreach (Piece p in count) closed[p.Part] = true;
                    count = count.Where(Counts).ToList();
                }
                if (count.Count == 0) return;

                // what hangs together when only those that count are closed
                closed = new bool[parts.Count + 1];
                foreach (Piece p in count) closed[p.Part] = true;
                bool Open(int i) => _free[i] && !closed[part[i]];
                var land = new int[_n];
                Parts(Open, land);
                List<Piece> told = count.Take(most).ToList();
                for (int k = 0; k < told.Count; k++)
                {
                    Piece p = told[k];
                    if (Later(walked, p, start)) { p.Way.Reverse(); List<int> s = p.SideA; p.SideA = p.SideB; p.SideB = s; int last = p.Way.Count - 1, f = p.From; p.From = last - p.To; p.To = last - f; f = p.Begin; p.Begin = last - p.End; p.End = last - f; p.Narrowest = last - p.Narrowest; p.Cut = last - p.Cut; }
                    p.Told = Made(p, k + 1);
                }
                foreach (Piece p in told) OtherWays(p, count, land, Open);
                r.Told = told.Select(p => p.Told).ToList();
                r.LeftOut = count.Count - told.Count;
            }

            /// <summary>
            /// The end at its last cell is the near one, and not that at its first: it is fewer metres on foot from the start. One that can be reached goes before one that can't; where neither can, or both
            /// are as far, the one nearer in a straight line.
            /// </summary>
            private bool Later(int[] walked, Piece p, double[] start)
            {
                int a = walked[p.Way[p.From]], b = walked[p.Way[p.To]];
                if (a != b && (a >= 0 || b >= 0)) return b >= 0 && (a < 0 || b < a);
                double Straight(int c) { double dx = X(c) - start[0], dy = Y(c) - start[1]; return dx * dx + dy * dy; }
                return Straight(p.Way[p.To]) < Straight(p.Way[p.From]);
            }

            /// <summary>How far a place lies from the line straight ahead; one behind the start as far as it is from the start.</summary>
            private static double Off(double[] p, double[] start, double ax, double ay)
            {
                double x = p[0] - start[0], y = p[1] - start[1];
                return x * ax + y * ay < 0 ? Math.Sqrt(x * x + y * y) : Math.Abs(x * ay - y * ax);
            }

            // ---------- the ground ----------

            /// <summary>All narrow ways through the ground as it is now (_free), each measured.</summary>
            private List<Piece> Search(double narrow)
            {
                _d = Distances(i => !_free[i]);
                double disc = (narrow / _step + 1) / 2;   // from the middle of a cell to the middle of the nearest one nobody can stand on, where the ground is as wide as that
                float[] toWide = Distances(i => _d[i] >= disc);
                var wide = new bool[_n];
                for (int i = 0; i < _n; i++) wide[i] = _free[i] && toWide[i] <= disc - 0.5;
                _part = new int[_n];
                _parts = Parts(i => _free[i] && !wide[i], _part);
                var pieces = new List<Piece>();
                for (int k = 0; k < _parts.Count; k++)
                {
                    InTime();
                    List<List<int>> sides = Sides(_parts[k], wide, narrow);
                    if (sides.Count < 2) continue;
                    // once a way is found it is shut at its narrowest: what still leads through is another one, with something between them
                    var shut = new HashSet<int>();
                    for (int turn = 0; ; turn++)
                    {
                        List<Piece> more = Through(k + 1, sides, shut);
                        if (more.Count == 0) break;
                        if (turn == LanesMost) throw new Late();
                        foreach (Piece p in more)
                        {
                            Measure(p);
                            Shut(p.Way[p.Cut], shut);
                            // over a short and wide gap the line that shuts it can leave a corner open: that is the same one, for nothing stands between the two
                            if (p.Width < narrow && !pieces.Any(o => o.Part == p.Part && (o.SideA == p.SideA && o.SideB == p.SideB || o.SideA == p.SideB && o.SideB == p.SideA) && Sees(o.Way[o.Cut], p.Way[p.Cut]))) pieces.Add(p);
                        }
                    }
                }
                return pieces;
            }

            /// <summary>
            /// Single rocks are filled, so that none of them makes a crossing or moves one: the width they take is counted off (_stone). Not filled is what splits a gap over more than half its
            /// length, such as the water between two bridges. Each is judged by the gap it lies in, with all of them filled.
            /// </summary>
            private void FillRocks(double rocks, double narrow)
            {
                if (!(rocks > 0)) return;
                List<List<int>> small = Small(rocks);
                if (small.Count == 0) return;
                _free = (bool[])_real.Clone();
                foreach (List<int> s in small) foreach (int c in s) _free[c] = true;
                _d = Distances(i => !_free[i]);
                // two ways narrower than `narrow`, and what lies between them
                List<List<int>> split = small.Where(s => Splits(s, 2 * narrow + rocks, 3 * rocks)).ToList();
                foreach (List<int> s in small) foreach (int c in s) _stone[c] = true;
                foreach (List<int> s in split) foreach (int c in s) { _free[c] = false; _stone[c] = false; }
            }

            /// <summary>It lies in a gap at most so wide (metres) and runs along more than half of it. far: how far the gap is followed to each side, more than twice as far as a rock can reach.</summary>
            private bool Splits(List<int> rock, double widest, double far)
            {
                InTime();
                double mx = rock.Average(c => (double)(c % _w)), my = rock.Average(c => (double)(c / _w)), least = double.PositiveInfinity;
                int at = rock[0];
                foreach (int c in rock) { double ex = c % _w - mx, ey = c / _w - my, d = ex * ex + ey * ey; if (d < least) { least = d; at = c; } }
                if (2 * _d[at] * _step > widest + _step) return false;   // the nearer side alone is too far away
                if (!Line(at, widest, out double ux, out double uy)) return false;
                double left = Reach(at % _w, at / _w, ux, uy, widest), right = Reach(at % _w, at / _w, -ux, -uy, widest), here = Math.Max(_step, (left + right - 0.5) * _step);
                int mid = At((int)Math.Round(at % _w + ux * (left - right) / 2), (int)Math.Round(at / _w + uy * (left - right) / 2));   // the gap's middle there: the rock may lie beside it
                Follow(mid, -uy, ux, widest, far, out List<int> way, out List<double> wide);
                Follow(mid, uy, -ux, widest, far, out List<int> back, out List<double> backWide);
                back.Reverse(); backWide.Reverse();
                back.Add(mid); backWide.Add(here);
                way.InsertRange(0, back); wide.InsertRange(0, backWide);
                double most = wide.Min() + Opens;
                int from = wide.FindIndex(w => w <= most), to = wide.FindLastIndex(w => w <= most), lies = 0;
                // along the way as it runs there, from its one end to its other
                int a = way[Math.Max(from, back.Count - 16)], b = way[Math.Min(to, back.Count + 14)];
                double dx = b % _w - a % _w, dy = b / _w - a / _w, l = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy));
                double On(int c) => ((c % _w) * dx + (c / _w) * dy) / l;
                double begins = On(way[from]), ends = On(way[to]), first = double.PositiveInfinity, last = double.NegativeInfinity;
                foreach (int c in rock)
                {
                    int near = from;
                    least = double.PositiveInfinity;
                    for (int i = from; i <= to; i++) { double d = Apart(c, way[i]); if (d < least) { least = d; near = i; } }
                    double on = Math.Max(begins, Math.Min(ends, On(c)));
                    first = Math.Min(first, on); last = Math.Max(last, on);
                    // what lies before the gap is nearest to its very end
                    if (near > from && near < to || least <= _step) lies++;
                }
                return lies * 2 >= rock.Count && (last - first + 1) * _step > (Along(way, from, to) + _step) / 2;
            }

            /// <summary>
            /// From a cell on along the gap it lies in, cell by cell, keeping to its middle and turning with it, until it is wider than `widest` or `far` metres are gone. How wide it is there is measured
            /// straight across the way it goes: the nearest blocked cell may be a corner behind or ahead. dx, dy: which way, a unit vector.
            /// </summary>
            private void Follow(int at, double dx, double dy, double widest, double far, out List<int> on, out List<double> wide)
            {
                on = new List<int>(); wide = new List<double>();
                double x = at % _w, y = at / _w;
                int last = at;
                for (double gone = 0; gone * _step < far; gone += 0.5)
                {
                    x += dx / 2; y += dy / 2;
                    int i = At((int)Math.Round(x), (int)Math.Round(y));
                    if (i < 0 || !_free[i]) return;
                    double left = Reach(x, y, -dy, dx, widest), right = Reach(x, y, dy, -dx, widest), w = Math.Max(_step, (left + right - 0.5) * _step);
                    if (w > widest) return;
                    double aside = Math.Max(-0.25, Math.Min(0.25, (left - right) / 2));
                    x -= dy * aside; y += dx * aside;
                    if (i == last) continue;
                    on.Add(i); wide.Add(w);
                    last = i;
                    // it turns with the gap, half of what it should each time
                    if (!Narrowest(x, y, Math.Atan2(dx, -dy), 4, widest, out double turned)) continue;
                    dx = Math.Sin(turned); dy = -Math.Cos(turned);
                }
            }

            /// <summary>The line across the ground through a cell on which it is narrowest: a unit vector along it. False when it is wider than `most` metres every way.</summary>
            private bool Line(int at, double most, out double ux, out double uy)
            {
                double x = at % _w, y = at / _w, best = double.PositiveInfinity, angle = 0;
                for (int k = 0; k < Turns; k++) { double w = Wide(x, y, k * Math.PI / Turns, most); if (w < best) { best = w; angle = k * Math.PI / Turns; } }
                ux = uy = 0;
                if (double.IsInfinity(best)) return false;
                // on a staircase of cells several lines are as short as the shortest: the middle of them, and once more about that
                for (int k = 0; k < 3; k++) Narrowest(x, y, angle, 6, most, out angle);
                ux = Math.Cos(angle); uy = Math.Sin(angle);
                return true;
            }

            /// <summary>Half a turn in so many steps.</summary>
            private const int Turns = 36;

            /// <summary>Turns a line across half way towards the middle of those that are shortest, up to so many steps to either side.</summary>
            private bool Narrowest(double x, double y, double angle, int steps, double most, out double turned)
            {
                turned = angle;
                var w = new double[2 * steps + 1];
                double least = double.PositiveInfinity, sum = 0;
                for (int k = -steps; k <= steps; k++) { w[k + steps] = Wide(x, y, angle + k * Math.PI / Turns, most); least = Math.Min(least, w[k + steps]); }
                if (double.IsInfinity(least)) return false;
                int n = 0;
                for (int k = -steps; k <= steps; k++) if (w[k + steps] <= least + _step) { sum += k; n++; }
                turned = angle + sum / n / 2 * Math.PI / Turns;
                return true;
            }

            /// <summary>Metres across the ground through a place, along this angle; infinity when it is more than `most`.</summary>
            private double Wide(double x, double y, double angle, double most)
            {
                double ux = Math.Cos(angle), uy = Math.Sin(angle), w = (Reach(x, y, ux, uy, most) + Reach(x, y, -ux, -uy, most) - 0.5) * _step;
                return w > most ? double.PositiveInfinity : w;
            }

            /// <summary>Cells from a place to where somebody can no longer stand, this way; not looked for farther than `most` metres.</summary>
            private double Reach(double x, double y, double ux, double uy, double most)
            {
                double t = 0.5;
                for (; (t - 1) * _step <= most; t += 0.25) { int i = At((int)Math.Round(x + ux * t), (int)Math.Round(y + uy * t)); if (i < 0 || !_free[i]) break; }
                return t;
            }

            /// <summary>Ground all the way from one cell to the other.</summary>
            private bool Sees(int a, int b)
            {
                int ax = a % _w, ay = a / _w, dx = b % _w - ax, dy = b / _w - ay, n = 2 * Math.Max(Math.Abs(dx), Math.Abs(dy));
                for (int k = 1; k < n; k++) if (!_free[(int)Math.Round(ay + (double)dy * k / n) * _w + (int)Math.Round(ax + (double)dx * k / n)]) return false;
                return true;
            }

            /// <summary>Pieces nobody can stand on that are less than so much across, each with its cells; not what touches the field's edge.</summary>
            private List<List<int>> Small(double rocks)
            {
                var l = new List<List<int>>();
                var seen = new bool[_n];
                for (int s = 0; s < _n; s++)
                {
                    if (_real[s] || seen[s]) continue;
                    var cells = new List<int> { s };
                    seen[s] = true;
                    int x0 = int.MaxValue, x1 = -1, y0 = int.MaxValue, y1 = -1;
                    for (int k = 0; k < cells.Count; k++)
                    {
                        int c = cells[k], x = c % _w, y = c / _w;
                        x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                        foreach (int o in _eight)
                        {
                            int i = c + o;
                            if (i < 0 || i >= _n || Math.Abs(i % _w - x) > 1 || _real[i] || seen[i]) continue;
                            seen[i] = true;
                            cells.Add(i);
                        }
                    }
                    if ((Math.Max(x1 - x0, y1 - y0) + 1) * _step < rocks && x0 > 0 && y0 > 0 && x1 < _w - 1 && y1 < _h - 1) l.Add(cells);
                }
                return l;
            }

            /// <summary>The cell nearest to a place where somebody can stand; -1 when there is none.</summary>
            private int Nearest(double[] p, bool[] ground)
            {
                int at = -1;
                double least = double.PositiveInfinity;
                for (int i = 0; i < _n; i++)
                {
                    if (!ground[i]) continue;
                    double dx = X(i) - p[0], dy = Y(i) - p[1], far = dx * dx + dy * dy;
                    if (far < least) { least = far; at = i; }
                }
                return at;
            }

            /// <summary>What hangs together (side by side, not by corners). of: the number of each cell's part, from 1; 0 for the others.</summary>
            private List<List<int>> Parts(Func<int, bool> holds, int[] of)
            {
                var l = new List<List<int>>();
                for (int s = 0; s < _n; s++)
                {
                    if (of[s] != 0 || !holds(s)) continue;
                    var cells = new List<int> { s };
                    of[s] = l.Count + 1;
                    for (int k = 0; k < cells.Count; k++)
                        foreach (int o in _four)
                        {
                            int i = cells[k] + o;
                            if (of[i] != 0 || !holds(i)) continue;   // holds is false on the rim, so i is never off the grid
                            of[i] = l.Count + 1;
                            cells.Add(i);
                        }
                    l.Add(cells);
                }
                return l;
            }

            /// <summary>From the middle of each cell to the middle of the nearest one that holds, in cells (Felzenszwalb and Huttenlocher: by columns, then by rows).</summary>
            private float[] Distances(Func<int, bool> holds)
            {
                InTime();
                const double Far = 1e12;
                var g = new double[_n];
                for (int i = 0; i < _n; i++) g[i] = holds(i) ? 0 : Far;
                int most = Math.Max(_w, _h);
                var f = new double[most];
                var v = new int[most];
                var z = new double[most + 1];
                void Line(int first, int step, int count)
                {
                    for (int q = 0; q < count; q++) f[q] = g[first + q * step];
                    int k = 0;
                    v[0] = 0; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity;
                    for (int q = 1; q < count; q++)
                    {
                        double s;
                        while (true)
                        {
                            s = (f[q] + (double)q * q - (f[v[k]] + (double)v[k] * v[k])) / (2.0 * (q - v[k]));
                            if (s > z[k] || k == 0) break;
                            k--;
                        }
                        if (s <= z[k]) { v[k] = q; z[k + 1] = double.PositiveInfinity; continue; }
                        k++;
                        v[k] = q; z[k] = s; z[k + 1] = double.PositiveInfinity;
                    }
                    k = 0;
                    for (int q = 0; q < count; q++)
                    {
                        while (z[k + 1] < q) k++;
                        g[first + q * step] = (double)(q - v[k]) * (q - v[k]) + f[v[k]];
                    }
                }
                for (int x = 0; x < _w; x++) Line(x, _w, _h);
                for (int y = 0; y < _h; y++) Line(y * _w, 1, _w);
                var d = new float[_n];
                for (int i = 0; i < _n; i++) d[i] = g[i] >= Far / 2 ? float.MaxValue : (float)Math.Sqrt(g[i]);
                return d;
            }

            // ---------- a narrow piece ----------

            /// <summary>Where a narrow piece touches the wide ground: the cells there, those of one bank together. Cells from which one gets to each other over wide ground without going farther than `narrow` are one bank.</summary>
            private List<List<int>> Sides(List<int> piece, bool[] wide, double narrow)
            {
                var touch = new HashSet<int>();
                foreach (int c in piece) foreach (int o in _four) if (wide[c + o]) touch.Add(c + o);
                var sides = new List<List<int>>();
                int reach = (int)(narrow / _step) * 5;
                while (touch.Count > 0)
                {
                    InTime();
                    int first = touch.First();
                    touch.Remove(first);
                    var side = new List<int> { first };
                    // from every cell found so far on, for a short way
                    var left = new Dictionary<int, int> { [first] = reach };
                    var open = new Queue<int>();
                    open.Enqueue(first);
                    while (open.Count > 0)
                    {
                        int c = open.Dequeue(), more = left[c] - 5;
                        if (more < 0) continue;
                        foreach (int o in _four)
                        {
                            int i = c + o;
                            if (!wide[i]) continue;
                            int has = more;
                            if (touch.Remove(i)) { side.Add(i); has = reach; }
                            if (left.TryGetValue(i, out int had) && had >= has) continue;
                            left[i] = has;
                            open.Enqueue(i);
                        }
                    }
                    sides.Add(side);
                }
                return sides;
            }

            /// <summary>The ways through a narrow piece that stay widest: from all its sides at once the ground is taken in, the widest first, and where two of them meet they are joined.</summary>
            private List<Piece> Through(int number, List<List<int>> sides, HashSet<int> shut)
            {
                var found = new List<Piece>();
                var taken = new List<int>();
                var heap = new Heap();
                void Take(int i, int side, int from, float wide) { _side[i] = side; _back[i] = from; taken.Add(i); heap.Push(wide, i); }
                for (int s = 0; s < sides.Count; s++)
                    foreach (int c in sides[s])
                        foreach (int o in _four)
                        {
                            int i = c + o;
                            if (_part[i] == number && _side[i] == 0 && !shut.Contains(i)) Take(i, s + 1, -1, _d[i]);
                        }
                int[] one = Enumerable.Range(0, sides.Count).ToArray();
                int Root(int s) { while (one[s] != s) s = one[s]; return s; }
                for (int turn = 0; heap.Count > 0; turn++)
                {
                    if ((turn & 4095) == 0) InTime();
                    int c = heap.Pop(out float key);
                    _done[c] = true;   // only where both have been reached is it known how wide the way between them is
                    foreach (int o in _four)
                    {
                        int i = c + o;
                        if (_part[i] != number) continue;
                        if (_side[i] == 0)
                        {
                            if (!shut.Contains(i)) Take(i, _side[c], c, Math.Min(key, _d[i]));
                            continue;
                        }
                        if (!_done[i]) continue;
                        int a = Root(_side[c] - 1), b = Root(_side[i] - 1);
                        if (a == b) continue;
                        one[a] = b;
                        var way = new List<int>();
                        for (int k = c; k >= 0; k = _back[k]) way.Add(k);
                        way.Reverse();
                        for (int k = i; k >= 0; k = _back[k]) way.Add(k);
                        found.Add(new Piece { Part = number, SideA = sides[_side[c] - 1], SideB = sides[_side[i] - 1], Way = way });
                    }
                }
                foreach (int i in taken) { _side[i] = 0; _done[i] = false; }
                return found;
            }

            /// <summary>How wide it is, where, and where it opens.</summary>
            private void Measure(Piece p)
            {
                p.Wide = new List<double>();
                var w = new double[p.Way.Count];
                for (int i = 0; i < w.Length; i++) { w[i] = Across(p.Way[i], out double wide); p.Wide.Add(wide); }
                p.Narrowest = 0;
                for (int i = 1; i < w.Length; i++) if (w[i] < w[p.Narrowest] - 1e-9) p.Narrowest = i;
                // of a stretch that is narrow all along, its middle
                int last = p.Narrowest;
                for (int i = p.Narrowest; i < w.Length; i++) if (w[i] <= w[p.Narrowest] + 1e-9) last = i;
                int mid = (p.Narrowest + last) / 2;
                if (w[mid] <= w[p.Narrowest] + _step / 2) p.Narrowest = mid;
                p.Width = w.Min();
                // it opens where it is so much wider; a pillar takes its width off at one place only and makes no end of it
                double most = p.Wide[p.Narrowest] + Opens;
                p.Begin = p.From = 0; p.End = p.To = w.Length - 1;
                while (p.From < p.Narrowest && p.Wide[p.From] > most) p.From++;
                while (p.To > p.Narrowest && p.Wide[p.To] > most) p.To--;
                // ground as wide as `narrow` reaches some way into the mouth of a wide way: there it goes on until it opens
                p.Cut = p.Narrowest;
                if (p.To == p.End) { Mouth(p, p.End, 1, most, out List<int> on, out List<double> wide); p.Way.AddRange(on); p.Wide.AddRange(wide); p.To += on.Count; }
                if (p.From == 0)
                {
                    Mouth(p, 0, -1, most, out List<int> on, out List<double> wide);
                    on.Reverse(); wide.Reverse();
                    p.Way.InsertRange(0, on); p.Wide.InsertRange(0, wide);
                    p.Begin += on.Count; p.End += on.Count; p.Narrowest += on.Count; p.Cut += on.Count; p.To += on.Count;
                }
                // a pillar may stand there too
                for (int i = p.From; i <= p.To; i++)
                {
                    if (i >= p.Begin && i <= p.End) continue;
                    double w1 = Across(p.Way[i], out _);
                    if (w1 < p.Width - 1e-9) { p.Width = w1; p.Narrowest = i; }
                }
            }

            /// <summary>On from an end of the way, cell by cell, as long as it is at most so wide there. side: 1 from its last cell, -1 from its first.</summary>
            private void Mouth(Piece p, int end, int side, double most, out List<int> on, out List<double> wide)
            {
                on = new List<int>(); wide = new List<double>();
                int at = p.Way[end];
                if (!Line(at, most, out double ux, out double uy)) return;
                // onwards is across the line across, away from the way: from some cells back, or for a short one from its other end
                int back = p.Way[side > 0 ? Math.Max(p.Begin, end - 12) : Math.Min(p.End, end + 12)];
                double dx = -uy, dy = ux, away = dx * (at % _w - back % _w) + dy * (at / _w - back / _w);
                if (Math.Abs(away) < 1e-9 ? side < 0 : away < 0) { dx = -dx; dy = -dy; }
                Follow(at, dx, dy, most, (_w + _h) * _step, out on, out wide);
            }

            /// <summary>Metres across the ground at a cell, less what stands in between: to the nearest cell nobody can stand on, and on the other side straight away from it. wide: with what stands there.</summary>
            private double Across(int c, out double wide)
            {
                wide = double.PositiveInfinity;
                if (!Chord(c, out double ux, out double uy, out double least, out double t)) return wide;
                // t: where the last free cell ends, not the middle of the next one; the near one lies half a cell farther than where it begins
                double blocked = 0;
                for (double k = -least + 0.5; k <= t; k += 0.25) { int i = At((int)Math.Round(c % _w + ux * k), (int)Math.Round(c / _w + uy * k)); if (i >= 0 && _stone[i]) blocked += 0.25; }
                wide = Math.Max(_step, (least + t - 0.5) * _step);
                return Math.Max(_step, (least + t - 0.5 - blocked) * _step);
            }

            /// <summary>The line across the ground through a cell: its direction, and how far it reaches on either side (in cells).</summary>
            private bool Chord(int c, out double ux, out double uy, out double least, out double t)
            {
                ux = uy = t = 0;
                int cx = c % _w, cy = c / _w, near = -1;
                least = double.PositiveInfinity;
                // ring by ring; those that lie wholly nearer than the nearest one is known to be are left out
                for (int k = Math.Max(1, (int)(_d[c] / 1.4143)); k <= Math.Max(_w, _h) && k <= least; k++)
                    for (int a = -k; a <= k; a++)
                        for (int side = 0; side < 4; side++)
                        {
                            int i = side == 0 ? At(cx + a, cy - k) : side == 1 ? At(cx + a, cy + k) : side == 2 ? At(cx - k, cy + a) : At(cx + k, cy + a);
                            if (i < 0 || _free[i]) continue;
                            double dx = i % _w - cx, dy = i / _w - cy, far = Math.Sqrt(dx * dx + dy * dy);
                            if (far < least) { least = far; near = i; }
                        }
                if (near < 0) return false;
                ux = (cx - near % _w) / least; uy = (cy - near / _w) / least; t = 0.5;
                while (true)
                {
                    int i = At((int)Math.Round(cx + ux * t), (int)Math.Round(cy + uy * t));
                    if (i < 0 || !_free[i]) break;
                    t += 0.25;
                }
                return true;
            }

            /// <summary>The whole line across the ground at a cell is shut, three cells thick, so that nobody slips through at a corner.</summary>
            private void Shut(int c, HashSet<int> shut)
            {
                if (!Chord(c, out double ux, out double uy, out double least, out double t)) return;
                for (double k = -least; k <= t + 1; k += 0.5)
                    for (int ay = -1; ay <= 1; ay++)
                        for (int ax = -1; ax <= 1; ax++)
                        {
                            int i = At((int)Math.Round(c % _w + ux * k) + ax, (int)Math.Round(c / _w + uy * k) + ay);
                            if (i >= 0) shut.Add(i);
                        }
            }

            private int At(int x, int y) => x < 0 || y < 0 || x >= _w || y >= _h ? -1 : y * _w + x;

            /// <summary>Metres along cells, by straight pieces of some five cells, so that its small steps don't count.</summary>
            private double Along(List<int> way, int from, int to)
            {
                double sum = 0;
                for (int i = from; i < to;) { int j = Math.Min(to, i + 5); sum += Apart(way[i], way[j]); i = j; }
                return sum;
            }

            /// <summary>Metres from the narrow piece's two ends on to the crossing's own, less than nothing where these lie before it.</summary>
            private double Beyond(Piece p) => Between(p.Way, p.Begin, p.From) + Between(p.Way, p.To, p.End);

            /// <summary>The same with a sign: less than nothing where `to` comes before `from`, for an end may lie in the wide ground, beyond the narrow piece.</summary>
            private double Between(List<int> way, int from, int to) => from <= to ? Along(way, from, to) : -Along(way, to, from);

            private FieldCrossing Made(Piece p, int number)
            {
                var c = new FieldCrossing { Name = "crossing " + number, Width = p.Width, Near = Firm(p.Way[p.From]), Far = Firm(p.Way[p.To]), Narrow = Firm(p.Way[p.Narrowest]), Length = Along(p.Way, p.From, p.To) };
                int mid = p.From;
                while (mid < p.To && Along(p.Way, p.From, mid) < c.Length / 2) mid++;
                c.Middle = Firm(p.Way[mid]);
                int every = Math.Max(1, (int)Math.Round(4 / _step));
                for (int i = p.From; ; i = Math.Min(p.To, i + every))
                {
                    c.Path.Add(new[] { X(p.Way[i]), Y(p.Way[i]), Math.Max(_step / 2, (_d[p.Way[i]] - 0.5) * _step) });
                    if (i >= p.To) break;
                }
                return c;
            }

            /// <summary>The place, or where a rock stands on it the nearest one beside it on which somebody can stand.</summary>
            private double[] Firm(int c)
            {
                if (_real[c]) return P(c);
                int i = Nearest(P(c), _real);
                return P(i < 0 ? c : i);
            }

            // ---------- other ways ----------

            /// <summary>What else leads to the ground beyond it, over every crossing there is, told or not.</summary>
            private void OtherWays(Piece p, List<Piece> count, int[] land, Func<int, bool> open)
            {
                int a = land[p.SideA[0]], b = land[p.SideB[0]];
                var others = new List<Piece>();
                if (a == b)
                {
                    // from either side over all the open ground: by these two walks it is known for each of the others how far it is from side to side over it
                    int[] here = Ways(p.SideA, open), there = Ways(p.SideB, open);
                    int least = -1;
                    foreach (int c in p.SideB) if (here[c] >= 0 && (least < 0 || here[c] < least)) least = here[c];
                    double wide = least < 0 ? double.PositiveInfinity : least * _step / 5.0, round = wide + Beyond(p);
                    if (!double.IsInfinity(round)) p.Told.Round = round;
                    // another one counts where it makes the way round shorter
                    foreach (Piece o in count)
                    {
                        if (o == p) continue;
                        if (o.Part == p.Part) { if (land[o.SideA[0]] == a && land[o.SideB[0]] == a) others.Add(o); continue; }   // beside it, with something between them
                        int first = o.Way[o.Begin], last = o.Way[o.End];
                        if (Math.Min(Up(here, first) + Up(there, last), Up(here, last) + Up(there, first)) + Foot(o.Way, o.Begin, o.End) + 1 < wide) others.Add(o);
                    }
                }
                else
                {
                    bool Joins(Piece o) { int c = land[o.SideA[0]], e = land[o.SideB[0]]; return c == a && e == b || c == b && e == a; }
                    others = count.Where(o => o != p && Joins(o)).ToList();
                    if (others.Count == 0) others = Chain(count.Where(o => o != p).ToList(), land, a, b);
                }
                foreach (Piece o in others) if (o.Told != null) p.Told.Others.Add(o.Told.Name); else p.Told.OthersLeftOut++;
            }

            /// <summary>Metres of a walk over open ground up to the cell at which a way through a narrow piece begins; infinity when the walk doesn't come there.</summary>
            private double Up(int[] walk, int begin)
            {
                int least = -1;
                foreach (int o in _four) if (walk[begin + o] >= 0 && (least < 0 || walk[begin + o] < least)) least = walk[begin + o];
                return least < 0 ? double.PositiveInfinity : (least + 5) * _step / 5.0;
            }

            /// <summary>Metres on foot along cells, counted as in Ways, by pieces of some five cells.</summary>
            private double Foot(List<int> way, int from, int to)
            {
                long sum = 0;
                for (int i = from; i < to;)
                {
                    int j = Math.Min(to, i + 5), dx = Math.Abs(way[i] % _w - way[j] % _w), dy = Math.Abs(way[i] / _w - way[j] / _w);
                    sum += 5 * Math.Max(dx, dy) + 2 * Math.Min(dx, dy);
                    i = j;
                }
                return sum * _step / 5.0;
            }

            /// <summary>Several crossings one after the other that lead from one piece of ground to another, the fewest; empty for none.</summary>
            private static List<Piece> Chain(List<Piece> all, int[] land, int from, int to)
            {
                var by = new Dictionary<int, KeyValuePair<int, Piece>>();
                var open = new Queue<int>();
                open.Enqueue(from);
                by[from] = new KeyValuePair<int, Piece>(0, null);
                while (open.Count > 0 && !by.ContainsKey(to))
                {
                    int at = open.Dequeue();
                    foreach (Piece o in all)
                    {
                        int c = land[o.SideA[0]], e = land[o.SideB[0]], next = c == at ? e : e == at ? c : 0;
                        if (next == 0 || by.ContainsKey(next)) continue;
                        by[next] = new KeyValuePair<int, Piece>(at, o);
                        open.Enqueue(next);
                    }
                }
                var l = new List<Piece>();
                if (!by.ContainsKey(to)) return l;
                for (int at = to; by[at].Value != null; at = by[at].Key) l.Add(by[at].Value);
                return all.Where(l.Contains).ToList();
            }

            /// <summary>Metres on foot from one set of cells to another over ground that is open; infinity when no way leads there, or only one longer than `most` metres.</summary>
            private double Between(List<int> from, List<int> to, Func<int, bool> open, double most)
            {
                foreach (int c in to) _goal[c] = true;
                int far = Walk(_walk, from, open, (int)Math.Min(int.MaxValue / 2, Math.Ceiling(most / _step * 5)), _goal, _seen);
                foreach (int c in to) _goal[c] = false;
                foreach (int c in _seen) _walk[c] = -1;
                _seen.Clear();
                return far < 0 ? double.PositiveInfinity : far * _step / 5.0;
            }

            /// <summary>The ways on foot from these cells to all others, in fifths of a cell; -1 where none leads.</summary>
            private int[] Ways(List<int> from, Func<int, bool> open)
            {
                var d = new int[_n];
                for (int i = 0; i < _n; i++) d[i] = -1;
                Walk(d, from, open, int.MaxValue / 2, null, null);
                return d;
            }

            /// <summary>
            /// On foot from these cells over open ground, in fifths of a cell (5 straight on, 7 across a corner, and no corner is cut), into d, which holds -1 everywhere before. Waves by length, so
            /// no sorting is needed. most: nothing farther is gone to. to: it ends at the first of these it comes to, and gives how far that is; else -1. seen: every cell it has written to.
            /// </summary>
            private int Walk(int[] d, List<int> from, Func<int, bool> open, int most, bool[] to, List<int> seen)
            {
                InTime();
                var waves = new List<int>[8];
                for (int i = 0; i < 8; i++) waves[i] = new List<int>();
                foreach (int c in from) { d[c] = 0; waves[0].Add(c); seen?.Add(c); }
                for (int at = 0, empty = 0; empty < 8; at++)
                {
                    List<int> wave = waves[at % 8];
                    if (wave.Count == 0) { empty++; continue; }
                    empty = 0;
                    if ((at & 63) == 0) InTime();
                    for (int k = 0; k < wave.Count; k++)
                    {
                        int c = wave[k];
                        if (d[c] != at) continue;   // it was reached by a shorter way meanwhile
                        if (to != null && to[c]) return at;
                        for (int j = 0; j < 8; j++)
                        {
                            int o = _eight[j], i = c + o;
                            if (i < 0 || i >= _n || !open(i)) continue;
                            if (j >= 4) { int dy = o > 0 ? _w : -_w; if (!open(c + dy) || !open(c + o - dy)) continue; }
                            int then = at + (j < 4 ? 5 : 7);
                            if (then > most || d[i] >= 0 && d[i] <= then) continue;
                            if (d[i] < 0) seen?.Add(i);
                            d[i] = then;
                            waves[then % 8].Add(i);
                        }
                    }
                    wave.Clear();
                }
                return -1;
            }
        }

        /// <summary>The widest first; of two as wide the one that came first.</summary>
        private sealed class Heap
        {
            private readonly List<KeyValuePair<float, long>> _l = new List<KeyValuePair<float, long>>();
            private readonly List<int> _cells = new List<int>();
            private long _came;
            internal int Count => _l.Count;

            private static bool Before(KeyValuePair<float, long> a, KeyValuePair<float, long> b) => a.Key > b.Key || a.Key == b.Key && a.Value < b.Value;
            private void Swap(int a, int b)
            {
                KeyValuePair<float, long> k = _l[a]; _l[a] = _l[b]; _l[b] = k;
                int c = _cells[a]; _cells[a] = _cells[b]; _cells[b] = c;
            }

            internal void Push(float key, int cell)
            {
                _l.Add(new KeyValuePair<float, long>(key, _came++));
                _cells.Add(cell);
                for (int i = _l.Count - 1; i > 0 && Before(_l[i], _l[(i - 1) / 2]); i = (i - 1) / 2) Swap(i, (i - 1) / 2);
            }

            internal int Pop(out float key)
            {
                int cell = _cells[0], last = _l.Count - 1;
                key = _l[0].Key;
                Swap(0, last);
                _l.RemoveAt(last);
                _cells.RemoveAt(last);
                for (int i = 0; ;)
                {
                    int a = 2 * i + 1, b = a + 1, first = i;
                    if (a < last && Before(_l[a], _l[first])) first = a;
                    if (b < last && Before(_l[b], _l[first])) first = b;
                    if (first == i) break;
                    Swap(i, first);
                    i = first;
                }
                return cell;
            }
        }
    }
}
