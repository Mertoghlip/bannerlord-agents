using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BannerlordAgents;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The area battle-shaped, the places of a drawn line in the open and who goes where (ontology/contracts/battle-shaped.md, sections 1, 2 and 5), on ground made up here. Written from the contract alone, before the code
        /// stood; each check begins with "contract" and the section, or with the id of its entry.
        /// </summary>
        private static void ShapedUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var bench = new ShapedBench();
                foreach (Action part in new Action[] { bench.Straight, bench.WhichWay, bench.Ranks, bench.FewMen, bench.Bends, bench.Gap, bench.Held, bench.HeldAndGap, bench.OverARoof, bench.UpARamp, bench.Nowhere, bench.Odd, bench.Riders, bench.ByChance, bench.WhoGoesWhere, bench.WhoByChance })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() + ")"); }
                }
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class ShapedBench
        {
            /// <summary>Flat ground 5 m high unless a check says otherwise: floors by their height at each spot, holes, and ground the enemy holds.</summary>
            private sealed class Ground : IShapedGround
            {
                public Func<double, double, IEnumerable<double>> Floors = (x, y) => new[] { 5.0 };
                public Func<double, double, bool> Hole = (x, y) => false, Enemy = (x, y) => false;
                public bool Stand(double x, double y, double near, out double z)
                {
                    z = 0;
                    if (Hole(x, y)) return false;
                    double[] all = Floors(x, y).Where(f => Math.Abs(f - near) <= 1.2).OrderBy(f => Math.Abs(f - near)).ToArray();
                    if (all.Length == 0) return false;
                    z = all[0];
                    return true;
                }
                public bool Free(double ax, double ay, double az, double bx, double by, double bz) => true;
                bool IShapedGround.Held(double x, double y, double z) => Enemy(x, y);
            }

            private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            private static List<double[]> Line(params double[][] p) => p.ToList();
            private static double[] P(double x, double y, double z = 5) => new[] { x, y, z };
            /// <summary>As a mouse gives it: a point every half metre between the corners.</summary>
            private static List<double[]> Drawn(params double[][] corners)
            {
                var l = new List<double[]>();
                for (int i = 0; i + 1 < corners.Length; i++)
                {
                    double[] a = corners[i], b = corners[i + 1]; int n = Math.Max(1, (int)Math.Round(Far(a[0], a[1], b[0], b[1]) / 0.5));
                    for (int k = i == 0 ? 0 : 1; k <= n; k++) l.Add(new[] { a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n, a[2] + (b[2] - a[2]) * k / n });
                }
                return l;
            }
            private static double Far(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
            private static ShapedResult Plan(List<double[]> line, int men, Ground g = null, double across = 1, double deep = 1.5, int shooters = 0, bool mounted = false) =>
                ShapedLine.Plan(new ShapedAsk { Line = line, Men = men, Shooters = shooters, Across = across, Deep = deep, Mounted = mounted }, g ?? new Ground(), null);
            private static List<ShapedPlace> Row(ShapedResult r, int row) => (r.Places ?? new List<ShapedPlace>()).Where(p => p.Row == row).OrderBy(p => p.Along).ToList();
            private static string Rows(ShapedResult r) => r?.Places == null ? "none" + (r?.Why == null ? "" : ", " + r.Why) : r.Places.Count == 0 ? "none" + (r.Why == null ? "" : ", " + r.Why) : string.Join(", ", r.Places.GroupBy(p => p.Row).OrderBy(g => g.Key).Select(g => g.Count()));
            /// <summary>The nearest two men on one floor.</summary>
            private static double Closest(IEnumerable<ShapedPlace> places)
            {
                ShapedPlace[] p = places.ToArray(); double d = double.MaxValue;
                for (int i = 0; i < p.Length; i++) for (int k = i + 1; k < p.Length; k++) if (Math.Abs(p[i].Z - p[k].Z) < 1.5) d = Math.Min(d, Far(p[i].X, p[i].Y, p[k].X, p[k].Y));
                return d;
            }

            // ---------- the front ----------

            public void Straight()
            {
                ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), 60);
                List<ShapedPlace> front = Row(r, 0);
                Check(r.Why == null && front.Count >= 60 && front.Count <= 61 && front.All(p => Math.Abs(p.Y) < 0.05 && p.X > -0.05 && p.X < 60.05 && Math.Abs(p.Z - 5) < 0.01), "contract 2, the front: sixty men on a line of 60 m: they stand on it, side by side (" + Rows(r) + ")");
                double[] steps = front.Skip(1).Select((p, i) => p.X - front[i].X).ToArray();
                Check(steps.Length > 0 && steps.All(s => s > 0.95 && s < 1.1), "contract 2, the front: one place every metre (" + (steps.Length == 0 ? "none" : N(steps.Min()) + " to " + N(steps.Max())) + ")");
                Check(Math.Abs(r.Length - 60) < 0.6 && Math.Abs(r.Stands - 60) < 1.1 && r.LeftOut < 0.6 && r.Held < 0.1, "contract 1, the numbers: 60 m drawn, all of it to stand on (" + N(r.Length) + ", " + N(r.Stands) + ", " + N(r.LeftOut) + ", " + N(r.Held) + ")");
                Check(front.Select(p => p.Along).SequenceEqual(front.Select(p => p.Along).OrderBy(a => a)) && front.All(p => Math.Abs(p.Along - p.X) < 0.6), "contract 1, a place: Along is the metres along the line");
                Check(r.Places.All(p => p.View == 0) && r.Waiting == 0 && r.OtherFloors == 0, "contract 1, a place: nobody asks for a view in the open, and nobody waits");
                r = Plan(Drawn(P(0, 0), P(60, 0)), 24, across: 2.4);
                front = Row(r, 0);
                Check(front.Count >= 24 && front.Count <= 26 && Closest(front) > 2.1, "contract 2, the front: with more room from man to man it holds fewer (" + Rows(r) + ", " + N(Closest(front)) + " m)");
            }

            public void WhichWay()
            {
                foreach (var (a, b, fx, fy) in new[] { (P(0, 0), P(40, 0), 0.0, 1.0), (P(40, 0), P(0, 0), 0.0, -1.0), (P(0, 0), P(0, 40), -1.0, 0.0), (P(0, 0), P(30, 30), -0.7071, 0.7071) })
                {
                    ShapedResult r = Plan(Drawn(a, b), 40);
                    Check(r.Places.Count >= 40 && r.Places.Where(p => p.Row == 0).All(p => Math.Abs(p.Fx - fx) < 0.05 && Math.Abs(p.Fy - fy) < 0.05), "contract 2, where they look: drawn from " + N(a[0]) + "/" + N(a[1]) + " to " + N(b[0]) + "/" + N(b[1]) + ": to the left of the way drawn (" + (r.Places.Count == 0 ? "nobody" : N(r.Places[0].Fx) + "/" + N(r.Places[0].Fy)) + ")");
                }
            }

            public void Ranks()
            {
                foreach (int men in new[] { 61, 100, 200, 400 })
                {
                    ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), men);
                    int front = Row(r, 0).Count;
                    bool rows = r.Places.GroupBy(p => p.Row).All(g => g.Count() <= front) && r.Places.Select(p => p.Row).Distinct().OrderBy(x => x).SequenceEqual(Enumerable.Range(0, r.Places.Max(p => p.Row) + 1));
                    Check(r.Places.Count >= men && rows, "contract 1, the places: " + men + " men: a place for each, in rows without a gap in their numbers, none longer than the front (" + Rows(r) + ")");
                    Check(r.Places.All(p => Math.Abs(p.Y + 1.5 * p.Row) < 0.1), "contract 2, ranks: each a metre and a half behind the one before, away from where they look (" + men + " men; " + string.Join(", ", r.Places.GroupBy(p => p.Row).OrderBy(g => g.Key).Take(4).Select(g => N(g.Average(p => p.Y)))) + ")");
                    Check(r.Places.SequenceEqual(r.Places.OrderBy(p => p.Row)), "contract 1, the places: they stand row by row in the list, as they are filled");
                }
            }

            public void FewMen()
            {
                foreach (int men in new[] { 2, 10, 25 })
                {
                    ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), men);
                    List<ShapedPlace> f = Row(r, 0);
                    double step = 60.0 / (men - 1);
                    Check(f.Count == men && r.Places.Count == men && f.Select((p, i) => Math.Abs(p.X - i * step)).All(d => d < 0.6), "contract 2, fewer men: " + men + " on a line for sixty: evenly from end to end (" + Rows(r) + "; " + string.Join(", ", f.Take(4).Select(p => N(p.X))) + " ...)");
                }
                ShapedResult one = Plan(Drawn(P(0, 0), P(60, 0)), 1);
                Check(one.Places.Count == 1 && one.Places[0].X > -0.1 && one.Places[0].X < 60.1, "contract 2, fewer men: one man alone stands somewhere on it (" + (one.Places.Count == 0 ? "nowhere" : N(one.Places[0].X)) + ")");
            }

            public void Bends()
            {
                foreach (var (what, line) in new[] { ("a corner to the left", Drawn(P(0, 0), P(40, 0), P(40, 40))), ("a corner to the right", Drawn(P(0, 0), P(40, 0), P(40, -40))), ("a zigzag", Drawn(P(0, 0), P(15, 10), P(30, 0), P(45, 10), P(60, 0))), ("a half circle", Drawn(Enumerable.Range(0, 19).Select(i => P(30 - 30 * Math.Cos(i * Math.PI / 18), 30 * Math.Sin(i * Math.PI / 18))).ToArray())) })
                    foreach (int men in new[] { 50, 160 })
                    {
                        ShapedResult r = Plan(line, men);
                        double off = Row(r, 0).Select(p => line.Min(q => Far(p.X, p.Y, q[0], q[1]))).DefaultIfEmpty(99).Max();
                        Check(r.Places.Count >= men && off < 0.4, "battle-shaped: " + what + ", " + men + " men: the front stands along the bends (" + Rows(r) + "; at most " + N(off) + " m beside the line)");
                        Check(Closest(r.Places) >= 0.9 - 0.001, "contract 2, ranks: " + what + ", " + men + " men: no two closer than 0.9 of a metre (" + N(Closest(r.Places)) + ")");
                        Check(r.Places.All(p => Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) < 0.01), "contract 1, a place: where he looks is a unit vector (" + what + ")");
                    }
                ShapedResult c = Plan(Drawn(P(0, 0), P(40, 0), P(40, 40)), 70);
                Check(Row(c, 0).Where(p => p.X < 35).All(p => p.Fy > 0.95) && Row(c, 0).Where(p => p.Y > 5).All(p => p.Fx < -0.95), "contract 2, where they look: round a corner each looks square to the line at his own place");
            }

            // ---------- where nobody can stand ----------

            public void Gap()
            {
                var g = new Ground { Hole = (x, y) => x > 20 && x < 30 };
                ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), 45, g);
                List<ShapedPlace> f = Row(r, 0);
                Check(r.Places.All(p => !(p.X > 20 && p.X < 30)) && f.Any(p => p.X < 20) && f.Any(p => p.X > 30) && r.Places.Count >= 45, "contract 2, the front: ten metres of it are a pond: nobody stands in it, and the line goes on behind (" + Rows(r) + ")");
                Check(Math.Abs(r.LeftOut - 10) < 1.5 && Math.Abs(r.Stands - 50) < 2 && r.Held < 0.1, "contract 1, the numbers: ten metres left out, fifty to stand on (" + N(r.LeftOut) + ", " + N(r.Stands) + ", " + N(r.Held) + ")");
                r = Plan(Drawn(P(0, 0), P(60, 0)), 150, new Ground { Hole = (x, y) => y < -1 && y > -2.4 && x < 30 });
                Check(r.Places.Count >= 150 && r.Places.All(p => !(p.Y < -1 && p.Y > -2.4 && p.X < 30)), "contract 2, ranks: each only where men can stand: half of the second rank's ground is a pond (" + Rows(r) + ")");
            }

            public void Held()
            {
                var g = new Ground { Enemy = (x, y) => x > 20 && x < 30 };
                ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), 45, g);
                Check(r.Places.All(p => !(p.X > 20 && p.X < 30)) && r.Places.Count >= 45 && Math.Abs(r.Held - 10) < 1.5 && r.LeftOut < 1.1, "contract 2, the front: enemies hold ten metres of it: nobody is sent there, and it is told how much (" + Rows(r) + "; held " + N(r.Held) + ", left out " + N(r.LeftOut) + ")");
            }

            public void HeldAndGap()
            {
                var g = new Ground { Enemy = (x, y) => x > 40 && x < 48, Hole = (x, y) => x > 10 && x < 15 };
                ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), 40, g);
                Check(Math.Abs(r.Held - 8) < 1.5 && Math.Abs(r.LeftOut - 5) < 1.5 && Math.Abs(r.Stands + r.Held + r.LeftOut - r.Length) < 2, "contract 1, the numbers: what there is to stand on, what is held and what is left out make up what was drawn (" + N(r.Stands) + " + " + N(r.Held) + " + " + N(r.LeftOut) + " of " + N(r.Length) + ")");
            }

            // ---------- the line's height ----------

            public void OverARoof()
            {
                // a walk 12 m high; from 20 to 30 a tower stands over it, and the cursor lies on its roof 20 m high. The walk goes on inside
                var g = new Ground { Floors = (x, y) => x > 20 && x < 30 ? new[] { 12.0, 20.0 } : new[] { 12.0 } };
                List<double[]> line = Drawn(P(0, 0, 12), P(60, 0, 12));
                foreach (double[] p in line) if (p[0] > 20 && p[0] < 30) p[2] = 20;
                ShapedResult r = Plan(line, 60, g);
                Check(r.Places.Count >= 60 && Row(r, 0).All(p => Math.Abs(p.Z - 12) < 0.1), "contract 2, its height: the cursor goes over a tower's roof, eight metres higher: the line stays on the walk, which goes on inside (" + N(Row(r, 0).Select(p => p.Z).DefaultIfEmpty(0).Max()) + ")");
                // no walk inside: then the roof it is
                g.Floors = (x, y) => x > 20 && x < 30 ? new[] { 20.0 } : new[] { 12.0 };
                r = Plan(line, 60, g);
                Check(Row(r, 0).Any(p => p.X > 21 && p.X < 29) && Row(r, 0).Where(p => p.X > 21 && p.X < 29).All(p => Math.Abs(p.Z - 20) < 0.1) && Row(r, 0).Where(p => p.X > 31).All(p => Math.Abs(p.Z - 12) < 0.1), "contract 2, its height: no ground at the height before: it takes the new one, and comes down again behind (" + Rows(r) + ")");
            }

            public void UpARamp()
            {
                // a ramp from 5 m up to 12 m between 20 and 40, and above the ground beside it nothing
                Func<double, double> h = x => x < 20 ? 5 : x > 40 ? 12 : 5 + (x - 20) * 0.35;
                var g = new Ground { Floors = (x, y) => new[] { h(x) } };
                List<double[]> line = Drawn(P(0, 0), P(60, 0));
                foreach (double[] p in line) p[2] = h(p[0]);
                ShapedResult r = Plan(line, 40, g);
                Check(Row(r, 0).All(p => Math.Abs(p.Z - h(p.X)) < 0.3) && Row(r, 0).Any(p => p.Z > 11.9) && Row(r, 0).Any(p => p.Z < 5.1), "contract 2, its height: drawn over a ramp the line goes up with it (" + Rows(r) + "; " + N(Row(r, 0).Select(p => p.Z).DefaultIfEmpty(0).Max()) + ")");
            }

            // ---------- odd ones ----------

            public void Nowhere()
            {
                ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), 40, new Ground { Hole = (x, y) => true });
                Check(r != null && !string.IsNullOrWhiteSpace(r.Why) && (r.Places == null || r.Places.Count == 0), "contract 1, why: nobody can stand anywhere: no places, and a reason (" + r?.Why + ")");
                r = Plan(Drawn(P(0, 0), P(60, 0)), 40, new Ground { Enemy = (x, y) => true });
                Check(r != null && !string.IsNullOrWhiteSpace(r.Why) && (r.Places == null || r.Places.Count == 0), "contract 1, why: the enemy holds all of it: no places, and a reason (" + r?.Why + ")");
            }

            public void Odd()
            {
                foreach (var (what, line, men) in new (string, List<double[]>, int)[] { ("no line", null, 20), ("a line without a point", new List<double[]>(), 20), ("one point", Line(P(5, 5)), 20), ("the same point three times", Line(P(5, 5), P(5, 5), P(5, 5)), 20), ("nobody", Drawn(P(0, 0), P(60, 0)), 0), ("half a metre and forty men", Line(P(0, 0), P(0.5, 0)), 40) })
                {
                    ShapedResult r;
                    try { r = Plan(line, men); } catch (Exception e) { Check(false, "contract 1: " + what + " throws nothing (" + e.GetType().Name + ")"); continue; }
                    bool numbers = r != null && (r.Places ?? new List<ShapedPlace>()).All(p => !new[] { p.X, p.Y, p.Z, p.Fx, p.Fy, p.Along }.Any(v => double.IsNaN(v) || double.IsInfinity(v)));
                    Check(numbers && (r.Why != null || r.Places.Count >= men) && (r.Why == null || r.Places == null || r.Places.Count == 0), "contract 1: " + what + ": either a place for everybody or a reason, and never a number that is none (" + Rows(r) + ")");
                }
            }

            public void Riders()
            {
                ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), 60, null, 2, 3.5, mounted: true);
                Check(r.Places.Count >= 60 && Closest(r.Places) >= 1.8 - 0.001 && r.Places.All(p => Math.Abs(p.Y + 3.5 * p.Row) < 0.2), "contract 2, riders: in the open they have the room of riders, across and behind (" + Rows(r) + ", " + N(Closest(r.Places)) + " m)");
            }

            /// <summary>Lines of every form over ground with ponds and enemies: what must hold for each.</summary>
            public void ByChance()
            {
                var rnd = new Random(41); var wrong = new List<string>(); int planned = 0;
                for (int k = 0; k < 300 && wrong.Count < 4; k++)
                {
                    var c = new List<double[]> { P(0, 0) };
                    double turn = 0;
                    for (int i = rnd.Next(1, 6); i > 0; i--) { turn += (rnd.NextDouble() - 0.5) * 2; double l = 8 + rnd.NextDouble() * 30; c.Add(P(c[c.Count - 1][0] + l * Math.Cos(turn), c[c.Count - 1][1] + l * Math.Sin(turn))); }
                    double px = rnd.NextDouble() * 60, py = rnd.NextDouble() * 30 - 15, pr = rnd.NextDouble() * 12, ex = rnd.NextDouble() * 60, ey = rnd.NextDouble() * 30 - 15, er = rnd.NextDouble() * 8;
                    var g = new Ground { Hole = (x, y) => Far(x, y, px, py) < pr, Enemy = (x, y) => Far(x, y, ex, ey) < er };
                    double across = 0.8 + rnd.NextDouble() * 1.5, deep = 1 + rnd.NextDouble() * 1.5; int men = rnd.Next(1, 300);
                    ShapedResult r = Plan(Drawn(c.ToArray()), men, g, across, deep);
                    string at = "line " + k + ", " + men + " men, " + N(across) + " x " + N(deep) + ": ";
                    if (r.Why != null) continue;
                    planned++;
                    if (r.Places.Count < men) wrong.Add(at + "only " + r.Places.Count + " places");
                    if (r.Places.Any(p => g.Hole(p.X, p.Y))) wrong.Add(at + "somebody stands in the pond");
                    if (r.Places.Any(p => p.Row == 0 && g.Enemy(p.X, p.Y))) wrong.Add(at + "somebody of the front stands where enemies are");
                    if (Closest(r.Places) < 0.9 * Math.Min(across, deep) - 0.001) wrong.Add(at + "two men " + N(Closest(r.Places)) + " m apart");
                    int front = r.Places.Count(p => p.Row == 0);
                    if (r.Places.GroupBy(p => p.Row).Any(x => x.Count() > front)) wrong.Add(at + "a row longer than the front (" + Rows(r) + ")");
                    if (r.Places.Any(p => Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) > 0.01)) wrong.Add(at + "a direction that is none");
                    if (Math.Abs(r.Stands + r.Held + r.LeftOut - r.Length) > 3) wrong.Add(at + N(r.Stands) + " + " + N(r.Held) + " + " + N(r.LeftOut) + " isn't " + N(r.Length));
                }
                Check(wrong.Count == 0 && planned > 250, "contract 2 and 9: three hundred lines by chance, over ponds and beside enemies, " + planned + " of them with places: everybody has one, on ground, nobody too close (" + (wrong.Count == 0 ? "all right" : string.Join(" | ", wrong)) + ")");
                ShapedResult a = Plan(Drawn(P(0, 0), P(20, 7), P(50, -4)), 120), b = Plan(Drawn(P(0, 0), P(20, 7), P(50, -4)), 120);
                Check(a.Places.Count == b.Places.Count && a.Places.Zip(b.Places, (p, q) => p.X == q.X && p.Y == q.Y && p.Row == q.Row).All(x => x), "contract 1: the same line gives the same places");
            }

            // ---------- who goes where ----------

            public void WhoGoesWhere()
            {
                // two stations with a view, and three places without; five men, two of them archers
                var places = new List<ShapedPlace> { S(0, 0, 0), S(10, 0, 0.6), S(20, 0, 0), S(30, 0, 0.4), S(40, 0, 0) };
                var men = Enumerable.Range(0, 5).Select(i => P(i * 2, -10)).ToList();
                int[] who = ShapedOrder.Who(places, men, new[] { true, false, false, true, false });
                Check(who != null && who.Length == 5 && who.OrderBy(x => x).SequenceEqual(new[] { 0, 1, 2, 3, 4 }), "contract 1, who: five men and five places: each has one of his own (" + (who == null ? "none" : string.Join(", ", who)) + ")");
                Check(who != null && who.Length == 5 && new[] { who[0], who[3] }.OrderBy(x => x).SequenceEqual(new[] { 1, 3 }), "contract 5, who goes where: the two who have something to shoot get the two stations (" + (who == null ? "none" : string.Join(", ", who)) + ")");
                who = ShapedOrder.Who(places.Take(3).ToList(), men, new[] { false, false, false, false, false });
                Check(who != null && who.Length == 5 && who.Count(x => x == -1) == 2 && who.Where(x => x >= 0).Distinct().Count() == 3, "contract 1, who: five men and three places: two have none (" + (who == null ? "none" : string.Join(", ", who)) + ")");
                who = ShapedOrder.Who(places, new List<double[]>(), new bool[0]);
                Check(who != null && who.Length == 0, "contract 1, who: nobody to be sent");
                who = ShapedOrder.Who(new List<ShapedPlace>(), men, new bool[5]);
                Check(who != null && who.Length == 5 && who.All(x => x == -1), "contract 1, who: no places: nobody has one");
            }
            private static ShapedPlace S(double x, double y, double view, int row = 0) => new ShapedPlace { X = x, Y = y, Z = 5, Fx = 0, Fy = 1, View = view, Row = row, Along = x };

            public void WhoByChance()
            {
                var rnd = new Random(5); var wrong = new List<string>();
                for (int k = 0; k < 200 && wrong.Count < 3; k++)
                {
                    int np = rnd.Next(0, 80), nm = rnd.Next(0, 80), stations = rnd.Next(0, np + 1);
                    var places = Enumerable.Range(0, np).Select(i => S(i % 20, -(i / 20) * 1.5, i < stations ? 0.1 + rnd.NextDouble() * 0.9 : 0, i / 20)).ToList();
                    var men = Enumerable.Range(0, nm).Select(i => P(rnd.NextDouble() * 60 - 20, rnd.NextDouble() * -40)).ToList();
                    bool[] shoots = Enumerable.Range(0, nm).Select(i => rnd.Next(3) == 0).ToArray();
                    int[] who = ShapedOrder.Who(places, men, shoots);
                    string at = nm + " men, " + np + " places, " + stations + " stations: ";
                    if (who == null || who.Length != nm) { wrong.Add(at + "not an answer for each man"); continue; }
                    int[] got = who.Where(x => x >= 0).ToArray();
                    if (got.Distinct().Count() != got.Length || got.Any(x => x >= np)) wrong.Add(at + "a place given twice, or one that isn't there");
                    if (got.Length != Math.Min(np, nm)) wrong.Add(at + got.Length + " have a place");
                    int archers = shoots.Count(x => x), at1 = who.Where((x, i) => shoots[i] && x >= 0 && x < stations).Count();
                    if (at1 < Math.Min(archers, stations)) wrong.Add(at + "of " + archers + " archers only " + at1 + " at a station");
                }
                Check(wrong.Count == 0, "contract 5, who goes where: two hundred crowds by chance: each place once, everybody a place while there are any, archers at the stations first (" + (wrong.Count == 0 ? "all right" : string.Join(" | ", wrong)) + ")");
            }
        }
    }
}
