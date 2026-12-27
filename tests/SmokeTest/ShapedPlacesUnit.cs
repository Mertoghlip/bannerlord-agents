using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BannerlordAgents.Battle;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The area battle-shaped on open ground: the places along a line I draw, without a castle (ontology/contracts/battle-shaped.md, sections 1, 2 and 10), on ground made up here. Written from the entries and the
        /// contract alone, without a look at the code; each check begins with the id of its entry, or with "contract" and the section. At the end the checks are tried themselves, on answers I spoil on purpose.
        /// </summary>
        private static void ShapedPlacesUnitTests()
        {
            CultureInfo was = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                new OpenLines((ask, ground) => ShapedLine.Plan(ask, ground, null), Check, 400).All();
                OpenLines.TryTheChecks(Check);
            }
            finally { CultureInfo.CurrentCulture = was; }
        }

        private sealed class OpenLines
        {
            /// <summary>Flat ground 5 m high unless a check says otherwise: floors by their height at each spot, spots where nobody can stand, and ground the enemy holds, by its height too.</summary>
            internal sealed class Ground : IShapedGround
            {
                public Func<double, double, double[]> Floors = (x, y) => new[] { 5.0 };
                public Func<double, double, bool> Hole = (x, y) => false;
                public Func<double, double, double, bool> Enemy = (x, y, z) => false;
                public int Asked;
                public bool Stand(double x, double y, double near, out double z)
                {
                    z = 0; Asked++;
                    if (Hole(x, y)) return false;
                    double best = double.MaxValue;
                    foreach (double f in Floors(x, y)) if (Math.Abs(f - near) <= 1.2 && Math.Abs(f - near) < best) { best = Math.Abs(f - near); z = f; }
                    return best < double.MaxValue;
                }
                /// <summary>Something solid between two spots, though men can stand on both sides of it.</summary>
                public Func<double, double, double, double, bool> Wall = (ax, ay, bx, by) => false;
                /// <summary>How high the solid thing reaches.</summary>
                public double Top = double.MaxValue;
                public bool Free(double ax, double ay, double az, double bx, double by, double bz) { Asked++; return !(Wall(ax, ay, bx, by) && (az + bz) / 2 < Top); }
                public bool Held(double x, double y, double z) { Asked++; return Enemy(x, y, z); }
                public bool Good(double x, double y, double z) => Stand(x, y, z, out double at) && !Enemy(x, y, at);
            }

            private readonly Func<ShapedAsk, IShapedGround, ShapedResult> _plan;
            private readonly Action<bool, string> _check;
            private readonly int _lines;
            private readonly HashSet<string> _failed = new HashSet<string>(), _said = new HashSet<string>();
            private readonly Dictionary<string, string> _found = new Dictionary<string, string>();
            private readonly List<string> _threw = new List<string>();
            private int _asked, _looks, _most;   // _looks: how often the last question made the build ask the ground; _most: the most for any

            public OpenLines(Func<ShapedAsk, IShapedGround, ShapedResult> plan, Action<bool, string> check, int lines) { _plan = plan; _check = check; _lines = lines; }

            public void All()
            {
                foreach (Action part in new Action[] { Straight, MouseAndAgent, Side, SideOfBends, Arcs, Rings, OddRings, RanksOfRings, Ranks, RanksEnd, Hillside, Spacing, Fewer, Bends, Ponds, Enemies, Sums, Heights, Roofs, Stairs, ShortPieces, Ends, Breach, Taken, Riders, Odd, Again, NoGround, RowOrder, LastRank, PastCentre, OnFoot, Stretches, DrawnTwice, EveryEnd, OneLook, BehindABend, StayTogether, ByChance })
                {
                    try { part(); }
                    catch (Exception e) { Say(false, "contract 1: the checks of " + part.Method.Name + " ran to their end", e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim()); }
                }
                Say(_threw.Count == 0, "contract 1: no question about a line ends in an exception or without an answer", _threw.Count == 0 ? _asked + " asked, the ground at most " + _most + " times for one of them" : _threw.Count + " of " + _asked + ", the first: " + _threw[0]);
            }

            // ---------- the tools ----------

            private void Say(bool ok, string what, string found)
            {
                _said.Add(what);
                if (!ok) { _failed.Add(what); _found[what] = found; }
                _check(ok, what + " (" + found + ")");
            }

            private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            private static double[] P(double x, double y, double z = 5) => new[] { x, y, z };
            private static double[] L(double x, double y) { double l = Math.Sqrt(x * x + y * y); return new[] { x / l, y / l }; }
            private static double Rad(double degrees) => degrees * Math.PI / 180;
            private static double Far(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
            private static List<double[]> Back(List<double[]> line) { List<double[]> l = line.Select(p => (double[])p.Clone()).ToList(); l.Reverse(); return l; }
            private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            /// <summary>The same question once more, whatever a question holds; the line is a copy.</summary>
            private static ShapedAsk Copy(ShapedAsk a)
            {
                var b = new ShapedAsk();
                foreach (FieldInfo f in typeof(ShapedAsk).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) f.SetValue(b, f.GetValue(a));
                b.Line = a.Line?.Select(p => (double[])p.Clone()).ToList();
                return b;
            }
            /// <summary>Settles the side of a whole line and notes it in the question; null when that went well. The contract names ShapedLine.Settle, but not how it is asked, so it is found by what it takes.</summary>
            private static string Settle(ShapedAsk whole, Ground g)
            {
                FieldInfo side = typeof(ShapedAsk).GetField("Side", Any);
                if (side == null) return "ShapedAsk has no Side";
                foreach (MethodInfo m in typeof(ShapedLine).GetMethods(Any).Where(x => x.Name == "Settle"))
                {
                    var with = new List<object>(); bool fits = true;
                    foreach (ParameterInfo a in m.GetParameters())
                        if (a.ParameterType == typeof(ShapedAsk)) with.Add(whole);
                        else if (a.ParameterType == typeof(IShapedGround)) with.Add(g);
                        else if (a.ParameterType == typeof(ShapedCastle)) with.Add(null);
                        else if (a.ParameterType == typeof(List<double[]>) || a.ParameterType == typeof(IList<double[]>)) with.Add(whole.Line);
                        else if (a.ParameterType == typeof(double[])) with.Add((a.Name ?? "").ToLowerInvariant().Contains("from") ? whole.From : whole.Look);
                        else if (a.HasDefaultValue) with.Add(a.DefaultValue);
                        else fits = false;
                    if (!fits) continue;
                    try { object got = m.Invoke(null, with.ToArray()); if (got != null && side.FieldType.IsInstanceOfType(got)) side.SetValue(whole, got); }
                    catch (TargetInvocationException e) { return "Settle ended in an exception: " + e.InnerException?.GetType().Name + " " + e.InnerException?.Message; }
                    return side.GetValue(whole) == null ? "Settle gave no side" : null;
                }
                return "there is no ShapedLine.Settle that takes a question, a ground and a castle, or a part of these";
            }

            /// <summary>As a mouse gives it: a point about every half metre between the corners.</summary>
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
            /// <summary>An arc from one angle to the other, in degrees, a point about every half metre.</summary>
            private static List<double[]> Arc(double r, double begin, double end, double cx = 0, double cy = 0)
            {
                int n = Math.Max(2, (int)Math.Round(Math.Abs(Rad(end - begin)) * r / 0.5));
                return Enumerable.Range(0, n + 1).Select(i => Rad(begin + (end - begin) * i / n)).Select(a => P(cx + r * Math.Cos(a), cy + r * Math.Sin(a))).ToList();
            }
            /// <summary>What lies under the cursor: the height at each point of the line, by x.</summary>
            private static List<double[]> Under(List<double[]> line, Func<double, double> height) { foreach (double[] p in line) p[2] = height(p[0]); return line; }

            private static ShapedAsk Ask(List<double[]> line, int men, double[] look, double[] me = null, double across = 1, double deep = 1.5, IList<ShapedPlace> taken = null) =>
                new ShapedAsk { Line = line, Men = men, Shooters = 0, Across = across, Deep = deep, Look = look, From = me, Taken = taken };
            private ShapedResult Plan(List<double[]> line, int men, double[] look, Ground g = null, double[] me = null, double across = 1, double deep = 1.5, IList<ShapedPlace> taken = null) => Plan(Ask(line, men, look, me, across, deep, taken), g);
            private ShapedResult Plan(ShapedAsk ask, Ground g = null)
            {
                ShapedResult r = null; string fault = null; _asked++; g = g ?? new Ground(); int before = g.Asked;
                try { r = _plan(ask, g); if (r == null) fault = "no answer"; }
                catch (Exception e) { fault = e.GetType().Name + ": " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim(); }
                _looks = g.Asked - before; _most = Math.Max(_most, _looks);
                if (fault != null) _threw.Add((ask.Line == null ? "no line" : ask.Line.Count + " points") + ", " + ask.Men + " men: " + fault);
                r = r ?? new ShapedResult { Why = fault };
                r.Places = r.Places ?? new List<ShapedPlace>();
                return r;
            }

            private static List<ShapedPlace> Front(ShapedResult r) => r.Places.Where(p => p.Row == 0 && !p.Waits).ToList();
            private static List<ShapedPlace> Stand(ShapedResult r) => r.Places.Where(p => !p.Waits).ToList();
            private static string Rows(ShapedResult r) => (r.Places.Count == 0 ? "no places" : string.Join(", ", Stand(r).GroupBy(p => p.Row).OrderBy(g => g.Key).Take(12).Select(g => g.Count()))) + (r.Places.Any(p => p.Waits) ? ", " + r.Places.Count(p => p.Waits) + " wait" : "") + ((NoRoom(r) ?? 0) > 0 ? ", " + NoRoom(r) + " without a place" : "") + (r.Why == null ? "" : ", why: " + r.Why);
            /// <summary>Where they are, roughly.</summary>
            private static string Lie(IEnumerable<ShapedPlace> places) { ShapedPlace[] p = places.ToArray(); return p.Length == 0 ? "nobody" : p.Length + " men, from " + N(p.Min(q => q.X)) + "/" + N(p.Min(q => q.Y)) + " to " + N(p.Max(q => q.X)) + "/" + N(p.Max(q => q.Y)); }
            /// <summary>The nearest two men on one floor.</summary>
            private static double Closest(IEnumerable<ShapedPlace> places, IEnumerable<ShapedPlace> others = null)
            {
                ShapedPlace[] p = places.ToArray(), q = others?.ToArray(); double d = 999;
                for (int i = 0; i < p.Length; i++)
                    if (q == null) { for (int k = i + 1; k < p.Length; k++) if (Math.Abs(p[i].Z - p[k].Z) < 1.5) d = Math.Min(d, Far(p[i].X, p[i].Y, p[k].X, p[k].Y)); }
                    else foreach (ShapedPlace o in q) if (Math.Abs(p[i].Z - o.Z) < 1.5) d = Math.Min(d, Far(p[i].X, p[i].Y, o.X, o.Y));
                return d;
            }
            /// <summary>The line at every tenth of a metre: x, y, z, the metres so far, and the way it runs there.</summary>
            private static List<double[]> Walk(List<double[]> line)
            {
                var w = new List<double[]>(); double s = 0;
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    double[] a = line[i], b = line[i + 1]; double l = Far(a[0], a[1], b[0], b[1]);
                    if (l < 1e-9) continue;
                    int n = Math.Max(1, (int)Math.Ceiling(l / 0.1 - 1e-6));
                    for (int k = 0; k < n; k++) w.Add(new[] { a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n, a[2] + (b[2] - a[2]) * k / n, s + l * k / n, (b[0] - a[0]) / l, (b[1] - a[1]) / l });
                    s += l;
                }
                if (w.Count > 0) { double[] e = line[line.Count - 1], v = w[w.Count - 1]; w.Add(new[] { e[0], e[1], e[2], s, v[4], v[5] }); }
                return w;
            }
            private static double[] Nearest(List<double[]> walk, double x, double y)
            {
                double[] best = null; double d = double.MaxValue;
                foreach (double[] q in walk) { double e = (q[0] - x) * (q[0] - x) + (q[1] - y) * (q[1] - y); if (e < d) { d = e; best = q; } }
                return best;
            }
            private static double Beside(List<double[]> walk, ShapedPlace p) { double[] q = Nearest(walk, p.X, p.Y); return Far(q[0], q[1], p.X, p.Y); }
            private static bool Inside(double x, double y, IList<double[]> ring)
            {
                bool within = false;
                for (int i = 0, k = ring.Count - 1; i < ring.Count; k = i++)
                    if (ring[i][1] > y != ring[k][1] > y && x < (ring[k][0] - ring[i][0]) * (y - ring[i][1]) / (ring[k][1] - ring[i][1]) + ring[i][0]) within = !within;
                return within;
            }
            /// <summary>How well the worst of them looks this way: 1 straight to it, 0 to the side, -1 away; -9 where there is nobody.</summary>
            private static double Worst(IEnumerable<ShapedPlace> places, Func<ShapedPlace, double[]> way) => places.Select(p => { double[] w = way(p); return p.Fx * w[0] + p.Fy * w[1]; }).DefaultIfEmpty(-9).Min();
            private static double Worst(IEnumerable<ShapedPlace> places, double x, double y) => Worst(places, p => new[] { x, y });
            private static double[] ToMiddle(ShapedPlace p, double cx = 0, double cy = 0) => L(cx - p.X, cy - p.Y);
            private static double[] FromMiddle(ShapedPlace p, double cx = 0, double cy = 0) => L(p.X - cx, p.Y - cy);
            /// <summary>What a stand-in of mine says of men without any ground, where the class itself has no such number.</summary>
            private static readonly ConditionalWeakTable<ShapedResult, object> Without = new ConditionalWeakTable<ShapedResult, object>();
            /// <summary>Men for whom there is no ground at all; null: the answer has no such number. Read by its name, so that a build without it fails here and not in the compiler.</summary>
            private static int? NoRoom(ShapedResult r)
            {
                if (Without.TryGetValue(r, out object mine)) return (int)mine;
                const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                return (typeof(ShapedResult).GetField("NoRoom", any)?.GetValue(r) ?? typeof(ShapedResult).GetProperty("NoRoom", any)?.GetValue(r)) as int?;
            }
            private static string Nr(ShapedResult r) => "NoRoom " + (NoRoom(r)?.ToString() ?? "isn't there");
            /// <summary>What of the numbers of an answer doesn't add up; null when all do.</summary>
            private static string Wrong(ShapedResult r, int men, double room)
            {
                if (new[] { r.Length, r.Stands, r.LeftOut, r.Held }.Any(v => double.IsNaN(v) || v < -1e-6)) return "a length below nothing";
                if (Math.Abs(r.Stands + r.LeftOut + r.Held - r.Length) > room) return N(r.Stands) + " + " + N(r.LeftOut) + " + " + N(r.Held) + " isn't " + N(r.Length);
                int stand = Stand(r).Count, wait = r.Places.Count - stand;
                if (r.Why == null && r.Waiting != Math.Max(0, men - stand - (NoRoom(r) ?? 0))) return men + " men, " + stand + " places in the line, and " + r.Waiting + " are said to wait";
                if (r.Waiting > wait) return r.Waiting + " wait, " + wait + " have a place to";
                return null;
            }
            /// <summary>The first spot of the line with good ground for more than Across to both sides and nobody of the front near; null: no gap.</summary>
            private static string Bare(ShapedResult r, List<double[]> line, Ground g, double across)
            {
                List<double[]> w = Walk(line); List<ShapedPlace> front = Front(r); bool[] good = w.Select(q => g.Good(q[0], q[1], q[2])).ToArray();
                for (int i = 0; i < w.Count; i++)
                {
                    if (w[i][3] < across + 0.2 || w[i][3] > w[w.Count - 1][3] - across - 0.2 || !good[i]) continue;
                    bool all = true;
                    for (int k = i; k >= 0 && w[i][3] - w[k][3] <= across + 0.2; k--) all &= good[k];
                    for (int k = i; k < w.Count && w[k][3] - w[i][3] <= across + 0.2; k++) all &= good[k];
                    if (all && !front.Any(p => Far(p.X, p.Y, w[i][0], w[i][1]) <= across + 0.15)) return "nobody near " + N(w[i][0]) + "/" + N(w[i][1]) + ", " + N(w[i][3]) + " m along";
                }
                return null;
            }
            private static bool Same(ShapedResult a, ShapedResult b) => a.Why == b.Why && a.Places.Count == b.Places.Count && a.Length == b.Length && a.Stands == b.Stands && a.LeftOut == b.LeftOut && a.Held == b.Held && a.Waiting == b.Waiting
                && a.Places.Zip(b.Places, (p, q) => p.X == q.X && p.Y == q.Y && p.Z == q.Z && p.Fx == q.Fx && p.Fy == q.Fy && p.Row == q.Row && p.Waits == q.Waits && p.Along == q.Along).All(x => x);

            // ---------- the front of a straight line ----------

            private void Straight()
            {
                foreach (var (what, a, b, look) in new[] { ("to the right", P(0, 0), P(60, 0), L(0, 1)), ("to the left", P(60, 0), P(0, 0), L(0, 1)), ("away from me", P(0, 0), P(0, 60), L(1, 0)), ("slanting", P(-10, 5), P(26, 53), L(-0.8, 0.6)) })
                {
                    string at = "a straight line of 60 m drawn " + what + ": ";
                    List<double[]> line = Drawn(a, b); double tx = (b[0] - a[0]) / 60, ty = (b[1] - a[1]) / 60;
                    ShapedResult r = Plan(line, 61, look);
                    List<ShapedPlace> front = Front(r); double[] s = front.Select(p => (p.X - a[0]) * tx + (p.Y - a[1]) * ty).OrderBy(v => v).ToArray();
                    double off = front.Select(p => Math.Abs((p.X - a[0]) * -ty + (p.Y - a[1]) * tx)).DefaultIfEmpty(99).Max();
                    Say(r.Why == null && front.Count >= 60 && front.Count <= 61, "contract 2, the front: " + at + "a place every metre makes 60 or 61", Rows(r));
                    Say(off < 0.05, "battle-shaped.drawn: " + at + "the front stands on it", N(off) + " m beside it at most");
                    Say(s.Length > 1 && s[0] < 0.6 && s[0] > -0.1 && s[s.Length - 1] > 59 && s[s.Length - 1] < 60.1, "battle-shaped.drawn: " + at + "the front reaches from one end to the other", s.Length == 0 ? "nobody" : N(s[0]) + " to " + N(s[s.Length - 1]));
                    double[] steps = s.Skip(1).Select((v, i) => v - s[i]).ToArray();
                    Say(steps.Length > 0 && steps.All(v => v > 0.95 && v < 1.1), "contract 2, the front: " + at + "a metre from man to man", steps.Length == 0 ? "none" : N(steps.Min()) + " to " + N(steps.Max()));
                    Say(Worst(r.Places, look[0], look[1]) > 0.995, "battle-shaped.look-mean: " + at + "everybody stands square to it, on the side I look to", N(Worst(r.Places, look[0], look[1])));
                    Say(Math.Abs(r.Length - 60) < 0.3 && Math.Abs(r.Stands - 60) < 1.1 && r.LeftOut < 0.6 && r.Held < 0.01, "contract 1, the numbers: " + at + "60 m, all of it to stand on", N(r.Length) + " long, " + N(r.Stands) + " to stand on, " + N(r.LeftOut) + " left out, " + N(r.Held) + " held");
                    Say(r.Places.Count > 0 && r.Places.All(p => Math.Abs(p.Z - 5) < 0.01), "contract 1, a place: " + at + "each has the height of the ground", N(r.Places.Select(p => p.Z).DefaultIfEmpty(0).Min()) + " to " + N(r.Places.Select(p => p.Z).DefaultIfEmpty(0).Max()));
                    Say(r.Places.Count > 0 && r.Places.All(p => p.Station == -1), "contract 1, a place: " + at + "in the open nobody stands at a shooting station", string.Join(", ", r.Places.Select(p => p.Station).Distinct().Take(5)));
                    Say(r.Places.Count > 0 && r.Places.All(p => p.View == 0), "contract 1, a place: " + at + "nobody asks for a view here, so it is 0", N(r.Places.Select(p => p.View).DefaultIfEmpty(0).Max()));
                    Say(r.Places.Count > 0 && r.Waiting == 0 && r.OtherFloors == 0 && r.Places.All(p => !p.Waits), "contract 1, the numbers: " + at + "nobody waits, and nobody is on another floor", r.Waiting + ", " + r.OtherFloors);
                    ShapedPlace[] by = front.OrderBy(p => p.Along).ToArray();
                    double worst = by.Skip(1).Select((p, i) => Math.Abs(p.Along - by[i].Along - Far(p.X, p.Y, by[i].X, by[i].Y))).DefaultIfEmpty(99).Max();
                    Say(worst < 0.45 && by[0].Along > -0.6 && by[by.Length - 1].Along < 60.6, "contract 1, a place: " + at + "Along is the metres along the line", "at most " + N(worst) + " m wrong from man to man");
                    double right = by.Skip(1).Select((p, i) => (p.X - by[i].X) * p.Fy - (p.Y - by[i].Y) * p.Fx).DefaultIfEmpty(-9).Min();
                    Say(right > 0, "contract 5, row 0: " + at + "Along grows from left to right as the men see it", "the next man stands " + N(right) + " m to the right, at the least");
                }
            }

            private void MouseAndAgent()
            {
                double[] look = L(0, 1);
                ShapedResult thick = Plan(Drawn(P(0, 0), P(60, 0)), 100, look);
                foreach (var (what, line) in new[]
                {
                    ("two points, as an agent gives it", new List<double[]> { P(0, 0), P(60, 0) }), ("twelve places in uneven steps", new[] { 0, 1, 3, 4, 11, 12, 20, 33, 34, 49, 50, 60 }.Select(x => P(x, 0)).ToList()),
                    ("a mouse that rests: each point three times", Drawn(P(0, 0), P(60, 0)).SelectMany(p => new[] { p, (double[])p.Clone(), (double[])p.Clone() }).ToList()), ("a slow mouse: a point every two centimetres", Enumerable.Range(0, 3001).Select(i => P(i * 0.02, 0)).ToList())
                })
                {
                    ShapedResult r = Plan(line, 100, look);
                    double off = thick.Places.Count == r.Places.Count ? thick.Places.Select(p => r.Places.Min(q => Far(p.X, p.Y, q.X, q.Y))).DefaultIfEmpty(99).Max() : 99;
                    Say(off < 0.1, "battle-shaped.drawn: the same line gives the same places, however many points it comes in: " + what, Rows(r) + " against " + Rows(thick) + (off < 99 ? ", at most " + N(off) + " m apart" : ""));
                }
                var rnd = new Random(7);
                List<double[]> shaky = Drawn(P(0, 0), P(60, 0)); foreach (double[] p in shaky) p[1] += (rnd.NextDouble() - 0.5) * 0.1;
                ShapedResult s = Plan(shaky, 61, look);
                Say(Front(s).Count >= 59 && Front(s).Count <= 62 && Worst(s.Places, 0, 1) > 0.9, "battle-shaped.look-mean: a hand that shakes by five centimetres: the line holds as many, and nobody looks askew", Rows(s) + "; the worst " + N(Worst(s.Places, 0, 1)));
            }

            // ---------- which way they look ----------

            private void Side()
            {
                foreach (double off in new[] { 10.0, 45, 80, 89 })
                    foreach (int side in new[] { 1, -1 })
                    {
                        // off: how far I look away from the square of the line, along it
                        var wrong = new List<string>();
                        foreach (List<double[]> line in new[] { Drawn(P(0, 0), P(40, 0)), Drawn(P(40, 0), P(0, 0)) })
                            foreach (int to in new[] { 1, -1 })
                            {
                                double w = Worst(Plan(line, 60, new[] { to * Math.Sin(Rad(off)), side * Math.Cos(Rad(off)) }).Places, 0, side);
                                if (w < 0.995) wrong.Add("drawn from " + N(line[0][0]) + ", looking to " + (to > 0 ? "its right" : "its left") + ": " + N(w));
                            }
                        Say(wrong.Count == 0, "battle-shaped.faces: I look " + N(off) + " degrees away from the square, " + (side > 0 ? "over the line" : "back over it") + ": everybody stands square to it on the side I look to, whichever way I drew it", wrong.Count == 0 ? "four lines" : string.Join("; ", wrong));
                    }
                foreach (double[] me in new[] { P(20, 15), P(20, -15), P(-15, 0.5), P(-15, -0.5) })
                    foreach (int side in new[] { 1, -1 })
                    {
                        ShapedResult r = Plan(Drawn(P(0, 0), P(40, 0)), 60, L(1, side * 0.09), null, me);
                        Say(Worst(r.Places, 0, side) > 0.995, "battle-shaped.look-mean: I stand at " + N(me[0]) + "/" + N(me[1]) + " and look nearly along the line, five degrees to " + (side > 0 ? "its left" : "its right") + ": my look decides, not my place", N(Worst(r.Places, 0, side)));
                    }
                foreach (var (what, a, b, look) in new[] { ("to the right", P(0, 0), P(40, 0), L(1, 0)), ("to the left", P(40, 0), P(0, 0), L(-1, 0)), ("away from me", P(0, 0), P(0, 40), L(0, 1)), ("slanting", P(0, 0), P(24, 32), L(0.6, 0.8)) })
                {
                    var wrong = new List<string>();
                    foreach (bool back in new[] { false, true })
                        foreach (double[] me in new[] { null, P(a[0] - 10 * look[0], a[1] - 10 * look[1]), P(a[0] + 9 * look[1], a[1] - 9 * look[0]), P(a[0] - 9 * look[1], a[1] + 9 * look[0]) })
                        {
                            double w = Worst(Plan(back ? Drawn(b, a) : Drawn(a, b), 60, look, null, me).Places, look[1], -look[0]);
                            if (w < 0.995) wrong.Add((back ? "drawn towards me" : "drawn away from me") + ", " + (me == null ? "my place unknown" : "I stand at " + N(me[0]) + "/" + N(me[1])) + ": " + N(w));
                        }
                    Say(wrong.Count == 0, "battle-shaped.either-way: the line runs " + what + ", straight along my look: everybody looks to the right of it, from whichever end I drew it and wherever I stand", wrong.Count == 0 ? "eight lines" : string.Join("; ", wrong));
                }
                foreach (double size in new[] { 0.05, 7 })
                {
                    ShapedResult r = Plan(Drawn(P(0, 0), P(40, 0)), 60, new[] { 0, -size }, null, P(20, -10));
                    Say(Worst(r.Places, 0, -1) > 0.995 && r.Places.All(p => Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) < 0.001), "battle-shaped.look-mean: the mean of my looks is " + N(size) + " long: only its direction counts", N(Worst(r.Places, 0, -1)));
                }
                ShapedAsk inner = Ask(Drawn(P(0, 0), P(40, 0)), 60, L(0, 1)), outer = Copy(inner); inner.Edge = "inner"; outer.Edge = "outer";
                Say(Worst(Plan(inner).Places, 0, 1) > 0.995 && Worst(Plan(outer).Places, 0, 1) > 0.995, "contract 7, which way they look: an edge is said for walls; in the open the look decides", N(Worst(Plan(inner).Places, 0, 1)) + ", " + N(Worst(Plan(outer).Places, 0, 1)));
            }

            private void SideOfBends()
            {
                List<double[]> even = Drawn(P(0, 0), P(40, 0), P(40, 40)), uneven = Drawn(P(0, 0), P(60, 0), P(60, 20)), teeth = Drawn(P(0, 0), P(15, 10), P(30, 0), P(45, 10), P(60, 0));
                foreach (var (what, line, look, side) in new[]
                {
                    // side: 1 to the left of the way the corners are named in, -1 to the right
                    ("a corner, I look over its first leg to the left", even, L(0, 1), 1), ("a corner, I look back over its first leg", even, L(0, -1), -1), ("a corner, I look into it", even, L(-1, 1), 1), ("a corner, I look out of it", even, L(1, -1), -1), ("a corner, I look out over its second leg", even, L(1, 0), -1),
                    ("60 m and 20 m, my look leans a little more to the left of both together", uneven, L(1, 0.5), 1), ("60 m and 20 m, my look leans a little more to the right of both together", uneven, L(1, 0.2), -1),
                    ("a zigzag, I look over it", teeth, L(0, 1), 1), ("a zigzag, I look over it slantwise, past the square of every other piece", teeth, L(0.9, 0.436), 1), ("a zigzag, I look back over it", teeth, L(0.3, -1), -1)
                })
                {
                    List<double[]> w = Walk(line);
                    double[][] corners = line.Where((q, i) => i > 0 && i + 1 < line.Count && Math.Abs((q[0] - line[i - 1][0]) * (line[i + 1][1] - q[1]) - (q[1] - line[i - 1][1]) * (line[i + 1][0] - q[0])) > 0.01).ToArray();
                    foreach (bool back in new[] { false, true })
                    {
                        ShapedResult r = Plan(back ? Back(line) : line, 50, look);
                        ShapedPlace[] away = Front(r).Where(p => corners.All(c => Far(c[0], c[1], p.X, p.Y) > 2.5)).ToArray();
                        double worst = Worst(away, p => { double[] q = Nearest(w, p.X, p.Y); return new[] { side * -q[5], side * q[4] }; });
                        Say(away.Length > 20 && worst > 0.98, "battle-shaped.look-mean: " + what + (back ? ", drawn the other way round" : "") + ": all pieces weighed by their length give the side, and each man stands square to his own", away.Length + " men away from the corners, the worst " + N(worst));
                    }
                }
                // the side is one for the whole line, also when a pond parts it into two pieces
                var pond = new Ground { Hole = (x, y) => Far(x, y, 60, 0) < 6 };
                ShapedResult t = Plan(uneven, 40, L(1, 0.5), pond);
                double f = Worst(Front(t).Where(p => p.X < 53), 0, 1), l = Worst(Front(t).Where(p => p.Y > 7), -1, 0);
                Say(f > 0.98 && l > 0.98, "contract 2, where they look: a pond parts the line into 54 m and 14 m; by itself the short piece would lean the other way: the side is one for the whole of it", N(f) + " and " + N(l));
            }

            private void Arcs()
            {
                const double R = 12;
                foreach (double turn in new[] { 90.0, 180, 270, 292 })
                    foreach (bool inward in new[] { true, false })
                        foreach (var (place, me) in new (string, double[])[] { ("inside", P(0, 0)), ("behind it", P(25, 0)), ("before its open side", P(-25, 0)), ("somewhere nobody knows", null) })
                        {
                            // the arc's middle lies at 12/0, its open side to the left
                            var wrong = new List<string>();
                            foreach (List<double[]> line in new[] { Arc(R, -turn / 2, turn / 2), Arc(R, turn / 2, -turn / 2) })
                                foreach (double askew in new[] { 0.0, 60, -60 })
                                {
                                    double a = Rad(askew + (inward ? 180 : 0));
                                    double w = Worst(Stand(Plan(line, 30, new[] { Math.Cos(a), Math.Sin(a) }, null, me)), p => inward ? ToMiddle(p) : FromMiddle(p));
                                    if (w < 0.97) wrong.Add("my look " + N(askew) + " degrees askew, drawn " + (line[0][1] < 0 ? "left round" : "right round") + ": " + N(w));
                                }
                            Say(wrong.Count == 0, (inward ? "battle-shaped.ring" : "battle-shaped.look-mean") + ": an arc of " + N(turn) + " degrees, I look " + (inward ? "into it" : "out over its back") + " and stand " + place + ": everybody looks " + (inward ? "to its middle" : "away from its middle"), wrong.Count == 0 ? "six arcs" : string.Join("; ", wrong));
                        }
            }

            private void Rings()
            {
                const double R = 12;
                foreach (double turn in new[] { 303.0, 330, 350, 359, 360 })
                    foreach (var (place, me, inward) in new (string, double[], bool)[] { ("in its middle", P(0, 0), false), ("inside, a metre from the line", P(11, 0), false), ("outside, a metre from the line", P(13, 0), true), ("far outside", P(40, 30), true), ("somewhere nobody knows", null, false) })
                    {
                        var wrong = new List<string>();
                        foreach (List<double[]> line in new[] { Arc(R, -turn / 2, turn / 2), Arc(R, turn / 2, -turn / 2) })
                            foreach (double[] look in new[] { L(1, 0), L(-1, 0), L(0.2, 1) })
                            {
                                double w = Worst(Stand(Plan(line, 70, look, null, me)), p => inward ? ToMiddle(p) : FromMiddle(p));
                                if (w < 0.97) wrong.Add("looking to " + N(look[0]) + "/" + N(look[1]) + ", drawn " + (line[0][1] < line[line.Count - 1][1] ? "left round" : "right round") + ": " + N(w));
                            }
                        Say(wrong.Count == 0, "battle-shaped.closed-ring: a ring of " + N(turn) + " degrees, I stand " + place + ": they look " + (inward ? "in" : "out") + ", wherever I look", wrong.Count == 0 ? "six rings" : string.Join("; ", wrong));
                    }
            }

            private void OddRings()
            {
                double[][] square = { P(0, 0), P(20, 0), P(20, 20), P(0, 20), P(0, 1) }, bay = { P(0, 0), P(40, 0), P(40, 30), P(28, 30), P(28, 10), P(12, 10), P(12, 30), P(0, 30), P(0, 1) }, lane = { P(0, 0), P(40, 0), P(40, 6), P(0, 6) };
                foreach (var (what, ring, me, inward) in new (string, double[][], double[], bool)[]
                {
                    ("a square, I stand in it", square, P(5, 16), false), ("a square, I stand beside it", square, P(-4, 10), true), ("a square, my place isn't known", square, null, false),
                    ("a ring with a bay, I stand in one of its arms", bay, P(5, 25), false), ("a ring with a bay, I stand in the bay, which is outside", bay, P(20, 22), true), ("a ring with a bay, I stand outside", bay, P(20, -8), true),
                    ("a lane of 40 m, 6 m wide, I stand in it", lane, P(20, 3), false), ("a lane of 40 m, 6 m wide, I stand beside it", lane, P(20, 20), true)
                })
                    foreach (bool back in new[] { false, true })
                    {
                        List<double[]> line = Drawn(ring); if (back) line = Back(line);
                        ShapedResult r = Plan(line, 40, L(0.3, 1), null, me);
                        ShapedPlace[] away = Front(r).Where(p => ring.All(c => Far(c[0], c[1], p.X, p.Y) > 2.5)).ToArray();
                        int wrong = away.Count(p => Inside(p.X + 0.6 * p.Fx, p.Y + 0.6 * p.Fy, ring) != inward);
                        Say(away.Length > 15 && wrong == 0, "battle-shaped.closed-ring: " + what + (back ? ", drawn the other way round" : "") + ": they look " + (inward ? "in" : "out"), wrong + " of " + away.Length + " look the other way");
                    }
            }

            private void RanksOfRings()
            {
                foreach (var (what, line, men, look, me, inward) in new (string, List<double[]>, int, double[], double[], bool)[]
                {
                    ("half a ring, looking in", Arc(12, -90, 90), 150, L(-1, 0), P(25, 0), true), ("half a ring, looking out", Arc(12, -90, 90), 90, L(1, 0), P(0, 0), false), ("a ring I stand in", Arc(12, -175, 175), 150, L(1, 0), P(0, 0), false), ("a ring I stand outside of", Arc(12, -175, 175), 150, L(1, 0), P(30, 0), true)
                })
                {
                    ShapedResult r = Plan(line, men, look, null, me); List<ShapedPlace> behind = Stand(r).Where(p => p.Row > 0).ToList();
                    double off = Stand(r).Select(p => Math.Abs(Far(p.X, p.Y, 0, 0) - (12 + (inward ? 1 : -1) * 1.5 * p.Row))).DefaultIfEmpty(99).Max();
                    Say(off < 0.2, "battle-shaped.ring: " + what + ": further ranks stand behind, " + (inward ? "on the outside" : "on the inside") + ", a metre and a half each", Rows(r) + "; at most " + N(off) + " m wrong");
                    Say(r.Places.Count >= men && r.Waiting == 0, "battle-shaped.too-many: " + what + ": " + men + " men find room in ranks on open ground", Rows(r));
                    Say(Closest(r.Places) >= 0.9 - 0.001, "contract 2, ranks: " + what + ": no two men closer than 0.9 of a metre", N(Closest(r.Places)) + " m");
                    Say(Worst(behind, p => inward ? ToMiddle(p) : FromMiddle(p)) > 0.97, "contract 2, where they look: " + what + ": the men behind look the same way as those before them", N(Worst(behind, p => inward ? ToMiddle(p) : FromMiddle(p))));
                }
            }

            // ---------- the ranks ----------

            private void Ranks()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0)); int full = Front(Plan(line, 1000, L(0, 1))).Count;
                Say(full >= 60 && full <= 61, "contract 2, the front: a thousand men behind it don't change how many the front holds", full + " places");
                if (full == 0) return;
                foreach (int men in new[] { full - 1, full, full + 1, 2 * full, 2 * full + 1, 200, 400, 1000 })
                {
                    ShapedResult r = Plan(line, men, L(0, 1)); string at = men + " men on a front of " + full + ": ";
                    int rows = r.Places.Select(p => p.Row).DefaultIfEmpty(-1).Max() + 1;
                    Say(r.Places.Count >= men && r.Why == null, "contract 1, the places: " + at + "a place for every man", Rows(r));
                    // a rank behind may stand between the files of the one before, and then holds one man fewer
                    Say(rows >= (men + full - 1) / full && rows <= 1 + (Math.Max(0, men - full) + full - 2) / (full - 1), "contract 7, places: " + at + "as many ranks deep as its men make", rows + " ranks");
                    Say(r.Places.GroupBy(p => p.Row).All(g => g.Count() <= Front(r).Count) && r.Places.Select(p => p.Row).Distinct().Count() == rows, "contract 1, the places: " + at + "no row longer than the front, and none missing between", Rows(r));
                    Say(r.Places.Count > 0 && r.Places.All(p => Math.Abs(p.Y + 1.5 * p.Row) < 0.1), "contract 2, ranks: " + at + "each a metre and a half behind the one before", string.Join(", ", r.Places.GroupBy(p => p.Row).OrderBy(g => g.Key).Take(5).Select(g => N(g.Average(p => p.Y)))));
                    Say(r.Places.Zip(r.Places.Skip(1), (p, q) => q.Row - p.Row).All(d => d >= 0) && r.Places.Count > 0, "contract 1, the places: " + at + "in the list they stand row by row", "rows " + string.Join(", ", r.Places.Select(p => p.Row).Distinct().Take(8)));
                    Say(r.Waiting == 0 && r.Places.All(p => !p.Waits), "battle-shaped.too-many: " + at + "on open ground nobody waits, they stand in ranks", r.Waiting + " wait");
                }
                ShapedResult other = Plan(line, 200, L(0, -1));
                Say(other.Places.Count >= 200 && other.Places.All(p => Math.Abs(p.Y - 1.5 * p.Row) < 0.1), "contract 2, ranks: I look the other way over the same line: now they stand on its other side", string.Join(", ", other.Places.GroupBy(p => p.Row).OrderBy(g => g.Key).Select(g => N(g.Average(p => p.Y)))));
            }

            private void RanksEnd()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0));
                // behind the front only a strip ten metres wide to stand on: a sixth of the front. The ground before it is free
                var strip = new Ground { Hole = (x, y) => y < -0.7 && (x < 9.75 || x > 20.25) };
                ShapedResult r = Plan(line, 100, L(0, 1), strip);
                int[] rows = Enumerable.Range(0, 6).Select(k => Stand(r).Count(p => p.Row == k)).ToArray();
                Say(rows[1] >= 9 && rows[1] <= 11 && rows[2] >= 9 && rows[2] <= 11, "contract 2, ranks: only a sixth of the front finds room behind it: the second and the third rank stand there all the same", Rows(r));
                // "the ranks end where fewer than a third find room": whether that rank still stands is left open; none stands behind it
                Say(rows[0] >= 60 && rows[4] == 0 && rows[5] == 0, "contract 2, ranks: only a sixth of the front finds room behind it: no rank stands behind the fourth", Rows(r));
                Say(r.Waiting == 100 - Stand(r).Count && r.Places.Count(p => p.Waits) >= r.Waiting && r.Waiting > 0, "contract 2, ranks: only a sixth of the front finds room behind it: the others wait, and each has a place to", r.Waiting + " wait, " + r.Places.Count(p => p.Waits) + " places to wait at");
                Say(r.Places.Count > 0 && r.Places.All(p => strip.Good(p.X, p.Y, p.Z)), "contract 10.1: those who wait stand on ground too", r.Places.Count(p => !strip.Good(p.X, p.Y, p.Z)) + " on none");
                Say(r.Places.Any(p => p.Waits) && r.Places.All(p => p.Y < 0.1) && Closest(r.Places) >= 0.9 - 0.001, "contract 2, archers on a wall: where there is no ground inside they wait in ranks behind: none before the front, and with room enough no two on one spot", r.Places.Count(p => p.Y >= 0.1) + " before it, the nearest two " + N(Closest(r.Places)) + " m");
                // whoever finds no room in the ranks waits farther back, wherever there is ground, and never two on one spot
                foreach (var (what, men, hole) in new (string, int, Func<double, double, bool>)[]
                {
                    ("a strip of 17 m behind the front, and 400 men", 400, (x, y) => y < -0.7 && (x < 9.75 || x > 26.75)), ("a strip of 10 m behind the front that ends 25 m back", 100, (x, y) => y < -0.7 && (x < 9.75 || x > 20.25 || y < -25))
                })
                {
                    var g = new Ground { Hole = hole }; r = Plan(line, men, L(0, 1), g); List<ShapedPlace> waits = r.Places.Where(p => p.Waits).ToList();
                    Say(waits.Count > 1 && waits.Count >= r.Waiting && r.Waiting == men - Stand(r).Count && waits.All(p => g.Good(p.X, p.Y, p.Z) && p.Y < -1.4), "contract 2, no room: " + what + ": they wait on ground at least as far back as a second rank, each with a place", Rows(r) + "; " + r.Waiting + " are said to wait, " + waits.Count(p => !g.Good(p.X, p.Y, p.Z)) + " on no ground, " + waits.Count(p => p.Y >= -1.4) + " nearer to the front");
                    Say(waits.Count > 1 && Closest(r.Places) >= 0.9 - 0.001, "contract 2, whoever waits: " + what + ": there is ground farther back, so no two are closer than 0.9 of a metre", N(Closest(r.Places)) + " m");
                }
                // a river nobody can cross right behind the front, without an end: ground that can't be reached on foot is none, and before the front nobody waits
                foreach (double broad in new[] { 6.0, 20 })
                {
                    var g = new Ground { Hole = (x, y) => y < -0.7 && y > -0.7 - broad }; r = Plan(line, 100, L(0, 1), g); string at = "a river of " + N(broad) + " m behind the front that never ends, and 100 men: ", spots = "those who wait: " + Lie(r.Places.Where(p => p.Waits)) + "; " + Rows(r);
                    Say(Front(r).Count >= 60 && r.Places.All(p => p.Y < 0.1), "contract 2, no room: " + at + "nobody waits before the front, on the enemy's side", spots);
                    Say(Front(r).Count >= 60 && !r.Places.Any(p => p.Y < -0.7), "contract 10.1: " + at + "nobody is sent to the other bank, which can't be reached on foot", spots);
                    Say(Front(r).Count >= 60 && r.Places.Count == Front(r).Count && NoRoom(r) == 100 - r.Places.Count, "battle-shaped.no-room: " + at + "there is no ground farther back, so whoever has no place at the front is counted", Nr(r) + ", " + r.Waiting + " are said to wait; " + spots);
                }
                var round = new Ground { Hole = (x, y) => y < -0.7 && y > -6.7 && x > -6 && x < 66 };
                r = Plan(line, 100, L(0, 1), round); int asked = _looks; List<ShapedPlace> rest = r.Places.Where(p => p.Waits).ToList();
                Say(Front(r).Count >= 60 && rest.All(p => p.Y < -1.4 && round.Good(p.X, p.Y, p.Z)), "contract 2, no room: a river of 6 m behind the front with a way round both its ends: whoever waits has ground, at least as far back as a second rank", "those who wait: " + Lie(rest) + "; " + Rows(r));
                Say(r.Places.Count >= 100, "battle-shaped.no-room: a river of 6 m behind the front with a way round both its ends: there is ground farther back that can be reached on foot, so each of 100 men has a place", "those who wait: " + Lie(rest) + "; " + Rows(r) + "; the ground was asked " + asked + " times");
                foreach (var (wide, more) in new[] { (17.0, false), (24.0, true) })
                {
                    var g = new Ground { Hole = (x, y) => y < -0.7 && (x < 9.75 || x > 9.75 + wide) };
                    r = Plan(line, 250, L(0, 1), g);
                    int fifth = Stand(r).Count(p => p.Row == 4), front = Front(r).Count;
                    Say(front >= 60 && (more ? fifth * 3 >= front && r.Waiting == 0 : fifth == 0 && r.Waiting > 0), "contract 2, ranks: 250 men, room behind for " + N(wide) + " m of 60, " + (more ? "more than a third: the ranks go on until everybody stands" : "less than a third: none stands behind the fourth, and the others wait"), Rows(r) + "; " + r.Waiting + " wait");
                }
                // the last few men, and nobody can stand behind the middle of the line; beside it there is room for all of them
                foreach (int men in new[] { 70, 80, 95 })
                {
                    var middle = new Ground { Hole = (x, y) => y < -0.7 && x > 18 && x < 42 };
                    r = Plan(line, men, L(0, 1), middle); int second = Stand(r).Count(p => p.Row == 1), front = Front(r).Count;
                    Say(front >= 60 && second == men - front && r.Waiting == 0, "contract 2, ranks: " + men + " men, and a pond behind the middle of the line: whoever finds no place at the front stands in the second rank beside the pond, which has room for 36", Rows(r) + "; " + r.Waiting + " wait");
                }
                // a small ring I stand in: the ranks grow shorter towards the middle
                // (at a metre from man to man its ranks have room for about 190)
                r = Plan(Arc(9, -175, 175), 250, L(1, 0), null, P(0, 0));
                int[] each = Stand(r).GroupBy(p => p.Row).OrderBy(g => g.Key).Select(g => g.Count()).ToArray();
                Say(each.Length >= 4 && each.Skip(3).Take(Math.Max(0, each.Length - 4)).All(c => c * 3 >= each[0]), "contract 2, ranks: a ring of 9 m I stand in: from the fourth rank on nobody stands behind a rank that holds less than a third of the front's number", Rows(r));
                int without = NoRoom(r) ?? 0;
                Say(each.Sum() < 250 && without > 0 && r.Waiting + without == 250 - each.Sum() && r.Places.Count == 250 - without, "battle-shaped.behind-a-bend: a closed ring of 9 m I stand in, and 250 men: it has no ground farther back, so whoever finds no room in it gets no place and is counted", Rows(r) + "; " + r.Waiting + " are said to wait");
                Say(each.Length > 0 && r.Places.All(p => Far(p.X, p.Y, 0, 0) < 9.1), "contract 2, no room: a closed ring of 9 m I stand in, and 250 men: nobody waits outside of it, before the front", r.Places.Count(p => Far(p.X, p.Y, 0, 0) >= 9.1) + " do; " + Rows(r));
                Say(Closest(Stand(r)) >= 0.9 - 0.001, "contract 2, ranks: a ring of 9 m I stand in: no two in its ranks closer than 0.9 of a metre", N(Closest(Stand(r))));
                var half = new Ground { Hole = (x, y) => y < -1 && y > -2.4 && x < 30 };
                r = Plan(line, 150, L(0, 1), half);
                Say(r.Places.Count >= 150 && r.Waiting == 0 && r.Places.All(p => half.Good(p.X, p.Y, p.Z)), "contract 2, ranks: a ditch where half of the second rank would stand: nobody stands in it, and each has a place", Rows(r));
                Say(Front(r).Count >= 60 && !Stand(r).Any(p => p.Row > 0 && p.X < 29), "contract 2, ranks: a ditch where half of the second rank would stand: a file ends at its first obstacle, and nobody of it stands behind the ditch", Stand(r).Count(p => p.Row > 0 && p.X < 29) + " there, " + Rows(r));
                var pool = new Ground { Hole = (x, y) => y < -1 && y > -4 && x > 20 && x < 26 };
                r = Plan(line, 290, L(0, 1), pool); List<ShapedPlace> past = Stand(r).Where(p => p.Row > 0 && p.X > 20.9 && p.X < 25.1).ToList(); int[] beside = Enumerable.Range(1, 4).Select(k => Stand(r).Count(p => p.Row == k && (p.X < 19.1 || p.X > 26.9))).ToArray();
                Say(Front(r).Count >= 60 && past.Count == 0, "contract 2, ranks: a pool of 6 m behind the front, 3 m deep: nobody stands behind it in the files that end at it", past.Count + " there, " + Rows(r));
                Say(beside.All(k => k >= 51), "contract 2, ranks: a pool of 6 m behind the front, 3 m deep: the files beside it go on, rank after rank", string.Join(", ", beside) + " beside it, " + Rows(r));
            }

            private void Hillside()
            {
                foreach (int side in new[] { 1, -1 })
                {
                    var hill = new Ground { Floors = (x, y) => new[] { 5 + 0.3 * y } }; string at = "a line along a hillside, looking " + (side > 0 ? "up" : "down") + " it: ";
                    ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), 400, L(0, side), hill);
                    Say(r.Places.Count >= 400 && r.Waiting == 0 && Stand(r).Select(p => p.Row).DefaultIfEmpty(0).Max() >= 6, "battle-shaped.any-ground: " + at + "seven ranks stand one " + (side > 0 ? "below" : "above") + " the other", Rows(r));
                    double off = r.Places.Select(p => Math.Abs(p.Z - 5 - 0.3 * p.Y)).DefaultIfEmpty(99).Max();
                    Say(off < 0.05, "contract 1, a place: " + at + "each has the height of the ground under him", "at most " + N(off) + " m wrong");
                }
                // archers: before the second and the last the ground falls by more than 2.5 m within 4 m, as before a wall
                foreach (var (what, side, height) in new (string, int, Func<double, double, double>)[]
                {
                    ("a hillside that falls 0.3 m a metre before them", -1, (x, y) => 5 + 0.3 * y), ("a hillside that falls 0.65 m a metre before them", -1, (x, y) => 5 + 0.65 * y), ("a hillside that climbs 0.65 m a metre before them", 1, (x, y) => 5 + 0.65 * y), ("a raised yard whose edge, two metres before them, drops three metres", 1, (x, y) => y > 2 ? 2 : 5)
                })
                {
                    var slope = new Ground { Floors = (x, y) => new[] { height(x, y) } }; ShapedAsk foot = Ask(Drawn(P(0, 0), P(60, 0)), 128, L(0, side)), bows = Copy(foot); bows.Shooters = 128;
                    ShapedResult f = Plan(foot, slope), b = Plan(bows, slope);
                    Say(b.Places.Count >= 128 && b.Waiting == 0 && Front(b).Count >= 60 && b.Places.All(p => !p.Waits && p.Row <= 2), "battle-shaped.not-a-hillside: 128 archers on " + what + ": they stand in three ranks along the line, and nobody waits because of the slope", Rows(b) + "; " + b.Waiting + " are said to wait");
                    Say(f.Places.Count >= 128 && Same(f, b), "battle-shaped.not-a-hillside: 128 archers on " + what + ": they get the same places as foot soldiers", Rows(b) + " against " + Rows(f));
                }
                var wavy = new Ground { Floors = (x, y) => new[] { 5 + 3 * Math.Sin(x / 15) + 0.1 * y } };
                List<double[]> over = Drawn(P(0, 0), P(90, 20)); foreach (double[] p in over) p[2] = wavy.Floors(p[0], p[1])[0];
                ShapedResult w = Plan(over, 200, L(0, 1), wavy);
                Say(Front(w).Count >= 91 && w.LeftOut < 0.6 && w.Places.All(p => Math.Abs(p.Z - wavy.Floors(p.X, p.Y)[0]) < 0.05), "battle-shaped.any-ground: a line over hill and dale, never steeper than one in four: nothing is left out", Rows(w) + "; left out " + N(w.LeftOut));
            }

            private void Spacing()
            {
                foreach (var (across, deep) in new[] { (0.7, 0.9), (0.8, 1.6), (1.0, 1.0), (1.5, 1.2), (2.2, 3.0), (3.0, 1.0) })
                {
                    ShapedResult r = Plan(Drawn(P(0, 0), P(60, 0)), 250, L(0, 1), null, null, across, deep); string at = N(across) + " m from man to man and " + N(deep) + " m from rank to rank: ";
                    int holds = (int)Math.Floor(60 / across + 1e-9);
                    Say(Front(r).Count >= holds && Front(r).Count <= holds + 1, "battle-shaped.spacings: " + at + "the front of 60 m holds " + holds + " or one more", Rows(r));
                    Say(r.Places.Count >= 250 && r.Places.All(p => Math.Abs(p.Y + deep * p.Row) < 0.1), "battle-shaped.spacings: " + at + "each rank stands that far behind the one before", string.Join(", ", r.Places.GroupBy(p => p.Row).OrderBy(g => g.Key).Take(4).Select(g => N(g.Average(p => p.Y)))));
                    ShapedResult c = Plan(Drawn(P(0, 0), P(25, 0), P(25, 25), P(0, 25)), 250, L(1, 0), null, null, across, deep);
                    int looks = _looks;
                    Say(Stand(c).Count > 1 && Closest(Stand(c)) >= 0.9 * Math.Min(across, deep) - 0.001, "contract 2, ranks: " + at + "round two corners no two are closer than 0.9 of the less of the two", N(Closest(Stand(c))) + " m; " + Rows(c));
                    Say(c.Places.Count >= 250, "battle-shaped.no-room: " + at + "round two corners, on open ground without an end: each of 250 men has a place, in a rank or to wait", Rows(c) + "; the ground was asked " + looks + " times");
                }
            }

            private void Fewer()
            {
                List<double[]> straight = Drawn(P(0, 0), P(60, 0)), corner = Drawn(P(0, 0), P(30, 0), P(30, 30)), arc = Arc(20, 0, 172);
                foreach (var (what, line, l) in new[] { ("a straight line", straight, 60.0), ("round a corner", corner, 60.0), ("an arc", arc, 60.04) })
                    foreach (int men in new[] { 2, 3, 10, 25, 45, 58 })
                    {
                        ShapedResult r = Plan(line, men, L(-0.3, 1)); List<double[]> w = Walk(line);
                        double[] s = Front(r).Select(p => Nearest(w, p.X, p.Y)[3]).OrderBy(v => v).ToArray(), steps = s.Skip(1).Select((v, i) => v - s[i]).ToArray();
                        double step = l / (men - 1), room = Math.Max(0.2, Math.Min(0.5, 0.15 * step));
                        // two men on both sides of a right angle are 0.9 m apart only when 1.27 m of the line lie between them
                        if (line == corner) room = Math.Max(room, 0.9 * Math.Sqrt(2) - step + 0.1);
                        Say(r.Places.Count == men && s.Length == men && s[0] < 0.3 + room && s[s.Length - 1] > l - 0.3 - room && steps.All(v => Math.Abs(v - step) <= room), "battle-shaped.fewer: " + men + " men on " + what + " for sixty: one row, evenly from end to end", Rows(r) + (s.Length < 2 ? "" : "; from " + N(s[0]) + " to " + N(s[s.Length - 1]) + ", " + N(steps.Min()) + " to " + N(steps.Max()) + " m apart"));
                    }
                foreach (var (what, line) in new[] { ("a straight line", straight), ("round a corner", corner), ("a ring", Arc(10, -170, 170)) })
                {
                    ShapedResult one = Plan(line, 1, L(0, 1)); double off = one.Places.Count == 0 ? 99 : Beside(Walk(line), one.Places[0]);
                    Say(one.Places.Count == 1 && one.Why == null && off < 0.3, "battle-shaped.fewer: one man alone on " + what + ": he stands on it", Rows(one) + (off < 99 ? "; " + N(off) + " m beside it" : ""));
                }
                var pond = new Ground { Hole = (x, y) => x > 20 && x < 40 };
                ShapedResult few = Plan(straight, 10, L(0, 1), pond); int before = Front(few).Count(p => p.X <= 20), behind = Front(few).Count(p => p.X >= 40);
                Say(few.Places.Count == 10 && before == 5 && behind == 5, "battle-shaped.fewer: ten men, and a pond over the middle third: five on each side of it", before + " and " + behind);
                Say(Front(few).Any(p => p.X < 1) && Front(few).Any(p => p.X > 59), "battle-shaped.fewer: ten men, and a pond over the middle third: they still stand from end to end", string.Join("; ", Front(few).Select(p => N(p.X))));
                var foes = new Ground { Enemy = (x, y, z) => x > 15 && x < 45 };
                few = Plan(straight, 8, L(0, 1), foes); before = Front(few).Count(p => p.X <= 15); behind = Front(few).Count(p => p.X >= 45);
                Say(few.Places.Count == 8 && before == 4 && behind == 4, "battle-shaped.fewer: eight men, and enemies on the middle half: four on each side of them", before + " and " + behind);
            }

            private void Bends()
            {
                foreach (var (what, line, look) in new[]
                {
                    ("a corner to the left", Drawn(P(0, 0), P(40, 0), P(40, 40)), L(-1, 1)), ("a corner to the right", Drawn(P(0, 0), P(40, 0), P(40, -40)), L(-1, 1)), ("a zigzag", Drawn(P(0, 0), P(15, 10), P(30, 0), P(45, 10), P(60, 0)), L(0, 1)), ("a sharp zigzag", Drawn(P(0, 0), P(6, 15), P(12, 0), P(18, 15), P(24, 0)), L(0, 1)),
                    ("a half circle", Arc(18, 0, 180), L(0, -1)), ("a wave", Enumerable.Range(0, 121).Select(i => P(i * 0.5, 4 * Math.Sin(i * 0.5 / 5))).ToList(), L(0, -1)), ("a snail", Enumerable.Range(0, 200).Select(i => Rad(i * 3.6)).Select(a => P((4 + 1.1 * a) * Math.Cos(a), (4 + 1.1 * a) * Math.Sin(a))).ToList(), L(0, 1))
                })
                    foreach (int men in new[] { 40, 250 })
                    {
                        ShapedResult r = Plan(line, men, look); List<double[]> w = Walk(line); string at = what + ", " + men + " men: ";
                        double off = Front(r).Select(p => Beside(w, p)).DefaultIfEmpty(99).Max();
                        Say(r.Places.Count >= men, "contract 10.6: " + at + "every man has a place", Rows(r));
                        Say(off < 0.3, "battle-shaped.drawn: " + at + "the front follows the bends", "at most " + N(off) + " m beside the line");
                        Say(Closest(Stand(r)) >= 0.9 - 0.001, "contract 10.2: " + at + "no two closer than 0.9 of a metre", N(Closest(Stand(r))));
                        if (men < 100) continue;
                        string bare = Bare(r, line, new Ground(), 1);
                        Say(bare == null, "contract 10.6: " + at + "the front has no gap wider than twice the room of a man", bare ?? "none");
                        double deep = Stand(r).Select(p => Beside(w, p) - 1.5 * p.Row).DefaultIfEmpty(99).Max();
                        Say(deep < 0.7, "contract 2, ranks: " + at + "each rank stands along the same bends, no farther behind than its number says", "at most " + N(deep) + " m farther");
                    }
            }

            // ---------- where nobody can stand, and where the enemy is ----------

            private void Ponds()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0));
                foreach (var (what, holes) in new[]
                {
                    ("ten metres in the middle", new[] { (20.0, 30.0) }), ("its first ten metres", new[] { (-50.0, 10.0) }), ("its last ten metres", new[] { (50.0, 90.0) }), ("three stretches", new[] { (8.0, 12.0), (25.0, 31.0), (44.0, 52.0) }), ("a metre, a brook", new[] { (29.5, 30.5) }), ("all but ten metres of it", new[] { (-50.0, 25.0), (35.0, 90.0) })
                })
                {
                    var g = new Ground { Hole = (x, y) => holes.Any(h => x > h.Item1 && x < h.Item2) };
                    double left = holes.Sum(h => Math.Min(60, h.Item2) - Math.Max(0, h.Item1));
                    ShapedResult r = Plan(line, 200, L(0, 1), g);
                    Say(r.Places.Count > 0 && r.Places.All(p => !g.Hole(p.X, p.Y)), "battle-shaped.left-out: water over " + what + ": nobody stands in it, in no rank", r.Places.Count(p => g.Hole(p.X, p.Y)) + " in the water");
                    Say(Math.Abs(r.LeftOut - left) < 0.55 * (holes.Length + 1) && r.Held < 0.01, "contract 1, the numbers: water over " + what + ": " + N(left) + " m are left out", N(r.LeftOut) + ", held " + N(r.Held));
                    string bare = Bare(r, line, g, 1);
                    Say(bare == null, "battle-shaped.left-out: water over " + what + ": the line goes on behind it, without a gap of its own", bare ?? Rows(r));
                    Say(r.Places.Count >= 200, "contract 10.6: water over " + what + ": every man has a place", Rows(r));
                }
                ShapedResult none = Plan(line, 40, L(0, 1), new Ground { Hole = (x, y) => true });
                Say(!string.IsNullOrWhiteSpace(none.Why) && none.Places.Count == 0, "contract 1, why: nobody can stand anywhere: no places, and a reason", Rows(none));
                none = Plan(line, 40, L(0, 1), new Ground { Hole = (x, y) => Math.Abs(y) < 0.5 });
                Say(!string.IsNullOrWhiteSpace(none.Why) && none.Places.Count == 0, "contract 1, why: the whole line lies in a brook with ground beside it: no places, and a reason", Rows(none));
            }

            private void Enemies()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0));
                foreach (var (what, begin, end) in new[] { ("ten metres in the middle", 20.0, 30.0), ("its first twenty metres", -50.0, 20.0), ("its last five metres", 55.0, 90.0) })
                {
                    var g = new Ground { Enemy = (x, y, z) => x > begin && x < end }; double held = Math.Min(60, end) - Math.Max(0, begin);
                    ShapedResult r = Plan(line, 200, L(0, 1), g);
                    Say(r.Places.Count > 0 && r.Places.All(p => !g.Held(p.X, p.Y, p.Z)), "contract 10.3: the enemy holds " + what + ": nobody is sent there, in no rank", r.Places.Count(p => g.Held(p.X, p.Y, p.Z)) + " are");
                    Say(Math.Abs(r.Held - held) < 1.1 && r.LeftOut < 0.6, "battle-shaped.left-out: the enemy holds " + what + ": I am told how much of the line that is", "held " + N(r.Held) + " of " + N(held) + ", left out " + N(r.LeftOut));
                    string bare = Bare(r, line, g, 1);
                    Say(bare == null && r.Places.Count >= 200, "battle-shaped.left-out: the enemy holds " + what + ": the men stand beside it, each with a place", bare ?? Rows(r));
                }
                ShapedResult n = Plan(line, 40, L(0, 1), new Ground { Enemy = (x, y, z) => true });
                Say(!string.IsNullOrWhiteSpace(n.Why) && n.Places.Count == 0, "contract 1, why: the enemy holds all of it: no places, and a reason", Rows(n));
                Say(n.Held > 59, "battle-shaped.left-out: the enemy holds all of it: I am told that it is all of it", "held " + N(n.Held));
                foreach (double on in new[] { 12.0, 5 })
                {
                    // two floors one over the other; the enemy stands on one of them, my line on the other
                    double mine = on == 12 ? 5 : 12;
                    var two = new Ground { Floors = (x, y) => new[] { 5.0, 12 }, Enemy = (x, y, z) => x > 20 && x < 30 && Math.Abs(z - on) < 2 };
                    ShapedResult r = Plan(Drawn(P(0, 0, mine), P(60, 0, mine)), 61, L(0, 1), two);
                    Say(r.Held < 0.01 && Front(r).Count >= 60 && r.Places.All(p => Math.Abs(p.Z - mine) < 0.01), "contract 1, held: enemies a floor " + (on > mine ? "above" : "below") + " my line hold nothing of it", "held " + N(r.Held) + "; " + Rows(r));
                }
                var behind = new Ground { Enemy = (x, y, z) => y < -2 && y > -5.5 && x > 10 && x < 30 };
                ShapedResult b = Plan(line, 200, L(0, 1), behind);
                Say(b.Places.Count >= 200 && b.Places.All(p => !behind.Held(p.X, p.Y, p.Z)) && b.Held < 0.01, "contract 10.3: enemies stand behind the front, where the third rank would: nobody is sent there, and nothing of the line counts as held", Rows(b) + "; " + b.Places.Count(p => behind.Held(p.X, p.Y, p.Z)) + " sent there, held " + N(b.Held));
            }

            private void Sums()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0)), corner = Drawn(P(0, 0), P(30, 0), P(30, 30));
                foreach (var (what, l, g, men, room) in new[]
                {
                    ("nothing in its way", line, new Ground(), 30, 0.6), ("a pond and enemies, apart", line, new Ground { Hole = (x, y) => x > 10 && x < 15, Enemy = (x, y, z) => x > 40 && x < 48 }, 80, 1.0), ("enemies on the shore of a pond", line, new Ground { Hole = (x, y) => x > 20 && x < 30, Enemy = (x, y, z) => x > 27 && x < 40 }, 80, 1.0),
                    ("round a corner, a pond over it", corner, new Ground { Hole = (x, y) => Far(x, y, 30, 0) < 5 }, 150, 1.0), ("only a strip behind", line, new Ground { Hole = (x, y) => y < -0.7 && (x < 9.75 || x > 20.25) }, 120, 0.6), ("an arc", Arc(15, 0, 200), new Ground(), 90, 0.6)
                })
                {
                    ShapedResult r = Plan(l, men, L(-0.2, 1), g); double len = Walk(l).Last()[3];
                    Say(Wrong(r, men, room) == null, "contract 1, the numbers: " + what + ", " + men + " men: what there is to stand on, what is left out and what is held make up the length, and those who wait are counted", Wrong(r, men, room) ?? N(r.Stands) + " + " + N(r.LeftOut) + " + " + N(r.Held) + " of " + N(r.Length) + ", " + r.Waiting + " wait");
                    Say(Math.Abs(r.Length - len) < 0.4, "contract 1, the numbers: " + what + ": Length is the metres I drew", N(r.Length) + " of " + N(len));
                }
            }

            // ---------- the line's height ----------

            private void Heights()
            {
                double[] look = L(0, 1);
                // a gallery 9 m high from 20 on, the ground goes on under it. The cursor lies on the gallery
                var gallery = new Ground { Floors = (x, y) => x > 20 ? new[] { 5.0, 9 } : new[] { 5.0 } };
                ShapedResult r = Plan(Under(Drawn(P(0, 0), P(60, 0)), x => x > 20 ? 9 : 5), 61, look, gallery);
                Say(Front(r).Count >= 60 && r.Places.All(p => Math.Abs(p.Z - 5) < 0.01) && r.LeftOut < 0.6, "battle-shaped.floor: the cursor jumps four metres up onto a gallery, and the ground goes on under it: the line stays on the ground", Rows(r) + "; the highest at " + N(r.Places.Select(p => p.Z).DefaultIfEmpty(0).Max()));
                // the same from above: it begins on the gallery, and the cursor slips down into the yard
                var over = new Ground { Floors = (x, y) => new[] { 5.0, 9 } };
                r = Plan(Under(Drawn(P(0, 0), P(60, 0)), x => x > 20 ? 5 : 9), 61, look, over);
                Say(Front(r).Count >= 60 && r.Places.All(p => Math.Abs(p.Z - 9) < 0.01), "battle-shaped.floor: the cursor slips off a gallery four metres down, and the gallery goes on: the line stays on it", Rows(r) + "; the lowest at " + N(r.Places.Select(p => p.Z).DefaultIfEmpty(0).Min()));
                // the ground itself steps up; long pieces on both sides
                foreach (double step in new[] { 1.5, 4.0 })
                {
                    var terrace = new Ground { Floors = (x, y) => new[] { x > 30 ? 5 + step : 5 } };
                    r = Plan(Under(Drawn(P(0, 0), P(60, 0)), x => x > 30 ? 5 + step : 5), 61, look, terrace);
                    int low = Front(r).Count(p => p.X < 30.01 && Math.Abs(p.Z - 5) < 0.01), high = Front(r).Count(p => p.X > 30 && Math.Abs(p.Z - 5 - step) < 0.01);
                    Say(low >= 28 && high >= 28 && low + high == Front(r).Count, "contract 2, its height: from the middle on the ground lies " + N(step) + " m higher, and none at the height before: the line takes the new one", low + " below, " + high + " above, " + Rows(r));
                }
                foreach (double bush in new[] { 1.0, 1.8 })
                {
                    r = Plan(Under(Drawn(P(0, 0), P(60, 0)), x => x > 20 && x < 24 || x > 40 && x < 41 ? 5 + bush : 5), 61, look);
                    Say(Front(r).Count >= 60 && r.LeftOut < 0.6 && r.Places.All(p => Math.Abs(p.Z - 5) < 0.01), "contract 2, its height: the cursor passes over bushes " + N(bush) + " m high on ground where men can stand: nothing is left out", Rows(r) + "; left out " + N(r.LeftOut));
                }
            }

            private void Roofs()
            {
                double[] look = L(0, 1);
                foreach (var (what, begin, end) in new[] { ("in the middle", 20.0, 30.0), ("where it begins", -1.0, 12.0), ("where it ends", 48.0, 61.0), ("all along", -1.0, 61.0) })
                {
                    // a shed 4.5 m high, open below: nobody can get onto its roof
                    ShapedResult r = Plan(Under(Drawn(P(0, 0), P(60, 0)), x => x > begin && x < end ? 9.5 : 5), 61, look);
                    Say(Front(r).Count >= 60 && r.LeftOut < 0.6 && r.Places.All(p => Math.Abs(p.Z - 5) < 0.01), "contract 2, a roof: the cursor hits a roof nobody can get onto, 4.5 m over the ground, " + what + ": the ground under it is meant", Rows(r) + "; left out " + N(r.LeftOut));
                }
                ShapedResult far = Plan(Drawn(P(0, 0, 15), P(60, 0, 15)), 61, look);
                Say(far.Places.Count == 0 && !string.IsNullOrWhiteSpace(far.Why), "contract 2, a roof: ten metres over the ground, all along: that is more than the 6 m down, so there are no places, and a reason", Rows(far));
            }

            private void Stairs()
            {
                double[] look = L(0, 1);
                // a stair with steps of 0.3 m from 20 to 27, from the ground at 5 up to 12; behind it a walk at 12, and the ground goes on under that
                Func<double, double> stair = x => x < 20 ? 5 : x > 27 ? 12 : 5 + Math.Min(7, Math.Floor((x - 20) / 0.3) * 0.3);
                var g = new Ground { Floors = (x, y) => x > 27 ? new[] { 5.0, 12 } : new[] { stair(x) } };
                foreach (bool back in new[] { false, true })
                {
                    List<double[]> line = Under(Drawn(P(0, 0), P(60, 0)), stair); if (back) line = Back(line);
                    // in the open whatever carries a man is ground; only a castle's files know which ground is a stair
                    ShapedResult r = Plan(line, 61, look, g); string at = "drawn " + (back ? "down" : "up") + " steps as steep as a stair, 7 m, in the open: ";
                    ShapedPlace[] on = Front(r).Where(p => p.X > 20.4 && p.X < 26.6).ToArray(); string bare = Bare(r, line, g, 1);
                    Say(on.Length >= 5 && on.All(p => Math.Abs(p.Z - stair(p.X)) < 0.01) && bare == null, "battle-shaped.left-out: " + at + "men stand on them, each at the height of his step, and the line has no hole", on.Length + " on them; " + (bare ?? "no hole"));
                    Say(Front(r).Count(p => p.X < 20.5 && Math.Abs(p.Z - 5) < 0.4) >= 18 && Front(r).Count(p => p.X > 26.5 && Math.Abs(p.Z - 12) < 0.4) >= 31, "battle-shaped.floor: " + at + "they take the line to the other floor, and above the line stays there though there is ground below", Front(r).Count(p => p.Z < 6) + " on the ground, " + Front(r).Count(p => p.Z > 11.5) + " above");
                    Say(r.Places.Count > 0 && r.LeftOut < 0.6, "battle-shaped.left-out: " + at + "nothing counts as left out", N(r.LeftOut));
                }
                foreach (double steep in new[] { 0.7, 1.0, 1.7 })
                {
                    // a hill the line runs over: up from 15 to its top at 30, and down again to 45
                    var hill = new Ground { Floors = (x, y) => new[] { 5 + steep * Math.Max(0, 15 - Math.Abs(x - 30)) + 0.1 * y } }; List<double[]> line = Under(Drawn(P(0, 0), P(60, 0)), x => hill.Floors(x, 0)[0]);
                    ShapedResult r = Plan(line, 200, look, hill); string bare = Bare(r, line, hill, 1), at = "a line over a hill that climbs " + N(steep) + " m a metre: ";
                    Say(Front(r).Count >= 60 && bare == null && r.LeftOut < 0.6, "battle-shaped.any-ground: " + at + "it has no hole, and nothing counts as left out", Rows(r) + "; left out " + N(r.LeftOut) + (bare == null ? "" : "; " + bare));
                    Say(r.Places.Count >= 200 && r.Waiting == 0 && r.Places.All(p => Math.Abs(p.Z - hill.Floors(p.X, p.Y)[0]) < 0.05), "contract 1, a place: " + at + "all ranks stand on it, each man at the ground's height", Rows(r) + "; at most " + N(r.Places.Select(p => Math.Abs(p.Z - hill.Floors(p.X, p.Y)[0])).DefaultIfEmpty(99).Max()) + " m wrong");
                }
                foreach (double steep in new[] { 0.2, 0.35 })
                {
                    Func<double, double> ramp = x => x < 20 ? 5 : x > 40 ? 5 + 20 * steep : 5 + (x - 20) * steep;
                    var up = new Ground { Floors = (x, y) => x > 40 ? new[] { 5.0, ramp(x) } : new[] { ramp(x) } };
                    ShapedResult r = Plan(Under(Drawn(P(0, 0), P(60, 0)), ramp), 61, look, up);
                    Say(Front(r).Any(p => p.X < 19) && Front(r).Count(p => p.X > 41 && Math.Abs(p.Z - ramp(p.X)) < 0.01) >= 17 && r.Places.All(p => Math.Abs(p.Z - ramp(p.X)) < 0.05), "battle-shaped.floor: a ramp that climbs " + N(steep) + " m a metre takes the line to the other floor", Rows(r) + "; the highest at " + N(r.Places.Select(p => p.Z).DefaultIfEmpty(0).Max()));
                    Say(Front(r).Count(p => p.X > 21 && p.X < 39) >= 16 && r.LeftOut < 1.1, "contract 2, the front: a ramp that climbs " + N(steep) + " m a metre is ground, not a stair: men stand on it", Front(r).Count(p => p.X > 21 && p.X < 39) + " on its 18 m, left out " + N(r.LeftOut));
                }
            }

            private void ShortPieces()
            {
                double[] look = L(0, 1);
                foreach (var (wide, stays) in new[] { (2.0, false), (5.0, false), (7.0, true), (12.0, true) })
                {
                    // something solid 4 m high that one can stand on, without a way up, and nothing under it
                    var g = new Ground { Floors = (x, y) => new[] { x > 20 && x < 20 + wide ? 9.0 : 5 } }; string at = N(wide) + " m of the line lie 4 m higher, without a stair: ";
                    ShapedResult r = Plan(Under(Drawn(P(0, 0), P(60, 0)), x => x > 20 && x < 20 + wide ? 9 : 5), 61, look, g);
                    int on = r.Places.Count(p => p.Z > 8), behind = Front(r).Count(p => p.X > 21 + wide && Math.Abs(p.Z - 5) < 0.01);
                    Say(stays ? on >= (int)wide - 2 : r.Places.Count > 0 && on == 0, "contract 2, its height: " + at + (stays ? "long enough to stay" : "shorter than 6 m, so they are left out"), on + " men on it");
                    Say(behind >= 58 - 21 - (int)wide, "contract 2, its height: " + at + "behind them it goes on down on the ground", behind + " behind it, " + Rows(r));
                    if (!stays) Say(Math.Abs(r.LeftOut - wide) < 1.1, "contract 2, its height: " + at + "that much is said to be left out", N(r.LeftOut));
                }
                // four and a half metres, but a stair leads up to them
                Func<double, double> up = x => x < 16 ? 5 : x < 20 ? 5 + Math.Floor((x - 16) / 0.25) * 0.25 : x < 24.5 ? 9 : 5;
                ShapedResult s = Plan(Under(Drawn(P(0, 0), P(60, 0)), up), 61, look, new Ground { Floors = (x, y) => new[] { up(x) } });
                Say(s.Places.Any(p => p.Z > 8.9 && p.X > 20 && p.X < 24.5), "contract 2, its height: four and a half metres of the line lie 4 m higher, and it goes up a stair to them: they stay", s.Places.Count(p => p.Z > 8.9) + " men on it, " + Rows(s));
            }

            // ---------- its ends, and a ring round a breach ----------

            private void Ends()
            {
                var walls = new Ground { Hole = (x, y) => x < 0 || x > 40 };
                foreach (double off in new[] { 0.6, 1.2, 1.4 })
                    foreach (int men in new[] { 12, 60 })
                    {
                        ShapedResult r = Plan(Drawn(P(off, 0), P(40 - off, 0)), men, L(0, 1), walls);
                        double a = Front(r).Select(p => p.X).DefaultIfEmpty(99).Min(), b = 40 - Front(r).Select(p => p.X).DefaultIfEmpty(-99).Max();
                        Say(a < 1.005 && b < 1.005 && r.Places.All(p => !walls.Hole(p.X, p.Y)), "contract 2, a ring: both ends lie " + N(off) + " m from a wall, " + men + " men: the line goes on up to it, and nobody slips past", "the outermost stand " + N(a) + " and " + N(b) + " m from it");
                    }
                ShapedResult far = Plan(Drawn(P(2, 0), P(38, 0)), 60, L(0, 1), walls);
                Say(Front(far).Count > 0 && Front(far).Min(p => p.X) > 1.9 && Front(far).Max(p => p.X) < 38.1, "contract 2, a ring: the ends lie 2 m from a wall: the line stays as I drew it", N(Front(far).Select(p => p.X).DefaultIfEmpty(0).Min()) + " to " + N(Front(far).Select(p => p.X).DefaultIfEmpty(0).Max()));
                far = Plan(Drawn(P(1, 0), P(38, 0)), 60, L(0, 1), new Ground { Hole = (x, y) => x < 0 });
                Say(Front(far).Count > 0 && Front(far).Min(p => p.X) < 0.99 && Front(far).Max(p => p.X) < 38.1, "contract 2, a ring: only one end lies near a wall: only that one goes on", N(Front(far).Select(p => p.X).DefaultIfEmpty(0).Min()) + " to " + N(Front(far).Select(p => p.X).DefaultIfEmpty(0).Max()));
            }

            private void Breach()
            {
                // the wall lies below y = 0, the breach is eight metres wide; I stand behind the arc and look at it
                var g = new Ground { Hole = (x, y) => y < 0 && (Math.Abs(x) > 4 || y < -3) };
                foreach (int men in new[] { 25, 40, 160 })
                    foreach (bool back in new[] { false, true })
                    {
                        List<double[]> line = Arc(12, 5.5, 174.5); if (back) line = Back(line);
                        ShapedResult r = Plan(line, men, L(0.2, -1), g, P(3, 22)); string at = men + " men in half a ring round a breach, drawn " + (back ? "from left to right: " : "from right to left: ");
                        double worst = Worst(Stand(r).Where(p => p.Y > 1.5), p => ToMiddle(p));
                        Say(worst > 0.96, "battle-shaped.ring: " + at + "everybody faces the breach", N(worst));
                        double left = Front(r).Where(p => p.X < 0).Select(p => p.Y).DefaultIfEmpty(99).Min(), right = Front(r).Where(p => p.X > 0).Select(p => p.Y).DefaultIfEmpty(99).Min();
                        Say(left < 1.005 && right < 1.005, "battle-shaped.ring: " + at + "its ends close up to the wall", "the last men stand " + N(left) + " and " + N(right) + " m from it");
                        Say(r.Places.Count >= men && r.Places.All(p => g.Good(p.X, p.Y, p.Z)), "contract 10.1: " + at + "each has a place on ground", Rows(r));
                        Say(r.Places.Count > 0 && Stand(r).Where(p => p.Row > 0 && p.Y > 1.5).All(p => Math.Abs(Far(p.X, p.Y, 0, 0) - 12 - 1.5 * p.Row) < 0.25), "battle-shaped.ring: " + at + "further ranks stand behind on the outside", Rows(r));
                    }
            }

            // ---------- places other formations hold already ----------

            private void Taken()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0)); double[] look = L(0, 1);
                List<ShapedPlace> half = Plan(Drawn(P(0, 0), P(30, 0)), 31, look).Places, loose = Plan(line, 30, look).Places, all = Plan(line, 61, look).Places;
                ShapedResult r = Plan(line, 29, look, taken: half);
                Say(r.Places.Count >= 29 && Closest(r.Places, half) >= 0.9 - 0.001, "contract 7, the same line for several: another formation holds its left half: nobody of mine comes closer than 0.9 of a metre to its men", Rows(r) + "; " + N(Closest(r.Places, half)) + " m");
                Say(Front(r).Count >= 28 && Front(r).All(p => p.X > 30.5), "contract 7, the same line for several: another formation holds its left half: mine gets the right one", Rows(r) + "; from " + N(Front(r).Select(p => p.X).DefaultIfEmpty(0).Min()) + " on");
                r = Plan(line, 30, look, taken: loose);
                Say((r.Places.Count >= 30 || r.Why != null) && Closest(r.Places, loose) >= 0.9 - 0.001, "contract 7, the same line for several: another formation of 30 stands along all of it: nobody of mine comes closer than 0.9 of a metre to its men", Rows(r) + "; " + N(Closest(r.Places, loose)) + " m");
                Say(r.Places.Count >= 30 && r.Waiting == 30 && Stand(r).Count == 0 && r.Places.All(p => p.Y < -1.4), "contract 7, the same line for several: another formation of 30 stands along all of it, two metres from man to man: mine don't go between them, they wait behind", Rows(r) + "; " + r.Waiting + " are said to wait, " + r.Places.Count(p => p.Y >= -1.4) + " stand nearer to the line than a second rank, or before it");
                Say(r.Places.Count(p => p.Waits) > 1 && Closest(r.Places) >= 0.9 - 0.001, "contract 2, whoever waits: another formation stands along the whole line: mine wait behind it, no two closer than 0.9 of a metre", N(Closest(r.Places)) + " m");
                r = Plan(line, 61, look, taken: all);
                Say((r.Places.Count >= 61 || r.Why != null) && Closest(r.Places, all) >= 0.9 - 0.001, "contract 7, the same line for several: its whole front is taken: a place for everybody or a reason, and nobody on another's", Rows(r) + (r.Places.Count == 0 ? "" : "; " + N(Closest(r.Places, all)) + " m"));
                Say(r.Why != null || Closest(r.Places) >= 0.9 - 0.001, "contract 2, whoever waits: the whole front is another formation's: no two of mine closer than 0.9 of a metre", N(Closest(r.Places)) + " m");
                var two = new Ground { Floors = (x, y) => new[] { 5.0, 12 } };
                List<ShapedPlace> above = Plan(Drawn(P(0, 0, 12), P(60, 0, 12)), 120, look, two).Places;
                ShapedResult free = Plan(line, 120, look, two), under = Plan(line, 120, look, two, taken: above);
                Say(above.Count > 0 && above.All(p => p.Z > 11.9) && free.Places.Count >= 120 && Same(free, under), "contract 2, ranks: men of another formation a floor higher are in nobody's way", Rows(under) + " against " + Rows(free));
                ShapedResult plain = Plan(line, 100, look), none = Plan(line, 100, look, taken: new List<ShapedPlace>()), far = Plan(line, 100, look, taken: Plan(Drawn(P(0, 50), P(60, 50)), 60, look).Places);
                Say(plain.Places.Count >= 100 && Same(plain, none) && Same(plain, far), "contract 1, taken: nobody there, or only far away: the same places as without", Rows(none) + " and " + Rows(far) + " against " + Rows(plain));
                ShapedResult cross = Plan(Drawn(P(30, -30), P(30, 30)), 60, L(1, 0), taken: all);
                Say(cross.Places.Count >= 60 && Closest(cross.Places, all) >= 0.9 - 0.001, "contract 2, ranks: my line crosses another formation's: nobody stands on its men", Rows(cross) + "; " + N(Closest(cross.Places, all)) + " m");
            }

            // ---------- riders, and odd ones ----------

            private void Riders()
            {
                foreach (int men in new[] { 10, 27, 90 })
                {
                    ShapedAsk ask = Ask(Drawn(P(0, 0), P(60, 0)), men, L(0, 1), null, 2.4, 3.5); ask.Mounted = true;
                    ShapedResult r = Plan(ask);
                    Say(r.Places.Count >= men && Closest(r.Places) >= 0.9 * 2.4 - 0.001 && r.Places.All(p => Math.Abs(p.Y + 3.5 * p.Row) < 0.1), "contract 2, riders: " + men + " of them in the open: they have the room of riders, across and behind", Rows(r) + ", " + N(Closest(r.Places)) + " m");
                }
                ShapedAsk bend = Ask(Drawn(P(0, 0), P(30, 0), P(30, 30)), 70, L(1, -1), null, 2.4, 3.5); bend.Mounted = true;
                ShapedResult b = Plan(bend, new Ground { Hole = (x, y) => Far(x, y, 12, 0) < 4 });
                Say(b.Places.Count >= 70 && Closest(Stand(b)) >= 0.9 * 2.4 - 0.001 && b.Places.All(p => Far(p.X, p.Y, 12, 0) >= 4), "contract 2, riders: round a corner and past a pond", Rows(b) + ", " + N(Closest(Stand(b))) + " m");
                ShapedAsk foot = Ask(Drawn(P(0, 0), P(30, 0), P(30, 30)), 100, L(-1, 1)), bows = Copy(foot); bows.Shooters = 60;
                ShapedResult f = Plan(foot), s = Plan(bows);
                Say(f.Places.Count >= 100 && Same(f, s), "contract 5, archers among foot soldiers: on open ground it makes no difference to the places how many of them have something to shoot", Rows(s) + " against " + Rows(f));
            }

            private void Odd()
            {
                foreach (var (what, line, men) in new (string, List<double[]>, int)[]
                {
                    ("no line", null, 20), ("a line without a point", new List<double[]>(), 20), ("one point", new List<double[]> { P(5, 5) }, 20), ("the same point three times", new List<double[]> { P(5, 5), P(5, 5), P(5, 5) }, 20), ("two points a centimetre apart", new List<double[]> { P(5, 5), P(5.01, 5) }, 20), ("nobody in the formation", Drawn(P(0, 0), P(60, 0)), 0)
                })
                {
                    int threw = _threw.Count; ShapedResult r = Plan(line, men, L(0, 1));
                    bool numbers = r.Places.All(p => !new[] { p.X, p.Y, p.Z, p.Fx, p.Fy, p.Along }.Any(v => double.IsNaN(v) || double.IsInfinity(v)));
                    Say(threw == _threw.Count && numbers && (r.Why == null ? r.Places.Count >= men : r.Places.Count == 0), "contract 1: " + what + ": either a place for everybody or a reason, and never a number that is none", Rows(r));
                }
                foreach (double l in new[] { 0.5, 1.0, 1.4, 2.0, 3.5 })
                    foreach (int men in new[] { 1, 2, 40 })
                    {
                        ShapedResult r = Plan(Drawn(P(0, 0), P(l, 0)), men, L(0, 1)); int front = Front(r).Count;
                        Say(r.Places.Count >= men && Closest(r.Places) >= 0.9 - 0.001 && front >= 1 && front <= (int)l + 1 && r.Places.All(p => p.Y < 0.1 && p.X > -0.6 && p.X < l + 0.6), "contract 2, the front: a line of only " + N(l) + " m and " + men + " men: each has a place, on it or behind it", Rows(r) + (r.Places.Count > 1 ? "; " + N(Closest(r.Places)) + " m" : ""));
                    }
                // a mouse that goes back a little and on again
                ShapedResult w = Plan(Drawn(P(0, 0), P(20, 0), P(14, 0), P(40, 0)), 80, L(0, 1)); double[] x = Front(w).Select(p => p.X).OrderBy(v => v).ToArray();
                Say(Closest(w.Places) >= 0.9 - 0.001 && w.Places.Count >= 80, "contract 10.2: the mouse went six metres back and on again: no two stand on one place there", N(Closest(w.Places)) + " m; " + Rows(w));
                Say(x.Length >= 38 && x[0] < 1 && x[x.Length - 1] > 39 && x.Skip(1).Select((v, i) => v - x[i]).All(v => v < 2.01), "contract 10.6: the mouse went six metres back and on again: the front has no gap there", Rows(w));
                Say(Worst(w.Places, 0, 1) > 0.98, "battle-shaped.look-mean: the mouse went six metres back and on again: everybody looks to my side", "the worst " + N(Worst(w.Places, 0, 1)));
                foreach (var (what, line) in new[] { ("a loop that crosses itself", Drawn(P(0, 0), P(30, 0), P(30, 20), P(10, 20), P(10, -20))), ("a ring drawn once and a third round", Arc(10, 0, 480)), ("an eight", Enumerable.Range(0, 161).Select(i => i * Math.PI / 80).Select(a => P(20 * Math.Sin(a), 10 * Math.Sin(2 * a))).ToList()) })
                {
                    ShapedResult r = Plan(line, 160, L(0, 1), null, P(0, -30)); string bare = Bare(r, line, new Ground(), 1);
                    Say(r.Places.Count >= 160 && Closest(Stand(r)) >= 0.9 - 0.001, "contract 10.2: " + what + ": no two men closer than 0.9 of a metre, and each has a place", N(Closest(Stand(r))) + " m; " + Rows(r));
                    Say(bare == null, "contract 10.6: " + what + ": nowhere a gap wider than twice the room of a man", bare ?? "none");
                }
                ShapedResult big = Plan(Drawn(P(0, 0), P(150, 60), P(300, 0)), 1000, L(0, 1));
                Say(big.Places.Count >= 1000 && Closest(Stand(big)) >= 0.9 - 0.001 && Front(big).Count > 300, "battle-shaped.drawn: more than three hundred metres and a thousand men", Rows(big) + "; " + N(Closest(Stand(big))) + " m");
            }

            private void Again()
            {
                var g = new Ground { Hole = (x, y) => Far(x, y, 25, 3) < 5, Enemy = (x, y, z) => Far(x, y, 45, 0) < 4 };
                List<double[]> line = Drawn(P(1, 0), P(20, 7), P(50, -4)), was = line.Select(p => (double[])p.Clone()).ToList();
                List<ShapedPlace> there = Plan(Drawn(P(10, -20), P(10, 20)), 30, L(1, 0)).Places; ShapedPlace[] held = there.ToArray(); string holds = string.Join(" ", there.Select(p => p.X + "/" + p.Y + "/" + p.Row));
                ShapedAsk ask = Ask(line, 120, L(0.2, 1), P(20, -20), taken: there); double[] look = (double[])ask.Look.Clone(), me = (double[])ask.From.Clone();
                ShapedResult a = Plan(ask, g); string first = Rows(a); ShapedPlace[] keep = a.Places.ToArray();
                Say(ask.Line.Count == was.Count && ask.Line.Zip(was, (p, q) => p.SequenceEqual(q)).All(x => x) && ask.Men == 120 && ask.Look.SequenceEqual(look) && ask.From.SequenceEqual(me) && there.SequenceEqual(held) && string.Join(" ", there.Select(p => p.X + "/" + p.Y + "/" + p.Row)) == holds, "contract 1, a question: asking changes nothing in it, neither the line nor the places others hold", ask.Line.Count + " of " + was.Count + " points, " + there.Count + " of " + held.Length + " places");
                Plan(Arc(9, 0, 300), 77, L(1, 0)); Plan(line, 10, L(0, -1));
                ShapedResult second = Plan(ask, g), third = Plan(Copy(ask), g);
                Say(Same(a, second) && Same(a, third), "contract 1, a question: the same line gives the same places again, whatever was asked in between", first + " against " + Rows(second) + " and " + Rows(third));
                Say(a.Places.SequenceEqual(keep) && Rows(a) == first, "contract 1, a question: an answer I have already doesn't change when the next one is asked", Rows(a));
            }

            // ---------- lines by chance ----------

            private void ByChance()
            {
                const string whole = "contract 10.6: every man has a place", why = "contract 1, why: no places only with a reason, and a reason only where nearly nothing of the line is free ground", ground = "contract 10.1: everybody in the line stands on ground, at its own height", enemy = "contract 10.3: nobody in the line stands where the enemy does",
                    wait = "contract 10.1 and 10.3: those who wait stand on ground too, and not where the enemy does", spot = "contract 2, whoever waits: no two men at the same spot", apart = "contract 2, whoever waits: nobody waits closer to another man than 0.9 of the less of Across and Deep, one of another formation there too", ahead = "contract 2, no room: nobody waits before the front", close = "contract 10.2: no two men in the line closer than 0.9 of the less of Across and Deep", rowsOf = "contract 1, the places: no row longer than the front, none missing, and the list row by row", unit = "contract 1, a place: where he looks is a direction one metre long, and no number is none",
                    sum = "contract 1, the numbers: the metres add up, and so do those who wait", on = "battle-shaped.drawn: the front stands on the line", gap = "contract 10.6: no gap wider than twice Across but where the ground has one", third = "contract 2, ranks: from the fourth on nobody stands behind a rank that holds less than a third of the front's number",
                    side = "battle-shaped.look-mean: away from the corners everybody of the front stands square to the line, on the side my look leans to", ring = "battle-shaped.closed-ring: in a ring that is nearly closed they look out where I stand inside, and in where I stand outside", few = "battle-shaped.fewer: fewer men than places: one row, and no place too many",
                    again = "contract 1: asked again, the same answer", takes = "contract 7, the same line for several: nobody in the line comes too close to a man of the formation that was there first", station = "contract 1, a place: in the open Station is -1, and nobody is on another floor",
                    order = "contract 1, the places: in the list each row stands from left to right along the line", filled = "contract 2, ranks: every place that exists in a rank is filled before the next begins", centre = "contract 2, ranks: in an arc that looks out no rank goes past its centre", foot = "battle-shaped.first-obstacle: nobody stands in a rank with the pond between him and the front";
                string[] names = { whole, why, ground, enemy, wait, spot, apart, ahead, close, rowsOf, unit, sum, on, gap, third, side, ring, few, again, takes, station, order, filled, centre, foot };
                var rnd = new Random(41); int planned = 0, nowhere = 0, sided = 0, rings = 0, waited = 0;
                Dictionary<string, List<string>> wrong = names.ToDictionary(n => n, n => new List<string>()); Dictionary<string, int> tried = names.ToDictionary(n => n, n => 0);
                for (int k = 0; k < _lines; k++)
                {
                    bool arc = k % 4 == 3; var c = new List<double[]>(); double r0 = 0, sweep = 0; List<double[]> line;
                    if (arc) { r0 = 4 + rnd.NextDouble() * 18; sweep = rnd.Next(3) == 0 ? 306 + rnd.NextDouble() * 54 : 60 + rnd.NextDouble() * 230; double a0 = rnd.NextDouble() * 360; line = Arc(r0, a0, a0 + (rnd.Next(2) == 0 ? sweep : -sweep), 30, 0); }
                    else
                    {
                        c.Add(P(0, 0)); double turn = (rnd.NextDouble() - 0.5) * 2;
                        for (int i = rnd.Next(1, 6); i > 0; i--) { double l = 4 + rnd.NextDouble() * 30; c.Add(P(c[c.Count - 1][0] + l * Math.Cos(turn), c[c.Count - 1][1] + l * Math.Sin(turn))); turn += (rnd.NextDouble() - 0.5) * 2.4; }
                        line = Drawn(c.ToArray());
                    }
                    double px = rnd.NextDouble() * 60, py = rnd.NextDouble() * 30 - 15, pr = rnd.NextDouble() * 12, ex = rnd.NextDouble() * 60, ey = rnd.NextDouble() * 30 - 15, er = rnd.NextDouble() * 8, hx = 0.12 * rnd.NextDouble(), hy = 0.12 * rnd.NextDouble();
                    if (k % 5 == 0) pr = er = 0;
                    var g = new Ground { Floors = (x, y) => new[] { 5 + hx * x + hy * y }, Hole = (x, y) => Far(x, y, px, py) < pr, Enemy = (x, y, z) => Far(x, y, ex, ey) < er };
                    foreach (double[] p in line) p[2] = g.Floors(p[0], p[1])[0];
                    double across = 0.8 + rnd.NextDouble() * 1.5, deep = 0.9 + rnd.NextDouble() * 1.6, la = rnd.NextDouble() * 2 * Math.PI; int men = rnd.Next(4) == 0 ? rnd.Next(1, 12) : rnd.Next(1, 300);
                    double[] look = { Math.Cos(la), Math.Sin(la) }; bool inside = rnd.Next(2) == 0; double[] me = arc ? P(30 + (inside ? 0.3 : 1.8) * r0, 0) : rnd.Next(3) == 0 ? null : P(rnd.NextDouble() * 80 - 10, rnd.NextDouble() * 60 - 30);
                    List<ShapedPlace> there = k % 6 == 5 ? Plan(Under(Drawn(P(10, -20), P(30, 20)), x => 5 + hx * x + hy * (2 * x - 40)), 45, L(1, -0.5), g).Places : null;
                    ShapedAsk ask = Ask(line, men, look, me, across, deep, there);
                    ShapedResult r = Plan(ask, g); int looks = _looks; List<double[]> w = Walk(line); List<ShapedPlace> front = Front(r), stand = Stand(r); bool looksOut = arc && Worst(front, p => FromMiddle(p, 30, 0)) > 0; int free = w.Count(q => g.Good(q[0], q[1], q[2]));
                    string at = "line " + k + (arc ? ", an arc of " + N(sweep) + " degrees and " + N(r0) + " m" : ", " + (c.Count - 1) + " pieces") + ", " + men + " men, " + N(across) + " x " + N(deep) + (there == null ? "" : ", another formation there") + ": ";
                    Action<string, bool, string> must = (name, ok, found) => { tried[name]++; if (!ok) wrong[name].Add(at + found); };
                    must(why, r.Why == null ? r.Places.Count > 0 : r.Places.Count == 0 && !string.IsNullOrWhiteSpace(r.Why) && (free < 15 || there != null), free / 10.0 + " m of it are free ground; " + Rows(r));
                    must(sum, Wrong(r, men, 1.6) == null, Wrong(r, men, 1.6));
                    if (r.Why != null || r.Places.Count == 0) { nowhere++; continue; }
                    planned++; waited += r.Waiting > 0 ? 1 : 0;
                    Func<ShapedPlace, bool> offGround = p => g.Hole(p.X, p.Y) || Math.Abs(p.Z - g.Floors(p.X, p.Y)[0]) >= 0.05;
                    must(whole, r.Places.Count >= men - (NoRoom(r) ?? 0) && ((NoRoom(r) ?? 0) == 0 || arc && sweep > 300 && looksOut), Rows(r) + "; " + Nr(r) + ", the ground was asked " + looks + " times");
                    must(ground, !stand.Any(offGround), stand.Count(p => g.Hole(p.X, p.Y)) + " in the pond, " + stand.Count(p => !g.Hole(p.X, p.Y) && offGround(p)) + " at another height");
                    must(enemy, !stand.Any(p => g.Held(p.X, p.Y, p.Z)), stand.Count(p => g.Held(p.X, p.Y, p.Z)) + " among them, rows " + string.Join(", ", stand.Where(p => g.Held(p.X, p.Y, p.Z)).Select(p => p.Row).Distinct().Take(6)));
                    if (r.Places.Any(p => p.Waits)) must(wait, !r.Places.Any(p => p.Waits && (offGround(p) || g.Held(p.X, p.Y, p.Z))), r.Places.Count(p => p.Waits && offGround(p)) + " on none, " + r.Places.Count(p => p.Waits && g.Held(p.X, p.Y, p.Z)) + " among enemies, of " + r.Places.Count(p => p.Waits));
                    double least = 0.9 * Math.Min(across, deep) - 0.001;
                    must(close, Closest(stand) >= least, N(Closest(stand)) + " m");
                    if (r.Places.Any(p => p.Waits))
                    {
                        must(spot, Closest(r.Places) > 0.1, N(Closest(r.Places)) + " m, " + Rows(r));
                        double least2 = there == null ? Closest(r.Places) : Math.Min(Closest(r.Places), Closest(r.Places, there)); must(apart, least2 >= least, N(least2) + " m, " + Rows(r));
                    }
                    if (there != null) must(takes, Closest(stand, there) >= least, N(Closest(stand, there)) + " m");
                    must(rowsOf, r.Places.GroupBy(p => p.Row).All(x => x.Count() <= r.Places.Count(p => p.Row == 0)) && r.Places.Select(p => p.Row).Distinct().Count() == r.Places.Max(p => p.Row) + 1 && r.Places.Zip(r.Places.Skip(1), (p, q) => q.Row >= p.Row).All(x => x), Rows(r));
                    must(unit, r.Places.All(p => Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) < 0.001 && !double.IsNaN(p.Along + p.X + p.Y + p.Z)), r.Places.Count(p => Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) >= 0.001) + " are none");
                    must(station, r.Places.All(p => p.Station == -1) && r.OtherFloors == 0, "stations " + string.Join(", ", r.Places.Select(p => p.Station).Distinct().Take(4)) + "; " + r.OtherFloors + " on other floors");
                    double[] e0 = line[0], e1 = line[line.Count - 1]; Func<ShapedPlace, bool> atAnEnd = p => Far(p.X, p.Y, e0[0], e0[1]) < 1.6 || Far(p.X, p.Y, e1[0], e1[1]) < 1.6;
                    double off = front.Where(p => !atAnEnd(p)).Select(p => Beside(w, p)).DefaultIfEmpty(0).Max();
                    must(on, front.Count > 0 && off < 0.35, N(off) + " m beside it");
                    if (r.Places.Any(p => p.Waits) && front.Count > 0 && (arc || c.Count <= 3))
                    {
                        // before the front: on the side the nearest man of the front looks to. Past an end or round a corner that can't be told, so it isn't asked there
                        ShapedPlace[] before = r.Places.Where(p => p.Waits).Where(p =>
                        {
                            double[] q = Nearest(w, p.X, p.Y);
                            if (Far(q[0], q[1], e0[0], e0[1]) < 0.4 || Far(q[0], q[1], e1[0], e1[1]) < 0.4 || c.Any(o => Far(o[0], o[1], q[0], q[1]) < 0.4)) return false;
                            ShapedPlace m = front.OrderBy(o => Far(o.X, o.Y, q[0], q[1])).First();
                            return m.Fx * (p.X - q[0]) + m.Fy * (p.Y - q[1]) > 0.1;
                        }).ToArray();
                        must(ahead, before.Length == 0, Lie(before) + "; " + Rows(r));
                    }
                    int max = stand.Select(p => p.Row).DefaultIfEmpty(0).Max();
                    if (max > 0 && there == null) { string bare = Bare(r, line, g, across); must(gap, bare == null, bare); }
                    must(order, stand.Zip(stand.Skip(1), (p, q) => p.Row != q.Row || q.Along > p.Along - 0.001).All(x => x), Rows(r));
                    if (max > 0)
                    {
                        // behind a bend that opens backwards a rank goes wider only when that brings in more men, so there the number of men changes it
                        if (c.Count == 2 || looksOut) {
                        ShapedAsk many = Copy(ask); many.Men = 700; List<ShapedPlace> all = Stand(Plan(many, g)); int short_ = Enumerable.Range(0, max).FirstOrDefault(x => stand.Count(p => p.Row == x) < all.Count(p => p.Row == x) || x == max - 1);
                        must(filled, stand.Count(p => p.Row == short_) >= all.Count(p => p.Row == short_), "row " + short_ + " holds " + stand.Count(p => p.Row == short_) + " of " + all.Count(p => p.Row == short_) + " and there is one behind it: " + Rows(r)); }
                        // his own file and one on each side of it: the man before may stand between two files. Half a metre of water at least: the ground is asked every 0.4 m
                        if (pr > 0) must(foot, !stand.Any(p => p.Row > 0 && new[] { -0.6, 0, 0.6 }.All(b => Enumerable.Range(1, (int)(p.Row * deep / 0.1)).Count(t => g.Hole(p.X + p.Fx * t * 0.1 + p.Fy * b * across, p.Y + p.Fy * t * 0.1 - p.Fx * b * across)) >= 5)), Rows(r));
                    }
                    if (arc && Worst(front, p => FromMiddle(p, 30, 0)) > 0) must(centre, stand.All(p => p.Fx * (p.X - 30) + p.Fy * p.Y > -0.05), stand.Count(p => p.Fx * (p.X - 30) + p.Fy * p.Y <= -0.05) + " are past it, " + Rows(r));
                    if (max == 0 && r.Waiting == 0) must(few, r.Places.Count == men, front.Count + " places for " + men);
                    int[] rows = Enumerable.Range(0, max + 1).Select(x => stand.Count(p => p.Row == x)).ToArray();
                    if (max >= 3) must(third, !Enumerable.Range(3, max - 2).Any(x => x < max && rows[x] * 3 < rows[0]), Rows(r));
                    // the side: only where every way to weigh the pieces gives the same one, clearly
                    double sx = -(e1[1] - e0[1]), sy = e1[0] - e0[0], len = w.Last()[3], gx = 0, gy = 0;
                    foreach (double[] q in w) if (g.Good(q[0], q[1], q[2])) { gx += -q[5] * 0.1; gy += q[4] * 0.1; }
                    double lean = (sx * look[0] + sy * look[1]) / len, lean2 = (gx * look[0] + gy * look[1]) / len;
                    // where the line comes near itself a man may belong to either piece
                    ShapedPlace[] away = front.Where(p => !atAnEnd(p) && c.All(q => Far(q[0], q[1], p.X, p.Y) > 2.5) && w.Count(q => Far(q[0], q[1], p.X, p.Y) < 1) <= 24).ToArray();
                    if (Math.Sqrt(sx * sx + sy * sy) / len > 0.3 && Math.Sqrt(gx * gx + gy * gy) / len > 0.3 && lean * lean2 > 0 && Math.Abs(lean) > 0.1 && Math.Abs(lean2) > 0.1 && away.Length > 0)
                    {
                        double bad = away.Select(p => { double[] q = Nearest(w, p.X, p.Y); return Math.Sign(lean) * (-q[5] * p.Fx + q[4] * p.Fy); }).Min();
                        sided++; must(side, bad > 0.97, "the worst " + N(bad) + ", my look leans by " + N(lean));
                    }
                    if (arc && sweep > 305 && free == w.Count) { rings++; double bad = Worst(front, p => inside ? FromMiddle(p, 30, 0) : ToMiddle(p, 30, 0)); must(ring, bad > 0.9, "I stand " + (inside ? "inside" : "outside") + ", the worst " + N(bad)); }
                    if (k % 3 == 0) must(again, Same(r, Plan(Copy(ask), g)), "another one");
                }
                Say(planned > _lines * 3 / 4 && names.All(n => tried[n] > (n == ahead ? 2 : _lines / 60)), "contract 10: lines by chance over slopes, ponds and enemies: most of them have places, and each rule below is tried on some", planned + " with places, " + nowhere + " without, " + sided + " with a side that is clear, " + rings + " rings, " + waited + " where men wait; the rule tried least: " + tried.Values.Min());
                foreach (string s in names) Say(wrong[s].Count == 0, s + ": in lines by chance", wrong[s].Count == 0 ? "in all " + tried[s] : wrong[s].Count + " of " + tried[s] + " don't: " + string.Join(" | ", wrong[s].Take(3)));
            }

            // ---------- what was settled on Dec 27: no room, whole ranks, files, stretches, a line drawn twice ----------

            private void NoGround()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0)); double[] look = L(0, 1);
                ShapedResult r = Plan(line, 100, look);
                Say(NoRoom(r) == 0 && r.Places.Count >= 100, "battle-shaped.no-room: open ground: NoRoom says that nobody is without ground", Nr(r) + ", " + Rows(r));
                foreach (var (what, men, hole) in new (string, int, Func<double, double, bool>)[]
                {
                    ("a dam a metre wide, water on both sides, and 100 men", 100, (x, y) => !(Math.Abs(y) < 0.5 && x > -0.01 && x < 60.01)),
                    ("a dam with a landing of 20 by 8 m behind it, and 400 men", 400, (x, y) => !(Math.Abs(y) < 0.5 && x > -0.01 && x < 60.01 || y < 0.5 && y > -8 && x > 10 && x < 30))
                })
                {
                    var g = new Ground { Hole = hole }; r = Plan(line, men, look, g); string at = what + ": ";
                    Say(r.Why == null && Front(r).Count >= 60 && r.Places.All(p => g.Good(p.X, p.Y, p.Z)) && Closest(r.Places) >= 0.9 - 0.001, "battle-shaped.no-room: " + at + "whoever has a place has it on ground and for himself", Rows(r) + "; " + r.Places.Count(p => !g.Good(p.X, p.Y, p.Z)) + " on no ground, the nearest two " + N(Closest(r.Places)) + " m apart");
                    Say(r.Places.Count < men && NoRoom(r) == men - r.Places.Count && r.Waiting == r.Places.Count(p => p.Waits), "battle-shaped.no-room: " + at + "whoever finds no ground gets no place and is counted, and he doesn't count as one who waits", r.Places.Count + " places, " + Nr(r) + ", " + r.Waiting + " are said to wait");
                    if (men == 100) continue;   // on the dam every spot is close to a man of the front
                    double empty = 0; for (double x = 0; x <= 60; x += 0.5) for (double y = -8; y <= 0; y += 0.5) if (g.Good(x, y, 5)) empty = Math.Max(empty, r.Places.Select(p => Far(p.X, p.Y, x, y)).DefaultIfEmpty(99).Min());
                    Say(empty < 3, "battle-shaped.no-room: " + at + "nobody goes without a place while ground lies empty", "the emptiest spot is " + N(empty) + " m from the next man");
                }
                r = Plan(line, 40, look, new Ground { Hole = (x, y) => true });
                Say(r.Places.Count == 0 && !string.IsNullOrWhiteSpace(r.Why) && NoRoom(r) == 40, "battle-shaped.no-room: no ground anywhere: a reason, and all forty are counted", Rows(r) + "; " + Nr(r));
            }

            private void RowOrder()
            {
                var strip = new Ground { Hole = (x, y) => y < -0.7 && (x < 9.75 || x > 20.25) };
                foreach (var (what, line, men, look, g) in new[]
                {
                    ("drawn to the right, I look over it", Drawn(P(0, 0), P(60, 0)), 150, L(0, 1), new Ground()), ("drawn to the left, I look over it", Drawn(P(60, 0), P(0, 0)), 150, L(0, 1), new Ground()), ("drawn to the right, I look back over it", Drawn(P(0, 0), P(60, 0)), 150, L(0, -1), new Ground()), ("drawn to the left, I look back over it", Drawn(P(60, 0), P(0, 0)), 150, L(0, -1), new Ground()),
                    ("only a strip behind the front, and men who wait", Drawn(P(0, 0), P(60, 0)), 100, L(0, 1), strip),
                    ("half a ring that looks in", Arc(12, -90, 90), 90, L(-1, 0), new Ground()), ("half a ring that looks in, drawn the other way round", Arc(12, 90, -90), 90, L(-1, 0), new Ground()), ("half a ring that looks out", Arc(12, -90, 90), 70, L(1, 0), new Ground()), ("half a ring that looks out, drawn the other way round", Arc(12, 90, -90), 70, L(1, 0), new Ground())
                })
                {
                    ShapedResult r = Plan(line, men, look, g);
                    int wrong = r.Places.Zip(r.Places.Skip(1), (p, q) => p.Row == q.Row && (q.X - p.X) * (p.Fy + q.Fy) - (q.Y - p.Y) * (p.Fx + q.Fx) < -0.001).Count(x => x);
                    Say(r.Places.Count >= men && wrong == 0, "contract 1, the places: " + what + ": in the list each row stands from left to right as the men see it", wrong + " stand to the left of the one before; " + Rows(r));
                }
            }

            private void LastRank()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0)); double[] look = L(0, 1);
                // room: the metres free behind the front, so the men a rank has room for
                foreach (var (what, room, hole) in new (string, int, Func<double, double, bool>)[] { ("free ground behind", 60, (x, y) => false), ("a pond behind the middle", 36, (x, y) => y < -0.7 && x > 18 && x < 42), ("a pond behind the left third", 40, (x, y) => y < -0.7 && x < 20), ("two ponds behind", 35, (x, y) => y < -0.7 && (x > 10 && x < 20 || x > 35 && x < 50)) })
                {
                    var g = new Ground { Hole = hole }; List<ShapedPlace> full = Stand(Plan(line, 1000, look, g)); int[] holds = Enumerable.Range(0, 4).Select(k => full.Count(p => p.Row == k)).ToArray();
                    var gaps = new List<string>(); var aside = new List<string>();
                    foreach (int men in new[] { holds[0] + 1, holds[0] + 9, holds[0] + 19, holds[0] + holds[1] - 1, holds[0] + holds[1] + 1, holds[0] + holds[1] + 12, holds[0] + holds[1] + holds[2] + 20 })
                    {
                        ShapedResult r = Plan(line, men, look, g); int last = 0, before = 0; while (last < 3 && before + holds[last] < men) before += holds[last++];
                        int[] rows = Enumerable.Range(0, 6).Select(k => Stand(r).Count(p => p.Row == k)).ToArray();
                        if (!rows.Take(last).SequenceEqual(holds.Take(last)) || rows.Skip(last + 1).Any(c => c > 0) || r.Waiting > 0) gaps.Add(men + " men: " + Rows(r));
                        double[] mine = Stand(r).Where(p => p.Row == last).Select(p => p.X).ToArray(), all = full.Where(p => p.Row == last).Select(p => p.X).ToArray();
                        if (mine.Length == 0) { aside.Add(men + " men: nobody in rank " + (last + 1)); continue; }
                        int left = all.Count(x => x < mine.Min() - 0.3), right = all.Count(x => x > mine.Max() + 0.3);
                        if (Math.Abs(left - right) > 1 || all.Length - left - right != mine.Length) aside.Add(men + " men: rank " + (last + 1) + " has " + mine.Length + " between " + N(mine.Min()) + " and " + N(mine.Max()) + ", " + left + " places free to the left of them, " + right + " to the right");
                    }
                    Say(holds.Skip(1).All(h => h >= room - 3), "contract 2, ranks: " + what + ": each rank has places for as many as the ground has room for", string.Join(", ", holds) + ", and behind the front there is room for " + room);
                    Say(holds.All(h => h > 0) && gaps.Count == 0, "contract 2, ranks: " + what + ": every place in a rank is filled before the next begins", gaps.Count == 0 ? "ranks of " + string.Join(", ", holds) : gaps.Count + " of 7: " + string.Join(" | ", gaps.Take(3)));
                    Say(holds.All(h => h > 0) && aside.Count == 0, "contract 2, ranks: " + what + ": a rank that isn't full stands about the middle of the places it has", aside.Count == 0 ? "seven numbers of men" : aside.Count + " of 7: " + string.Join(" | ", aside.Take(3)));
                }
            }

            private void PastCentre()
            {
                foreach (var (r0, turn, men) in new[] { (12.0, 180.0, 400), (9.0, 350.0, 300), (6.0, 90.0, 200), (4.0, 270.0, 100) })
                {
                    ShapedResult r = Plan(Arc(r0, -turn / 2, turn / 2), men, L(1, 0), null, P(0, 0)); List<ShapedPlace> stand = Stand(r);
                    int past = stand.Count(p => p.Fx * p.X + p.Fy * p.Y < -0.05 || p.Row * 1.5 > r0 + 0.05);
                    Say(stand.Count > 0 && stand.Max(p => p.Row) >= 2 && past == 0, "contract 2, ranks: an arc of " + N(turn) + " degrees and " + N(r0) + " m that looks out, " + men + " men: no rank goes past its centre", past + " men past it, " + Rows(r));
                }
            }

            private void OnFoot()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0));
                foreach (var (what, free, g) in new[]
                {
                    // free: how many ranks stand before it
                    ("a ditch half a metre wide between the first and the second rank", 1, new Ground { Hole = (x, y) => y < -0.5 && y > -1 && x > 20 && x < 40 }), ("a ditch half a metre wide between the second and the third rank", 2, new Ground { Hole = (x, y) => y < -2 && y > -2.5 && x > 20 && x < 40 }),
                    ("a wall 0.3 m thick", 1, new Ground { Hole = (x, y) => y < -0.6 && y > -0.9 && x > 20 && x < 40, Wall = (ax, ay, bx, by) => (ay + 0.75) * (by + 0.75) < 0 && (ax + bx) / 2 > 20 && (ax + bx) / 2 < 40 }),
                    ("a wall that only IShapedGround.Free tells of, with ground right on both sides", 1, new Ground { Wall = (ax, ay, bx, by) => (ay + 0.75) * (by + 0.75) < 0 && (ax + bx) / 2 > 20 && (ax + bx) / 2 < 40 })
                })
                {
                    ShapedResult r = Plan(line, 260, L(0, 1), g); int behind = Stand(r).Count(p => p.Row >= free && p.X > 21 && p.X < 39), next = Stand(r).Count(p => p.Row == free && (p.X < 19 || p.X > 41));
                    Say(Front(r).Count >= 60 && behind == 0, "battle-shaped.first-obstacle: " + what + ", behind the middle third: nobody stands behind it in a rank", behind + " do, " + Rows(r) + "; the ranks behind it: " + Lie(Stand(r).Where(p => p.Row >= free && p.X > 21 && p.X < 39)));
                    Say(next >= 36 && (free == 1 || Stand(r).Count(p => p.Row == 1 && p.X > 21 && p.X < 39) >= 16), "battle-shaped.first-obstacle: " + what + ", behind the middle third: before it and beside it the ranks go on", next + " beside it, " + Rows(r));
                }
                var edge = new Ground { Floors = (x, y) => new[] { y < -2 ? 2.0 : 5 } };
                ShapedResult e = Plan(line, 200, L(0, 1), edge);
                Say(Stand(e).Count > 100 && Stand(e).All(p => p.Z > 4.9), "contract 2, ranks: behind the second rank the ground drops three metres: no rank stands down there, for there is no way on foot from the man before", Stand(e).Count(p => p.Z < 4.9) + " do, " + Rows(e));
                var low = new Ground { Wall = (ax, ay, bx, by) => (ay + 0.75) * (by + 0.75) < 0 && (ax + bx) / 2 > 20 && (ax + bx) / 2 < 40, Top = 5.5 };
                ShapedResult o = Plan(line, 260, L(0, 1), low); int over = Stand(o).Count(p => p.Row >= 1 && p.X > 21 && p.X < 39);
                Say(over >= 48, "contract 2, ranks: stones half a metre high behind the middle third: Free is asked 0.8 m above the feet, so they are no obstacle, and the ranks stand behind them", over + " do, " + Rows(o));
            }

            private static List<ShapedPlace> Others(params (double, double)[] stretches) => stretches.SelectMany(a => Enumerable.Range(0, (int)Math.Round(a.Item2 - a.Item1) + 1).Select(i => new ShapedPlace { X = a.Item1 + i, Y = 0, Z = 5, Fy = 1, Station = -1, Along = a.Item1 + i })).ToList();

            private void Stretches()
            {
                List<double[]> line = Drawn(P(0, 0), P(60, 0)); double[] look = L(0, 1); const string id = "battle-shaped.taken-line: ";
                ShapedResult r = Plan(line, 19, look, taken: Others((0, 20), (22.5, 39.5)));
                Say(r.Places.Count >= 19 && !Front(r).Any(p => p.X > 20 && p.X < 22.5), id + "two and a half metres free between their men have room for one of mine: nobody goes in there", Front(r).Count(p => p.X > 20 && p.X < 22.5) + " did, " + Rows(r));
                Say(Front(r).Count == 19 && Front(r).All(p => p.X > 40.3), id + "beside it twenty metres are free: all nineteen of mine stand there at the front", Front(r).Count(p => p.X > 40.3) + " of 19, " + Rows(r));
                r = Plan(line, 10, look, taken: Others((0, 20), (24, 60)));
                Say(Front(r).Count >= 2 && Front(r).Count <= 3 && Front(r).All(p => p.X > 20.8 && p.X < 23.2), id + "four metres free between their men have room for two or three: mine stand there", string.Join("; ", Front(r).Select(p => N(p.X))) + "; " + Rows(r));
                r = Plan(line, 21, look, taken: Others((0, 20), (24, 40)));
                Say(Front(r).Count == 21 && r.Places.Count == 21, id + "stretches of four and of twenty metres are free, and I have 21 men: no second rank while the front has room", Rows(r));
                r = Plan(line, 40, look, across: 1.5, taken: Others((0, 30))); double[] s = Front(r).Select(p => p.X).OrderBy(x => x).ToArray(), steps = s.Skip(1).Select((x, i) => x - s[i]).ToArray();
                Say(s.Length >= 19 && steps.All(x => x > 1.34 && x < 1.66) && Closest(r.Places, Others((0, 30))) >= 1.35 - 0.001, id + "their men stand a metre apart, mine a metre and a half: mine keep their own spacing in the half that is left", (steps.Length == 0 ? "nobody there" : s.Length + " from " + N(s[0]) + " on, " + N(steps.Min()) + " to " + N(steps.Max()) + " m apart") + "; " + Rows(r));
                r = Plan(line, 10, look, taken: Others((0, 30))); s = Front(r).Select(p => p.X).OrderBy(x => x).ToArray(); steps = s.Skip(1).Select((x, i) => x - s[i]).ToArray();
                Say(s.Length == 10 && s[0] > 30.8 && s[0] < 31.9 && s[9] > 59.4 && steps.All(x => Math.Abs(x - 29 / 9.0) < 0.5), "battle-shaped.fewer: ten men and half the line left by another formation: they stand evenly over that half", string.Join("; ", s.Select(N)) + "; " + Rows(r));
            }

            private void DrawnTwice()
            {
                double[] look = L(0, 1); ShapedResult once = Plan(Drawn(P(0, 0), P(40, 0)), 80, look);
                foreach (var (what, line) in new[]
                {
                    ("six metres back and on again", Drawn(P(0, 0), P(20, 0), P(14, 0), P(40, 0))), ("back and on again, twice", Drawn(P(0, 0), P(12, 0), P(5, 0), P(30, 0), P(22, 0), P(40, 0))), ("all the way back to where it began", Drawn(P(0, 0), P(40, 0), P(0, 0))), ("back and on again, ten centimetres beside the first way", Drawn(P(0, 0), P(20, 0), P(14, 0.1), P(40, 0)))
                })
                {
                    ShapedResult r = Plan(line, 80, look); double off = r.Places.Count == 0 ? 99 : once.Places.Select(p => r.Places.Min(q => Far(p.X, p.Y, q.X, q.Y))).DefaultIfEmpty(99).Max();
                    Say(Stand(r).GroupBy(p => p.Row).Select(k => k.Count()).SequenceEqual(Stand(once).GroupBy(p => p.Row).Select(k => k.Count())) && off < 0.55, "contract 2, drawn twice: the mouse goes " + what + ": the same ranks as along the line drawn once", Rows(r) + " against " + Rows(once) + ", at most " + N(off) + " m apart");
                    Say(Worst(r.Places, 0, 1) > 0.98 && r.Places.All(p => p.Y < 0.3), "contract 2, drawn twice: the mouse goes " + what + ": everybody looks to my side, and nobody stands before the front", "the worst " + N(Worst(r.Places, 0, 1)) + ", " + r.Places.Count(p => p.Y >= 0.3) + " before it");
                    Say(Math.Abs(r.Length - 40) < 1 && Math.Abs(r.Stands - 40) < 1.5, "contract 2, drawn twice: the mouse goes " + what + ": the metres count once", N(r.Length) + " long, " + N(r.Stands) + " to stand on");
                }
            }

            private void EveryEnd()
            {
                var walls = new Ground { Hole = (x, y) => x < 0 || x > 40 };
                foreach (int men in new[] { 12, 60 })
                {
                    var open = new List<string>(); double[] offs = Enumerable.Range(1, 14).Select(i => i * 0.1).Concat(new[] { 1.45, 1.49 }).ToArray();
                    foreach (double off in offs)
                    {
                        List<ShapedPlace> f = Front(Plan(Drawn(P(off, 0), P(40 - off, 0)), men, L(0, 1), walls)); double a = f.Select(p => p.X).DefaultIfEmpty(99).Min(), b = 40 - f.Select(p => p.X).DefaultIfEmpty(-99).Max();
                        // the line is filled a metre from man to man, so the last one may stand up to his own metre from the wall
                        if (a > 1.005 || b > 1.005) open.Add("ends " + N(off) + " m from it: the outermost " + N(a) + " and " + N(b));
                    }
                    Say(open.Count == 0, "contract 2, a ring: " + men + " men: the ends close up to a wall for every distance below 1.5 m", open.Count == 0 ? offs.Length + " distances" : open.Count + " of " + offs.Length + " don't: " + string.Join(" | ", open.Take(4)));
                }
                List<ShapedPlace> far = Front(Plan(Drawn(P(1.6, 0), P(38.4, 0)), 60, L(0, 1), walls));
                Say(far.Count > 0 && far.Min(p => p.X) > 1.5 && far.Max(p => p.X) < 38.5, "contract 2, a ring: the ends lie 1.6 m from a wall: the line stays as I drew it", N(far.Select(p => p.X).DefaultIfEmpty(0).Min()) + " to " + N(far.Select(p => p.X).DefaultIfEmpty(0).Max()));
            }

            /// <summary>The share one formation has of a line whose side is settled.</summary>
            private static ShapedAsk Share(ShapedAsk whole, List<double[]> part, int men) { ShapedAsk a = Copy(whole); a.Line = part; a.Men = men; return a; }

            private void OneLook()
            {
                const string id = "battle-shaped.one-look: ";
                // 60 m and 20 m round a corner: my look leans to the left of both together, and to the right of the short one alone
                List<double[]> corner = Drawn(P(0, 0), P(60, 0), P(60, 20)), first = Drawn(P(0, 0), P(60, 0)), second = Drawn(P(60, 0), P(60, 20));
                foreach (bool back in new[] { false, true })
                {
                    ShapedAsk whole = Ask(back ? Back(corner) : corner, 120, L(1, 0.5)); string fault = Settle(whole, new Ground()), at = "a line round a corner, drawn " + (back ? "from its short end" : "from its long end") + ", shared by two formations: ";
                    ShapedAsk one = Share(whole, back ? Back(first) : first, 70), two = Share(whole, back ? Back(second) : second, 40);
                    double a = Worst(Plan(one).Places, 0, 1), b = Worst(Plan(two).Places, -1, 0);
                    Say(fault == null && a > 0.98 && b > 0.98, id + at + "both keep the side settled for all of it, also the one on the short piece, which would turn round by itself", fault ?? N(a) + " and " + N(b));
                    ShapedAsk anew = Copy(two); anew.Look = L(-1, -0.5); anew.From = P(80, 40); anew.Men = 25;
                    double c = Worst(Plan(anew).Places, -1, 0);
                    Say(fault == null && c > 0.98, id + at + "the share is laid anew, and I look somewhere else by then: its men keep the side", fault ?? N(c));
                }
                foreach (bool inside in new[] { true, false })
                {
                    ShapedAsk ring = Ask(Arc(12, 0, 350), 90, L(1, 0), inside ? P(2, 1) : P(30, 0)); string fault = Settle(ring, new Ground()); var wrong = new List<string>();
                    foreach (double begin in new[] { 0.0, 90, 180, 260 })
                    {
                        double w = Worst(Plan(Share(ring, Arc(12, begin, begin + 90), 25)).Places, p => inside ? FromMiddle(p) : ToMiddle(p));
                        if (w < 0.97) wrong.Add("from " + N(begin) + " degrees on: " + N(w));
                    }
                    Say(fault == null && wrong.Count == 0, id + "a ring shared by four formations, I stand " + (inside ? "in it: each looks out" : "outside: each looks in") + ", though a quarter alone would go by my look", fault ?? (wrong.Count == 0 ? "four quarters" : string.Join("; ", wrong)));
                }
                ShapedAsk along = Ask(Drawn(P(0, 0), P(60, 0)), 80, L(1, 0)); string bad = Settle(along, new Ground());
                double l = Worst(Plan(Share(along, Drawn(P(0, 0), P(30, 0)), 40)).Places, 0, -1), r = Worst(Plan(Share(along, Drawn(P(30, 0), P(60, 0)), 40)).Places, 0, -1);
                Say(bad == null && l > 0.995 && r > 0.995, id + "a line straight along my look, shared by two formations: both look to the right of it", bad ?? N(l) + " and " + N(r));
                ShapedAsk plain = Ask(corner, 100, L(1, 0.5)), settled = Copy(plain); bad = Settle(settled, new Ground());
                Say(bad == null && Same(Plan(plain), Plan(settled)), id + "a line I don't share: it makes no difference whether its side was settled before", bad ?? Rows(Plan(settled)) + " against " + Rows(Plan(plain)));
            }

            private void BehindABend()
            {
                double[] look = L(1, 0);
                // the ends of the arc lie at x = -6, those of the line round two corners at x = 0: what lies farther left is behind the whole line
                foreach (var (what, line, end, within) in new (string, List<double[]>, double, Func<double, double, bool>)[]
                {
                    ("an arc of 240 degrees that looks out", Arc(12, -120, 120), -6, (x, y) => Far(x, y, 0, 0) < 12.1), ("a line round two corners that looks out", Drawn(P(0, 0), P(25, 0), P(25, 25), P(0, 25)), 0, (x, y) => x < 25.1 && y > -0.1 && y < 25.1)
                })
                {
                    int holds = Stand(Plan(line, 700, look, null, P(0, 5))).Count;
                    ShapedResult r = Plan(line, holds + 10, look, null, P(0, 5)); List<ShapedPlace> waits = r.Places.Where(p => p.Waits).ToList();
                    // a spot between the ends with a metre and a half to everybody would have been free for one who waits farther out
                    double room = 0; string spot = ""; for (double x = end + 1; x < 25; x += 0.5) for (double y = -12; y < 25; y += 0.5) if (within(x, y)) { double d = r.Places.Select(p => Far(p.X, p.Y, x, y)).DefaultIfEmpty(99).Min(); if (d > room && Beside(Walk(line), new ShapedPlace { X = x, Y = y }) > 1.4) { room = d; spot = N(x) + "/" + N(y); } }
                    Say(holds > 100 && waits.Count > 0 && (waits.All(p => p.X > end - 0.1 && within(p.X, p.Y)) || room < 2), "battle-shaped.behind-a-bend: " + what + ", ten men more than its ranks hold: the ground between its ends fills first", "those who wait: " + Lie(waits) + "; the emptiest spot between the ends is " + N(room) + " m from everybody, at " + spot + "; " + Rows(r));
                    r = Plan(line, holds + 150, look, null, P(0, 5)); int looks = _looks; waits = r.Places.Where(p => p.Waits).ToList();
                    Say(r.Places.Count >= holds + 150, "battle-shaped.behind-a-bend: " + what + ", 150 men more than its ranks hold: when it is full the ground farther out counts, and each has a place", Rows(r) + "; the ground was asked " + looks + " times");
                    Say(waits.Count > 0 && waits.All(p => p.X < end + 0.1 || within(p.X, p.Y)), "contract 2, no room: " + what + ", 150 men more than its ranks hold: nobody waits before the front", waits.Count(p => p.X >= end + 0.1 && !within(p.X, p.Y)) + " do; " + Lie(waits));
                    Say(Closest(r.Places) >= 0.9 - 0.001, "contract 2, whoever waits: " + what + ", 150 men more than its ranks hold: no two closer than 0.9 of a metre", N(Closest(r.Places)) + " m");
                }
            }

            private void StayTogether()
            {
                foreach (var (r0, turn, men) in new[] { (6.0, 180.0, 150), (4.0, 270.0, 90) })
                {
                    ShapedResult r = Plan(Arc(r0, -turn / 2, turn / 2), men, L(-1, 0), null, P(40, 0)); double widest = 0; int at = 0;
                    foreach (IGrouping<int, ShapedPlace> row in Stand(r).GroupBy(p => p.Row))
                    {
                        ShapedPlace[] a = row.OrderBy(p => Math.Atan2(p.Y, p.X)).ToArray();
                        for (int i = 1; i < a.Length; i++) { double d = Far(a[i].X, a[i].Y, a[i - 1].X, a[i - 1].Y); if (d > widest) { widest = d; at = row.Key; } }
                    }
                    Say(r.Places.Count >= men && widest > 0 && widest < 2.3, "battle-shaped.stay-together: an arc of " + N(turn) + " degrees and " + N(r0) + " m that looks in, " + men + " men: behind it nobody stands farther than about two metres from the next man of his rank", "the widest gap is " + N(widest) + " m, in rank " + (at + 1) + "; " + Rows(r));
                }
            }

            /// <summary>
            /// A stand-in of my own for the places, only for straight lines along y = 0 and for arcs round 0/0: right by the contract, or with one fault. It shows that the checks above can be kept,
            /// and that each notices its fault, also as long as the build doesn't keep them yet.
            /// </summary>
            private static ShapedResult Own(ShapedAsk q, Ground g, string fault)
            {
                double across = fault == "mine take the others' spacing" ? 1 : q.Across, deep = q.Deep, least = 0.9 * Math.Min(q.Across, deep), r0 = Far(q.Line[0][0], q.Line[0][1], 0, 0), lo, hi, drawn = 0;
                bool flat = q.Line.All(p => Math.Abs(p[1]) <= 0.2), outward = false;
                for (int i = 1; i < q.Line.Count; i++) drawn += Far(q.Line[i][0], q.Line[i][1], q.Line[i - 1][0], q.Line[i - 1][1]);
                if (flat) { lo = q.Line.Min(p => p[0]); hi = q.Line.Max(p => p[0]); }
                else
                {
                    double a = Math.Atan2(q.Line[0][1], q.Line[0][0]), first = a, turn = q.Line[0][0] * (q.Line[1][1] - q.Line[0][1]) - q.Line[0][1] * (q.Line[1][0] - q.Line[0][0]) > 0 ? 1 : -1;
                    lo = r0 * (turn > 0 ? first : first - drawn / r0); hi = lo + drawn; double middle = (lo + hi) / 2 / r0;
                    outward = drawn / r0 > Rad(300) ? q.From == null || Far(q.From[0], q.From[1], 0, 0) < r0 : q.Look[0] * Math.Cos(middle) + q.Look[1] * Math.Sin(middle) > 0;
                }
                double side = flat ? q.Look[1] >= 0 ? 1 : -1 : outward ? -1 : 1, length = hi - lo;   // side: 1 where the men's right hand is where the metres grow
                if (flat && fault == "a piece drawn twice counts twice") { hi = lo + drawn; length = drawn; }
                Func<double, double, double[]> at = (s, back) => flat ? new[] { s, -side * back, 0, side } : new[] { (r0 + (outward ? -back : back)) * Math.Cos(s / r0), (r0 + (outward ? -back : back)) * Math.Sin(s / r0), (outward ? 1 : -1) * Math.Cos(s / r0), (outward ? 1 : -1) * Math.Sin(s / r0) };
                double reach = fault == "the ends close up only below 1.3 m" ? 1.3 : fault == "the ends go on up to 2 m" ? 2 : 1.5; bool alone = fault == "nobody gets a place behind the front";
                if (flat) foreach (int end in new[] { -1, 1 }) for (double d = 0.005; d < reach; d += 0.005) if (!g.Stand((end < 0 ? lo : hi) + end * d, 0, 5, out _)) { if (end < 0) lo -= d - 0.005; else hi += d - 0.005; break; }
                var placed = new List<ShapedPlace>(); IList<ShapedPlace> others = q.Taken ?? new List<ShapedPlace>();
                Func<double, double, bool> free = (x, y) => g.Good(x, y, 5) && others.All(o => Far(o.X, o.Y, x, y) >= least);
                var runs = new List<double[]>(); int n = (int)Math.Round((hi - lo) / 0.05);
                for (int i = 0; i <= n; i++) { double s = lo + (hi - lo) * i / Math.Max(1, n); double[] p = at(s, 0); if (!free(p[0], p[1])) continue; if (runs.Count > 0 && s - runs[runs.Count - 1][1] < 0.06) runs[runs.Count - 1][1] = s; else runs.Add(new[] { s, s }); }
                if (others.Count > 0 && fault != "a man goes in between the others") runs.RemoveAll(a => a[1] - a[0] < (fault == "a stretch of four metres is passed over" ? 5 : across - 0.01));
                List<double> files = runs.SelectMany(a => Enumerable.Range(0, (int)Math.Floor((a[1] - a[0]) / across + 0.001) + 1).Select(i => a[0] + i * across)).ToList();
                Action<double, int, double> put = (s, row, z) => { double[] p = at(s, row * deep); placed.Add(new ShapedPlace { X = p[0], Y = p[1], Z = z, Fx = p[2], Fy = p[3], Row = row, Station = -1, Along = side > 0 ? s - lo : hi - s }); };
                if (files.Count > q.Men && fault == "few men stand at one end") foreach (double s in files.Take(q.Men)) put(s, 0, 5);
                else if (files.Count > q.Men)
                {
                    double all = runs.Sum(a => a[1] - a[0]);
                    for (int i = 0; i < q.Men; i++) { double t = q.Men == 1 ? all / 2 : all * i / (q.Men - 1); foreach (double[] a in runs) { if (t <= a[1] - a[0] + 1e-6 || a == runs[runs.Count - 1]) { put(a[0] + t, 0, 5); break; } t -= a[1] - a[0]; } }
                }
                else foreach (double s in files) put(s, 0, 5);
                Func<double, int, double> way = (s, row) =>   // the height he stands at, or none
                {
                    double z = 5; double[] was = at(s, 0);
                    if (fault == "a file goes on behind an obstacle") { double[] e = at(s, row * deep); return g.Stand(e[0], e[1], 5, out z) || g.Stand(e[0], e[1], 2, out z) ? z : double.NaN; }
                    for (int t = 1; t <= (int)Math.Round(row * deep / 0.1); t++) { double[] p = at(s, t * 0.1); if (!g.Stand(p[0], p[1], z, out double next) || !g.Free(was[0], was[1], z + 1, p[0], p[1], next + 1)) return double.NaN; z = next; was = p; }
                    return z;
                };
                for (int row = 1; row < 60 && placed.Count < q.Men && files.Count > 0 && !alone; row++)
                {
                    if (!flat && outward && r0 - row * deep <= 0 && fault != "ranks go on past the centre") break;
                    var can = new List<double>();
                    foreach (double s in files) { if (double.IsNaN(way(s, row))) continue; double[] p = at(s, row * deep); if (can.All(o => { double[] k = at(o, row * deep); return Far(k[0], k[1], p[0], p[1]) >= least; }) && placed.All(o => Math.Abs(o.Z - 5) > 9 || Far(o.X, o.Y, p[0], p[1]) >= least) && others.All(o => Far(o.X, o.Y, p[0], p[1]) >= least)) can.Add(s); }
                    int rest = q.Men - placed.Count; bool half = fault == "a rank begins before the one before it is full";
                    if (fault != "ranks go on past the centre" && (can.Count == 0 || row >= 3 && can.Count * 3 < files.Count)) break;
                    if (rest < can.Count && fault == "the last men stand about the middle of the whole line") can = files.Skip((files.Count - rest) / 2).Take(rest).Where(can.Contains).ToList();
                    else if (rest < can.Count || half) { int take = Math.Min(rest, half ? (can.Count * 2 + 2) / 3 : can.Count); can = can.Skip((can.Count - take) / 2).Take(take).ToList(); }
                    foreach (double s in can) put(s, row, way(s, row));
                }
                int front = Math.Max(1, placed.Count(p => p.Row == 0)), after = placed.Count == 0 ? 0 : placed.Max(p => p.Row) + 1; var wait = new List<ShapedPlace>();
                for (int k = 0; k < 60 && placed.Count + wait.Count < q.Men && !alone; k++)
                    for (double x = flat ? lo : -60; x <= (flat ? hi : -25) && placed.Count + wait.Count < q.Men; x += 1)
                    {
                        double y = flat ? -side * (deep + k) : k - 30;
                        if (free(x, y) && placed.All(o => Far(o.X, o.Y, x, y) >= least) && wait.All(o => Far(o.X, o.Y, x, y) >= least)) wait.Add(new ShapedPlace { X = x, Y = y, Z = 5, Fx = flat ? 0 : at((lo + hi) / 2, 0)[2], Fy = flat ? side : at((lo + hi) / 2, 0)[3], Waits = true, Station = -1 });
                    }
                int without = q.Men - placed.Count - wait.Count;
                if (without > 0 && placed.Count > 0 && fault == "whoever finds no room shares the middle") for (; without > 0; without--) wait.Add(new ShapedPlace { X = (lo + hi) / 2, Y = 0, Z = 5, Fy = side, Waits = true, Station = -1 });
                for (int i = 0; i < wait.Count; i++) wait[i].Row = after + i / front;
                if (fault == "a man on a piece drawn twice looks back") placed[0].Fy = -placed[0].Fy;
                int turned = fault == "each row stands from right to left" ? -1 : 1;
                var a1 = new ShapedResult
                {
                    Places = placed.OrderBy(p => p.Row).ThenBy(p => turned * p.Along).Concat(wait.OrderBy(p => p.Row).ThenBy(p => turned * (p.X * p.Fy - p.Y * p.Fx))).ToList(), Length = length, Stands = length, Waiting = wait.Count, Why = placed.Count + wait.Count == 0 ? "nobody can stand there" : null
                };
                Without.Add(a1, fault == "whoever finds no room isn't counted" ? 0 : without);
                return a1;
            }

            // ---------- do the checks bite? ----------

            /// <summary>The same checks on answers I spoil on purpose: in each part named with a fault a check must fail that doesn't fail without it.</summary>
            internal static void TryTheChecks(Action<bool, string> check)
            {
                Func<ShapedAsk, IShapedGround, ShapedResult> real = (a, g) => ShapedLine.Plan(a, g, null);
                Func<ShapedAsk, Action<ShapedAsk>, ShapedAsk> with = (a, change) => { ShapedAsk b = Copy(a); change(b); return b; };
                Func<ShapedAsk, IShapedGround, Action<ShapedResult, ShapedAsk>, ShapedResult> spoil = (a, g, change) => { ShapedResult r = real(a, g); if (r?.Places != null && r.Places.Count > 0) change(r, a); return r; };
                Func<IShapedGround, Ground> its = g => (Ground)g;
                int calls = 0; ShapedResult last = null;
                var faults = new (string, Func<ShapedAsk, IShapedGround, ShapedResult>, Func<OpenLines, Action[]>)[]
                {
                    ("the way I drew decides the side", (a, g) => real(with(a, b => { if (b.Line != null && b.Line.Count > 1) b.Look = new[] { -(b.Line[1][1] - b.Line[0][1]), b.Line[1][0] - b.Line[0][0] }; }), g), t => new Action[] { t.Side, t.SideOfBends, t.Arcs }),
                    ("they look the other way", (a, g) => real(with(a, b => b.Look = new[] { -b.Look[0], -b.Look[1] }), g), t => new Action[] { t.Side, t.Breach, t.Ranks, t.RanksOfRings }),
                    ("every man finds his side by himself", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) if (p.Fx * q.Look[0] + p.Fy * q.Look[1] < 0) { p.Fx = -p.Fx; p.Fy = -p.Fy; } }), t => new Action[] { t.SideOfBends, t.Arcs, t.ByChance }),
                    ("my place counts for nothing in a ring", (a, g) => real(with(a, b => b.From = null), g), t => new Action[] { t.Rings, t.OddRings }),
                    ("my place decides in every bend", (a, g) => spoil(a, g, (r, q) => { if (q.From == null) return; foreach (ShapedPlace p in r.Places) if (p.Fx * (p.X - q.From[0]) + p.Fy * (p.Y - q.From[1]) < 0) { p.Fx = -p.Fx; p.Fy = -p.Fy; } }), t => new Action[] { t.Side, t.Arcs }),
                    ("one man looks askew", (a, g) => spoil(a, g, (r, q) => { ShapedPlace p = r.Places[r.Places.Count / 2]; double x = p.Fx; p.Fx = 0.8 * x - 0.6 * p.Fy; p.Fy = 0.6 * x + 0.8 * p.Fy; }), t => new Action[] { t.Straight, t.Rings, t.RanksOfRings }),
                    ("ponds aren't seen", (a, g) => real(a, new Ground { Floors = its(g).Floors, Enemy = its(g).Enemy }), t => new Action[] { t.Ponds, t.RanksEnd, t.ByChance }),
                    ("enemies aren't seen", (a, g) => real(a, new Ground { Floors = its(g).Floors, Hole = its(g).Hole }), t => new Action[] { t.Enemies, t.ByChance }),
                    ("enemies count on every floor", (a, g) => real(a, new Ground { Floors = its(g).Floors, Hole = its(g).Hole, Enemy = (x, y, z) => its(g).Floors(x, y).Any(f => its(g).Enemy(x, y, f)) }), t => new Action[] { t.Enemies }),
                    ("places others hold aren't seen", (a, g) => real(with(a, b => b.Taken = null), g), t => new Action[] { t.Taken, t.ByChance }),
                    ("places others hold count on every floor", (a, g) => real(with(a, b => b.Taken = b.Taken?.Select(p => new ShapedPlace { X = p.X, Y = p.Y, Z = b.Line[0][2] }).ToList()), g), t => new Action[] { t.Taken }),
                    ("they stand a tenth too close", (a, g) => real(with(a, b => { b.Across *= 0.88; b.Deep *= 0.88; }), g), t => new Action[] { t.Spacing, t.Riders, t.ByChance }),
                    ("two men a little too close", (a, g) => spoil(a, g, (r, q) => { if (r.Places.Count > 5) { r.Places[4].X += (r.Places[3].X - r.Places[4].X) * 0.15; r.Places[4].Y += (r.Places[3].Y - r.Places[4].Y) * 0.15; } }), t => new Action[] { t.Spacing, t.Bends }),
                    ("the ranks half as deep again", (a, g) => real(with(a, b => b.Deep *= 1.5), g), t => new Action[] { t.Ranks, t.RanksOfRings, t.Breach }),
                    ("one man has no place", (a, g) => spoil(a, g, (r, q) => { while (r.Places.Count >= q.Men && r.Places.Count > 0) r.Places.RemoveAt(r.Places.Count - 1); }), t => new Action[] { t.Ranks, t.Fewer, t.Odd, t.Spacing, t.ByChance }),
                    ("a gap of three men in the front", (a, g) => spoil(a, g, (r, q) => { List<ShapedPlace> f = Front(r).OrderBy(p => p.Along).ToList(); if (f.Count > 15) foreach (ShapedPlace p in f.Skip(5).Take(3)) r.Places.Remove(p); }), t => new Action[] { t.Straight, t.Bends, t.Ponds, t.ByChance }),
                    ("the front stands half a metre beside the line", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) { p.X += 0.5 * p.Fx; p.Y += 0.5 * p.Fy; } }), t => new Action[] { t.Straight, t.Bends, t.ByChance }),
                    ("the list isn't in the order of the rows", (a, g) => spoil(a, g, (r, q) => r.Places.Reverse()), t => new Action[] { t.Ranks, t.ByChance }),
                    ("few men stand crowded at one end", (a, g) => spoil(a, g, (r, q) => { List<ShapedPlace> f = Front(real(with(q, b => b.Men = 1000), g)); if (q.Men < f.Count) r.Places = f.OrderBy(p => p.Along).Take(q.Men).ToList(); }), t => new Action[] { t.Fewer }),
                    ("the ends stay where I drew them", (a, g) => spoil(a, g, (r, q) => { List<double[]> w = Walk(q.Line); r.Places.RemoveAll(p => p.Row == 0 && Beside(w, p) > 0.15); }), t => new Action[] { t.Ends, t.Breach }),
                    ("the ranks never end", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) p.Waits = false; r.Waiting = 0; }), t => new Action[] { t.RanksEnd }),
                    ("nobody is told who waits", (a, g) => spoil(a, g, (r, q) => r.Waiting = 0), t => new Action[] { t.RanksEnd, t.Sums }),
                    ("what the enemy holds is counted as left out", (a, g) => spoil(a, g, (r, q) => { r.LeftOut += r.Held; r.Held = 0; }), t => new Action[] { t.Enemies }),
                    ("the metres don't add up", (a, g) => spoil(a, g, (r, q) => r.Stands -= 2), t => new Action[] { t.Straight, t.Sums, t.ByChance }),
                    ("a roof counts as a floor", (a, g) => real(a, new Ground { Floors = (x, y) => its(g).Floors(x, y).Concat(new[] { 9.5, 15 }).ToArray(), Hole = its(g).Hole }), t => new Action[] { t.Roofs }),
                    ("the men stand as high as the cursor", (a, g) => spoil(a, g, (r, q) => { List<double[]> w = Walk(q.Line); foreach (ShapedPlace p in r.Places) p.Z = Nearest(w, p.X, p.Y)[2]; }), t => new Action[] { t.Heights, t.Roofs, t.Hillside }),
                    ("a stair is left out in the open", (a, g) => spoil(a, g, (r, q) => { int n = r.Places.RemoveAll(p => Math.Abs(its(g).Floors(p.X + 0.5, p.Y).Last() - its(g).Floors(p.X - 0.5, p.Y).Last()) > 0.6); r.LeftOut += n; r.Stands -= n; }), t => new Action[] { t.Stairs }),
                    ("the men on the steps all stand at one height", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) if (p.Z > 5.2) p.Z = 8; }), t => new Action[] { t.Stairs }),
                    ("whoever finds no room is sent over the river", (a, g) => spoil(a, g, (r, q) => { if (its(g).Hole(-500, -3) && its(g).Hole(500, -3)) r.Places.Add(new ShapedPlace { X = 30, Y = -40, Z = 5, Fy = 1, Waits = true, Station = -1, Row = r.Places.Last().Row + 1 }); }), t => new Action[] { t.RanksEnd }),
                    ("each share finds its side by itself", (a, g) => real(with(a, b => typeof(ShapedAsk).GetField("Side", Any)?.SetValue(b, null)), g), t => new Action[] { t.OneLook }),
                    ("a line along my look looks to its left", (a, g) => spoil(a, g, (r, q) => { if (r.Places.All(p => Math.Abs(p.Fx * q.Look[0] + p.Fy * q.Look[1]) < 0.01)) foreach (ShapedPlace p in r.Places) { p.Fx = -p.Fx; p.Fy = -p.Fy; } }), t => new Action[] { t.Side, t.OneLook }),
                    ("what only Free tells of is no obstacle", (a, g) => real(a, new Ground { Floors = its(g).Floors, Hole = its(g).Hole, Enemy = its(g).Enemy }), t => new Action[] { t.OnFoot }),
                    ("whatever is solid is an obstacle, however low", (a, g) => real(a, new Ground { Floors = its(g).Floors, Hole = its(g).Hole, Enemy = its(g).Enemy, Wall = its(g).Wall }), t => new Action[] { t.OnFoot }),
                    ("one who waits stands level with the front", (a, g) => spoil(a, g, (r, q) => { ShapedPlace f = r.Places.FirstOrDefault(p => p.Waits); if (f != null) f.Y = -0.6; }), t => new Action[] { t.RanksEnd, t.Taken }),
                    ("whoever finds no room behind a bend gets no place", (a, g) => spoil(a, g, (r, q) => r.Places.RemoveAll(p => p.Waits)), t => new Action[] { t.BehindABend }),
                    ("those who wait go far out first", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) if (p.Waits) p.X -= 60; }), t => new Action[] { t.BehindABend }),
                    ("every other man of a rank is missing", (a, g) => spoil(a, g, (r, q) => { int n = 0; r.Places.RemoveAll(p => p.Row > 1 && !p.Waits && n++ % 2 == 1); }), t => new Action[] { t.StayTogether, t.Ranks }),
                    ("one who waits stands outside the ring", (a, g) => spoil(a, g, (r, q) => { if (Math.Abs(Far(q.Line[0][0], q.Line[0][1], 0, 0) - 9) < 0.1) r.Places.Add(new ShapedPlace { X = 30, Y = 0, Z = 5, Fx = 1, Waits = true, Station = -1, Row = r.Places.Last().Row + 1 }); }), t => new Action[] { t.RanksEnd }),
                    ("a slope before archers counts as a wall", (a, g) => spoil(a, g, (r, q) =>
                    {
                        ShapedPlace m = r.Places[0];
                        if (q.Shooters == 0 || its(g).Floors(m.X + 4 * m.Fx, m.Y + 4 * m.Fy)[0] > m.Z - 2.5) return;
                        foreach (ShapedPlace p in r.Places) if (p.Row > 0) { p.Waits = true; r.Waiting++; }
                    }), t => new Action[] { t.Hillside }),
                    ("a file goes on behind an obstacle", (a, g) => { ShapedResult r = real(a, new Ground { Floors = its(g).Floors, Enemy = its(g).Enemy }); r.Places?.RemoveAll(p => its(g).Hole(p.X, p.Y)); return r; }, t => new Action[] { t.RanksEnd, t.ByChance }),
                    ("each row of the list from right to left", (a, g) => spoil(a, g, (r, q) => r.Places = r.Places.GroupBy(p => p.Row).SelectMany(k => k.Reverse()).ToList()), t => new Action[] { t.RowOrder, t.ByChance }),
                    ("all files end where one does", (a, g) => spoil(a, g, (r, q) => { if (its(g).Hole(23, -2) && !its(g).Hole(23, -10)) r.Places.RemoveAll(p => p.Row > 1); }), t => new Action[] { t.RanksEnd }),
                    ("one man stands half a metre over the ground", (a, g) => spoil(a, g, (r, q) => r.Places[0].Z += 0.5), t => new Action[] { t.Straight, t.Stairs, t.ByChance }),
                    ("mine go between the men of another formation", (a, g) => { if (a.Taken == null || a.Taken.Count != 30) return real(a, g); ShapedResult r = real(with(a, b => b.Taken = null), g); foreach (ShapedPlace p in r.Places) p.X += 1.03; return r; }, t => new Action[] { t.Taken }),
                    ("all who wait stand on one spot", (a, g) => spoil(a, g, (r, q) => { ShapedPlace f = r.Places.FirstOrDefault(p => p.Waits); if (f != null) foreach (ShapedPlace p in r.Places) if (p.Waits) { p.X = f.X; p.Y = f.Y; p.Z = f.Z; } }), t => new Action[] { t.RanksEnd, t.Taken, t.ByChance }),
                    ("those who wait stand half as far apart", (a, g) => spoil(a, g, (r, q) => { ShapedPlace f = r.Places.FirstOrDefault(p => p.Waits); if (f != null) foreach (ShapedPlace p in r.Places) if (p.Waits) { p.X = f.X + (p.X - f.X) / 2; p.Y = f.Y + (p.Y - f.Y) / 2; } }), t => new Action[] { t.RanksEnd, t.Taken, t.ByChance }),
                    ("those who wait stand before the front", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) if (p.Waits) p.Y = -p.Y; }), t => new Action[] { t.RanksEnd, t.Taken }),
                    ("a short piece on another height stays", (a, g) => spoil(a, g, (r, q) => { if (its(g).Stand(21, 0, 9, out double z)) r.Places.Add(new ShapedPlace { X = 21, Y = 0, Z = z, Fy = 1, Station = -1, Row = r.Places.Last().Row }); }), t => new Action[] { t.ShortPieces }),
                    ("each time a little different", (a, g) => spoil(a, g, (r, q) => { calls++; r.Places[0].X += calls * 1e-6; }), t => new Action[] { t.Again, t.ByChance }),
                    ("asking lengthens the line", (a, g) => { ShapedResult r = real(a, g); a.Line?.Add(P(0, 0)); return r; }, t => new Action[] { t.Again }),
                    ("a place at a station", (a, g) => spoil(a, g, (r, q) => r.Places.Last().Station = 0), t => new Action[] { t.Straight, t.ByChance }),
                    ("archers change the ground's places", (a, g) => real(with(a, b => b.Across += b.Shooters * 0.001), g), t => new Action[] { t.Riders }),
                    ("only the points of the mouse count, not the way between", (a, g) => real(with(a, b => { if (b.Line != null && b.Line.Count == 2) b.Line[1][0] -= 5; }), g), t => new Action[] { t.MouseAndAgent }),
                    ("one man waits though there is room", (a, g) => spoil(a, g, (r, q) => { r.Places.Last().Waits = true; r.Waiting++; }), t => new Action[] { t.Straight, t.Ranks, t.RanksOfRings }),
                    ("the number of a row is missing", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) if (p.Row > 0) p.Row++; }), t => new Action[] { t.Ranks, t.ByChance }),
                    ("the men behind stand all in one row", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) if (p.Row > 0) p.Row = 1; }), t => new Action[] { t.Ranks, t.ByChance }),
                    ("three ranks too many", (a, g) => real(with(a, b => b.Men += 190), g), t => new Action[] { t.Ranks, t.Fewer }),
                    ("a view, and men on another floor", (a, g) => spoil(a, g, (r, q) => { r.Places[0].View = 0.5; r.OtherFloors = 1; }), t => new Action[] { t.Straight, t.ByChance }),
                    ("the length three metres too much", (a, g) => spoil(a, g, (r, q) => { r.Length += 3; r.Stands += 3; }), t => new Action[] { t.Straight, t.Sums }),
                    ("whatever lies higher is left out", (a, g) => spoil(a, g, (r, q) => r.Places.RemoveAll(p => p.Z > 5.3)), t => new Action[] { t.Heights, t.Stairs, t.ShortPieces }),
                    ("a ramp counts as a stair", (a, g) => spoil(a, g, (r, q) => r.Places.RemoveAll(p => Math.Abs(its(g).Floors(p.X + 0.5, p.Y).Last() - its(g).Floors(p.X - 0.5, p.Y).Last()) > 0.05)), t => new Action[] { t.Stairs, t.Hillside }),
                    ("the ends always go on for a metre", (a, g) => real(with(a, b => { if (b.Line == null || b.Line.Count < 2) return; double[] e = b.Line[0], f = b.Line[1], h = b.Line[b.Line.Count - 1], i = b.Line[b.Line.Count - 2], u = L(e[0] - f[0], e[1] - f[1]), v = L(h[0] - i[0], h[1] - i[1]); b.Line.Insert(0, new[] { e[0] + u[0], e[1] + u[1], e[2] }); b.Line.Add(new[] { h[0] + v[0], h[1] + v[1], h[2] }); }), g), t => new Action[] { t.Straight, t.Ends }),
                    ("a look two metres long", (a, g) => spoil(a, g, (r, q) => { r.Places[0].Fx *= 2; r.Places[0].Fy *= 2; }), t => new Action[] { t.Side, t.ByChance }),
                    ("two men on one spot", (a, g) => spoil(a, g, (r, q) => { if (r.Places.Count > 1) { r.Places[1].X = r.Places[0].X; r.Places[1].Y = r.Places[0].Y; } }), t => new Action[] { t.Bends, t.Odd, t.ByChance }),
                    ("the men behind stand beside their rank", (a, g) => spoil(a, g, (r, q) => { foreach (ShapedPlace p in r.Places) if (p.Row > 0) { p.X -= 0.4 * p.Fx; p.Y -= 0.4 * p.Fy; } }), t => new Action[] { t.Ranks, t.RanksOfRings, t.Breach }),
                    ("no places, and no reason", (a, g) => { ShapedResult r = real(a, g); if (r?.Places == null || r.Places.Count == 0) r.Why = null; return r; }, t => new Action[] { t.Ponds, t.Enemies, t.Odd }),
                    ("a new question changes the last answer", (a, g) => { if (last?.Places != null && last.Places.Count > 0) last.Places.RemoveAt(0); return last = real(a, g); }, t => new Action[] { t.Again }),
                    ("a slow mouse draws a longer line", (a, g) => real(with(a, b => { if (b.Line != null && b.Line.Count > 130 && b.Line[1][1] == 0) b.Line[b.Line.Count - 1][0] += 5; }), g), t => new Action[] { t.MouseAndAgent }),
                    ("an exception in every answer", (a, g) => throw new InvalidOperationException("spoilt"), t => new Action[] { t.Straight, t.Odd })
                };
                // what was settled last: my own stand-in keeps all of it, and each fault in it is noticed
                var never = new HashSet<string>();
                foreach (var (what, parts) in new (string, Func<OpenLines, Action[]>)[]
                {
                    (null, t => new Action[] { t.NoGround, t.RowOrder, t.LastRank, t.PastCentre, t.OnFoot, t.Stretches, t.DrawnTwice, t.EveryEnd }),
                    ("whoever finds no room isn't counted", t => new Action[] { t.NoGround }), ("whoever finds no room shares the middle", t => new Action[] { t.NoGround }), ("each row stands from right to left", t => new Action[] { t.RowOrder }), ("the last men stand about the middle of the whole line", t => new Action[] { t.LastRank }),
                    ("a rank begins before the one before it is full", t => new Action[] { t.LastRank }), ("ranks go on past the centre", t => new Action[] { t.PastCentre }), ("a file goes on behind an obstacle", t => new Action[] { t.OnFoot }), ("a man goes in between the others", t => new Action[] { t.Stretches }),
                    ("mine take the others' spacing", t => new Action[] { t.Stretches }), ("a piece drawn twice counts twice", t => new Action[] { t.DrawnTwice }), ("the ends close up only below 1.3 m", t => new Action[] { t.EveryEnd }),
                    ("the ends go on up to 2 m", t => new Action[] { t.EveryEnd }), ("nobody gets a place behind the front", t => new Action[] { t.NoGround, t.LastRank, t.OnFoot }), ("a stretch of four metres is passed over", t => new Action[] { t.Stretches }),
                    ("few men stand at one end", t => new Action[] { t.Stretches }), ("a man on a piece drawn twice looks back", t => new Action[] { t.DrawnTwice })
                })
                {
                    var own = new OpenLines((a, g) => Own(a, (Ground)g, what), (ok, text) => { }, 0); string broke = null;
                    try { foreach (Action part in parts(own)) part(); } catch (Exception e) { broke = e.GetType().Name + ": " + e.Message; }
                    if (own._threw.Count > 0) broke = own._threw[0];
                    if (what == null) never.UnionWith(own._said); else never.ExceptWith(own._failed);
                    if (what == null) check(broke == null && own._failed.Count == 0, "the checks themselves: a stand-in of my own keeps everything settled on Dec 27, so it can be kept (" + (broke ?? (own._failed.Count == 0 ? own._asked + " asked" : own._failed.Count + " fail: " + string.Join(" | ", own._failed.Take(6).Select(f => f + " (" + own._found[f] + ")")))) + ")");
                    else check(broke == null && own._failed.Count > 0, "the checks themselves: my stand-in with the fault \"" + what + "\" is noticed (" + (broke ?? own._failed.Count + " checks fail") + ")");
                }
                Console.WriteLine("        of the checks tried on my stand-in " + never.Count + " are tripped by none of its faults" + (never.Count == 0 ? "" : ": " + string.Join(" | ", never)));
                var clean = new Dictionary<string, HashSet<string>>();
                foreach (var (what, plan, parts) in faults)
                {
                    var each = new List<string>(); bool all = true;
                    for (int i = 0; i < parts(new OpenLines(plan, (ok, text) => { }, 0)).Length; i++)
                    {
                        var sound = new OpenLines(real, (ok, text) => { }, 60); var spoilt = new OpenLines(plan, (ok, text) => { }, 60); string part = parts(sound)[i].Method.Name;
                        // a part may end early where an answer is spoilt; what it found until then counts
                        if (!clean.ContainsKey(part)) { try { parts(sound)[i](); } catch (Exception) { } clean[part] = sound._failed; }
                        try { parts(spoilt)[i](); } catch (Exception) { }
                        int more = spoilt._failed.Count(f => !clean[part].Contains(f)); all &= more > 0;
                        each.Add(part + " " + more);
                    }
                    check(all, "the checks themselves: \"" + what + "\" is noticed in every part that must (checks that fail with it and not without it: " + string.Join(", ", each) + ")");
                }
            }
        }
    }
}
