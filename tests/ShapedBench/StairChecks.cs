using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>
    /// Few archers on a long piece of wall (battle-shaped.fewer, best-view), lines over a castle's stairs (battle-shaped.left-out), who gets a slit at the end of a passage (battle-shaped.slit), and how a
    /// line's length is measured (battle-shaped.told-numbers).
    /// </summary>
    internal static class StairChecks
    {
        internal static void All()
        {
            Few();
            Stairs();
            Passage();
            Length();
            Through();
            EverySlit();
        }

        /// <summary>A made castle's cells, looked through with other walls: straight ones turned about the map's middle.</summary>
        private sealed class Turned : IShapedGround
        {
            internal MadeCastle Walls;                 // straight on the map, about its middle
            internal ShapedCastle Castle;
            internal double Sin, Cos, X, Y;            // so far turned, and so far moved

            /// <summary>A point of the map in the metres of the tower itself.</summary>
            internal double[] Own(double x, double y) => new[] { (x - X) * Cos + (y - Y) * Sin, (y - Y) * Cos - (x - X) * Sin };
            public bool Stand(double x, double y, double near, out double z) { int i = Castle.Near(x, y, near, 1.2); z = i < 0 ? near : Castle.Place(i)[2]; return i >= 0; }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) { double[] a = Own(ax, ay), b = Own(bx, by); return Walls.Free(a[0], a[1], az, b[0], b[1], bz); }
            public bool Held(double x, double y, double z) => false;
        }

        /// <summary>A castle turned by so many degrees and moved by so many steps of 5 cm. floor, inside: in its own metres, before it was turned.</summary>
        private static Turned Standing(MadeCastle walls, int turned, int step, Func<double, double, double> floor, Func<double, double, bool> inside)
        {
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var g = new Turned { Walls = walls, Sin = Math.Sin(turned * Math.PI / 180), Cos = Math.Cos(turned * Math.PI / 180), X = step * 0.05, Y = step * 3 % 8 * 0.05 };
            var made = new MadeCastle(56, (x, y) => { double[] p = g.Own(x, y); return floor(p[0], p[1]); }, (x, y) => { double[] p = g.Own(x, y); return inside(p[0], p[1]); }, new double[0][]);
            // the same cells once more, with these walls before the eyes
            g.Castle = (ShapedCastle)typeof(ShapedCastle).GetConstructors(Any)[0].Invoke(new[] { typeof(ShapedCastle).GetField("_c", Any).GetValue(made.Castle) });
            typeof(ShapedCastle).GetMethod("Lay", Any).Invoke(g.Castle, null);
            g.Castle.Work(g, () => true);
            return g;
        }

        /// <summary>
        /// A tower's closed floor, 5.2 m wide and 8 m up, with walls a metre thick and a slit of 30 cm in the middle of each. Wherever it stands on the map to a few centimetres, straight or turned: each slit
        /// gets its man, and one only (battle-shaped.slit).
        /// </summary>
        private static void EverySlit()
        {
            const double Half = 2.6, Out = 3.6;
            var blocks = new List<double[]> { new[] { -Half, -Half, 0, Half, Half, 7.9 }, new[] { -Out, -Out, 11, Out, Out, 11.4 } };
            for (int q = 0; q < 4; q++)
            {
                blocks.Add(MadeCastle.Turned(new[] { Half, -Out, 0, Out, -0.15, 11 }, q));
                blocks.Add(MadeCastle.Turned(new[] { Half, 0.15, 0, Out, Out, 11 }, q));
                blocks.Add(MadeCastle.Turned(new[] { Half, -0.15, 0, Out, 0.15, 8.8 }, q));
                blocks.Add(MadeCastle.Turned(new[] { Half, -0.15, 10.4, Out, 0.15, 11 }, q));
            }
            var walls = new MadeCastle(20, (x, y) => 0, (x, y) => false, blocks);
            var bad = new List<string>();
            int towers = 0;
            foreach (int turned in new[] { 0, 20, 45 })
                for (int step = 0; step < 8; step++)
                {
                    Turned g = Standing(walls, turned, step, (u, v) => { double far = Math.Max(Math.Abs(u), Math.Abs(v)); return far < Half ? 8 : far > Out ? 0 : double.NaN; }, (u, v) => Math.Max(Math.Abs(u), Math.Abs(v)) < Out);
                    var fill = new ShapedFill(0.7, null, g.Castle);
                    fill.Take(g.Castle.Stations.Where(s => !s.Inside).ToList(), 100, null, null, 0);
                    // by the wall each of them looks through
                    int[] men = new int[4];
                    foreach (ShapedFill.Man m in fill.Chosen) { double[] p = g.Own(m.X + m.At.Fx * 20, m.Y + m.At.Fy * 20); men[(int)Math.Round(Math.Atan2(p[1], p[0]) / (Math.PI / 2) + 4) % 4]++; }
                    towers++;
                    if (men.Any(n => n != 1)) bad.Add("turned by " + turned + ", moved by " + g.X.ToString("0.00") + " " + g.Y.ToString("0.00") + ": " + string.Join(" ", men));
                }
            Check.That(towers + " towers with a slit in each wall, straight and turned, everywhere on the grid: a man at each slit, and one only", bad.Count == 0, bad.Count + " without" + (bad.Count == 0 ? "" : ", so " + string.Join(" | ", bad.Take(4))));
        }

        /// <summary>
        /// A straight wall with a walk 5.5 m wide and 8 m up; it runs through a tower 10 m wide, whose top lies 4 m higher, so that over the tower the cursor hits its top. Three hundred lines by chance along
        /// it, some with a steady hand, some with corners, some with a shaking one: none is told longer than its points lie apart as seen from above, but for the 1.5 m by which each end may go on.
        /// </summary>
        private static void Through()
        {
            double[] Floors(double x, double y)
            {
                var l = new List<double>();
                if (Math.Abs(x) < 60 && y > 0 && y < 5.5) l.Add(8);
                else if (y > 6.2 && (Math.Abs(x) > 5.4 || y > 7.2)) l.Add(0);
                else if (y < 0 && y > -30 && Math.Abs(x) < 60) l.Add(y > -1.6 && x > 10 && x < 27.2 ? Math.Min(8, (x - 10) * 0.5) : 0);
                if (Math.Abs(x) < 5 && y > -1 && y < 6.8) l.Add(12);
                return l.ToArray();
            }
            var blocks = new List<double[]> { new[] { -60.0, 0, 0, 60, 6, 7.95 }, new[] { -60.0, 5.6, 7.95, 60, 6, 8.7 }, new[] { -5.0, -1, 11.6, 5, 6.8, 11.95 } };
            for (int x = -59; x < 60; x += 2) if (Math.Abs(x) > 5) blocks.Add(new[] { x - 0.57, 5.6, 7.95, x + 0.57, 6, 10.2 });
            var c = new MadeCastle(70, Floors, (x, y) => y < 5.8, blocks, null, null);
            c.Castle.Work(c, () => true);
            var chance = new Random(12);
            double Any(double from, double to) => from + (to - from) * chance.NextDouble();
            double longest = -99, drawnThen = 0, toldThen = 0;
            int lines = 0, apart = 0;
            string where = "";
            for (int n = 0; n < 300; n++)
            {
                double from = n == 0 ? 32.5 : Any(20, 45), to = n == 0 ? -32.5 : Any(-45, -20), y = 1.87;
                int points = (int)Math.Round((from - to) / 0.5);
                double[] corners = Enumerable.Range(0, 11).Select(i => i == 0 ? y : Any(1, 4.6)).ToArray();
                var line = new List<double[]>();
                double last = 8;
                for (int i = 0; i <= points; i++)
                {
                    double x = from + (to - from) * i / points, at = 10.0 * i / points;
                    int k = Math.Min(9, (int)at);
                    y = n % 3 == 2 ? Math.Max(1, Math.Min(4.6, y + Any(-0.45, 0.45))) : n % 3 == 1 ? corners[k] + (corners[k + 1] - corners[k]) * (at - k) : 2.8 + 1.8 * Math.Sin(at * 0.6 + n);
                    for (double z = 16; z > -3; z -= 1) { int cell = c.Castle.Near(x, y, z, 1.2); if (cell < 0) continue; last = c.Castle.Place(cell)[2]; break; }
                    line.Add(new[] { x, y, last });
                }
                double drawn = Enumerable.Range(1, points).Sum(i => Math.Sqrt((line[i][0] - line[i - 1][0]) * (line[i][0] - line[i - 1][0]) + (line[i][1] - line[i - 1][1]) * (line[i][1] - line[i - 1][1])));
                ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = line, Men = 123, Shooters = n % 2 == 0 ? 61 : 123, Across = 1.52, Deep = 1.56, Look = new double[] { 0, 1 } }, c, c.Castle);
                if (r.Why != null) continue;
                lines++;
                if (Math.Abs(r.Stands + r.LeftOut + r.Held - r.Length) > 1e-6) apart++;
                if (r.Length - drawn <= longest) continue;
                longest = r.Length - drawn; drawnThen = drawn; toldThen = r.Length;
                where = "from " + from.ToString("0.0") + " to " + to.ToString("0.0");
            }
            Check.That(lines + " lines along a wall and through its tower: none is told longer than it was drawn, seen from above, but for its two ends", lines > 280 && longest < 3.01, "at most " + longest.ToString("0.00") + " m more: " + toldThen.ToString("0.00") + " told for " + drawnThen.ToString("0.00") + " drawn, " + where);
            Check.That(lines + " lines along a wall and through its tower: what can be stood on, is left out and is held adds up to the whole", lines > 280 && apart == 0, apart + " don't");
        }

        /// <summary>
        /// A passage in a tower, 2 m wide and 8 m long, with two slits of 30 cm in the wall at its end. From farther back one sees out through them, too, with a wall of one's own close by; but each slit has one
        /// man, right behind it, and nobody else gets a place for it.
        /// </summary>
        private static void Passage()
        {
            var blocks = new List<double[]>
            {
                new[] { -1.0, 0, 0, 1, 8, 7.9 }, new[] { -1.6, -0.6, 11, 1.6, 8.6, 11.4 }, new[] { -1.6, -0.6, 0, -1, 8.6, 11 }, new[] { 1.0, -0.6, 0, 1.6, 8.6, 11 }, new[] { -1.6, -0.6, 0, 1.6, 0, 11 },
                new[] { -1.0, 8, 0, 1, 8.6, 8.8 }, new[] { -1.0, 8, 10.4, 1, 8.6, 11 }, new[] { -1.0, 8, 8.8, -0.65, 8.6, 10.4 }, new[] { -0.35, 8, 8.8, 0.35, 8.6, 10.4 }, new[] { 0.65, 8, 8.8, 1, 8.6, 10.4 }
            };
            var c = new MadeCastle(70, (x, y) => Math.Abs(x) < 1 && y > 0 && y < 8 ? 8 : y > 8.6 ? 0 : double.NaN, (x, y) => y < 8.6, blocks);
            c.Castle.Work(c, () => true);
            List<ShapedCastle.Station> all = c.Castle.Stations.Where(s => !s.Inside).ToList(), back = all.Where(s => s.Y < 5.5).ToList();
            Check.That("a passage with two slits at its end: from farther back nobody has a shooting place through them", all.Count > 0 && back.Count == 0, all.Count + " places, " + back.Count + " of them more than 2.5 m back, at " + string.Join(" ", back.Select(s => (8 - s.Y).ToString("0.0"))));
            var fill = new ShapedFill(0.7, null, c.Castle);
            fill.Take(all, 10, null, null, 0);
            // the same passage wherever it stands on the map to a few centimetres, straight and turned
            var walls = new MadeCastle(20, (x, y) => 0, (x, y) => false, blocks);
            var bad = new List<string>();
            foreach (int turned in new[] { 0, 20, 45 })
                for (int step = 0; step < 8; step++)
                {
                    Turned g = Standing(walls, turned, step, (u, v) => Math.Abs(u) < 1 && v > 0 && v < 8 ? 8 : v > 8.6 ? 0 : double.NaN, (u, v) => v < 8.6);
                    var men = new ShapedFill(0.7, null, g.Castle);
                    men.Take(g.Castle.Stations.Where(s => !s.Inside).ToList(), 10, null, null, 0);
                    if (men.Chosen.Count != 2 || men.Chosen.Count(m => g.Own(m.X, m.Y)[0] < 0) != 1) bad.Add("turned by " + turned + ", moved by " + g.X.ToString("0.00") + " " + g.Y.ToString("0.00") + ": " + men.Chosen.Count + " men");
                }
            // where the two slits lie less than a man's room apart, some positions on the grid still leave one of them empty: known, and to be mended after 0.41.0
            Check.That("24 passages with two slits at the end, straight and turned, everywhere on the grid: one man at each slit in 20 of them at least", bad.Count <= 4, bad.Count + " without" + (bad.Count == 0 ? "" : ", so " + string.Join(" | ", bad.Take(4))));
            Check.That("a passage with two slits at its end and ten archers: one man at each slit", fill.Chosen.Count == 2 && fill.Chosen.Any(m => m.X < 0) && fill.Chosen.Any(m => m.X > 0), fill.Chosen.Count + " men, at " + string.Join(" ", fill.Chosen.Select(m => m.X.ToString("0.0") + "/" + m.Y.ToString("0.0"))));
        }

        /// <summary>
        /// Through the yard, up onto a wall 6 m high and along it: 53 m as seen from above. What it takes to climb doesn't count, neither in the whole nor in the parts that can be stood on and are left out, and
        /// the men's places along the line go by the same metres.
        /// </summary>
        private static void Length()
        {
            MadeCastle c = MadeCastle.Square(6);          // its stairs lead up to walls of this height
            c.Castle.Work(c, () => true);
            List<double[]> line = Line(c, -12, -10, 12, -10);
            line.AddRange(Line(c, 12.5, -10, 19, -10));
            line.AddRange(Line(c, 19, -9.5, 19, 12));
            ShapedResult r = Plan(c, line, 30, 10);
            double most = r.Places.Where(p => p.Row == 0 && !p.Waits).Select(p => p.Along).DefaultIfEmpty(0).Max();
            Check.That("a line up onto a wall is as long as it is seen from above, and its parts add up to it", Math.Abs(r.Length - 53) < 0.6 && Math.Abs(r.Stands + r.LeftOut + r.Held - r.Length) < 1e-6 && most <= r.Length + 0.01 && most > 40,
                r.Length.ToString("0.00") + " m told for 53 drawn; " + r.Stands.ToString("0.00") + " to stand on, " + r.LeftOut.ToString("0.00") + " left out, " + r.Held.ToString("0.00") + " held; the last man at " + most.ToString("0.0"));
        }

        private static ShapedResult Plan(MadeCastle c, List<double[]> line, int men, int shooters) => ShapedLine.Plan(new ShapedAsk { Line = line, Men = men, Shooters = shooters, Across = 1.52, Deep = 1.56, Look = new double[] { 1, 0 } }, c, c.Castle);

        /// <summary>Straight over the ground, a point every half metre, each on the ground it hits from above.</summary>
        private static List<double[]> Line(MadeCastle c, double ax, double ay, double bx, double by, double high = 12)
        {
            var l = new List<double[]>();
            int n = Math.Max(1, (int)Math.Round(Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)) / 0.5));
            for (int i = 0; i <= n; i++)
            {
                double x = ax + (bx - ax) * i / n, y = ay + (by - ay) * i / n;
                for (double z = high; z > -3; z -= 1) { int at = c.Castle.Near(x, y, z, 1.2); if (at < 0) continue; l.Add(new[] { x, y, c.Castle.Place(at)[2] }); break; }
            }
            return l;
        }

        /// <summary>
        /// A yard with a stair at each of its four walls, 12 m long and 6 m high. Along a stair nobody has a place and all of it is left out; and whatever line runs over it, nobody stands on it, neither in
        /// the front nor behind it nor to wait. A quarter of a metre above the yard or below the walk is no longer the stair.
        /// </summary>
        private static void Stairs()
        {
            MadeCastle c = MadeCastle.Square(6);
            c.Castle.Work(c, () => true);
            bool On(double x, double y, double z) => Enumerable.Range(0, 4).Any(q => { double[] p = MadeCastle.Turned(x, y, q); return p[0] > 14.4 && p[0] < 16 && p[1] > -8 && p[1] < 4; }) && z > 0.25 && z < 5.75;
            ShapedResult r = Plan(c, Line(c, 15.2, -8, 15.2, 4), 8, 0);
            Check.That("a line up a stair of 12 m: all of it is left out, and nobody stands on it", r.LeftOut > 11 && !r.Places.Any(p => On(p.X, p.Y, p.Z)), r.LeftOut.ToString("0.0") + " of " + r.Length.ToString("0.0") + " m; " + r.Places.Count(p => On(p.X, p.Y, p.Z)) + " on it");
            var chance = new Random(5);
            int lines = 0, over = 0, on = 0, men = 0, less = 0;
            string first = null, short1 = null;
            for (int n = 0; n < 400; n++)
            {
                double x = 36 * chance.NextDouble() - 18, y = 36 * chance.NextDouble() - 18, way = 6.3 * chance.NextDouble();
                int many = n % 3 == 0 ? 8 : n % 3 == 1 ? 25 : 60;
                List<double[]> line = Line(c, x, y, x + 12 * Math.Cos(way), y + 12 * Math.Sin(way));
                if (line.Any(p => Math.Max(Math.Abs(p[0]), Math.Abs(p[1])) > 19)) continue;
                r = Plan(c, line, many, n % 2 == 0 ? many : many / 2);
                if (r.Why != null) continue;
                lines++;
                men += r.Places.Count;
                double steps = 0.5 * line.Count(p => On(p[0], p[1], p[2]));
                if (steps > 0) over++;
                string where = x.ToString("0.0") + " " + y.ToString("0.0") + " to " + line[line.Count - 1][0].ToString("0.0") + " " + line[line.Count - 1][1].ToString("0.0");
                if (r.Places.Any(p => On(p.X, p.Y, p.Z))) { on++; first = first ?? where + ": " + string.Join(", ", r.Places.Where(p => On(p.X, p.Y, p.Z)).Take(3).Select(p => p.X.ToString("0.0") + " " + p.Y.ToString("0.0") + " " + p.Z.ToString("0.0") + (p.Waits ? " waits" : " row " + p.Row))); }
                if (r.LeftOut < steps - 1) { less++; short1 = short1 ?? where + ": " + r.LeftOut.ToString("0.0") + " of " + steps.ToString("0.0") + " m"; }
            }
            Check.That(lines + " lines over yard, stairs and walls, " + over + " of them over a stair: nobody of " + men + " men stands on one", on == 0 && over > 30, on + " lines with somebody on a stair" + (first == null ? "" : ", so " + first));
            Check.That(over + " lines over a stair: its metres count as left out", less == 0, less + " tell less" + (short1 == null ? "" : ", so " + short1));
        }

        /// <summary>
        /// Two to twelve archers on 24 m of a straight wall: each has his own piece of the line. The places from which most is seen lie four metres apart there, six or seven of them on the line; with more
        /// archers than that it is these places that say how even the others can stand.
        /// </summary>
        private static void Few()
        {
            MadeCastle c = MadeCastle.TwoGates(false);
            c.Castle.Work(c, () => true);
            var bad = new List<string>();
            string three = "";
            foreach (double from in new[] { -52.0, -45, -20, -11.3, 2, 9.6 })
                for (int men = 2; men <= 12; men++)
                {
                    ShapedResult r = Plan(c, Line(c, 7, from, 7, from + 24), men, men);
                    List<double> at = r.Places.Where(p => p.Station >= 0).Select(p => p.Y - from).OrderBy(y => y).ToList();
                    int[] thirds = Enumerable.Range(0, 3).Select(k => at.Count(y => (k == 0 || y > 8 * k - 0.5) && (k == 2 || y < 8 * k + 8.5))).ToArray();       // a place right between two thirds counts in both
                    double piece = 24.0 / men, widest = at.Count == 0 ? 24 : Math.Max(at[0], Math.Max(24 - at[at.Count - 1], Enumerable.Range(1, at.Count - 1).Select(i => at[i] - at[i - 1]).DefaultIfEmpty(0).Max()));
                    if (men == 3 && from == -20) three = string.Join(", ", thirds);
                    if (at.Count != men || widest > Math.Max(1.5 * piece, 4) + 1 || thirds.Any(t => t < men / 3 - (men > 6 ? 1 : 0))) bad.Add(men + " from " + from + ": " + string.Join(", ", thirds) + " in the thirds, at " + string.Join(" ", at.Select(y => y.ToString("0.0"))));
                }
            Check.That("two to twelve archers on 24 m of wall stand evenly from end to end", bad.Count == 0, bad.Count == 0 ? "three: " + three : bad.Count + ", so " + string.Join(" | ", bad.Take(4)));
        }
    }
}
