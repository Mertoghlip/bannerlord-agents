using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>Made-up ground: where a man can stand, how high it is there, where nothing solid lies between two men, and where the enemy stands. Asked counts every question, Rays those for solid things.</summary>
    internal sealed class Field : IShapedGround
    {
        internal Func<double, double, bool> Here = (x, y) => true, Foes = (x, y) => false;
        internal Func<double, double, double> High = (x, y) => 0;
        internal Func<double, double, double, double, bool> Clear = (ax, ay, bx, by) => true;
        internal int Asked, Rays;
        public bool Stand(double x, double y, double near, out double z) { Asked++; z = High(x, y); return Math.Abs(near - z) <= 1.2 && Here(x, y); }
        public bool Free(double ax, double ay, double az, double bx, double by, double bz) { Asked++; Rays++; return Clear(ax, ay, bx, by); }
        public bool Held(double x, double y, double z) => Foes(x, y);
    }

    /// <summary>Lines in the open: how the ranks fill, where they end, what others hold already, and who finds no room (contract battle-shaped, section 2).</summary>
    internal static class OpenChecks
    {
        /// <summary>What is looked at with a picture, too: set by whoever wants to draw it.</summary>
        internal static Action<string, ShapedAsk, Field, ShapedResult> Seen;

        internal static void All()
        {
            Middle();
            Rings();
            Ends();
            Others();
            Twice();
            Roofs();
            Corners();
            Rooms();
            Fences();
            River();
            Bends();
            Many();
            var watch = Stopwatch.StartNew();
            Shapes();
            Console.WriteLine("        shapes on every ground: " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s");
            watch.Restart();
            WallLineChecks.All();
            Check.That("no plan asks the ground more than " + Limit + " times", _most <= Limit, _most + " at most: " + _mostOf);
            Console.WriteLine("        lines on a castle's walls: " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s");
        }

        // ---------------------------------------------------------------- how it is asked

        internal const double Tight = 0.76, Loose = 1.52, Row = 1.56;

        private static ShapedAsk Ask(int men, List<double[]> line, double across = Tight, double deep = 0, double lookX = 0, double lookY = 1)
            => new ShapedAsk { Line = line, Men = men, Across = across, Deep = deep > 0 ? deep : across == Loose ? Row : across, Look = new[] { lookX, lookY } };

        /// <summary>So often one plan may ask the ground: in the game each question costs time, and I draw while it is worked out.</summary>
        internal const int Limit = 8000, Rays = 600;
        private static int _most;
        private static string _mostOf;
        internal static void Looked(string what, int asked) { if (asked > _most) { _most = asked; _mostOf = what; } }

        private static ShapedResult Plan(string what, ShapedAsk ask, Field g)
        {
            g.Asked = 0;
            ShapedResult r = ShapedLine.Plan(ask, g, null);
            Looked(what, g.Asked - g.Rays);
            Seen?.Invoke(what, ask, g, r);
            return r;
        }

        private static List<double[]> Line(params double[] xy)
        {
            var l = new List<double[]>();
            for (int i = 0; i + 1 < xy.Length; i += 2) l.Add(new[] { xy[i], xy[i + 1], 0 });
            return l;
        }

        /// <summary>From one angle to another (degrees, 0: to the right, against the clock), a point every half metre as my hand draws it.</summary>
        private static List<double[]> Arc(double r, double from, double to, double x = 0, double y = 0)
        {
            int n = Math.Max(4, (int)(r * Math.Abs(to - from) * Math.PI / 180 / 0.5));
            return Enumerable.Range(0, n + 1).Select(i => { double a = (from + (to - from) * i / n) * Math.PI / 180; return new[] { x + r * Math.Cos(a), y + r * Math.Sin(a), 0.0 }; }).ToList();
        }

        private static string Rows(ShapedResult r) => r.Why ?? string.Join("/", r.Places.Where(p => !p.Waits).GroupBy(p => p.Row).OrderBy(g => g.Key).Select(g => g.Count())) + (r.Waiting > 0 ? ", " + r.Waiting + " wait" : "") + (r.NoRoom > 0 ? ", " + r.NoRoom + " without" : "");
        private static int InRow(ShapedResult r, int row) => r.Places.Count(p => p.Row == row && !p.Waits);
        private static double Way(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

        private static double Nearest(IList<ShapedPlace> l)
        {
            double least = 99;
            for (int i = 0; i < l.Count; i++) for (int k = 0; k < i; k++) least = Math.Min(least, Way(l[i].X, l[i].Y, l[k].X, l[k].Y));
            return least;
        }

        /// <summary>What must hold for every line, whatever it looks like; null: all of it does.</summary>
        private static string Wrong(ShapedAsk ask, Field g, ShapedResult r)
        {
            if (r.Why != null) return r.Why;
            if (r.Places.Count < ask.Men - r.NoRoom) return r.Places.Count + " places for " + ask.Men + ", " + r.NoRoom + " without";
            double least = 0.9 * Math.Min(ask.Across, ask.Deep), near = Nearest(r.Places);
            if (near < least - 1e-6) return "two stand " + near.ToString("0.00") + " m apart";
            if (r.Places.Any(p => !g.Here(p.X, p.Y) || Math.Abs(p.Z - g.High(p.X, p.Y)) > 0.01)) return "a place on no ground";
            if (r.Places.Any(p => g.Foes(p.X, p.Y))) return "a place among the enemy";
            if (r.Places.GroupBy(p => p.Row).Any(q => q.Count() > r.Places.Count(p => p.Row == 0))) return "a row wider than the first";
            if (r.Places.Any(p => Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) > 1e-6)) return "somebody looks nowhere";
            foreach (ShapedPlace p in r.Places)
            {
                double off = Off(ask.Line, p.X, p.Y);
                if (p.Row == 0 && !p.Waits && off > 1.6) return "a man of the front " + off.ToString("0.0") + " m from the line";
                if (p.Row == 0 || p.Waits) continue;
                // straight before him lies the line, and the way from there to him is ground all along
                double back = p.Row * ask.Deep;
                if (off > back + 0.7 || off < 0.6 * back - 0.2) return "a man of row " + p.Row + " " + off.ToString("0.0") + " m from the line";
                for (double t = 0; t <= back; t += 0.1)
                {
                    double x = p.X + p.Fx * t, y = p.Y + p.Fy * t;
                    if (!g.Here(x, y) && !g.Here(x + 0.16, y) && !g.Here(x - 0.16, y) && !g.Here(x, y + 0.16) && !g.Here(x, y - 0.16)) return "a man of row " + p.Row + " stands behind ground nobody can cross";
                }
            }
            if (Before(ask, r) is string before) return before;
            return Reached(g, ask.Line, r.Places.Where(p => p.Waits).ToList()) ? null : "one waits where no way leads";
        }

        /// <summary>
        /// Somebody waits before the front, or right beside it: by the look of the line at its point nearest to him, square to it, and at a corner in the middle between its two sides. Whoever lies farther
        /// out beyond one of its ends than behind the man there is judged by the look of the whole line; a ring that is closed looks nowhere.
        /// </summary>
        private static string Before(ShapedAsk ask, ShapedResult r)
        {
            List<ShapedPlace> front = r.Places.Where(p => p.Row == 0 && !p.Waits).ToList();
            if (front.Count == 0) return null;
            int last = ask.Line.Count - 1;
            // to the left of each piece of the line, or all to the right: as most of its men look
            var look = new double[last][];
            for (int i = 0; i < last; i++)
            {
                double dx = ask.Line[i + 1][0] - ask.Line[i][0], dy = ask.Line[i + 1][1] - ask.Line[i][1], q = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy));
                look[i] = new[] { -dy / q, dx / q, q };
            }
            double left = 0;
            foreach (ShapedPlace p in front)
            {
                int i = Enumerable.Range(0, last).OrderBy(k => Off(ask.Line.GetRange(k, 2), p.X, p.Y)).First();
                left += p.Fx * look[i][0] + p.Fy * look[i][1];
            }
            if (left < 0) foreach (double[] n in look) { n[0] = -n[0]; n[1] = -n[1]; }
            double fx = look.Sum(n => n[0] * n[2]) / look.Sum(n => n[2]), fy = look.Sum(n => n[1] * n[2]) / look.Sum(n => n[2]), l = Math.Sqrt(fx * fx + fy * fy);
            foreach (ShapedPlace p in r.Places.Where(p => p.Waits))
            {
                double[] at = null, on = null, way = null;           // the nearest point of the line; where it is an end: which way the line would go on; which way it looks there
                double least = 1e9;
                for (int i = 0; i < last; i++)
                {
                    double[] a = ask.Line[i], b = ask.Line[i + 1];
                    double dx = b[0] - a[0], dy = b[1] - a[1], q = dx * dx + dy * dy, t = q < 1e-12 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a[0]) * dx + (p.Y - a[1]) * dy) / q)), d = Way(a[0] + dx * t, a[1] + dy * t, p.X, p.Y);
                    if (d >= least) continue;
                    least = d;
                    at = new[] { a[0] + dx * t, a[1] + dy * t };
                    on = i == 0 && t < 1e-6 ? new[] { -dx / Math.Sqrt(q), -dy / Math.Sqrt(q) } : i == last - 1 && t > 1 - 1e-6 ? new[] { dx / Math.Sqrt(q), dy / Math.Sqrt(q) } : null;
                    double[] other = t < 1e-6 && i > 0 ? look[i - 1] : t > 1 - 1e-6 && i + 1 < last ? look[i + 1] : look[i];
                    double nx = look[i][0] + other[0], ny = look[i][1] + other[1], n = Math.Max(1e-9, Math.Sqrt(nx * nx + ny * ny));
                    way = new[] { nx / n, ny / n };
                }
                double back = -((p.X - at[0]) * way[0] + (p.Y - at[1]) * way[1]);
                if (on != null && (p.X - at[0]) * on[0] + (p.Y - at[1]) * on[1] >= back)
                {
                    if (l < 0.1) continue;
                    back = -((p.X - at[0]) * fx + (p.Y - at[1]) * fy) / l;
                }
                if (back < 0.3) return "one waits " + (back < 0 ? (-back).ToString("0.0") + " m before the front" : "beside the front") + " at " + p.X.ToString("0.0") + " " + p.Y.ToString("0.0");
            }
            return null;
        }

        private static double Off(List<double[]> line, double x, double y)
        {
            double best = 1e9;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double dx = line[i + 1][0] - line[i][0], dy = line[i + 1][1] - line[i][1], l = dx * dx + dy * dy, t = l < 1e-12 ? 0 : Math.Max(0, Math.Min(1, ((x - line[i][0]) * dx + (y - line[i][1]) * dy) / l));
                best = Math.Min(best, Way(line[i][0] + dx * t, line[i][1] + dy * t, x, y));
            }
            return best;
        }

        /// <summary>On foot from the line to each of them: straight, or over squares of a third of a metre.</summary>
        private static bool Reached(Field g, List<double[]> line, List<ShapedPlace> all)
        {
            all = all.Where(p => !line.Any(q => Enumerable.Range(0, 1 + (int)(Way(p.X, p.Y, q[0], q[1]) / 0.2)).All(i => { double t = i * 0.2 / Math.Max(0.2, Way(p.X, p.Y, q[0], q[1])); return g.Here(p.X + (q[0] - p.X) * t, p.Y + (q[1] - p.Y) * t); }))).ToList();
            if (all.Count == 0) return true;
            const double Square = 3;
            var open = new HashSet<long>();
            foreach (ShapedPlace p in all) open.Add(Key((int)Math.Round(p.X * Square), (int)Math.Round(p.Y * Square)));
            var seen = new HashSet<long>();
            var next = new Queue<int[]>();
            foreach (double[] p in line) next.Enqueue(new[] { (int)Math.Round(p[0] * Square), (int)Math.Round(p[1] * Square) });
            while (next.Count > 0 && open.Count > 0 && seen.Count < 600000)
            {
                int[] c = next.Dequeue();
                if (!g.Here(c[0] / Square, c[1] / Square) || !seen.Add(Key(c[0], c[1]))) continue;
                for (int u = -1; u <= 1; u++) for (int v = -1; v <= 1; v++) open.Remove(Key(c[0] + u, c[1] + v));
                next.Enqueue(new[] { c[0] + 1, c[1] }); next.Enqueue(new[] { c[0] - 1, c[1] }); next.Enqueue(new[] { c[0], c[1] + 1 }); next.Enqueue(new[] { c[0], c[1] - 1 });
            }
            return open.Count == 0;
        }
        private static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

        /// <summary>
        /// Somebody stands farther back, or waits, though in a rank before him there is still a place: ground straight behind the line, reached from it, a full place away from everybody. Looked for
        /// on lines without corners only, where it is plain what "behind" means. A lane between two trees narrower than 1.2 m doesn't count: the ground is asked in files, and one that thin can lie
        /// between two of them.
        /// </summary>
        private static string Missed(ShapedAsk ask, Field g, ShapedResult r)
        {
            int rows = r.Places.Where(p => !p.Waits).Max(p => p.Row), front = InRow(r, 0);
            var full = Enumerable.Range(0, rows + 1).Select(k => k == rows && r.Waiting == 0 || k > 0 && InRow(r, k) >= front).ToList();
            int deepest = full.FindLastIndex(f => !f);
            if (deepest < 0) return null;
            double away = 1.25 * ask.Across;
            var stand = new Dictionary<long, List<ShapedPlace>>();
            foreach (ShapedPlace p in r.Places)
            {
                long key = Key((int)Math.Floor(p.X / away), (int)Math.Floor(p.Y / away));
                if (!stand.TryGetValue(key, out List<ShapedPlace> l)) stand[key] = l = new List<ShapedPlace>();
                l.Add(p);
            }
            bool Taken(double x, double y, int row)
            {
                for (int u = -1; u <= 1; u++)
                    for (int v = -1; v <= 1; v++)
                        if (stand.TryGetValue(Key((int)Math.Floor(x / away) + u, (int)Math.Floor(y / away) + v), out List<ShapedPlace> l) && l.Any(p => p.Row <= row && Way(p.X, p.Y, x, y) < away)) return true;
                return false;
            }
            List<ShapedPlace> first = r.Places.Where(p => p.Row == 0).ToList();
            for (int i = 0; i + 1 < ask.Line.Count; i++)
            {
                double dx = ask.Line[i + 1][0] - ask.Line[i][0], dy = ask.Line[i + 1][1] - ask.Line[i][1], l = Math.Sqrt(dx * dx + dy * dy), nx = -dy / l, ny = dx / l;
                ShapedPlace near = first.OrderBy(p => Way(p.X, p.Y, ask.Line[i][0], ask.Line[i][1])).First();
                if (nx * near.Fx + ny * near.Fy < 0) { nx = -nx; ny = -ny; }
                for (double t = 0; t < l; t += 0.25)
                {
                    double x = ask.Line[i][0] + dx / l * t, y = ask.Line[i][1] + dy / l * t;
                    if (g.Foes(x, y)) continue;
                    int row = 0;
                    for (int step = 0; row <= deepest; step++)
                    {
                        double b = step * 0.15, qx = x - nx * b, qy = y - ny * b, sx = ny * 0.6, sy = nx * 0.6;
                        if (!g.Here(qx, qy) || b > 0 && (!g.Here(qx + sx, qy - sy) || !g.Here(qx - sx, qy + sy))) break;
                        if (b < row * ask.Deep) continue;
                        if (!full[row] && !g.Foes(qx, qy) && !Taken(qx, qy, row) && Off(ask.Line, qx, qy) > b - 0.05) return "row " + row + " has " + InRow(r, row) + " and still a place at " + qx.ToString("0.0") + " " + qy.ToString("0.0");
                        row++;
                    }
                }
            }
            return null;
        }

        private static void Holds(string what, ShapedAsk ask, Field g, ShapedResult r, bool smooth = true)
        {
            string wrong = Wrong(ask, g, r) ?? (smooth ? Missed(ask, g, r) : null);
            Check.That(what + ": stands as it should", wrong == null, (wrong == null ? "" : wrong + "; ") + Rows(r));
        }

        // ---------------------------------------------------------------- what the tester found

        /// <summary>Ranks forgot men where there was room.</summary>
        private static void Middle()
        {
            // a pond behind the middle: the second rank has room on both sides of it
            var pond = new Field { Here = (x, y) => !(y < -0.4 && y > -6 && x > 13 && x < 33) };
            ShapedAsk ask = Ask(80, Line(0, 0, 46, 0));
            ShapedResult r = Plan("pond", ask, pond);
            List<ShapedPlace> second = r.Places.Where(p => p.Row == 1).ToList();
            Check.That("a pond behind the middle: the second rank stands on both sides of it", Math.Abs(second.Count(p => p.X < 23) - second.Count(p => p.X > 23)) <= 1 && second.Count == 80 - InRow(r, 0), second.Count(p => p.X < 23) + " left, " + second.Count(p => p.X > 23) + " right; " + Rows(r));
            Check.That("a pond behind the middle: they stand beside the pond, not at the far ends", second.All(p => p.X > 5 && p.X < 41));
            Holds("a pond behind the middle", ask, pond, r);
            ask = Ask(200, Line(0, 0, 46, 0));
            r = Plan("pond-200", ask, pond);
            Check.That("a pond behind the middle, 200 men: each rank is as full as its ground", InRow(r, 1) >= 34 && InRow(r, 2) >= 34, Rows(r));
            Holds("a pond behind the middle, 200 men", ask, pond, r);

            // a strip behind the front: fourteen find room in each rank, and from the fourth rank on that is too few
            var strip = new Field { Here = (x, y) => y > -0.4 || x > 18 && x < 28.5 };
            ask = Ask(100, Line(0, 0, 46, 0));
            r = Plan("strip", ask, strip);
            Check.That("a strip behind the front: its ranks are full", InRow(r, 1) >= 13 && InRow(r, 2) == InRow(r, 1), Rows(r));
            Check.That("a strip behind the front: from the fourth rank on they wait, in the strip", InRow(r, 3) == 0 && r.Waiting == 100 - InRow(r, 0) - 2 * InRow(r, 1) && r.NoRoom == 0, Rows(r));
            Holds("a strip behind the front", ask, strip, r);

            // the same with a strip to one side, and with two
            var side = new Field { Here = (x, y) => y > -0.4 || x > 2 && x < 9 || x > 30 && x < 44 };
            ask = Ask(120, Line(0, 0, 46, 0));
            r = Plan("two-strips", ask, side);
            Check.That("two strips behind the front: both are used", InRow(r, 1) >= 26 && r.Places.Count(p => p.Row == 1 && p.X < 10) >= 8, Rows(r));
            Holds("two strips behind the front", ask, side, r);

            // open ground: a rank that isn't full stands in the middle, one that is has as many as the front
            ask = Ask(150, Line(0, 0, 46, 0));
            r = Plan("plain", ask, new Field());
            Check.That("open ground: every rank is as wide as the front before the next begins", InRow(r, 0) == 61 && InRow(r, 1) == 61 && InRow(r, 2) == 28, Rows(r));
            Check.That("open ground: the last rank stands about the middle", Math.Abs(r.Places.Where(p => p.Row == 2).Average(p => p.X) - 23) < 0.5);
            List<double> odd = r.Places.Where(p => p.Row == 1).Select(p => p.X).OrderBy(x => x).ToList(), first = r.Places.Where(p => p.Row == 0).Select(p => p.X).OrderBy(x => x).ToList();
            Check.That("open ground: the men of the second rank look between those of the first", odd.Count(x => first.Min(f => Math.Abs(f - x)) > 0.3) >= 45, odd.Count(x => first.Min(f => Math.Abs(f - x)) > 0.3) + " of " + odd.Count);
            Holds("open ground", ask, new Field(), r);
        }

        /// <summary>Round and half round: a rank inside has fewer men, never one past the centre.</summary>
        private static void Rings()
        {
            foreach (double apart in new[] { 0.76, 1.0, 1.52 })
            {
                foreach (int to in new[] { 180, 270, 355, 360, 400 })
                {
                    var g = new Field();
                    ShapedAsk ask = Ask(150, Arc(9, 0, to), apart);
                    ask.From = new double[] { 0, 0, 0 };
                    if (to < 300) ask.Look = new[] { Math.Cos(to * Math.PI / 360), Math.Sin(to * Math.PI / 360) };       // outwards at its middle
                    ShapedResult r = Plan("ring-" + to + "-" + apart, ask, g);
                    string what = "a bend of " + to + " degrees, 9 m, " + apart + " m apart";
                    int front = InRow(r, 0);
                    double turn = Math.Min(360, to) * Math.PI / 180;
                    Check.That(what + ": the men look out", r.Places.Where(p => p.Row == 0).All(p => p.X * p.Fx + p.Y * p.Fy > 8), Rows(r));
                    Check.That(what + ": each rank inside is as full as its shorter way", Enumerable.Range(1, 2).All(k => InRow(r, k) >= Math.Min(150 - r.Places.Count(p => p.Row < k), 0.9 * turn * (9 - k * ask.Deep) / apart - 2)), Rows(r));
                    Check.That(what + ": from the fourth rank on none with fewer than a third of the front", Enumerable.Range(3, 20).All(k => InRow(r, k) == 0 || 3 * InRow(r, k) >= front || k == r.Places.Where(p => !p.Waits).Max(p => p.Row)), Rows(r));
                    Check.That(what + ": nobody past the centre", r.Places.Where(p => !p.Waits).All(p => p.X * p.Fx + p.Y * p.Fy > -0.1));
                    Holds(what, ask, g, r);
                }
            }
            // seen from outside they look in, and the ranks stand behind on the outside
            {
                var g = new Field();
                ShapedAsk ask = Ask(150, Arc(9, 0, 180), Tight, 0, 0, -1);
                ShapedResult r = Plan("breach", ask, g);
                Check.That("round a breach: all look in, the ranks stand outside", r.Places.All(p => p.X * p.Fx + p.Y * p.Fy < 0) && r.Places.Where(p => p.Row > 0).All(p => Way(p.X, p.Y, 0, 0) > 9.5), Rows(r));
                Check.That("round a breach: no rank is wider than the front, each spreads over the whole arc", InRow(r, 1) == InRow(r, 0) && r.Places.Where(p => p.Row == 1).Max(p => p.X) > 9 && r.Places.Where(p => p.Row == 1).Min(p => p.X) < -9, Rows(r));
                Holds("round a breach", ask, g, r);
            }
        }

        /// <summary>An end near a wall goes on up to it, from every distance below a metre and a half.</summary>
        private static void Ends()
        {
            var bad = new List<string>();
            foreach (double gap in Enumerable.Range(1, 14).Select(i => i / 10.0).Concat(new[] { 1.45, 1.49 }))
            {
                var wall = new Field { Here = (x, y) => y > 0 };
                foreach (int men in new[] { 20, 60 })
                {
                    ShapedAsk ask = Ask(men, Arc(8, 0, 180, 0, gap), Tight, 0, 0, -1);
                    ShapedResult r = Plan("wall-" + gap + "-" + men, ask, wall);
                    double left = r.Places.Where(p => p.Row == 0 && p.X < 0).Min(p => p.Y), right = r.Places.Where(p => p.Row == 0 && p.X > 0).Min(p => p.Y);
                    if (left > 0.5 || right > 0.5) bad.Add(gap + ": " + left.ToString("0.00") + " and " + right.ToString("0.00"));
                }
            }
            Check.That("an arc's ends close up to a wall from each distance below 1.5 m", bad.Count == 0, string.Join("; ", bad));
            // an arc that runs at the wall aslant
            foreach (int from in new[] { 20, 35, 50 })
            {
                var wall = new Field { Here = (x, y) => y > 0 };
                double low = 10 * Math.Sin(from * Math.PI / 180);
                ShapedAsk ask = Ask(20, Arc(10, from, 180 - from, 0, 1.3 - low), Tight, 0, 0, -1);
                ShapedResult r = Plan("aslant-" + from, ask, wall);
                double left = r.Places.Where(p => p.Row == 0 && p.X < 0).Min(p => p.Y), right = r.Places.Where(p => p.Row == 0 && p.X > 0).Min(p => p.Y);
                Check.That("an arc whose end runs at the wall aslant (" + (90 - from) + " degrees) closes up too", left < 0.5 && right < 0.5, left.ToString("0.00") + " and " + right.ToString("0.00"));
            }
            // a line along a wall stays straight
            {
                var wall = new Field { Here = (x, y) => y > -0.8 };
                ShapedAsk ask = Ask(20, Line(0, 0, 30, 0));
                ShapedResult r = Plan("along-wall", ask, wall);
                Check.That("a line along the foot of a wall stays straight", r.Places.Where(p => p.Row == 0).All(p => Math.Abs(p.Y) < 0.01) && InRow(r, 0) == 20, Rows(r));
            }
        }

        /// <summary>Where others stand along the line already.</summary>
        private static void Others()
        {
            List<ShapedPlace> Stand(double from, double to, double gap, int rows = 1) => Enumerable.Range(0, (int)((to - from) / gap + 1e-6) + 1).SelectMany(i => Enumerable.Range(0, rows).Select(k => new ShapedPlace { X = from + i * gap, Y = -k * 1.5, Fy = 1, Row = k })).ToList();
            var g = new Field();
            ShapedAsk ask = Ask(29, Line(0, 0, 45, 0));
            ask.Taken = Stand(0, 22, 1.52);
            ShapedResult r = Plan("half", ask, g);
            List<double> x0 = r.Places.Where(p => p.Row == 0).Select(p => p.X).OrderBy(x => x).ToList();
            Check.That("half the line is another formation's: mine stand in the other half, in their own spacing", InRow(r, 0) == 29 && x0[0] > 21.9 && Enumerable.Range(1, 28).All(i => x0[i] - x0[i - 1] < 1), Rows(r));
            Check.That("half the line is another formation's: nobody too close to them", r.Places.All(p => ask.Taken.All(q => Way(p.X, p.Y, q.X, q.Y) >= 0.68)));
            ask.Men = 70;
            r = Plan("half-70", ask, g);
            Check.That("half the line is another formation's: further ranks come when it is full, and only behind mine", InRow(r, 0) >= 29 && InRow(r, 1) == InRow(r, 0) && r.Places.Where(p => !p.Waits).All(p => p.X > 21.3), Rows(r));

            foreach (double gap in new[] { 0.76, 1.52, 2.0 })
            {
                foreach (int rows in new[] { 1, 3 })
                {
                    ask = Ask(40, Line(0, 0, 40, 0));
                    ask.Taken = Stand(0, 40, gap, rows);
                    r = Plan("whole-" + gap + "-" + rows, ask, g);
                    Check.That("others along the whole line, " + gap + " m from man to man, " + rows + " deep: mine wait behind, none between them", r.Why == null && r.Waiting == 40 && r.NoRoom == 0 && r.Places.All(p => p.Waits && p.Y < -(rows - 1) * 1.5 - 0.6 || p.X < -1 || p.X > 41), Rows(r));
                    Check.That("others along the whole line, " + gap + " m, " + rows + " deep: those who wait stand in ranks and not on each other", Nearest(r.Places) >= 0.68 && r.Places.GroupBy(p => p.Row).All(q => q.Count() <= InAll(r, 0)) && r.Places.Max(p => p.Row) < 6, (r.Places.Max(p => p.Row) + 1) + " rows");
                }
            }
            // gaps of three metres in between, and one of a single man's width at the end
            ask = Ask(30, Line(0, 0, 40, 0));
            ask.Taken = Stand(0, 10, 1.52).Concat(Stand(13.5, 25, 1.52)).Concat(Stand(28, 39.3, 1.52)).ToList();
            r = Plan("gaps", ask, g);
            List<ShapedPlace> all = r.Places.Where(p => p.Row == 0 && !p.Waits).ToList();
            Check.That("gaps between others: each that holds two of mine or more is filled, no other", all.Count >= 4 && all.All(p => all.Any(q => q != p && Way(p.X, p.Y, q.X, q.Y) < 1.6)), string.Join(" ", all.Select(p => p.X.ToString("0.0"))));
        }

        private static int InAll(ShapedResult r, int row) => r.Places.Count(p => p.Row == row);

        /// <summary>The hand goes back and on again.</summary>
        private static void Twice()
        {
            var g = new Field();
            List<double[]> Hand(params double[] way)
            {
                var l = new List<double[]>();
                for (int i = 0; i + 3 < way.Length; i += 2)
                {
                    int n = Math.Max(1, (int)(Way(way[i], way[i + 1], way[i + 2], way[i + 3]) / 0.5));
                    for (int k = i == 0 ? 0 : 1; k <= n; k++) l.Add(new[] { way[i] + (way[i + 2] - way[i]) * k / n, way[i + 1] + (way[i + 3] - way[i + 1]) * k / n, 0 });
                }
                return l;
            }
            foreach (double aside in new[] { 0, 0.3, 0.7 })
            {
                foreach (int men in new[] { 30, 60 })
                {
                    ShapedAsk ask = Ask(men, Hand(0, 0, 20, 0, 14, -aside, 30, -aside / 2));
                    ShapedResult r = Plan("back-" + aside + "-" + men, ask, g);
                    string what = "the hand goes back 6 m, " + aside + " m beside, and on, " + men + " men";
                    Check.That(what + ": the piece counts once", Math.Abs(r.Length - 30) < 1.5 && InRow(r, 0) == Math.Min(men, 40), Math.Round(r.Length, 1) + " m, " + Rows(r));
                    Check.That(what + ": all look the same way, nobody stands before the line", r.Places.All(p => p.Fy > 0.8 && p.Y < 0.2));
                    Check.That(what + ": no two too close", Nearest(r.Places) >= 0.68);
                }
            }
            {
                ShapedResult r = Plan("back-start", Ask(30, Hand(0, 0, -3, 0, 25, 0)), g);
                Check.That("the hand first goes the wrong way: one line", Math.Abs(r.Length - 28) < 1 && r.Places.All(p => p.Fy > 0.9), Math.Round(r.Length, 1) + " m");
                r = Plan("back-end", Ask(30, Hand(0, 0, 25, 0, 21, 0.2)), g);
                Check.That("the hand goes back at the end: one line", Math.Abs(r.Length - 25) < 1 && r.Places.All(p => p.Fy > 0.9), Math.Round(r.Length, 1) + " m");
                r = Plan("back-thrice", Ask(30, Hand(0, 0, 10, 0, 6, 0, 20, 0, 12, 0, 25, 0)), g);
                Check.That("the hand goes back twice: one line", Math.Abs(r.Length - 25) < 1 && r.Places.All(p => p.Fy > 0.9), Math.Round(r.Length, 1) + " m");
                // drawn unsteadily, but never back
                var chance = new Random(5);
                List<double[]> shaky = Enumerable.Range(0, 81).Select(i => new[] { i * 0.5 + 0.12 * (chance.NextDouble() - 0.5), 0.3 * (chance.NextDouble() - 0.5), 0 }).ToList();
                r = Plan("shaky", Ask(80, shaky), g);
                Check.That("an unsteady hand: the line is whole", r.Length > 39 && InRow(r, 0) >= 50 && r.Places.All(p => p.Fy > 0.8), Math.Round(r.Length, 1) + " m, " + Rows(r));
            }
        }

        /// <summary>The cursor hits a roof: the ground under it is meant, wherever the line begins.</summary>
        private static void Roofs()
        {
            foreach (double roof in new[] { 2.5, 3, 4, 5.5 })
                foreach (string where in new[] { "0 8", "10 18", "22 30", "0 30" })
                {
                    double from = double.Parse(where.Split(' ')[0]), to = double.Parse(where.Split(' ')[1]);
                    List<double[]> line = Enumerable.Range(0, 61).Select(i => i * 0.5).Select(x => new[] { x, 0, x >= from && x <= to ? roof : 0 }).ToList();
                    var g = new Field();
                    ShapedAsk ask = Ask(40, line);
                    ShapedResult r = Plan("roof-" + roof + "-" + where.Replace(' ', '-'), ask, g);
                    Check.That("a roof " + roof + " m high over " + where.Replace(" ", " to ") + " m of 30: the ground under it is meant", r.Why == null && InRow(r, 0) == 40 && r.LeftOut < 0.5 && r.Places.All(p => p.Z == 0), Rows(r) + ", " + r.LeftOut + " m left out");
                }
            // two floors under the roof: the upper one
            var two = new Two();
            ShapedResult u = ShapedLine.Plan(Ask(20, Enumerable.Range(0, 41).Select(i => new[] { i * 0.5, 0, 6.0 }).ToList()), two, null);
            Check.That("two floors under a roof: the upper one is meant", u.Why == null && u.Places.All(p => p.Z == 3), u.Why);
        }

        /// <summary>A floor at 3 m over the ground.</summary>
        private sealed class Two : IShapedGround
        {
            public bool Stand(double x, double y, double near, out double z) { z = Math.Abs(near - 3) <= 1.2 ? 3 : 0; return Math.Abs(near - z) <= 1.2; }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) => true;
            public bool Held(double x, double y, double z) => false;
        }

        /// <summary>Round corners everybody finds a place in front, as long as there is one.</summary>
        private static void Corners()
        {
            foreach (int angle in new[] { 150, 120, 90, 60, 45 })
                for (int men = 50; men <= 62; men += 4)
                {
                    double a = angle * Math.PI / 180;
                    List<double[]> line = Line(23, 0, 0, 0, 23 * Math.Cos(a), 23 * Math.Sin(a));
                    foreach (int side in new[] { 1, -1 })
                    {
                        ShapedAsk ask = Ask(men, line, Tight, 0, side * Math.Cos(a / 2), side * Math.Sin(a / 2));
                        var g = new Field();
                        ShapedResult r = Plan("corner-" + angle + "-" + men + "-" + side, ask, g);
                        int room = angle >= 90 ? 61 : 60;
                        string what = men + " men round a corner of " + angle + " degrees, " + (side > 0 ? "looking in" : "looking out");
                        Check.That(what + ": all in front who have room there", InRow(r, 0) == Math.Min(men, InRow(r, 0) >= room ? InRow(r, 0) : room), Rows(r));
                        Holds(what, ask, g, r, false);
                    }
                }
        }

        /// <summary>Whoever finds no room at all gets no place, and nobody the same one as another.</summary>
        private static void Rooms()
        {
            // an island: some find room, the others none
            var isle = new Field { Here = (x, y) => x > -1 && x < 11 && y > -2.5 && y < 1 };
            ShapedAsk ask = Ask(150, Line(0, 0, 10, 0));
            ShapedResult r = Plan("isle", ask, isle);
            Check.That("an island: whoever finds no room gets no place, and it is said for how many", r.NoRoom > 50 && r.Places.Count == 150 - r.NoRoom && r.Places.Count >= 50, Rows(r));
            Holds("an island", ask, isle, r);
            // a small yard behind the line, more ground through a gate of 1.2 m
            var yard = new Field { Here = (x, y) => y > -4 && x > -2 && x < 14 || y > -5 && y < -3.9 && x > 5 && x < 6.2 || y <= -5 };
            ask = Ask(150, Line(0, 0, 12, 0));
            r = Plan("yard", ask, yard);
            Check.That("a small yard: the others wait on the ground farther back, through its gate", r.NoRoom == 0 && r.Waiting > 20 && r.Places.Count(p => p.Waits && p.Y < -5) > 10, Rows(r));
            Holds("a small yard", ask, yard, r);
            // a ditch behind the line, all along: nobody is sent over it
            var ditch = new Field { Here = (x, y) => y > -2 || y < -6 };
            ask = Ask(150, Line(0, 0, 20, 0));
            r = Plan("ditch", ask, ditch);
            Check.That("a ditch behind the line: nobody stands behind it", r.Places.All(p => p.Y > -2), Rows(r));
            Holds("a ditch behind the line", ask, ditch, r);
            // a wall with a way round it
            var wall = new Field { Here = (x, y) => !(y < -2 && y > -3 && x > -8 && x < 25) };
            ask = Ask(200, Line(0, 0, 20, 0));
            r = Plan("wall", ask, wall);
            Check.That("a wall behind the line that ends beside it: they go round it to wait", r.NoRoom == 0, Rows(r));
            Holds("a wall behind the line that ends beside it", ask, wall, r);
            // a steep hillside behind the line
            var hill = new Field { High = (x, y) => -0.9 * y };
            ask = Ask(300, Line(0, 0, 20, 0));
            r = Plan("hill", ask, hill);
            Check.That("a steep hillside: no slope counts as a stair, the ranks go up it", r.Waiting == 0 && r.NoRoom == 0 && InRow(r, 5) == InRow(r, 0), Rows(r));
            Holds("a steep hillside", ask, hill, r);
        }

        /// <summary>
        /// Fences behind the front: half a metre of ground is missing where they stand, or the ground goes on under them and only what is solid tells of them. Nobody stands behind one, however far apart
        /// the men are; a man may stand past its end by half a place. Beside them the ranks go on (battle-shaped.first-obstacle).
        /// </summary>
        private static void Fences()
        {
            double[] At(double degrees, double r) => new[] { r * Math.Cos(degrees * Math.PI / 180), r * Math.Sin(degrees * Math.PI / 180) };
            var straight = new List<double[][]> { new[] { new[] { 4, -1.9 }, new[] { 16, -2.6 } }, new[] { new[] { 22, -4.4 }, new[] { 31, -3.6 } }, new[] { new[] { 36, -1.1 }, new[] { 44, -3.4 } } };
            straight.AddRange(straight.Select(f => f.Select(p => new[] { p[0], -p[1] }).ToArray()).ToList());
            var arc = new List<double[][]> { new[] { At(103, 38.3), At(86, 37.6) }, new[] { At(80, 35.6), At(68, 36.4) } };
            var lines = new Dictionary<string, List<double[]>> { ["a straight line"] = Line(0, 0, 50, 0), ["an arc of 60 degrees, 40 m"] = Arc(40, 60, 120) };
            foreach (KeyValuePair<string, List<double[]>> l in lines)
                foreach (bool solid in new[] { false, true })
                {
                    List<double[][]> fences = l.Value.Count == 2 ? straight : arc;
                    var bad = new List<string>();
                    foreach (double[] apart in new[] { new[] { Tight, Tight }, new[] { Loose, Row }, new[] { 2.4, 3.1 } })
                        foreach (int look in l.Value.Count == 2 ? new[] { 1, -1 } : new[] { 1 })
                        {
                            var gap = new Field { Here = (x, y) => fences.All(f => Off(f.ToList(), x, y) > 0.25) };
                            Field g = solid ? new Field { Clear = (ax, ay, bx, by) => fences.All(f => Past(f, ax, ay, bx, by) < 0) } : gap;
                            ShapedAsk ask = Ask((int)(200 * Tight / apart[0]), l.Value, apart[0], apart[1], 0, look);
                            ask.Mounted = apart[0] > 2;
                            ShapedResult r = Plan("fences behind " + l.Key + (solid ? ", solid " : ", ") + apart[0] + " " + look, ask, g);
                            string wrong = Wrong(ask, new Field(), r) ?? (!solid && r.Places.Any(p => !gap.Here(p.X, p.Y)) ? "a place on no ground" : null) ?? Missed(ask, gap, r);
                            int behind = r.Places.Count(p => !p.Waits && p.Row > 0 && fences.Any(f => Past(f, p.X, p.Y, p.X + p.Fx * p.Row * ask.Deep, p.Y + p.Fy * p.Row * ask.Deep) > ask.Across / 2 + 0.15));
                            if (behind > 0) wrong = behind + " stand behind a fence";
                            if (wrong != null) bad.Add(apart[0] + " m apart" + (look > 0 ? "" : ", the other way") + " (" + Rows(r) + "): " + wrong);
                        }
                    Check.That("fences behind " + l.Key + (solid ? ", under which the ground goes on" : ", half a metre thick") + ": nobody stands behind one, and beside them the ranks go on", bad.Count == 0, string.Join(" | ", bad));
                }
            // a rock in the ground: it stands on a bank as well, where the ground's height differs from man to man
            {
                var g = new Field { High = (x, y) => 0.5 * y, Clear = (ax, ay, bx, by) => Off(new List<double[]> { new[] { ax, ay }, new[] { bx, by } }, 12, -4) > 1.2 };
                ShapedAsk ask = Ask(150, Line(0, 0, 30, 0), Loose, Row);
                ShapedResult r = Plan("a rock on a bank", ask, g);
                int behind = r.Places.Count(p => !p.Waits && p.Y < -3 && Math.Abs(p.X - 12) < 0.4);
                Check.That("a rock on a bank that the ground doesn't know of: nobody stands in it or behind it, all others in their ranks", behind == 0 && InRow(r, 1) == InRow(r, 0) && InRow(r, 5) >= InRow(r, 0) - 3, behind + " behind it; " + Rows(r));
            }
            // what that costs
            foreach (double[] apart in new[] { new[] { Tight, Tight }, new[] { Loose, Row } })
            {
                var told = new List<string>();
                bool good = true;
                foreach (double length in new[] { 40.0, 80, 160 })
                {
                    var g = new Field();
                    ShapedResult r = Plan("400 men on " + length + " m, " + apart[0], Ask(400, Line(0, 0, length, 0), apart[0], apart[1]), g);
                    int back = r.Places.Count(p => !p.Waits && p.Row > 0);
                    good &= r.NoRoom == 0 && g.Rays <= back;
                    told.Add("on " + length + " m " + Rows(r) + ": " + g.Rays + " of " + g.Asked);
                }
                Check.That("400 men " + apart[0] + " m apart: whether something solid stands between two is asked once for each man behind the front", good, string.Join("; ", told));
            }
        }

        /// <summary>The way from one point to another goes through this fence: so far from its nearer end; less than nothing: it doesn't.</summary>
        private static double Past(double[][] f, double ax, double ay, double bx, double by)
        {
            double ux = f[1][0] - f[0][0], uy = f[1][1] - f[0][1], dx = bx - ax, dy = by - ay, turn = ux * dy - uy * dx;
            if (Math.Abs(turn) < 1e-9) return -1;
            double t = ((ax - f[0][0]) * dy - (ay - f[0][1]) * dx) / turn, s = ((ax - f[0][0]) * uy - (ay - f[0][1]) * ux) / turn;
            return t < 0 || t > 1 || s < 0 || s > 1 ? -1 : Math.Min(t, 1 - t) * Math.Sqrt(ux * ux + uy * uy);
        }

        /// <summary>A river close behind the whole front: whoever can't get behind it on foot gets no place, and nobody waits beside the front or before it (battle-shaped.no-room).</summary>
        private static void River()
        {
            foreach (double wide in new[] { 6.0, 20 })
                foreach (double near in new[] { 0.3, 0.5, 0.7 })
                    foreach (double beyond in new[] { 1000.0, 5 })
                    {
                        var g = new Field { Here = (x, y) => !(y < -near && y > -near - wide && x > -beyond && x < 46 + beyond) };
                        ShapedAsk ask = Ask(100, Line(0, 0, 46, 0));
                        ShapedResult r = Plan("river-" + wide + "-" + near + "-" + beyond, ask, g);
                        string what = "a river " + wide + " m wide, " + near + " m behind the front, " + (beyond > 100 ? "without an end" : "that ends 5 m beside it");
                        // on the way round it some find room beside the river already, behind the front all the same
                        bool good = beyond > 100 ? r.Waiting == 0 && r.NoRoom == 100 - InRow(r, 0) : r.NoRoom == 0 && r.Waiting == 100 - InRow(r, 0) && r.Places.Where(p => p.Waits).All(p => p.Y < -0.6);
                        Check.That(what + ": " + (beyond > 100 ? "the others get no place" : "the others wait behind it, or on the way round it"), good && Before(ask, r) == null, Rows(r) + (Before(ask, r) is string no ? "; " + no : ""));
                    }
        }

        /// <summary>On ground without an end everybody has a place or room to wait, however the line is bent, as long as it isn't a ring (battle-shaped.no-room).</summary>
        private static void Bends()
        {
            var lines = new Dictionary<string, List<double[]>>
            {
                ["two corners, 25 m each way"] = Line(0, 0, 0, 25, 25, 25, 25, 0),
                ["two corners, 10 m each way"] = Line(0, 0, 0, 10, 10, 10, 10, 0),
                ["two corners, 25 m deep and 10 m wide"] = Line(0, 0, 0, 25, 10, 25, 10, 0),
                ["two corners, 10 m deep and 25 m wide"] = Line(0, 0, 0, 10, 25, 10, 25, 0),
                ["two corners, one to each side"] = Line(0, 0, 20, 0, 20, 25, 40, 25),
                ["two blunt corners"] = Line(0, 0, 14, 14, 24, 14, 38, 0),
                ["a half ring of 9 m"] = Arc(9, 180, 0),
                ["three quarters of a ring of 9 m"] = Arc(9, 225, -45)
            };
            foreach (KeyValuePair<string, List<double[]>> l in lines)
            {
                var bad = new List<string>();
                int most = 0;
                foreach (double[] apart in new[] { new[] { 2.2, 3.0 }, new[] { Tight, Tight }, new[] { Loose, Row } })
                    foreach (int look in new[] { 1, -1 })
                    {
                        var g = new Field();
                        ShapedAsk ask = Ask(250, l.Value, apart[0], apart[1], 0, look);
                        ask.From = new double[] { 5, 5, 0 };
                        ShapedResult r = Plan("250 men round " + l.Key, ask, g);
                        most = Math.Max(most, g.Asked);
                        string wrong = r.NoRoom > 0 ? r.NoRoom + " without a place" : Wrong(ask, g, r);
                        if (wrong != null) bad.Add(apart[0] + " m apart" + (look > 0 ? "" : ", the other way") + ": " + wrong + " (" + Rows(r) + ")");
                    }
                Check.That("250 men round " + l.Key + ", on ground without an end: everybody has a place or room to wait", bad.Count == 0, "the ground asked " + most + " times at most" + string.Concat(bad.Select(x => "; " + x)));
            }
        }

        /// <summary>A thousand men on foot, on lines as I would draw them: all of them get their places before the ground has been asked too often.</summary>
        private static void Many()
        {
            var lines = new Dictionary<string, List<double[]>>
            {
                ["a straight line of 40 m"] = Line(0, 0, 40, 0),
                ["a straight line of 100 m"] = Line(0, 0, 100, 0),
                ["a straight line of 250 m"] = Line(0, 0, 250, 0),
                ["an arc of 180 degrees, 60 m"] = Arc(60, 0, 180),
                ["an arc of 90 degrees, 60 m"] = Arc(60, 45, 135),
                ["waves over 150 m"] = Enumerable.Range(0, 301).Select(i => new[] { i * 0.5, 5 * Math.Sin(i * 0.5 / 15), 0 }).ToList()
            };
            foreach (KeyValuePair<string, List<double[]>> l in lines)
            {
                var told = new List<string>();
                bool good = true;
                foreach (double across in new[] { Tight, Loose })
                    foreach (int look in new[] { 1, -1 })
                    {
                        var g = new Field();
                        ShapedResult r = Plan("1000 men, " + l.Key, Ask(1000, l.Value, across, 0, 0, look), g);
                        told.Add(g.Asked - g.Rays + " and " + g.Rays);
                        // whether something solid stands between two men has a bound of its own (battle-shaped.solid-most): behind it nobody loses his place for it
                        good &= r.Why == null && r.NoRoom == 0 && r.Places.Count == 1000 && g.Asked - g.Rays < Limit && g.Rays <= Rays;
                    }
                Check.That("a thousand men along " + l.Key + ": a place for each", good, "the ground, and what is solid, asked " + string.Join(", ", told) + " times");
            }
            {
                // five hundred men, with fences behind them that have to be found: they never come to that bound
                int most = 0;
                foreach (double across in new[] { Tight, Loose })
                    foreach (double length in new[] { 30.0, 60, 120 })
                    {
                        var g = new Field { Clear = (ax, ay, bx, by) => Past(new[] { new[] { 5.0, -4 }, new[] { 17.0, -5 } }, ax, ay, bx, by) < 0 };
                        Plan("500 men on " + length + " m, " + across, Ask(500, Line(0, 0, length, 0), across), g);
                        most = Math.Max(most, g.Rays);
                    }
                Check.That("five hundred men and a fence behind them: whether something solid stands between two is asked less often than it may be", most < Rays, most + " times at most");
            }
            // few beside each other and very deep behind a bulge: they stay together
            {
                var g = new Field();
                ShapedAsk ask = Ask(200, Arc(5, 75, 105), 2.4, 3.1, 0, -1);
                ask.Mounted = true;
                ShapedResult r = Plan("200 riders, two beside each other", ask, g);
                List<double> gaps = r.Places.Where(p => !p.Waits).GroupBy(p => p.Row).Where(q => q.Count() == 2).Select(q => Way(q.First().X, q.First().Y, q.Last().X, q.Last().Y)).ToList();
                Check.That("two riders beside each other and a hundred deep: no pair stands farther apart than two and a half places", r.NoRoom == 0 && gaps.Count > 50 && gaps.Max() < 2.5 * 2.4 + 0.1, (gaps.Count == 0 ? 0 : gaps.Max()).ToString("0.0") + " m; the ground asked " + g.Asked + " times; " + r.NoRoom + " without");
            }
        }

        /// <summary>Lines of every kind, in both spacings and for riders.</summary>
        private static void Shapes()
        {
            var lines = new Dictionary<string, List<double[]>>();
            foreach (int turn in new[] { 30, 60, 90, 135, 220, 300 }) foreach (double r in new[] { 5.0, 15, 40 }) lines["an arc of " + turn + " degrees, " + r + " m"] = Arc(r, 90 - turn / 2.0, 90 + turn / 2.0);
            lines["an S"] = Arc(10, 180, 0).Concat(Arc(10, 180, 360, 20).Skip(1)).ToList();
            lines["waves"] = Enumerable.Range(0, 121).Select(i => new[] { i * 0.5, 4 * Math.Sin(i * 0.5 / 5), 0 }).ToList();
            lines["a zigzag"] = Line(0, 0, 6, 5, 12, 0, 18, 5, 24, 0, 30, 5, 36, 0);
            lines["a sharp zigzag"] = Line(0, 0, 3, 8, 6, 0, 9, 8, 12, 0, 15, 8);
            lines["a flat zigzag"] = Enumerable.Range(0, 21).Select(i => new[] { i * 2.0, i % 2 * 0.8, 0 }).ToList();
            lines["a horseshoe"] = Line(0, 12, 0, 0).Concat(Arc(4, 180, 360, 4, 0).Skip(1)).Concat(Line(8, 12)).ToList();
            lines["a short line"] = Line(0, 0, 2, 0);
            lines["a very short line"] = Line(0, 0, 0.5, 0);
            lines["a straight line"] = Line(0, 0, 50, 0);
            var grounds = new Dictionary<string, Func<double, double, bool>>
            {
                ["open ground"] = (x, y) => true,
                ["ground with three holes"] = (x, y) => Way(x, y, 6, 1) > 2 && Way(x, y, 15, -1) > 1.2 && Way(x, y, -3, 6) > 1.5,
                ["a wood"] = (x, y) => { double u = x - 7 * Math.Floor(x / 7) - 3.5, v = y - 6 * Math.Floor(y / 6) - 3; return u * u + v * v > 0.8; },
                ["a bank"] = (x, y) => y > -3 + 0.1 * x
            };
            var watch = new Stopwatch();
            double worst = 0;
            string slow = "";
            foreach (KeyValuePair<string, List<double[]>> l in lines)
                foreach (KeyValuePair<string, Func<double, double, bool>> h in grounds)
                {
                    var bad = new List<string>();
                    int looked = 0;
                    foreach (double[] apart in new[] { new[] { Tight, Tight }, new[] { Loose, Row }, new[] { 2.4, 3.1 } })
                        foreach (int men in new[] { 1, 2, 17, 60, 200 })
                            foreach (int look in men < 17 ? new[] { 1 } : new[] { 1, -1 })
                            {
                                var g = new Field { Here = h.Value };
                                ShapedAsk ask = Ask(men, l.Value, apart[0], apart[1], 0, look);
                                ask.Mounted = apart[0] > 2;
                                ask.From = new double[] { 0, 0, 0 };
                                watch.Restart();
                                ShapedResult r = ShapedLine.Plan(ask, g, null);
                                double ms = watch.Elapsed.TotalMilliseconds;
                                g.Asked = 0;
                                watch.Restart();
                                r = Plan(l.Key + " " + h.Key + " " + apart[0] + " " + men + " " + look, ask, g);
                                ms = Math.Min(ms, watch.Elapsed.TotalMilliseconds);          // the machine is busy with other things now and then: the better of two
                                if (looked++ > 0 && ms > worst && Seen == null) { worst = ms; slow = l.Key + ", " + h.Key + ", " + men + " men, " + g.Asked + " looks at the ground"; }
                                if (r.Why != null && r.Stands < 0.5) continue;            // no ground at all under it
                                bool smooth = l.Key.StartsWith("an arc") || l.Key.Contains("straight") || l.Key == "an S";
                                string wrong = Wrong(ask, g, r) ?? (smooth ? Missed(ask, g, r) : null) ?? Even(ask, g, r, h.Key == "open ground" && smooth);
                                if (wrong != null) bad.Add(men + " men " + apart[0] + " m apart " + (look > 0 ? "" : "the other way ") + "(" + Rows(r) + "): " + wrong);
                            }
                    Check.That(l.Key + " on " + h.Key + ": " + looked + " formations stand as they should", bad.Count == 0, bad.Count == 0 ? null : bad.Count + ", so " + string.Join(" | ", bad.Take(3)));
                }
            Console.WriteLine("        the slowest of them: " + worst.ToString("0.0") + " ms (" + slow + ")");
        }

        /// <summary>Fewer men than places: the same way from each to the next, and one at each end.</summary>
        private static string Even(ShapedAsk ask, Field g, ShapedResult r, bool open)
        {
            if (!open || ask.Men < 3 || InRow(r, 0) < ask.Men) return null;
            List<ShapedPlace> l = r.Places.OrderBy(p => p.Along).ToList();
            List<double> gaps = Enumerable.Range(1, l.Count - 1).Select(i => Way(l[i].X, l[i].Y, l[i - 1].X, l[i - 1].Y)).ToList();
            if (gaps.Max() > 1.15 * gaps.Min() + 0.05) return "from " + gaps.Min().ToString("0.00") + " to " + gaps.Max().ToString("0.00") + " m from man to man";
            double[] a = ask.Line[0], b = ask.Line[ask.Line.Count - 1];
            if (ask.Men * ask.Across < 0.9 * r.Length && (l.Min(p => Way(p.X, p.Y, a[0], a[1])) > 0.1 || l.Min(p => Way(p.X, p.Y, b[0], b[1])) > 0.1)) return "an end is empty";
            return null;
        }
    }
}
