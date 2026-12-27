using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;

namespace ShapedBench
{
    /// <summary>A made-up castle: a floor's height and mark for each point, and solid blocks. It is looked through by the same code as a real one.</summary>
    internal sealed class MadeCastle : IShapedGround
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly int[] StepX = { 1, 0, 1, 1 }, StepY = { 0, 1, 1, -1 };
        internal readonly List<double[]> Blocks = new List<double[]>();      // from x, y, z to x, y, z
        internal readonly ShapedCastle Castle;
        private readonly CastleCells _c;

        /// <summary>half: so far the ground reaches to each side. floor: its height, NaN where there is none. inside: the castle's own ground.</summary>
        internal MadeCastle(double half, Func<double, double, double> floor, Func<double, double, bool> inside, IEnumerable<double[]> blocks)
            : this(half, (x, y) => { double h = floor(x, y); return double.IsNaN(h) ? new double[0] : new[] { h }; }, inside, blocks, null, null) { }

        /// <summary>The same with several floors at one point. gates, marks: x, y, z and the way each looks.</summary>
        internal MadeCastle(double half, Func<double, double, double[]> floors, Func<double, double, bool> inside, IEnumerable<double[]> blocks, IEnumerable<double[]> gates, IEnumerable<double[]> marks)
        {
            Blocks.AddRange(blocks);
            const double size = 0.4;
            int n = (int)Math.Round(2 * half / size);
            _c = new CastleCells { Nx = n, Ny = n, X0 = (float)-half, Y0 = (float)-half, Bridge = new Dictionary<int, List<int>>(), First = new int[n * n + 1] };
            var cell = new List<int>();
            var z = new List<float>();
            var mark = new List<byte>();
            for (int k = 0; k < n * n; k++)
            {
                _c.First[k] = cell.Count;
                double x = -half + (k % n + 0.5) * size, y = -half + (k / n + 0.5) * size;
                foreach (double h in floors(x, y)) { cell.Add(k); z.Add((float)h); mark.Add((byte)(inside(x, y) ? 1 : 0)); }
            }
            if (gates != null) _c.Gates.AddRange(gates);
            if (marks != null) _c.Marks.AddRange(marks);
            _c.First[n * n] = _c.N = cell.Count;
            _c.Cell = cell.ToArray(); _c.Z = z.ToArray(); _c.Digit = mark.ToArray(); _c.Bare = new float[_c.N];
            _c.Link = Enumerable.Repeat(-1, 8 * _c.N).ToArray();
            for (int i = 0; i < _c.N; i++)
                for (int d = 0; d < 4; d++)
                {
                    int x = _c.Cell[i] % n + StepX[d], y = _c.Cell[i] / n + StepY[d];
                    if (x < 0 || y < 0 || x >= n || y >= n) continue;
                    int j = -1;
                    double most = d < 2 ? 0.55 : 0.75;
                    for (int o = _c.First[y * n + x]; o < _c.First[y * n + x + 1]; o++) if (Math.Abs(_c.Z[i] - _c.Z[o]) < most) { most = Math.Abs(_c.Z[i] - _c.Z[o]); j = o; }
                    if (j < 0) continue;
                    _c.Link[8 * i + d] = j;
                    _c.Link[8 * j + d + 4] = i;
                }
            Clear(size);
            Castle = (ShapedCastle)typeof(ShapedCastle).GetConstructors(Any)[0].Invoke(new object[] { _c });
            typeof(ShapedCastle).GetMethod("Lay", Any).Invoke(Castle, null);
            Castle.Work(this, () => true);
        }

        /// <summary>How far each cell lies from the nearest edge of its floor: handed on from neighbour to neighbour.</summary>
        private void Clear(double size)
        {
            _c.Clear = Enumerable.Repeat(8f, _c.N).ToArray();
            var edge = new double[_c.N][];
            var now = new Queue<int>();
            double X(int i) => _c.X0 + (_c.Cell[i] % _c.Nx + 0.5) * size;
            double Y(int i) => _c.Y0 + (_c.Cell[i] / _c.Nx + 0.5) * size;
            void Offer(int i, double[] e)
            {
                double dx = Math.Max(0, Math.Abs(X(i) - e[0]) - e[2]), dy = Math.Max(0, Math.Abs(Y(i) - e[1]) - e[3]), d = Math.Sqrt(dx * dx + dy * dy);
                if (d >= _c.Clear[i] - 1e-6) return;
                _c.Clear[i] = (float)d; edge[i] = e; now.Enqueue(i);
            }
            for (int i = 0; i < _c.N; i++)
                foreach (int d in new[] { 0, 1, 4, 5 })
                {
                    if (_c.Link[8 * i + d] >= 0) continue;
                    double way = d < 4 ? size / 2 : -size / 2;
                    Offer(i, d % 4 == 0 ? new[] { X(i) + way, Y(i), 0, size / 2 } : new[] { X(i), Y(i) + way, size / 2, 0 });
                }
            while (now.Count > 0) { int i = now.Dequeue(); for (int d = 0; d < 8; d++) if (_c.Link[8 * i + d] >= 0) Offer(_c.Link[8 * i + d], edge[i]); }
        }

        public bool Stand(double x, double y, double near, out double z) { int i = Castle.Near(x, y, near, 1.2); z = i < 0 ? 0 : _c.Z[i]; return i >= 0; }
        public bool Held(double x, double y, double z) => false;
        public bool Free(double ax, double ay, double az, double bx, double by, double bz)
        {
            foreach (double[] b in Blocks)
            {
                double from = 0, to = 1;
                if (Cut(ax, bx - ax, b[0], b[3], ref from, ref to) && Cut(ay, by - ay, b[1], b[4], ref from, ref to) && Cut(az, bz - az, b[2], b[5], ref from, ref to)) return false;
            }
            return true;
        }

        private static bool Cut(double a, double d, double low, double high, ref double from, ref double to)
        {
            if (Math.Abs(d) < 1e-12) return a > low && a < high;
            double s = (low - a) / d, t = (high - a) / d;
            from = Math.Max(from, Math.Min(s, t));
            to = Math.Min(to, Math.Max(s, t));
            return from < to;
        }

        /// <summary>The same turned by so many quarters to the left.</summary>
        internal static double[] Turned(double x, double y, int quarters) { for (; quarters > 0; quarters--) { double t = x; x = -y; y = t; } return new[] { x, y }; }
        internal static double[] Turned(double[] b, int quarters)
        {
            double[] p = Turned(b[0], b[1], quarters), q = Turned(b[3], b[4], quarters);
            return new[] { Math.Min(p[0], q[0]), Math.Min(p[1], q[1]), b[2], Math.Max(p[0], q[0]), Math.Max(p[1], q[1]), b[5] };
        }

        private static double Far(double x, double y) => Math.Max(Math.Abs(x), Math.Abs(y));

        /// <summary>
        /// Four equal walls round a yard 32 m wide: a walk of 3.6 m, teeth with a gap every 2 m, and at each wall a stair along its inner side. The gaps are 86 cm wide: at 80 cm a line slantwise from the
        /// middle of a cell of 40 cm would just graze the tooth, and rounding alone would say on which walls it is free. cut: the south wall has no stair, and holes part its walk from the others.
        /// </summary>
        internal static MadeCastle Square(double high, bool cut = false)
        {
            double Floor(double x, double y)
            {
                double far = Far(x, y);
                if (far > 20) return 0;
                if (far > 19.6 || cut && y < -16 && Math.Abs(x) > 13 && Math.Abs(x) < 14.2) return double.NaN;
                if (far > 16) return high;
                for (int q = 0; q < (cut ? 3 : 4); q++)
                {
                    double[] p = Turned(x, y, (4 - q) % 4);
                    if (p[0] > 14.4 && p[1] > 4 - 2 * high && p[1] < 5.199) return Math.Max(0, Math.Min(high, high - (4 - p[1]) * 0.5));
                }
                return 0;
            }
            var blocks = new List<double[]>();
            for (int q = 0; q < 4; q++)
            {
                blocks.Add(Turned(new[] { 16, -20, 0, 19.6, 20, high - 0.05 }, q));
                blocks.Add(Turned(new[] { 19.6, -20, 0, 20, 20, high + 1 }, q));
                for (int a = -19; a < 20; a += 2) blocks.Add(Turned(new[] { 19.6, a - 0.57, 0, 20, a + 0.57, high + 2.2 }, q));
            }
            return new MadeCastle(70, Floor, (x, y) => Far(x, y) < 19.6, blocks);
        }

        /// <summary>
        /// A room 8 m above a passage 4 m wide that leads out through a wall, a stair up to it from the yard, and in its floor a narrow opening to the left of the passage's middle: through it one sees the
        /// passage from about 2.5 to 5 m before the gate. Behind it a place the map marks for an archer; it faces the wall.
        /// </summary>
        internal static MadeCastle Gatehouse(bool marked)
        {
            double[] Floors(double x, double y)
            {
                var l = new List<double>();
                if (x > 8 || x > -20 && Math.Abs(y) < 2 || x > -20 && x < -3.2 && Math.Abs(y) < 14) l.Add(0);       // the field, the passage, the yard
                if (x > -3.2 && x < 6.8 && Math.Abs(y) < 4 && !(x > 1 && x < 1.8 && y > 0.4 && y < 2)) l.Add(8);
                if (x > -20 && x < -3.2 && y > 2 && y < 4) l[0] = Math.Max(0, 8 - (-3.2 - x) * 0.5);      // the stair
                return l.ToArray();
            }
            var blocks = new List<double[]>
            {
                new[] { 7.0, -60, 0, 8, -2, 14 }, new[] { 7.0, 2, 0, 8, 60, 14 }, new[] { 7.0, -2, 4, 8, 2, 14 },                                     // the wall, with the gate's opening
                new[] { -3.2, -4, 7.6, 1, 4, 7.95 }, new[] { 1.6, -4, 7.6, 7, 4, 7.95 }, new[] { 1.0, -4, 7.6, 1.6, 0.5, 7.95 }, new[] { 1.0, 2, 7.6, 1.6, 4, 7.95 }      // the room's floor round the opening
            };
            return new MadeCastle(60, Floors, (x, y) => x < 7.5, blocks, new[] { new double[] { 0, 0, 0, 1, 0 } }, marked ? new[] { new[] { 0.55, 1.25, 8, 1, 0 } } : null);
        }

        /// <summary>
        /// One straight wall along 120 m with a walk 6 m up, teeth with a gap every 2 m, a stair in the middle and a passage 4 m wide under it 30 m to each side. The map tells a gate at the first of them, and at the
        /// second only when both is said: in all else the two castles are the same.
        /// </summary>
        internal static MadeCastle TwoGates(bool both)
        {
            double[] Floors(double x, double y)
            {
                var l = new List<double>();
                bool passage = Math.Abs(Math.Abs(y) - 30) < 2, wall = x > 3.2 && x < 8;
                if (Math.Abs(y) < 60 && x > -14 && (!wall || passage)) l.Add(x > 1.6 && x < 3.2 && y > -13 && y < 1.2 ? Math.Max(0, Math.Min(6, 6 + y * 0.5)) : 0);
                if (Math.Abs(y) < 60 && x > 3.2 && x < 7.6) l.Add(6);
                return l.ToArray();
            }
            var blocks = new List<double[]>();
            foreach (double[] part in new[] { new double[] { -60, -32 }, new double[] { -28, 28 }, new double[] { 32, 60 } }) blocks.Add(new[] { 3.2, part[0], 0, 8, part[1], 5.95 });
            foreach (int y in new[] { -30, 30 }) blocks.Add(new[] { 3.2, y - 2.0, 4, 8, y + 2.0, 5.95 });
            blocks.Add(new[] { 7.6, -60, 5.95, 8, 60, 6.7 });
            for (int y = -59; y < 60; y += 2) blocks.Add(new[] { 7.6, y - 0.57, 5.95, 8, y + 0.57, 8.2 });
            var gates = new List<double[]> { new double[] { 7, -30, 0, 1, 0 } };
            if (both) gates.Add(new double[] { 7, 30, 0, 1, 0 });
            return new MadeCastle(70, Floors, (x, y) => x < 7.8, blocks, gates, null);
        }

        /// <summary>A tower's closed floor, 2.8 m wide and 8 m up, with a slit of 30 cm in the middle of each wall.</summary>
        internal static MadeCastle Slits()
        {
            var blocks = new List<double[]> { new[] { -1.4, -1.4, 0, 1.4, 1.4, 7.9 }, new[] { -2.0, -2, 11, 2, 2, 11.4 } };
            for (int q = 0; q < 4; q++)
            {
                blocks.Add(Turned(new[] { 1.4, -2, 0, 2, -0.15, 11 }, q));
                blocks.Add(Turned(new[] { 1.4, 0.15, 0, 2, 2, 11 }, q));
                blocks.Add(Turned(new[] { 1.4, -0.15, 0, 2, 0.15, 8.8 }, q));
                blocks.Add(Turned(new[] { 1.4, -0.15, 10.4, 2, 0.15, 11 }, q));
            }
            return new MadeCastle(70.2, (x, y) => Far(x, y) < 1.4 ? 8 : Far(x, y) > 2 ? 0 : double.NaN, (x, y) => Far(x, y) < 2, blocks);
        }
    }

    /// <summary>
    /// On made-up castles: four equal walls are used alike whichever way they look (battle-shaped.best-view), each slit of a tower gets its man (slit), and an order in the yard close beside a walk
    /// means that walk (scatter).
    /// </summary>
    internal static class MadeChecks
    {
        internal static void All()
        {
            Alike();
            Tower();
            Beside();
            Cut();
            Marked();
            Gates();
        }

        /// <summary>
        /// Two gates 60 m apart in one wall, and the order at one of them: that gate comes first, and the other counts nothing. As many men go to the far half of the wall, and as far, as where the map knows no
        /// second gate: only when the wall between is used, by view and way.
        /// </summary>
        private static void Gates()
        {
            MadeCastle two = MadeCastle.TwoGates(true), one = MadeCastle.TwoGates(false);
            bool Sees(ShapedCastle.Station s, int gate) => s.Ahead != null && s.Ahead.Any(g => ReferenceEquals(g.Gate, two.Castle.Gates[gate]));
            int first = two.Castle.Stations.Count(s => Sees(s, 0)), second = two.Castle.Stations.Count(s => Sees(s, 1));
            Check.That("two gates in one wall: from places on it one sees the ground at each", first >= 5 && second >= 5, first + " and " + second + " of " + two.Castle.Stations.Count + " places");
            List<ShapedPlace> Send(MadeCastle c, double y, int men) => ShapedScatter.Plan(5, y, 6, men, men, 100, c, c.Castle).Places;
            foreach (int men in new[] { 12, 30, 60 })
            {
                List<ShapedPlace> to = Send(two, -30, men), alone = Send(one, -30, men);
                int far = to.Count(p => p.Y > 10), without = alone.Count(p => p.Y > 10);
                Check.That("two gates 60 m apart, " + men + " archers at the first: no more go towards the second than without it", to.Count == men && alone.Count == men && far <= without + 1, far + " and " + without + " beyond the wall's middle, the farthest at " + to.Max(p => p.Y).ToString("0") + " and " + alone.Max(p => p.Y).ToString("0") + " m");
                Check.That("two gates 60 m apart, " + men + " archers at the first: its first five see the ground there", to.Take(5).All(p => Sees(two.Castle.Stations[p.Station], 0)));
            }
            List<ShapedPlace> other = Send(two, 30, 12);
            Check.That("two gates 60 m apart, the order at the second: they go to that one", other.Count == 12 && other.All(p => p.Y > 0) && other.Take(5).All(p => Sees(two.Castle.Stations[p.Station], 1)), string.Join(" ", other.Select(p => p.Y.ToString("0"))));
        }

        /// <summary>What the map marks for an archer is a shooting place at its own point; and what he sees of a gate through an opening in the floor counts, also beside the passage's middle.</summary>
        private static void Marked()
        {
            MadeCastle without = MadeCastle.Gatehouse(false), with = MadeCastle.Gatehouse(true);
            ShapedCastle.Station s = with.Castle.Stations.FirstOrDefault(q => Math.Abs(q.X - 0.55) < 0.01 && Math.Abs(q.Y - 1.25) < 0.01);
            Check.That("a place the map marks for an archer above a gate is a shooting place at its own point", s != null && Math.Abs(s.Z - 8) < 0.01, with.Castle.Stations.Count + " places, " + without.Castle.Stations.Count + " without the mark; " + (with.Castle.Below(0.55, 1.25, 8) == null ? "no way leads there" : "one gets there on foot"));
            Check.That("from there he sees the ground before the gate through the opening in the floor", s != null && s.Gate > 0, s == null ? "no place" : s.Gate.ToString("0.000"));
            ShapedResult r = ShapedScatter.Plan(0, 1, 8, 1, 1, 80, with, with.Castle);
            ShapedCastle.Station got = r.Places.Count == 1 ? with.Castle.Stations.First(q => q.Number == r.Places[0].Station) : null;
            // another place at the opening may see as much of the gate's ground as the marked one, or more
            Check.That("a scatter given above the gate sends its first man where he sees the ground before it", s != null && got != null && got.Gate >= s.Gate && got.Gate > 0,
                r.Why ?? string.Join(", ", with.Castle.Stations.Select(q => (q == got ? "sent to " : "") + q.X.ToString("0.0") + " " + q.Y.ToString("0.0") + " " + q.Z.ToString("0.0") + " gate " + q.Gate.ToString("0.000") + " view " + (q.Sees.Count / (double)q.Field).ToString("0.00"))));
            // two men one behind the other at the opening: the first hides the gate's ground from the second, and then a good view elsewhere comes before him
            var gate = new double[] { 5, 0, 0, 1, 0 };
            ShapedCastle.Station At(double x, double y, double[][] seen, int bits)
            {
                var q = new ShapedCastle.Station { X = x, Y = y, Z = 8, Fx = 1, Field = 40, Low = 0, Ahead = seen == null ? null : new[] { new ShapedCastle.GateGround { Gate = gate, Seen = seen, Share = 0.125 } }, Gate = seen == null ? 0 : 0.125 };
                for (int b = 0; b < bits; b++) q.Sees.Set(b);
                return q;
            }
            var ground = new[] { new[] { 6.0, 0, 0 } };
            ShapedCastle.Station first = At(0, 0, ground, 2), behind = At(-0.8, 0, ground, 2), aside = At(0, 1.5, ground, 0), wall = At(20, 20, null, 16);
            var fill = new ShapedFill(0.7, null) { Gates = new[] { gate } };
            fill.Take(new[] { wall, behind, first, aside }, 3, q => ReferenceEquals(q, behind) ? -0.01 : 0, null, 0);
            Check.That("at a gate: who sees its ground comes first, but not from behind another", fill.Chosen.Count == 3 && ReferenceEquals(fill.Chosen[0].At, first) && ReferenceEquals(fill.Chosen[1].At, aside) && ReferenceEquals(fill.Chosen[2].At, wall),
                string.Join(", ", fill.Chosen.Select(m => ReferenceEquals(m.At, first) ? "first" : ReferenceEquals(m.At, behind) ? "behind" : ReferenceEquals(m.At, aside) ? "aside" : "wall")));
            // the enemy right under him: he counts for the man at the opening, and for nobody at a parapet
            var under = new ShapedToward(new List<double[]> { new[] { 4.0, 1 } }, null);
            Check.That("told to face the enemy: one who stands under the opening counts for the man above it", s != null && under.Counts(s) == 1 && under.Looks(s) != null && under.Looks(s)[0] > 0.9);
            MadeCastle walls = MadeCastle.Square(6);
            ShapedCastle.Station edge = walls.Castle.Stations.First(q => !q.Inside && q.X > 18.8 && Math.Abs(q.Y) < 5);
            Check.That("told to face the enemy: one who stands right under a wall doesn't count for the man on it", new ShapedToward(new List<double[]> { new[] { edge.X + 3, edge.Y } }, null).Counts(edge) == 0);
        }

        /// <summary>A wall that hangs together with nothing: nobody gets there, so nobody is sent there.</summary>
        private static void Cut()
        {
            MadeCastle c = MadeCastle.Square(6, true);
            var n = new int[4];
            foreach (ShapedCastle.Station s in c.Castle.Stations) if (!s.Inside) { int q = Wall(s.X, s.Y, out double aside); if (Math.Abs(aside) < 12) n[q]++; }
            Check.That("a wall nobody gets to on foot has no shooting places, the others have theirs", n[3] == 0 && n.Take(3).All(k => k > 20), string.Join(", ", n.Select((k, q) => Names[q] + " " + k)));
            Check.That("a wall nobody gets to on foot: no way leads down from it, and from the others one does", c.Castle.Below(0, -18, 6) == null && c.Castle.Below(18, 0, 6) != null);
            Check.That("a scatter on a wall nobody gets to gives no places", ShapedScatter.Plan(0, -18, 6, 20, 20, 80, c, c.Castle).Places.Count == 0);
        }

        private static readonly string[] Names = { "east", "north", "west", "south" };

        /// <summary>To which wall it belongs, 0 to 3, and how far from that wall's middle.</summary>
        private static int Wall(double x, double y, out double aside)
        {
            for (int q = 0; q < 4; q++)
            {
                double[] p = MadeCastle.Turned(x, y, (4 - q) % 4);
                if (p[0] < Math.Abs(p[1])) continue;
                aside = p[1];
                return q;
            }
            aside = 0;
            return 0;
        }

        private static void Alike()
        {
            MadeCastle c = MadeCastle.Square(6);
            var view = new List<double>[4];
            var lean = new List<double>[4];
            for (int q = 0; q < 4; q++) { view[q] = new List<double>(); lean[q] = new List<double>(); }
            foreach (ShapedCastle.Station s in c.Castle.Stations)
            {
                int q = Wall(s.X, s.Y, out double aside);
                if (s.Inside || Math.Abs(aside) > 13) continue;
                double[] o = MadeCastle.Turned(1, 0, q);
                view[q].Add(s.Sees.Count / (double)s.Field);
                lean[q].Add(s.Fx * o[0] + s.Fy * o[1]);
            }
            double Mean(int q) => view[q].Count == 0 ? 0 : view[q].Average();
            double Best(int q) => view[q].OrderByDescending(d => d).Take(10).Sum();
            string told = string.Join(", ", Enumerable.Range(0, 4).Select(q => Names[q] + " " + view[q].Count + " places, " + (100 * Mean(q)).ToString("0.0") + " in 100, the best ten " + (10 * Best(q)).ToString("0.0")));
            // where a wall lies on the grid of 40 cm makes a few places more or fewer: one in six is no fault as long as they see alike
            Check.That("four equal walls: about as many shooting places on each, with the same view", view.All(v => v.Count > 0 && Math.Abs(v.Count - view[0].Count) * 6 <= view[0].Count) && Enumerable.Range(0, 4).All(q => Math.Abs(Mean(q) - Mean(0)) < 0.05 * Mean(0) && Math.Abs(Best(q) - Best(0)) < 0.02 * Best(0)), told);
            // a man looks to the middle of what he sees: one who stands half behind a tooth sees out only slantwise through the gap beside it, up to 36 degrees aside, and that is right
            Check.That("four equal walls: the men look straight out, and nobody far aside", lean.All(l => l.Count > 0 && l.Average() > 0.95 && l.Min() > 0.75), string.Join(", ", lean.Select(l => l.Count == 0 ? "-" : l.Average().ToString("0.00") + " and at least " + l.Min().ToString("0.00"))));
            int crooked = 0;
            for (int q = 0; q < 4; q++)
                for (double aside = -12; aside <= 12; aside += 0.8)
                {
                    double[] o = MadeCastle.Turned(1, 0, q);
                    foreach (double off in new[] { 18.4, 19.2 })
                    {
                        double[] p = MadeCastle.Turned(off, aside, q);
                        if (!c.Castle.Edge(p[0], p[1], 6, false, out double fx, out double fy, out double _) || fx * o[0] + fy * o[1] < 0.99) crooked++;
                    }
                    if (aside > -9) continue;          // the stair begins there
                    double[] back = MadeCastle.Turned(16.6, aside, q);
                    if (!c.Castle.Edge(back[0], back[1], 6, true, out double gx, out double gy, out double _) || gx * o[0] + gy * o[1] > -0.99) crooked++;
                }
            Check.That("four equal walls: straight over the edge is straight over it, outwards and into the yard", crooked == 0, crooked + " places look aside");

            // a scatter from the middle of each wall: on it, to its left, opposite, to its right
            var shares = new List<int[]>();
            for (int q = 0; q < 4; q++)
            {
                double[] at = MadeCastle.Turned(18, 0, q);
                ShapedResult r = ShapedScatter.Plan(at[0], at[1], 6, 60, 60, 80, c, c.Castle);
                var n = new int[4];
                foreach (ShapedPlace p in r.Places) n[(Wall(p.X, p.Y, out double _) - q + 4) % 4]++;
                shares.Add(n);
            }
            Check.That("four equal walls: a scatter told nothing uses them alike from whichever it is given", Enumerable.Range(0, 4).All(k => shares.Max(n => n[k]) - shares.Min(n => n[k]) <= 3) && shares.All(n => n.Sum() == 60 && Math.Abs(n[1] - n[3]) <= 4), string.Join(" | ", shares.Select(n => string.Join(" ", n))));
        }

        private static void Tower()
        {
            MadeCastle c = MadeCastle.Slits();
            int Way(double x, double y) => (int)Math.Round(Math.Atan2(y, x) / (Math.PI / 2) + 4) % 4;
            int found = c.Castle.Stations.Where(s => !s.Inside).Select(s => Way(s.Fx, s.Fy)).Distinct().Count();
            Check.That("a tower with four slits: a shooting place behind each", found == 4, found + " of 4, " + c.Castle.Stations.Count(s => s.Slit) + " places at slits");
            var fill = new ShapedFill(0.7, null, c.Castle);
            fill.Take(c.Castle.Stations.Where(s => !s.Inside).ToList(), 10, null, null, 0);
            int held = fill.Chosen.Select(m => Way(m.At.Fx, m.At.Fy)).Distinct().Count();
            Check.That("a tower with four slits and ten archers: a man at each slit, and one only", held == 4 && fill.Chosen.Count == 4, fill.Chosen.Count + " men, " + held + " slits held");
        }

        private static void Beside()
        {
            MadeCastle c = MadeCastle.Square(3);
            foreach (double off in new[] { 2, 4.5 })
            {
                double[] at = MadeCastle.Turned(16 - off, -9, 1);      // seven metres from the next wall, and beside the stair, not on it
                ShapedResult r = ShapedScatter.Plan(at[0], at[1], 0, 20, 20, 80, c, c.Castle);
                List<int> walls = r.Places.OrderBy(p => p.Along).Select(p => Wall(p.X, p.Y, out double _)).ToList();
                // from there it goes on along the walls on foot, round the corner 9 m on too; so the first are on that walk, and none of the others has more
                Check.That("an order in the yard " + off + " m beside a walk 3 m up means that walk", r.Why == null && walls.Count == 20 && walls.Take(3).All(w => w == 1) && Names.Select((name, w) => walls.Count(k => k == w)).Max() == walls.Count(w => w == 1), r.Why ?? string.Join(" ", walls.Select(w => Names[w])));
            }
            Check.That("an order in the middle of the yard means no wall", ShapedScatter.Plan(0, 0, 0, 20, 20, 80, c, c.Castle).Why != null);
        }
    }
}
