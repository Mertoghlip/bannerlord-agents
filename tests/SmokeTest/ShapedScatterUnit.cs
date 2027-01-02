using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Scatter in a siege (contract battle-shaped, sections 1, 3 and 4, "Told to face something" in 5, and 10), written from the entries and the contract alone, without seeing the code. Each check begins with the id
        /// of the entry it tests, or with "contract" and its section. Two kinds of castle: one of my own making, whose every gap and slit I know, and the game's own maps, whose files are only read.
        /// Distances on foot, free lines and what a man sees are measured here once more, coarser or finer than the build does it; so each limit has a little room, and it is said how much.
        /// What an order does with the places isn't here, for ShapedScatter.Plan doesn't decide it: scatter-stops, face-holds, usual-facing, own-place.
        /// </summary>
        private static void ShapedScatterUnitTests(string root) => new ScatterBench(Path.Combine(root, "scatter")).Run();

        private sealed class ScatterBench
        {
            private readonly string _dir;
            /// <summary>All of it takes 200 seconds at most: the game's own maps come last and get what is left.</summary>
            private readonly Stopwatch _all = Stopwatch.StartNew();
            public ScatterBench(string dir) { _dir = dir; }

            public void Run()
            {
                if (!GroupPieces.First)
                {
                    // my castle as Reading, a step of the first piece, leaves it to all the others; its checks are said there
                    _keep = new Keep(); _folder = _keep.Write(Path.Combine(_dir, "keep"));
                    _castle = Looked(_keep, _folder, Stage, null, out string fault);
                    if (_castle == null) Check(false, "contract 1: my own castle can be read for the steps of this piece (" + fault + ")");
                }
                foreach (Action part in GroupPieces.Steps(Parts(), nameof(ByChance), nameof(WayOnFoot), nameof(RealMaps)))
                {
                    var t = Stopwatch.StartNew();
                    // a part that throws doesn't stop the checks of the others
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e.GetType().Name + ": " + e.Message + " " + string.Join(" ", (e.StackTrace ?? "").Split('\n').Take(3).Select(l => l.Trim())) + ")"); }
                    Console.WriteLine("        " + part.Method.Name + ": " + (t.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s");
                }
                Console.WriteLine("        scatter, all of it: " + _all.ElapsedMilliseconds / 1000 + " s");
                try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch (IOException) { /* a file left open is a check's matter */ }
            }

            // ---------------------------------------------------------------- helpers

            /// <summary>What is known and nothing one would notice in a battle: it is told, but it is no failure.</summary>
            private static void Known(bool ok, string what) { if (ok) Check(true, what); else Console.WriteLine("  KNOWN, left for later: " + what); }

            /// <summary>Where a message begins with "3 of 60", the share it speaks of; else all.</summary>
            private static double Share(string wrong) { Match m = Regex.Match(wrong ?? "", @"^(\d+) of (\d+)"); return m.Success && m.Groups[2].Value != "0" ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) / double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1; }

            /// <summary>A failure when more than this share of the men, or gaps, is concerned; known and left for later when it is less.</summary>
            private static void Judge(string what, string wrong, double notice, string held)
            {
                string told = what + " (" + (wrong ?? held) + ")";
                if (wrong != null && Share(wrong) <= notice) Known(false, told); else Check(wrong == null, told);
            }

            private static string N(double v) => double.IsInfinity(v) ? "no way" : v.ToString("0.##", CultureInfo.InvariantCulture);
            private static string At(ShapedPlace p) => p == null ? "nobody" : "[" + N(p.X) + " " + N(p.Y) + " " + N(p.Z) + "]";
            private static string At(double[] p) => "[" + string.Join(" ", p.Take(3).Select(N)) + "]";
            private static double Far(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

            /// <summary>One question for places, with all that goes into it.</summary>
            private sealed class Ask
            {
                public Ground G; public ShapedCastle C; public string Where; public double X, Y, Z, Reach = 80; public int Men = 60; public int? Shooters;
                public IList<ShapedPlace> Taken; public ShapedToward Toward;
                public Ask With(Action<Ask> change) { var a = (Ask)MemberwiseClone(); change(a); return a; }
                public int Shoot => Shooters ?? Men;
                public ShapedResult Plan() => ShapedScatter.Plan(X, Y, Z, Men, Shoot, Reach, G, C, Taken, Toward);
                public override string ToString() => Where + ", " + (Shooters == null ? Men + " men" : Shooters + " shooters of " + Men + " men") + ", reach " + N(Reach);

                private static readonly Dictionary<(Ground, double, double, double, double), Way> Ways = new Dictionary<(Ground, double, double, double, double), Way>();
                public static void Forget() => Ways.Clear();
                /// <summary>
                /// From where the way on foot counts: from the order's own point on a walk, a floor or a stair; for a point on the bare ground beside a wall from the place on the walk that is meant, the nearest within 6 m,
                /// the height counted.
                /// </summary>
                public double[] Start()
                {
                    Ground g = G.Itself; var own = new[] { X, Y, Z };
                    if (Math.Abs(Z - g.Bare(X, Y)) > 0.1) return own;
                    double best = 6; double[] meant = own; int ci = (int)Math.Round(X * 2), cj = (int)Math.Round(Y * 2);
                    for (int dj = -12; dj <= 12; dj++) for (int di = -12; di <= 12; di++) foreach (double z in g.Heights(ci + di, cj + dj))
                    {
                        double x = (ci + di) / 2.0, y = (cj + dj) / 2.0, d = Math.Sqrt((x - X) * (x - X) + (y - Y) * (y - Y) + (z - Z) * (z - Z));
                        if (d < best && z > g.Bare(x, y) + 2.5 && !OnAStair(g, new ShapedPlace { X = x, Y = y, Z = z })) { best = d; meant = new[] { x, y, z }; }
                    }
                    return meant;
                }
                /// <summary>Metres on foot from where the way counts.</summary>
                public Way OnFoot()
                {
                    Ground g = G.Itself; double most = Math.Max(Reach + 25, g.Whole); double[] p = Start();
                    if (!Ways.TryGetValue((g, p[0], p[1], p[2], most), out Way w)) { if (Ways.Count >= 24) Ways.Clear(); Ways[(g, p[0], p[1], p[2], most)] = w = g.From(p[0], p[1], p[2], most); }
                    return w;
                }
            }

            private static List<ShapedPlace> Of(ShapedResult r) => r?.Places ?? new List<ShapedPlace>();

            // ---- what a man sees, by my own measure

            private const double Eye = 1.6, Breast = 1.2;

            /// <summary>battle-shaped.gate-near: a station at most this far from a gate counts for the ground before it; measured on the map, without the height.</summary>
            private const double GateFrom = 40;
            /// <summary>battle-shaped.scatter-apart: two scattered men stand at least 0.7 m apart; two hundredths less, as room for the reckoning.</summary>
            private const double Least = 0.68;

            /// <summary>Whether he has a free line to the open field within 80 m; within: only so many degrees to either side of where he looks. Eyes and aims at several heights, so that a no is a plain no.</summary>
            private static bool SeesField(Ground g, ShapedPlace p, double within = 180)
            {
                double look = Math.Atan2(p.Fy, p.Fx);
                foreach (double eye in new[] { Eye, 1.45, 1.75 })
                    for (int a = 0; a < 72; a++)
                    {
                        double way = look + (a % 2 == 0 ? 1 : -1) * ((a + 1) / 2) * Math.PI / 36;
                        if ((a + 1) / 2 * 5 > within) break;
                        for (double d = 80; d >= 4; d -= 4)
                        {
                            double x = p.X + d * Math.Cos(way), y = p.Y + d * Math.Sin(way);
                            if (!g.Field(x, y, out double z)) continue;
                            foreach (double aim in new[] { Breast, 1.7, 0.2 }) if (g.Free(p.X, p.Y, p.Z + eye, x, y, z + aim)) return true;
                        }
                    }
                return false;
            }

            /// <summary>The field within 80 m of him in squares of 5 m: which of them he sees, and how many there are.</summary>
            private static HashSet<(int, int)> Seen(Ground g, ShapedPlace p, out int all)
            {
                var seen = new HashSet<(int, int)>(); all = 0;
                int ci = (int)Math.Round(p.X / 5), cj = (int)Math.Round(p.Y / 5);
                for (int j = cj - 16; j <= cj + 16; j++) for (int i = ci - 16; i <= ci + 16; i++)
                {
                    if (Far(i * 5, j * 5, p.X, p.Y) > 80 || !g.Field(i * 5, j * 5, out double z)) continue;
                    all++;
                    if (g.Free(p.X, p.Y, p.Z + Eye, i * 5, j * 5, z + Breast)) seen.Add((i, j));
                }
                return seen;
            }

            private static readonly Dictionary<(Ground, double, double, double), bool> Views = new Dictionary<(Ground, double, double, double), bool>();
            private static bool SeesOut(Ground g, ShapedPlace p)
            {
                g = g.Itself;
                if (!Views.TryGetValue((g, p.X, p.Y, p.Z), out bool sees)) Views[(g, p.X, p.Y, p.Z)] = sees = SeesField(g, p);
                return sees;
            }

            private static readonly Dictionary<(Ground, double, double, double, double, double), int> Gated = new Dictionary<(Ground, double, double, double, double, double), int>();
            /// <summary>Whether he sees the ground before a gate: 2 when plainly, 0 when plainly not, not even a little beside it or into the gateway, 1 when it hangs by a hair.</summary>
            private static int SeesGate(Ground g, ShapedPlace p, double[] gate)
            {
                g = g.Itself;
                var k = (g, p.X, p.Y, p.Z, gate[0], gate[1]);
                if (!Gated.TryGetValue(k, out int s)) Gated[k] = s = SeesGate0(g, p, gate);
                return s;
            }
            private static int SeesGate0(Ground g, ShapedPlace p, double[] gate)
            {
                // battle-shaped.gate-near: from so far off a place counts at all; a metre is room for the measuring
                if (Far(p.X, p.Y, gate[0], gate[1]) > GateFrom + 1) return 0;
                // plainly: the ground straight before it, followed from the gate outwards
                for (int side = -1; side <= 1; side++)
                {
                    double z = gate[2];
                    for (int o = 0; o <= 14; o++)
                    {
                        double x = gate[0] + o * gate[3] - side * gate[4], y = gate[1] + o * gate[4] + side * gate[3];
                        if (!g.Stand(x, y, z, out double h)) continue;
                        z = h;
                        if (o >= 3 && g.Free(p.X, p.Y, p.Z + Eye, x, y, z + Breast) && g.Free(p.X, p.Y, p.Z + Eye, x, y, z + 0.9)) return 2;
                    }
                }
                // by a hair: any ground in the gateway or up to 15 m before the gate (battle-shaped.gate-ground, a metre of room), 9 m to each side, also what lies beside and below a causeway
                for (int side = -9; side <= 9; side++) for (int o = -10; o <= 16; o++)
                {
                    double x = gate[0] + o * gate[3] - side * gate[4], y = gate[1] + o * gate[4] + side * gate[3];
                    foreach (double z in g.Floors(x, y))
                        if (z > gate[2] - 12 && z < gate[2] + 2.5 && new[] { 1.45, 1.75 }.Any(eye => g.Free(p.X, p.Y, p.Z + eye, x, y, z + 0.1) || g.Free(p.X, p.Y, p.Z + eye, x, y, z + 1.8))) return 1;
                }
                return 0;
            }

            /// <summary>What one needs beside a place in a message to judge it: what the build told of it, where I find the field nearest to his look, and the nearest gate.</summary>
            private static string About(Ask a, ShapedPlace p)
            {
                double look = Math.Atan2(p.Fy, p.Fx); int off = -1;
                for (int d = 0; d <= 180 && off < 0; d += 5) if (SeesAlong(a.G, p, look + d * Math.PI / 180) || SeesAlong(a.G, p, look - d * Math.PI / 180)) off = d;
                double[] gate = a.G.Gates.OrderBy(q => Far(q[0], q[1], p.X, p.Y)).FirstOrDefault();
                string at = gate == null ? "no gate" : N(Far(gate[0], gate[1], p.X, p.Y)) + " m from a gate whose ground he sees " + new[] { "not at all", "by a hair", "plainly" }[SeesGate(a.G, p, gate)];
                return At(p) + " (told a view of " + N(100 * p.View) + " in 100, looks to " + N(look * 180 / Math.PI) + " degrees; I find the field " + (off < 0 ? "nowhere" : off + " degrees from there") + "; " + at + ((a.G as RealMap)?.Pieces is string f ? "; the field here: " + f : "") + ")";
            }

            // ---------------------------------------------------------------- what must hold for every answer: each says what is wrong, or null

            private delegate string Rule(Ask a, ShapedResult r);

            private static string Stands(Ask a, ShapedResult r) => Of(r).Where(p => !a.G.Stand(p.X, p.Y, p.Z, out double z) || Math.Abs(z - p.Z) > 0.2).Select(p => At(p) + " is no ground").FirstOrDefault();

            /// <summary>Whether he stands on a stair: built ground that goes on up to one side of him and down to the other, steeper than the 0.7 m in 1.6 m of battle-shaped.stair-steep; I ask for 0.9.</summary>
            private static bool OnAStair(Ground g, ShapedPlace p)
            {
                if (Math.Abs(p.Z - g.Bare(p.X, p.Y)) <= 0.7) return false;
                for (int d = 0; d < 4; d++)
                {
                    double x = 0.8 * Math.Cos(d * Math.PI / 4), y = 0.8 * Math.Sin(d * Math.PI / 4);
                    if (g.Stand(p.X + x, p.Y + y, p.Z, out double one) && g.Stand(p.X - x, p.Y - y, p.Z, out double other) && (one - p.Z) * (p.Z - other) > 0 && Math.Min(Math.Abs(one - p.Z), Math.Abs(p.Z - other)) > 0.3 && Math.Abs(one - other) > 0.9) return true;
                }
                return false;
            }
            private static string OffTheStairs(Ask a, ShapedResult r) => Of(r).Where(p => OnAStair(a.G.Itself, p)).Take(1).Select(p => At(p) + " stands on a stair").FirstOrDefault();

            /// <summary>Nobody stands where a stair passes less than 2 m above him; 1.9, as room for the measuring.</summary>
            private static string NotUnderAStair(Ask a, ShapedResult r)
            {
                Ground g = a.G.Itself;
                return Of(r).Where(p => g.Floors(p.X, p.Y).Any(z => z > p.Z + 0.4 && z < p.Z + 1.9 && OnAStair(g, new ShapedPlace { X = p.X, Y = p.Y, Z = z }))).Take(1).Select(p => At(p) + " stands under a stair").FirstOrDefault();
            }

            private const double Room = 2.5;
            private static string OnFoot(Ask a, ShapedResult r)
            {
                if (Of(r).Count == 0) return null;
                Way w = a.OnFoot();
                return Of(r).Select(p => (p, d: w.To(p.X, p.Y, p.Z))).Where(q => !(q.d <= 1.03 * a.Reach + Room) || q.p.Along > a.Reach + 0.5).Select(q => At(q.p) + " lies " + N(q.d) + " m on foot from " + N(a.X) + " " + N(a.Y) + " " + N(a.Z) + ", told as " + N(q.p.Along) + ", as the crow flies " + N(Far(q.p.X, q.p.Y, a.X, a.Y))).FirstOrDefault();
            }

            private static double Closest(IList<ShapedPlace> all, IList<ShapedPlace> others, out string pair)
            {
                double best = double.PositiveInfinity; pair = "nobody";
                var by = new Dictionary<(int, int), List<int>>();
                IList<ShapedPlace> b = others ?? all;
                for (int i = 0; i < b.Count; i++) { var k = ((int)Math.Floor(b[i].X / 2), (int)Math.Floor(b[i].Y / 2)); if (!by.TryGetValue(k, out var l)) by[k] = l = new List<int>(); l.Add(i); }
                for (int i = 0; i < all.Count; i++) for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) if (by.TryGetValue(((int)Math.Floor(all[i].X / 2) + di, (int)Math.Floor(all[i].Y / 2) + dj), out var l)) foreach (int j in l)
                {
                    if (others == null && j >= i || Math.Abs(all[i].Z - b[j].Z) > 1.5) continue;
                    double d = Far(all[i].X, all[i].Y, b[j].X, b[j].Y);
                    if (d < best) { best = d; pair = At(all[i]) + " and " + At(b[j]); }
                }
                return best;
            }
            private static string Apart(Ask a, ShapedResult r) { double d = Closest(Of(r), null, out string pair); return d < Least ? pair + " are " + N(d) + " m apart" : null; }

            private static string OneEach(Ask a, ShapedResult r) => Of(r).Any(p => p.Station < 0) ? At(Of(r).First(p => p.Station < 0)) + " is no station" : Of(r).GroupBy(p => p.Station).Where(g => g.Count() > 1).Select(g => "station " + g.Key + " has " + g.Count() + " men").FirstOrDefault() ?? Of(r).GroupBy(p => At(p)).Where(g => g.Count() > 1).Select(g => g.Key + " has " + g.Count() + " men").FirstOrDefault();

            private static string Numbers(Ask a, ShapedResult r)
            {
                int most = Math.Min(a.Shoot, a.Men);
                if (r == null) return "no answer";
                if (Of(r).Count > most) return Of(r).Count + " places for " + most + " shooters";
                if (r.CanShoot != Of(r).Count) return Of(r).Count + " places, " + r.CanShoot + " said to shoot";
                if (Of(r).Any(p => p.Row != 0 || p.Waits)) return At(Of(r).First(p => p.Row != 0 || p.Waits)) + " is in a later row or waits";
                if (Of(r).Any(p => Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) > 0.02)) return At(Of(r).First(p => Math.Abs(p.Fx * p.Fx + p.Fy * p.Fy - 1) > 0.02)) + " has a look that is no unit vector";
                if (Of(r).Any(p => !(p.View >= 0 && p.View <= 1))) return At(Of(r).First(p => !(p.View >= 0 && p.View <= 1))) + " has a view of " + N(Of(r).First(p => !(p.View >= 0 && p.View <= 1)).View);
                return Of(r).Count > 0 && r.Why != null ? "places, and a reason why there are none: " + r.Why : Of(r).Count == 0 && most > 0 && string.IsNullOrEmpty(r.Why) ? "no places, and no reason" : null;
            }

            private static string Some(Ask a, ShapedResult r, Func<ShapedPlace, bool> bad, string what)
            {
                List<ShapedPlace> l = Of(r).Where(bad).ToList();
                return l.Count == 0 ? null : l.Count + " of " + Of(r).Count + " " + what + ", as " + About(a, l[0]);
            }

            private static string LooksOut(Ask a, ShapedResult r) => Some(a, r, p => !SeesOut(a.G, p) && !ForGate(a, p, 1), "without a free line to the field or a gate's ground");

            /// <summary>Told nothing, he looks to the middle of what he sees, and what he sees lies within 75 degrees of straight over the wall. So he never turns farther than that to see the field.</summary>
            private static string TurnedOut(Ask a, ShapedResult r)
            {
                List<ShapedPlace> bad = Of(r).Where(p => !SeesField(a.G, p, 75)).ToList();
                return bad.Count == 0 ? null : bad.Count + " of " + Of(r).Count + ", as " + About(a, bad[0]);
            }

            private static bool Beside(List<ShapedPlace> all, ShapedPlace p, double within) => all.Any(q => !ReferenceEquals(q, p) && Math.Abs(q.Z - p.Z) < 1.5 && Far(q.X, q.Y, p.X, p.Y) < within);

            /// <summary>Whether he sees the field in this direction, somewhere out to 80 m.</summary>
            private static bool SeesAlong(Ground g, ShapedPlace p, double way)
            {
                for (double d = 80; d >= 8; d -= 4) { double x = p.X + d * Math.Cos(way), y = p.Y + d * Math.Sin(way); if (g.Field(x, y, out double z) && g.Free(p.X, p.Y, p.Z + Eye, x, y, z + Breast)) return true; }
                return false;
            }

            /// <summary>
            /// The middle of the directions in which he sees the field, 75 degrees to each side of straight over his wall, in degrees from there: once with every one of them, once with those alone that lie in a stretch
            /// of 15 degrees and more, for a narrower one the build may pass over. Null when he sees none.
            /// </summary>
            private static double[] Middles(Ground g, ShapedPlace p, double straight)
            {
                const int step = 3;
                bool[] sees = Enumerable.Range(0, 150 / step + 1).Select(i => SeesAlong(g, p, straight + (i * step - 75) * Math.PI / 180)).ToArray();
                int first = Array.IndexOf(sees, true), last = Array.LastIndexOf(sees, true), firstWide = -1, lastWide = -1;
                if (first < 0) return null;
                for (int i = 0, start = -1; i <= sees.Length; i++)
                {
                    if (i < sees.Length && sees[i]) { if (start < 0) start = i; continue; }
                    if (start >= 0 && (i - 1 - start) * step >= 15) { if (firstWide < 0) firstWide = start; lastWide = i - 1; }
                    start = -1;
                }
                double all = (first + last) * step / 2.0 - 75;
                return firstWide < 0 ? new[] { all } : new[] { all, (firstWide + lastWide) * step / 2.0 - 75 };
            }

            private const double Turning = 20;
            /// <summary>The middle of what he sees, for men on straight walls with nobody of mine beside them. The build looks in directions some way apart; so 20 degrees are allowed.</summary>
            private static string ToTheMiddle(Ask a, ShapedResult r)
            {
                var k = (Keep)a.G.Itself; int asked = 0, wrong = 0; string first = null;
                foreach (ShapedPlace p in Of(r))
                {
                    double[] gap = k.Gaps.Where(q => Math.Abs(q[2] - p.Z) < 0.5).OrderBy(q => Far(q[0], q[1], p.X, p.Y)).First();
                    if (!k.OnStraightWall(p.X, p.Y) || Far(gap[0], gap[1], p.X, p.Y) > 1.9 || Beside(Of(r), p, 2)) continue;
                    double straight = Math.Atan2(gap[4], gap[3]); double[] middles = Middles(k, p, straight);
                    if (middles == null) continue;
                    asked++;
                    double look = Math.IEEERemainder((Math.Atan2(p.Fy, p.Fx) - straight) * 180 / Math.PI, 360);
                    if (look >= middles.Min() - Turning && look <= middles.Max() + Turning) continue;
                    wrong++; first = first ?? At(p) + " looks " + N(look) + " degrees off straight over the wall, the middle of what he sees lies at " + string.Join(" or ", middles.Select(N));
                }
                return asked == 0 ? "nobody on a straight wall to ask" : wrong == 0 ? null : wrong + " of " + asked + ", as " + first;
            }

            private static bool ForGate(Ask a, ShapedPlace p, int least) => a.G.Gates.Any(g => SeesGate(a.G, p, g) >= least);

            /// <summary>Whether he sees out through no more than a narrow opening: of all directions, 5 degrees apart, at most nine.</summary>
            private static bool ThroughASlit(Ground g, ShapedPlace p) => Enumerable.Range(0, 72).Count(i => SeesAlong(g, p, i * Math.PI / 36)) is int n && n > 0 && n <= 9;

            private static string Enough(Ask a, ShapedResult r) => Some(a, r, p => p.View < 0.015 - 1e-6 && !ForGate(a, p, 1) && !ThroughASlit(a.G, p), "see too little");

            // The order of the places in the answer doesn't say who is filled first (contract 1). So whatever is about first and last is asked by giving the order to fewer men: who few men are sent to comes first.

            private static readonly int[] Few = { 1, 4, 12, 30 };
            private static double Worth(ShapedPlace p) => p.View - p.Along / 1000;
            /// <summary>
            /// Of the places of many men none that fewer men don't get is worth more than one they do get: its view less 1 in 100 for each ten metres on foot, by the build's own numbers. A place left out beside one of
            /// the few doesn't count, for he would stand in its way. The message begins with how many are sent to a place that is worse by 5 in 100 and more.
            /// </summary>
            private static string BestFirst(Ask a, ShapedResult many) => Few.Where(n => n < Of(many).Count).Select(n => BestFirst(Of(a.With(q => q.Men = n).Plan()), Of(many))).Where(w => w != null).OrderByDescending(Share).FirstOrDefault();
            private static string BestFirst(List<ShapedPlace> few, List<ShapedPlace> many)
            {
                if (few.Count == 0) return "no places";
                var had = new HashSet<int>(few.Select(p => p.Station));
                List<ShapedPlace> taken = few.OrderBy(Worth).ToList(), left = many.Where(p => !had.Contains(p.Station) && !Beside(few, p, 2)).OrderByDescending(Worth).ToList();
                if (left.Count == 0 || Worth(left[0]) <= Worth(taken[0]) + 0.004) return null;
                int worse = Enumerable.Range(0, Math.Min(taken.Count, left.Count)).Count(i => Worth(left[i]) > Worth(taken[i]) + 0.05);
                string Told(ShapedPlace p) => At(p) + " (view " + (100 * p.View).ToString("0.0", CultureInfo.InvariantCulture) + " in 100, " + N(p.Along) + " m)";
                return worse + " of " + few.Count + " men are sent to places worse by 5 in 100 and more than such as are left; the worst goes to " + Told(taken[0]) + " and not to " + Told(left[0]);
            }

            /// <summary>Of so few men that all could see the ground before the gate, who plainly doesn't.</summary>
            private static string GateFirst(Ask a, ShapedResult few)
            {
                double[] gate = a.G.Gates.OrderBy(g => Far(g[0], g[1], a.X, a.Y)).First();
                List<ShapedPlace> not = Of(few).Where(p => SeesGate(a.G, p, gate) == 0 && !ForGate(a, p, 1)).ToList();
                return Of(few).Count == 0 ? "no places" : not.Count == 0 ? null : not.Count + " of " + Of(few).Count + " don't see it, as " + About(a, not[0]);
            }
            /// <summary>The stations within so many metres of the gate from which its ground is plainly seen.</summary>
            private static List<ShapedPlace> PlainlyOver(Ask a, double within)
            {
                double[] gate = a.G.Gates.OrderBy(g => Far(g[0], g[1], a.X, a.Y)).First();
                return Of(a.With(q => q.Men = 3000).Plan()).Where(p => Far(p.X, p.Y, gate[0], gate[1]) <= within && SeesGate(a.G, p, gate) == 2).ToList();
            }

            private static string NotHeld(Ask a, ShapedResult r) => Of(r).Where(p => a.G.Held(p.X, p.Y, p.Z)).Select(p => At(p) + " is held").FirstOrDefault();

            private static string NotTaken(Ask a, ShapedResult r)
            {
                if (a.Taken == null) return null;
                var had = new HashSet<int>(a.Taken.Select(p => p.Station));
                ShapedPlace same = Of(r).FirstOrDefault(p => had.Contains(p.Station));
                if (same != null) return "station " + same.Station + ", " + At(same) + ", is another formation's";
                double d = Closest(Of(r), a.Taken, out string pair);
                return d < Least ? pair + " of two formations are " + N(d) + " m apart" : null;
            }

            /// <summary>With archers to spare every gap within reach has its man; free: whether a gap may be asked for.</summary>
            private static string EveryGap(Ask a, ShapedResult r, Func<double[], bool> free = null)
            {
                Way w = a.OnFoot(); var k = (Keep)a.G; int asked = 0; var empty = new List<double[]>();
                foreach (double[] g in k.Gaps)
                {
                    var man = new ShapedPlace { X = g[0] - 1.1 * g[3], Y = g[1] - 1.1 * g[4], Z = g[2], Fx = g[3], Fy = g[4] };
                    // over the tower's stair the way may be counted longer than I do; and a gap that shows only the castle's own yard, or next to nothing of the field, needs no man
                    if (!(w.To(man.X, man.Y, man.Z) <= (Math.Abs(g[2] - a.Z) < 1 ? 1 : 0.7) * a.Reach - Room - 0.5) || free != null && !free(g) || !SeesOut(k, man) || Part(k, man) < 0.05) continue;
                    asked++;
                    if (!Of(r).Any(p => Math.Abs(p.Z - g[2]) < 1 && Math.Abs((p.X - g[0]) * g[4] - (p.Y - g[1]) * g[3]) <= 1.3 && -((p.X - g[0]) * g[3] + (p.Y - g[1]) * g[4]) is double back && back > 0 && back < 2.2)) empty.Add(g);
                }
                return asked == 0 ? "I found no gap within reach" : empty.Count == 0 ? null : empty.Count + " of " + asked + " gaps are empty, at " + string.Join(", ", empty.Take(4).Select(At));
            }

            private static readonly Dictionary<(Ground, double, double, double), double> Parts0 = new Dictionary<(Ground, double, double, double), double>();
            /// <summary>The share of the field within 80 m that he sees, by my own measure.</summary>
            private static double Part(Ground g, ShapedPlace p)
            {
                g = g.Itself;
                if (!Parts0.TryGetValue((g, p.X, p.Y, p.Z), out double s)) { int n = Seen(g, p, out int all).Count; Parts0[(g, p.X, p.Y, p.Z)] = s = (double)n / Math.Max(1, all); }
                return s;
            }

            private static readonly (string, string, Rule)[] Always =
            {
                ("contract 10.1", "every place is ground a man can stand on", Stands), ("battle-shaped.scatter-reach", "no place is farther on foot from the order's point than the reach (room for my own measure: 2.5 m and 3 in 100)", OnFoot), ("battle-shaped.scatter-apart", "no two men on one floor stand closer than " + N(Least) + " m", Apart),
                ("contract 4", "no station and no place is given to two men, and every place is a station", OneEach), ("contract 1", "never more places than shooters, all in row 0, nobody waits, all of them counted as able to shoot, each with a unit vector to look to and a view from 0 to 1, and a reason where there are none", Numbers),
                ("battle-shaped.no-inner", "everybody has a free line to the field, nobody sees only the yard", LooksOut), ("contract 10.3", "nobody stands where the enemy holds the ground", NotHeld), ("contract 4", "nobody gets a station of another formation, or stands within " + N(Least) + " m of its men", NotTaken),
                ("battle-shaped.what-is-stair", "nobody gets a place on a stair", OffTheStairs), ("battle-shaped.under-a-stair", "nobody gets a place less than 2 m under a stair", NotUnderAStair)
            };

            /// <summary>Counts for each rule how many answers broke it, and keeps the first of them and the maps they were on.</summary>
            private sealed class Tally
            {
                private readonly (string, string, Rule)[] _rules; private readonly int[] _bad; private readonly double[] _worst; private readonly List<(int, double)>[] _men; private readonly string[] _first; private readonly List<string>[] _maps, _more;
                public int Orders, Places;
                public Tally(IEnumerable<(string, string, Rule)> rules)
                {
                    _rules = rules.ToArray(); int n = _rules.Length; _bad = new int[n]; _worst = new double[n]; _first = new string[n];
                    _men = _rules.Select(r => new List<(int, double)>()).ToArray(); _maps = _rules.Select(r => new List<string>()).ToArray(); _more = _rules.Select(r => new List<string>()).ToArray();
                }

                public void Add(Ask a, ShapedResult r, string map = null)
                {
                    Orders++; Places += Of(r).Count;
                    for (int i = 0; i < _rules.Length; i++)
                    {
                        string wrong = _rules[i].Item3(a, r);
                        if (wrong == null) continue;
                        double share = Share(wrong); _worst[i] = Math.Max(_worst[i], share);
                        Match many = Regex.Match(wrong, @"^(\d+) of "); _men[i].Add((many.Success ? int.Parse(many.Groups[1].Value, CultureInfo.InvariantCulture) : int.MaxValue, share));
                        bool fresh = map != null && !_maps[i].Contains(map);
                        if (fresh) _maps[i].Add(map);
                        if (++_bad[i] == 1) _first[i] = a + ": " + wrong;
                        // of each map one example, elsewhere four in all
                        else if (map == null ? _bad[i] <= 4 : fresh) _more[i].Add("        also, " + _rules[i].Item1 + ": " + a + ": " + wrong);
                    }
                }

                /// <summary>notice: up to this share of an order's men is nothing to notice. known: for a rule by its id a share of its own, or so many men, whichever is more; with any of them named, the other rules allow nothing.</summary>
                public void Tell(string what, double notice = 0, params (string id, double share, int men)[] known)
                {
                    for (int i = 0; i < _rules.Length; i++)
                    {
                        string told = _rules[i].Item1 + ": " + what + ", " + _rules[i].Item2 + " (" + (_bad[i] == 0 ? Orders + " orders, " + Places + " places" : _bad[i] + " of " + Orders + " orders, at most " + N(100 * _worst[i]) + " in 100 of the men; " + _first[i] + (_maps[i].Count > 0 ? "; maps: " + string.Join(", ", _maps[i]) : "")) + ")";
                        var (_, most, few) = known.Length == 0 ? ("", notice, 0) : known.FirstOrDefault(k => k.id == _rules[i].Item1);
                        if (_bad[i] > 0 && (most > 0 || few > 0) && _men[i].All(m => m.Item2 <= most || m.Item1 <= few)) Known(false, told); else Check(_bad[i] == 0 && Orders > 0, told);
                        foreach (string line in _more[i]) Console.WriteLine(line);
                    }
                }
            }

            /// <summary>Asks all these questions and gives each rule one check: how many held, and the first that didn't.</summary>
            private static List<(Ask, ShapedResult)> Hold(string what, IEnumerable<Ask> asks, IEnumerable<(string, string, Rule)> rules, double notice = 0)
            {
                var all = asks.Select(a => (a, r: a.Plan())).ToList(); var t = new Tally(rules);
                foreach (var (a, r) in all) t.Add(a, r);
                t.Tell(what, notice);
                return all;
            }

            // ---------------------------------------------------------------- my own castle

            private Keep _keep; private ShapedCastle _castle; private string _folder;

            private static ShapedCastle Looked(Ground g, string folder, string levels, ICollection<int> closed, out string fault)
            {
                ShapedCastle c = ShapedCastle.Read(folder, levels, closed, out fault);
                if (c != null) for (int i = 0; i < 100000 && !c.Work(g, () => true); i++) { }
                return c;
            }

            private const string Stage = "level_1 siege";
            private Ask On(string where, double x, double y, double z = 8, int men = 60, double reach = 80) => new Ask { G = _keep, C = _castle, Where = where, X = x, Y = y, Z = z, Men = men, Reach = reach };

            private Action[] Parts() => new Action[] { Reading, OnMyWalls, ByChance, WayOnFoot, TheGate, GapsAndSlits, WhatOthersSee, EveryWall, FarAndWideAndGone, TheStairsOpening, HowMany, WhereTheOrderIs, OrdersOnAStair, OrdersInTheYard, AHillInTheYard, OtherFormations, SameAgain, FacingTheEnemy, FacingAWay, Bites, RealMaps };

            private void Reading()
            {
                // what every real map has: inside a castle all ground carries a number that ends in 1, outside none does; and no more than two pieces of ground meet at one edge, so that none begins below a stair at its foot
                foreach (var (what, k) in new[] { ("as it is", new Keep()), ("with walls of 3.2 m", new Keep(3.2)), ("with walls of 3.2 m and a steeper stair", new Keep(3.2, 5)), ("with walls of 12 m", new Keep(12)), ("with a hill", new Keep(3.2, 12, true)), ("turned by 20 degrees", new Keep(8, 12, false, 20)),
                    ("turned by 45 degrees", new Keep(8, 12, false, 45)), ("turned by 180 degrees", new Keep(8, 12, false, 180)), ("with its west wall 158 m from the gate", new Keep(8, 12, false, 0, true)), ("with a terrace", new Keep(8, 12, false, 0, false, true)), ("with a roof over a walk", new Keep(8, 12, false, 0, false, false, 1)), ("with a roof over a walk that is cut off", new Keep(8, 12, false, 0, false, false, 2)), ("with ground under its stairs", new Keep(8, 12, false, 0, false, false, 0, true)) })
                    Check(k.Unlike() == null, "the checks themselves: my castle " + what + " marks its ground as the real maps do, and nothing begins below a stair at its foot (" + (k.Unlike() ?? "it does") + ")");
                _keep = new Keep(); _folder = _keep.Write(Path.Combine(_dir, "keep"));
                FieldMap map = MapFiles.Read(_folder, 0, 0, Keep.Side, Keep.Side, 1, true, Stage, null);
                Check(map.Fault == null && map.StandAt(248, 230).Count == 1 && map.StandAt(200, 230).Count == 1 && map.StandAt(244, 156).Count == 2, "contract 1: my own castle can be read as a map's files, with its walk, its yard and the tower's two floors (" + (map.Fault ?? "no fault") + "; " + string.Join(", ", map.StandAt(244, 156).Select(N)) + ")");
                ShapedCastle c = ShapedCastle.Read(_folder, Stage, null, out string fault);
                Check(c != null && string.IsNullOrEmpty(fault) && !c.Ready, "contract 1: ShapedCastle.Read reads it without a fault, and before its sight lines are done it isn't ready (" + (c == null ? "null" : "ready " + c.Ready) + ", " + (fault ?? "no fault") + ")");
                if (c == null) return;
                ShapedResult early = ShapedScatter.Plan(248, 225, 8, 20, 20, 80, _keep, c);
                Check(Of(early).Count == 0, "contract 9: as long as the castle is still looked through, a scatter gets no places of ours (" + Of(early).Count + " places, " + early?.Why + ")");
                bool done = c.Work(_keep, () => true);
                for (int i = 0; i < 100000 && !done; i++) done = c.Work(_keep, () => true);
                Check(done && c.Ready, "contract 1: once Work says all is done, the castle is ready");
                Check(c.Work(_keep, () => true) && c.Ready, "contract 1: asked again, Work says at once that all is done");
                _castle = c;
                ShapedCastle none = ShapedCastle.Read(Path.Combine(_dir, "never there"), Stage, null, out string why);
                Check(none == null && !string.IsNullOrEmpty(why), "contract 1: a folder that isn't there gives no castle and says why (" + why + ")");
                ShapedResult open = ShapedScatter.Plan(300, 300, 0, 20, 20, 80, _keep, null);
                Check(Of(open).Count == 0, "contract 4: without a castle scatter stays the game's, so there are no places (" + Of(open).Count + ", " + open?.Why + ")");
            }

            private (string, double, double, double)[] Points() => new[]
            {
                ("on the east wall", 248.0, 225.0, 8.0), ("over the gate", 248, 201, 8), ("near the gate", 248, 188, 8), ("near the tower", 247.5, 172, 8), ("at the north-east corner", 247.5, 247.5, 8), ("on the north wall", 230, 248, 8), ("just east of the cut", 216, 248, 8), ("just west of the cut", 208, 248, 8), ("on the north wall's west end", 170, 247.5, 8),
                ("on the west wall", 152, 205, 8), ("at the head of the stair", 155, 181, 8), ("at the south-west corner", 152, 152, 8), ("on the south wall", 190, 152, 8), ("on the tower's closed floor", 244, 156, 8), ("on the tower's top", 244, 156, 14), ("in a corner of the tower's top", 250.5, 149.5, 14)
            };

            private static double FromGate(Ask a) => a.G.Gates.Min(g => Far(g[0], g[1], a.X, a.Y));

            private void OnMyWalls()
            {
                var asks = (from p in Points() from men in new[] { 1, 7, 60, 400 } from reach in new[] { 20.0, 80, 200 } select On(p.Item1, p.Item2, p.Item3, p.Item4, men, reach)).ToList();
                var all = Hold("on my castle", asks, Always);
                Check(all.All(q => Of(q.Item2).Count > 0), "battle-shaped.scatter: every order on a walk or a tower's floor of my castle brings places (" + (all.Where(q => Of(q.Item2).Count == 0).Select(q => q.Item1 + ": " + q.Item2.Why).FirstOrDefault() ?? "all " + all.Count) + ")");
                // which way they look, station by station
                var one = On("on the east wall", 248, 225, 8, 2000, 200); ShapedResult r = one.Plan();
                string turned = TurnedOut(one, r);
                Check(turned == null, "battle-shaped.looks-out: each scattered man looks out: he need not turn more than 75 degrees to see the field (" + (turned ?? "all " + Of(r).Count) + ")");
                Hold("on the four straight walls of my castle", new[] { On("on the east wall", 248, 225, 8, 12, 40), On("on the north wall", 180, 248, 8, 12, 40), On("on the west wall", 152, 205, 8, 12, 40), On("on the south wall", 190, 152, 8, 12, 40) }, new (string, string, Rule)[] { ("contract 3", "told nothing, a man looks to the middle of what he sees, " + N(Turning) + " degrees allowed", ToTheMiddle) });
                Hold("on my castle", asks.Where(a => a.Men == 400), new (string, string, Rule)[] { ("battle-shaped.least-view", "nobody is sent where he sees less than 1.5 in 100 of the field past my own men, but for one who sees a gate's ground, who may even see nothing else, and for a slit's man", Enough) });
                Hold("for orders 45 m and more from the gate", asks.Where(a => FromGate(a) > 45 && a.Men == 60 && a.Reach == 20), new (string, string, Rule)[] { ("battle-shaped.way-counts", "by the views and ways the build tells, the best comes first, ten metres on foot counting as 1 in 100, with nothing of the gate within reach", BestFirst) }, 0.25);
                Hold("for orders 22 m and more from the gate", asks.Where(a => FromGate(a) > 22 && a.Men == 60 && a.Reach == 80), new (string, string, Rule)[] { ("battle-shaped.at-gate", "the gate doesn't count: by the views and ways the build tells, the best comes first also with the gate within reach", BestFirst) }, 0.25);
                double off = all.Where(q => q.Item1.Z == 8).SelectMany(q => Of(q.Item2).Where(p => p.Z == 8).Select(p => Math.Abs(p.Along - q.Item1.OnFoot().To(p.X, p.Y, p.Z)))).DefaultIfEmpty(999).Max();
                Check(off <= 4, "contract 1: Along tells the metres on foot from the order's point, on the walk within 4 m of my own measure, up to 200 m away (" + N(off) + " m off at most)");
                // the same with a wall that is only 3.2 m high, and one of 12 m
                foreach (double high in new[] { 3.2, 12 })
                {
                    var k = new Keep(high); ShapedCastle c = Looked(k, k.Write(Path.Combine(_dir, "keep " + N(high))), Stage, null, out string fault);
                    if (c == null) { Check(false, "battle-shaped.any-ground: my castle with walls " + N(high) + " m high is read (" + fault + ")"); continue; }
                    Hold("on my castle with walls " + N(high) + " m high", from p in Points() from men in new[] { 12, 400 } select new Ask { G = k, C = c, Where = p.Item1, X = p.Item2, Y = p.Item3, Z = p.Item4 - 8 + high, Men = men }, Always);
                }
            }

            private void ByChance()
            {
                var chance = new Random(20261227);
                // on walks and floors, and on the stairs between them
                var walks = new List<double[]>();
                for (double x = 150; x <= 252; x += 0.7) for (double y = 148; y <= 250; y += 0.7) foreach (double z in _keep.Floors(x, y)) if (z > 3) walks.Add(new[] { x, y, z });
                // 400, 100 and 120 of them, whatever time it takes: so every run has the same cases
                string none = null; var free = new Tally(Always); Ask last = null;
                for (int i = 0; i < 400; i++)
                {
                    double[] at = walks[chance.Next(walks.Count)];
                    Ask a = On("by chance " + i + " at " + At(at), at[0], at[1], at[2], chance.Next(5) == 0 ? chance.Next(400) : chance.Next(80), 20 + chance.Next(181));
                    if (chance.Next(3) == 0) a.Shooters = chance.Next(a.Men + 1);
                    if (last != null && chance.Next(3) == 0) a.Taken = Of(last.Plan());
                    if (chance.Next(3) == 0) a.Toward = chance.Next(2) == 0 ? new ShapedToward(Block(20 + chance.Next(360), 20 + chance.Next(360), 1 + chance.Next(140)), null) : new ShapedToward(null, Turned(chance.NextDouble() * 360));
                    free.Add(a, a.Plan()); last = a;
                }
                free.Tell("in cases by chance, some with other formations' places, some told to face something");
                // enemies on the walls
                var held = new Tally(Always);
                for (int i = 0; i < 100; i++)
                {
                    double[] at = walks[chance.Next(walks.Count)], foe = walks[chance.Next(walks.Count)];
                    double wide = 3 + chance.Next(25);
                    var k = new Held(_keep, (x, y, z) => Far(x, y, foe[0], foe[1]) < wide && Math.Abs(z - foe[2]) < 2);
                    var a = new Ask { G = k, C = _castle, Where = "by chance " + i + " at " + At(at) + ", the enemy within " + N(wide) + " m of " + At(foe), X = at[0], Y = at[1], Z = at[2], Men = 1 + chance.Next(300), Reach = 80 };
                    held.Add(a, a.Plan());
                }
                held.Tell("with enemies on the walls, in cases by chance");
                // about a wall of 3.2 m: on its walk, on its stair, and in the yard within 6 m of the walk; not where two walls or the stair's head are about equally near
                var low = new Keep(3.2, 5); ShapedCastle seen = Looked(low, low.Write(Path.Combine(_dir, "chance")), Stage, null, out string fault); var spots = new List<double[]>();
                if (seen == null) { Check(false, "battle-shaped.any-ground: my castle with walls of 3.2 m is read (" + fault + ")"); return; }
                for (double x = 150.3; x <= 252; x += 0.7) for (double y = 148.3; y <= 250; y += 0.7) foreach (double z in low.Floors(x, y))
                {
                    if (z > 0.4) { spots.Add(new[] { x, y, z }); continue; }
                    if (z > 0.01 || low.Field(x, y, out _) || x < 160 && y > 165 && y < 192) continue;
                    double[] meant = new Ask { G = low, X = x, Y = y, Z = z }.Start();
                    if (meant[2] > 3 && low.OnStraightWall(meant[0], meant[1]) && Math.Sqrt(Math.Pow(meant[0] - x, 2) + Math.Pow(meant[1] - y, 2) + Math.Pow(meant[2], 2)) < 5.7) spots.Add(new[] { x, y, z });
                }
                var about = new Tally(Always); int yard = 0;
                for (int i = 0; i < 120; i++)
                {
                    // every other one in the yard
                    bool below = i % 2 == 0; List<double[]> half = spots.Where(q => (q[2] < 0.01) == below).ToList(); double[] at = half[chance.Next(half.Count)]; if (at[2] < 0.01) yard++;
                    var a = new Ask { G = low, C = seen, Where = "by chance " + i + " at " + At(at), X = at[0], Y = at[1], Z = at[2], Men = 1 + chance.Next(300), Reach = 20 + chance.Next(61) }; ShapedResult r = a.Plan();
                    about.Add(a, r); if (at[2] < 0.01 && Of(r).Count == 0) none = none ?? a + ": " + r?.Why;
                }
                about.Tell("about a wall of 3.2 m, in cases by chance on its walk, on its stair and in the yard beside it");
                Check(yard > 0 && none == null, "contract 4: an order in the yard within 6 m of a walk brings places, wherever it lies (" + (none ?? yard + " orders") + ")");
                Console.WriteLine("        " + free.Orders + " cases by chance, " + held.Orders + " with enemies on the walls, and " + about.Orders + " about a low wall");
            }

            /// <summary>My castle with enemies on it.</summary>
            private sealed class Held : Ground
            {
                private readonly Ground _g;
                public Held(Ground g, Func<double, double, double, bool> enemy) { _g = g; Enemy = enemy; Gates = g.Gates; Steep = g.Steep; }
                public override Ground Itself => _g;
                public override IEnumerable<double> Floors(double x, double y) => _g.Floors(x, y);
                public override bool Free(double ax, double ay, double az, double bx, double by, double bz) => _g.Free(ax, ay, az, bx, by, bz);
                public override bool Field(double x, double y, out double z) => _g.Field(x, y, out z);
                public override double Bare(double x, double y) => _g.Bare(x, y);
            }

            /// <summary>My castle after a stretch of it has gone: there nobody can stand any more. It was looked through while it was whole.</summary>
            private sealed class Gone : Ground
            {
                private readonly Ground _g; private readonly Func<double, double, bool> _where;
                public Gone(Ground g, Func<double, double, bool> where) { _g = g; _where = where; Gates = g.Gates; Steep = g.Steep; }
                public override Ground Itself => _g;
                public override IEnumerable<double> Floors(double x, double y) => _where(x, y) ? Enumerable.Empty<double>() : _g.Floors(x, y);
                public override bool Free(double ax, double ay, double az, double bx, double by, double bz) => _g.Free(ax, ay, az, bx, by, bz);
                public override bool Field(double x, double y, out double z) => _g.Field(x, y, out z);
                public override double Bare(double x, double y) => _g.Bare(x, y);
            }

            private void WayOnFoot()
            {
                // 4 m apart as the crow flies, on foot round the whole castle
                foreach (var (where, x, beyond) in new (string, double, Func<ShapedPlace, bool>)[] { ("just east of the cut", 216, p => p.X < 212 && p.Y > 240), ("just west of the cut", 208, p => p.X > 212 && p.Y > 240) })
                    foreach (double reach in new[] { 20.0, 80, 200 })
                    {
                        Ask a = On(where, x, 248, 8, 2000, reach); ShapedResult r = a.Plan();
                        int over = Of(r).Count(beyond);
                        Check(Of(r).Count > 0 && over == 0, "battle-shaped.scatter-reach: " + where + " in the walk, with a reach of " + N(reach) + " m, nobody is sent to the other side of it, 4 m away and more than 300 on foot (" + over + " of " + Of(r).Count + ")");
                    }
                // just within, just beyond, on a straight wall and round corners
                var wrong = new List<string>(); int looked = 0;
                foreach (var (where, x, y) in new[] { ("on the east wall", 248.0, 225.0), ("on the south wall", 190, 152), ("on the west wall", 152, 215) })
                    for (double reach = 20; reach <= 200; reach += reach < 60 ? 2 : 15)
                    {
                        Ask a = On(where, x, y, 8, 3000, reach); ShapedResult r = a.Plan(); looked++;
                        string far = OnFoot(a, r), gap = EveryGap(a, r);
                        if (far != null) wrong.Add(a + ": " + far);
                        if (gap != null) wrong.Add(a + ": " + gap);
                    }
                Check(wrong.Count == 0, "battle-shaped.scatter-reach: from 20 to 200 m, with archers to spare, the gaps just within the reach have men and nothing beyond it has (" + (wrong.Count == 0 ? looked + " orders" : wrong.Count + ", as " + wrong[0]) + ")");
                int last = -1; bool grows = true;
                foreach (double reach in new[] { 20.0, 40, 80, 120, 200 }) { int n = Of(On("on the west wall", 152, 215, 8, 3000, reach).Plan()).Count; grows &= n >= last; last = n; }
                Check(grows, "battle-shaped.scatter-reach: a longer reach never brings fewer places");
            }

            private void TheGate()
            {
                // the gate lies at y 200, 8 m below the walk; I ask well within 20 m of it and well beyond
                foreach (double off in new[] { 0.0, 6, 12, 16, -6, -12, -16 })
                {
                    Ask a = On(N(Math.Abs(off)) + " m " + (off < 0 ? "south" : "north") + " of the gate", 248, 200 + off, 8, 400, 80); int plain = PlainlyOver(a, 25).Count;
                    Check(plain >= 5, "battle-shaped.gate-first: scattered " + a.Where + ", there are stations close by that see the ground before it (" + plain + ")");
                    foreach (int men in new[] { 1, 4, plain })
                    {
                        string wrong = GateFirst(a, a.With(q => q.Men = men).Plan());
                        Check(wrong == null, "battle-shaped.gate-first: of " + men + " men scattered " + a.Where + " all see the ground before it or its gateway (" + (wrong ?? "all " + men) + ")");
                    }
                }
                // a place farther off that sees it well counts too, as the tower's top
                Ask over = On("over the gate", 248, 200, 8, 400, 80); List<ShapedPlace> all = PlainlyOver(over, GateFrom - 1); string late = GateFirst(over, over.With(q => q.Men = all.Count).Plan()); ShapedPlace far = all.OrderByDescending(p => Far(p.X, p.Y, 249.5, 200)).First();
                Check(late == null, "battle-shaped.gate-near: over the gate, with as many men as there are stations up to " + N(GateFrom - 1) + " m from it that see the ground before it, the farthest " + At(far) + ", all of them see it (" + (late ?? "all " + all.Count) + ")");
                // farther than 20 m the gate counts for nothing: a lone archer goes to the best place by the build's own numbers
                foreach (double off in new[] { 24.0, 30, 40, -24, -28 })
                {
                    Ask a = On(N(Math.Abs(off)) + " m " + (off < 0 ? "south" : "north") + " of the gate", 248, 200 + off, 8, 1, 20);
                    string wrong = BestFirst(Of(a.Plan()), Of(a.With(q => q.Men = 3000).Plan()));
                    Check(wrong == null, "battle-shaped.at-gate: a lone archer scattered " + a.Where + ", so not given at the gate, goes to the best place, the nearer one where the view is alike (" + (wrong ?? At(Of(a.Plan()).First())) + ")");
                }
                // and by my own measure, all round the castle
                var off0 = new List<string>(); int asked = 0;
                foreach (var (where, x, y, z) in Points())
                {
                    Ask a = On(where, x, y, z, 1, 40); ShapedPlace p = Of(a.Plan()).FirstOrDefault(); if (p == null || FromGate(a) < 45) continue;
                    asked++;
                    ShapedPlace better = Of(a.With(b => b.Men = 3000).Plan()).OrderByDescending(q => Part(_keep, q) - a.OnFoot().To(q.X, q.Y, q.Z) / 1000).First();
                    double his = Part(_keep, p) - a.OnFoot().To(p.X, p.Y, p.Z) / 1000, best = Part(_keep, better) - a.OnFoot().To(better.X, better.Y, better.Z) / 1000;
                    if (his < 0.6 * best) off0.Add(a.Where + ", " + N(FromGate(a)) + " m from the gate, " + About(a, p) + " with " + N(100 * his) + " in 100, " + At(better) + " has " + N(100 * best));
                }
                Check(off0.Count == 0 && asked > 4, "battle-shaped.best-view: a lone archer goes to a place that has at least six tenths of the best view there is, by my own measure of the field within 80 m less his way (" + (off0.FirstOrDefault() ?? asked + " orders") + ")");
            }

            private void GapsAndSlits()
            {
                foreach (var (where, x, y, z) in Points())
                {
                    Ask a = On(where, x, y, z, 3000, 80); ShapedResult r = a.Plan();
                    string gap = EveryGap(a, r);
                    Check(gap == null, "battle-shaped.scatter: " + where + ", with archers to spare, every gap between the teeth that is within reach and shows at least a twentieth of the field has its man (" + (gap ?? "all") + ")");
                }
                Ask tower = On("on the tower's closed floor", 244, 156, 8, 3000, 80); ShapedResult t = tower.Plan();
                foreach (double[] s in _keep.Slits)
                {
                    List<ShapedPlace> near = Of(t).Where(p => p.Z == 8 && Far(p.X, p.Y, s[0], s[1]) < 2.4 && Keep.In(p.X, p.Y, Keep.T0, Keep.T2, Keep.T1, Keep.T3)).ToList();
                    var behind = new ShapedPlace { X = s[0] - 1 * s[3], Y = s[1] - 1 * s[4], Z = 8, Fx = s[3], Fy = s[4] };
                    double sees = (double)Seen(_keep, behind, out int all).Count / Math.Max(1, all);
                    string where = "the slit at " + N(s[0]) + " " + N(s[1]);
                    Check(near.Count <= 1, "battle-shaped.slit: " + where + " has no more than one man (" + string.Join(", ", near.Select(At)) + ")");
                    Check(near.Count >= 1, "battle-shaped.slit: " + where + " has its man, with " + (3000 - Of(t).Count) + " archers left without a station; a man right behind it sees " + N(100 * sees) + " in 100 of the field, and " + N(100 * Fan(_keep, behind, Math.Atan2(s[4], s[3]))) + " in the 75 degrees to each side (" + (near.Count == 0 ? "nobody" : At(near[0])) + ")");
                    if (near.Count == 1) Check(Math.Abs((near[0].X - s[0]) * s[4] - (near[0].Y - s[1]) * s[3]) <= 0.5, "battle-shaped.slit: he stands right behind it, at most half a metre to the side (" + At(near[0]) + " at " + where + ")");
                }
                ShapedPlace back = Of(t).FirstOrDefault(p => p.Z == 8 && Keep.In(p.X, p.Y, 237, 149, 251, 163) && _keep.Slits.All(q => Far(q[0], q[1], p.X, p.Y) >= 2.4) && Far(p.X, p.Y, 236.4, 152.2) > 3 && Far(p.X, p.Y, 247.9, 163.6) > 3 && ThroughASlit(_keep, p));
                Check(back == null, "battle-shaped.slit: nobody stands farther back in the tower's closed room who sees out only through a slit (" + At(back) + ")");
                // the same slits in a castle that stands slanted on the map
                foreach (double turn in new[] { 20.0, 45 })
                {
                    var k = new Keep(8, 12, false, turn); ShapedCastle c = Looked(k, k.Write(Path.Combine(_dir, "slits " + N(turn))), Stage, null, out string fault);
                    if (c == null) { Check(false, "battle-shaped.any-ground: my castle turned by " + N(turn) + " degrees is read (" + fault + ")"); continue; }
                    var (mx, my) = k.ToMap(244, 156); ShapedResult r = new Ask { G = k, C = c, Where = "on the tower's closed floor", X = mx, Y = my, Z = 8, Men = 3000 }.Plan();
                    int[] men = k.Slits.Select(q => Of(r).Count(p => { var (x, y) = k.Own(p.X, p.Y); return Math.Abs(p.Z - 8) < 0.1 && Far(p.X, p.Y, q[0], q[1]) < 2.4 && Keep.In(x, y, Keep.T0, Keep.T2, Keep.T1, Keep.T3); })).ToArray();
                    Check(men.All(n => n == 1), "battle-shaped.slit: in my castle turned by " + N(turn) + " degrees, with men to spare, each of the tower's four slits has one man (" + string.Join(", ", men) + ")");
                }
                // along the walls before men behind men
                foreach (var (where, x, y, reach) in new[] { ("on the east wall", 248.0, 232.0, 60.0), ("on the west wall", 152, 215, 60), ("on the south wall", 190, 152, 30) })
                {
                    Ask a = On(where, x, y, 8, 3000, reach); Way w = a.OnFoot();
                    int gaps = _keep.Gaps.Count(g => g[2] == 8 && w.To(g[0] - 1.1 * g[3], g[1] - 1.1 * g[4], 8) <= reach - 3);
                    string pair = InSecondRow(Of(a.With(q => q.Men = gaps).Plan()));
                    Check(gaps > 5 && pair == null, "battle-shaped.scatter: " + where + ", as many archers as there are gaps within " + N(reach) + " m go on along the walls, none is put behind another (" + (pair ?? gaps + " men") + ")");
                }
            }

            private string InSecondRow(List<ShapedPlace> l)
            {
                foreach (ShapedPlace p in l.Where(p => p.Z == 8))
                {
                    double[] g = _keep.Gaps.Where(q => q[2] == 8).OrderBy(q => Far(q[0], q[1], p.X, p.Y)).First();
                    ShapedPlace before = l.FirstOrDefault(q => q.Z == p.Z && Math.Abs((q.X - p.X) * g[4] - (q.Y - p.Y) * g[3]) < 0.6 && (q.X - p.X) * g[3] + (q.Y - p.Y) * g[4] is double ahead && ahead > 0.5 && ahead < 2);
                    if (before != null) return At(p) + " behind " + At(before);
                }
                return null;
            }

            private readonly Dictionary<(Ground, int), ShapedPlace> _alone = new Dictionary<(Ground, int), ShapedPlace>();
            /// <summary>This station of that castle asked for alone, with the enemy everywhere else, so that nobody of mine is about. Null when it isn't given.</summary>
            private ShapedPlace Alone(Ask of, ShapedPlace p)
            {
                Ground g = of.G.Itself;
                if (!_alone.TryGetValue((g, p.Station), out ShapedPlace alone))
                {
                    var only = new Ask { G = new Held(g, (x, y, z) => Far(x, y, p.X, p.Y) > 0.4 || Math.Abs(z - p.Z) > 1), C = of.C, Where = "alone at " + At(p), X = p.X, Y = p.Y, Z = p.Z, Men = 1, Reach = 20 };
                    _alone[(g, p.Station)] = alone = Of(only.Plan()).FirstOrDefault(q => q.Station == p.Station);
                }
                return alone;
            }

            /// <summary>What others see from elsewhere takes nothing from a view: with nobody of mine within 2 m of him it is the one he has alone.</summary>
            private string WholeViews(Ask a, ShapedResult r)
            {
                int asked = 0;
                foreach (ShapedPlace p in Of(r))
                {
                    if (Beside(Of(r), p, 2)) continue;
                    ShapedPlace alone = Alone(a, p);
                    if (alone == null) continue;
                    asked++;
                    if (Math.Abs(alone.View - p.View) > 0.005) return At(p) + " is told as " + N(100 * p.View) + " in 100 among the others, and as " + N(100 * alone.View) + " alone";
                }
                return asked == 0 ? "nobody stands 2 m from the next man" : null;
            }

            private void WhatOthersSee()
            {
                foreach (var (where, x, y, z) in new[] { ("on the east wall", 248.0, 232.0, 8.0), ("on the west wall", 152, 215, 8), ("on the south wall", 190, 152, 8) })
                {
                    Ask a = On(where, x, y, z, 10, 20); string wrong = WholeViews(a, a.Plan());
                    Check(wrong == null, "battle-shaped.best-view: 10 men " + where + " within 20 m: what the others see from elsewhere takes nothing from a man's view (" + (wrong ?? "each who stands 2 m and more from the next has the view he has alone") + ")");
                }
                Ask many = On("on the east wall", 248, 232, 8, 3000, 20); List<ShapedPlace> crowd = Of(many.Plan()); string more = null; int close = 0; double told = 0, whole = 0;
                foreach (ShapedPlace p in crowd)
                {
                    ShapedPlace alone = Alone(many, p);
                    if (alone == null) continue;
                    if (p.View > alone.View + 0.005) more = more ?? At(p) + " is told as " + N(100 * p.View) + " in 100 among the others, and as " + N(100 * alone.View) + " alone";
                    if (Beside(crowd, p, 1.3)) { close++; told += p.View; whole += alone.View; }
                }
                Check(crowd.Count > 0 && more == null, "battle-shaped.best-view: with every station taken nobody is told a larger view than he has alone (" + (more ?? crowd.Count + " men") + ")");
                Check(close > 3 && told < 0.95 * whole, "battle-shaped.best-view: my own men standing in his way take from a man's view: the " + close + " who stand within 1.3 m of another are told as " + N(100 * told) + " in 100 all together, each alone they would be " + N(100 * whole));
            }

            /// <summary>The share of the field he sees out to 80 m, 75 degrees to each side of straight over his wall, by my own count: every 3 degrees, every 10 m.</summary>
            private static double Fan(Ground g, ShapedPlace p, double straight)
            {
                int seen = 0, all = 0;
                for (int a = -75; a <= 75; a += 3) for (int d = 10; d <= 80; d += 10)
                {
                    double way = straight + a * Math.PI / 180, x = p.X + d * Math.Cos(way), y = p.Y + d * Math.Sin(way);
                    if (!g.Field(x, y, out double z)) continue;
                    all++;
                    if (g.Free(p.X, p.Y, p.Z + Eye, x, y, z + Breast)) seen++;
                }
                return (double)seen / Math.Max(1, all);
            }

            /// <summary>
            /// Equal walls give equal views whichever way they look. My castle's four walls are alike, and the castle stands straight on the map, turned by 20 degrees, by 45 and by 180: sixteen walls in all. So each wall looks more than one way, and it shows whether a fault goes
            /// with the wall or with the way it looks. The men in the
            /// middle of a gap are asked for alone, one by one, and what the build tells of them is held against my own count, because they don't stand equally far behind the teeth everywhere.
            /// </summary>
            private void EveryWall()
            {
                var told = new List<(string, double, string)>(); var west = new List<double>(); var east = new List<double>();
                foreach (double turn in new[] { 0.0, 20, 45, 180 })
                {
                    Keep k = _keep; ShapedCastle c = _castle; string fault = null;
                    if (turn != 0) { k = new Keep(8, 12, false, turn); c = Looked(k, k.Write(Path.Combine(_dir, "turned " + N(turn))), Stage, null, out fault); }
                    if (c == null) { Check(false, "battle-shaped.any-ground: my castle turned by " + N(turn) + " degrees is read (" + fault + ")"); continue; }
                    foreach (var (side, x, y, way) in new[] { ("east", 248.0, 225.0, 0.0), ("north", 180, 248, 90), ("west", 152, 225, 180), ("south", 190, 152, 270) })
                    {
                        var (mx, my) = k.ToMap(x, y); string name = "the castle's " + side + " wall, which looks to " + N((way + turn) % 360) + " degrees,";
                        double times = InTheGaps(k, c, name, mx, my, (way + turn) * Math.PI / 180, out int men, out string first);
                        if (men < 3) { Check(false, "contract 3: on " + name + " men stand in the middle of the gaps (" + men + ")"); continue; }
                        told.Add((name, times, first)); if (side == "west") west.Add(times); if (side == "east") east.Add(times);
                    }
                    if (turn != 0) Hold("on my castle turned by " + N(turn) + " degrees", Points().Select(p => { var (mx, my) = k.ToMap(p.Item2, p.Item3); return new Ask { G = k, C = c, Where = p.Item1, X = mx, Y = my, Z = p.Item4 }; }).ToList(), Always.Concat(new (string, string, Rule)[] { ("battle-shaped.looks-out", "each looks out: he need not turn more than 75 degrees to see the field", TurnedOut) }));
                }
                if (told.Count == 0) return;
                double middle = told.Select(t => t.Item2).OrderBy(v => v).ElementAt(told.Count / 2);
                foreach (var (name, times, example) in told)
                    Check(times > 0.7 * middle && times < 1.4 * middle, "contract 3: equal walls give equal views: on " + name + " a view is counted as on the others (" + N(times) + " times my own count, in the middle of all " + told.Count + " walls " + N(middle) + "; " + example + ")");
                Check(middle > 0.6 && middle < 1.6, "contract 3: a view is the share of the field a man sees out to 80 m, 75 degrees to each side of straight over the wall, by my own count (" + N(middle) + " times that, in the middle of " + told.Count + " walls)");
                if (west.Count > 0 && east.Count > 0) Check(west.Average() > 0.75 * east.Average(), "battle-shaped.ground-read: the field counts for a view also farther out than the ground is read: the wall 98 m behind the gate, which looks at ground up to 178 m from it, is told as good a view as the gate's own (" + N(west.Average()) + " times my own count against " + N(east.Average()) + ")");
            }

            /// <summary>What the build tells of men in the middle of the gaps, each asked for alone, against my own count; men: how many there were.</summary>
            private double InTheGaps(Keep k, ShapedCastle c, string wall, double mx, double my, double straight, out int men, out string first)
            {
                double views = 0, mine = 0; men = 0; string one = null;
                var a = new Ask { G = k, C = c, Where = "on " + wall.TrimEnd(','), X = mx, Y = my, Z = 8, Men = 3000, Reach = 35 };
                foreach (ShapedPlace p in Of(a.Plan()).OrderBy(q => Far(q.X, q.Y, mx, my)))
                {
                    if (men == 8) break;
                    double[] gap = k.Gaps.Where(q => Math.Abs(q[2] - p.Z) < 0.5).OrderBy(q => Far(q[0], q[1], p.X, p.Y)).First();
                    if (p.Z > 9 || !k.OnStraightWall(p.X, p.Y) || gap[3] * Math.Cos(straight) + gap[4] * Math.Sin(straight) < 0.99 || Math.Abs((p.X - gap[0]) * gap[4] - (p.Y - gap[1]) * gap[3]) > 0.35 || Far(p.X, p.Y, gap[0], gap[1]) > 1.5) continue;
                    ShapedPlace alone = Alone(a, p);
                    if (alone == null) continue;
                    double own = Fan(k, p, straight);
                    men++; views += alone.View; mine += own; one = one ?? At(p) + " is told as " + N(100 * alone.View) + " in 100, I count " + N(100 * own);
                }
                first = men + " men " + N(Far(mx, my, k.Gates[0][0], k.Gates[0][1])) + " m from the gate, " + one;
                return mine > 0 ? views / mine : 0;
            }

            /// <summary>Walls far from every gate, walls that hang together with a large terrace, and walls that are gone.</summary>
            private void FarAndWideAndGone()
            {
                // 158 m from the gate and from every marked stretch of wall, but with a marked place for an archer on it
                var wide = new Keep(8, 12, false, 0, true); ShapedCastle c = Looked(wide, wide.Write(Path.Combine(_dir, "wide")), Stage, null, out string fault); double x = wide.West(152);
                if (c == null) Check(false, "battle-shaped.any-ground: my castle with a west wall 158 m from its gate is read (" + fault + ")");
                else
                {
                    var asks = new[] { 215.0, 225, 200, 235 }.Select(y => new Ask { G = wide, C = c, Where = "on the far west wall", X = x, Y = y, Z = 8, Men = 60, Reach = 40 }).ToList();
                    var all = Hold("on a wall 158 m from the gate, where the map marks a place for an archer", asks, Always);
                    Check(all.All(q => Of(q.Item2).Count > 10), "battle-shaped.garrison-reaches: a wall far from every gate has its shooting places when the map marks one for an archer on it (" + string.Join(", ", all.Select(q => Of(q.Item2).Count + (q.Item2.Why == null ? "" : " " + q.Item2.Why))) + ")");
                    double times = InTheGaps(wide, c, "the far west wall", x, 225, Math.PI, out int men, out string first);
                    Check(men >= 3 && times > 0.7 && times < 1.7, "battle-shaped.ground-read: and the field it looks at counts as at any other wall (" + N(times) + " times my own count; " + first + ")");
                }
                // a terrace over the whole yard
                var deck = new Keep(8, 12, false, 0, false, true); c = Looked(deck, deck.Write(Path.Combine(_dir, "deck")), Stage, null, out fault);
                if (c == null) Check(false, "battle-shaped.floor-most: my castle with a terrace over its yard is read (" + fault + ")");
                else
                    foreach (var (where, px, py) in new[] { ("on the east wall", 248.0, 225.0), ("on the south wall", 190, 152), ("on the west wall", 152, 215) })
                    {
                        var a = new Ask { G = deck, C = c, Where = where, X = px, Y = py, Z = 8, Men = 3000, Reach = 60 }; ShapedResult r = a.Plan(); string gap = EveryGap(a, r);
                        Check(gap == null && LooksOut(a, r) == null, "battle-shaped.floor-most: with a terrace of 8,000 m2 that hangs together with the walls they are left out nowhere: " + where + " every gap has its man (" + (gap ?? LooksOut(a, r) ?? Of(r).Count + " places") + ")");
                    }
                // the ground goes on under both stairs
                var under = new Keep(8, 12, false, 0, false, false, 0, true); c = Looked(under, under.Write(Path.Combine(_dir, "under")), Stage, null, out fault);
                if (c == null) Check(false, "battle-shaped.under-a-stair: my castle with ground under its stairs is read (" + fault + ")");
                else
                {
                    var asks = Points().Select(p => new Ask { G = under, C = c, Where = p.Item1, X = p.Item2, Y = p.Item3, Z = p.Item4, Men = 400, Reach = 60 }).ToList(); var all = Hold("on my castle where the ground goes on under the stairs", asks, Always);
                    int least = all.Min(q => Of(q.Item2).Count);
                    Check(least > 0, "battle-shaped.under-a-stair: ground under a stair cuts no wall off from its way down: every order on a walk or a tower's floor brings places (" + (least > 0 ? least + " at least" : all.Where(q => Of(q.Item2).Count == 0).Select(q => q.Item1 + ": " + q.Item2?.Why).First()) + ")");
                }
                // a stretch of the east wall falls after the castle was looked through
                bool Fallen(double px, double py) => px > 244 && py > 208 && py < 232;
                foreach (var (where, py) in new[] { ("20 m beside a stretch of wall that has fallen", 182.0), ("just beside a stretch of wall that has fallen", 204) })
                {
                    var a = new Ask { G = new Gone(_keep, Fallen), C = _castle, Where = where, X = 248, Y = py, Z = 8, Men = 400, Reach = 80 }; List<ShapedPlace> l = Of(a.Plan()); int there = l.Count(p => Fallen(p.X, p.Y));
                    Check(l.Count > 0 && there == 0, "battle-shaped.ground-gone: scattered " + where + ", nobody is sent where one can't stand any more (" + there + " of " + l.Count + ")");
                }
            }

            /// <summary>
            /// The opening for the stair in the tower's top is no edge of it: nobody up there looks across it, as if the field or the yard began there. Whoever stands beside it and looks out over the parapet is right.
            /// </summary>
            private static string AcrossTheOpening(Ask a, ShapedResult r)
            {
                var k = (Keep)a.G.Itself;
                foreach (ShapedPlace p in Of(r).Where(q => Math.Abs(q.Z - k.High - 6) < 0.1))
                    for (double d = 0.25; d < 15; d += 0.25)
                    {
                        var (x, y) = k.Own(p.X + d * p.Fx, p.Y + d * p.Fy);
                        if (!Keep.In(x, y, 237, 149, 251, 163)) break;                                    // over the rim and out
                        if (Keep.In(x, y, 239, 159, 247, 161)) return About(a, p) + " looks across the opening, which begins " + N(d) + " m before him";
                    }
                return null;
            }

            /// <summary>Nor does an archer get a place beside it. The top reaches from 237 to 251 and from 149 to 163; whoever stands farther than 2 m from its rim stands at the opening.</summary>
            private static string BesideTheOpening(Ask a, ShapedResult r)
            {
                var k = (Keep)a.G.Itself;
                List<ShapedPlace> top = Of(r).Where(p => Math.Abs(p.Z - k.High - 6) < 0.1).ToList(), at = top.Where(p => { var (x, y) = k.Own(p.X, p.Y); return Keep.In(x, y, 239.1, 151.1, 248.9, 160.9); }).ToList();
                return at.Count == 0 ? null : at.Count + " of " + top.Count + " men up there stand beside the opening, not at the rim, as " + About(a, at[0]);
            }

            private void TheStairsOpening()
            {
                foreach (double turn in new[] { 0.0, 45 })
                {
                    Keep k = _keep; ShapedCastle c = _castle; string fault = null;
                    if (turn != 0) { k = new Keep(8, 12, false, turn); c = Looked(k, k.Write(Path.Combine(_dir, "opening " + N(turn))), Stage, null, out fault); }
                    if (c == null) { Check(false, "battle-shaped.any-ground: my castle turned by " + N(turn) + " degrees is read (" + fault + ")"); continue; }
                    foreach (var (where, x, y, z, men, reach) in new[] { ("on the tower's top", 244.0, 156.0, 14.0, 3000, 20.0), ("over the gate", 248, 201, 8, 400, 80) })
                    {
                        var (mx, my) = k.ToMap(x, y); var a = new Ask { G = k, C = c, Where = where, X = mx, Y = my, Z = z, Men = men, Reach = reach }; ShapedResult r = a.Plan(); int up = Of(r).Count(p => p.Z > 13);
                        string across = AcrossTheOpening(a, r), beside = BesideTheOpening(a, r), whose = where + (turn == 0 ? "" : " of my castle turned by " + N(turn) + " degrees");
                        Check(up > 0 && across == null, "battle-shaped.stair-opening: scattered " + whose + ", nobody on the tower's top looks across the opening for its stair (" + (across ?? up + " men up there") + ")");
                        // one archer in forty who stands a metre from it and looks out over the parapet: nothing to notice
                        Judge("battle-shaped.stair-opening: scattered " + whose + ", nobody on the tower's top gets a place beside that opening", up == 0 ? "nobody is up there" : beside, 0.06, up + " men up there");
                    }
                }
            }

            private void HowMany()
            {
                Ask a = On("on the east wall", 248, 225, 8, 3000, 80); ShapedResult most = a.Plan(); int room = Of(most).Count;
                Check(room > 50 && most.CanShoot == room, "contract 4: with 3000 archers the stations are filled and the others get none of ours (" + room + " stations, " + most.CanShoot + " can shoot)");
                foreach (int men in new[] { 1, 2, 10, room - 1, room, room + 1 }) { int n = Of(a.With(q => q.Men = men).Plan()).Count; Check(n == Math.Min(men, room), "battle-shaped.scatter: " + men + " archers get " + Math.Min(men, room) + " places where there are " + room + " stations (" + n + ")"); }
                foreach (var (men, shooters) in new[] { (0, 0), (50, 0), (50, 10), (50, 1), (300, 49) })
                {
                    ShapedResult r = a.With(q => { q.Men = men; q.Shooters = shooters; }).Plan();
                    Check(Of(r).Count == shooters && r.CanShoot == shooters, "contract 4: of " + men + " men " + shooters + " have something to shoot: they alone get places (" + Of(r).Count + " places, " + r.CanShoot + " can shoot)");
                }
                string Same(IList<ShapedPlace> l, IList<ShapedPlace> m) => Alike(l, m);
                ShapedResult ten = a.With(q => { q.Men = 50; q.Shooters = 10; }).Plan(), alone = a.With(q => q.Men = 10).Plan();
                Check(Same(Of(ten), Of(alone)) == null, "contract 4: men with nothing to shoot don't change where the ten archers beside them go (" + (Same(Of(ten), Of(alone)) ?? "the same") + ")");
                foreach (var (where, x, y, z) in new[] { ("on the east wall", 248.0, 225.0, 8.0), ("near the gate", 248, 190, 8), ("on the tower's top", 244, 156, 14) })
                {
                    var large = new HashSet<int>(Of(On(where, x, y, z, 60).Plan()).Select(p => p.Station)); var off = new List<string>();
                    foreach (int men in new[] { 1, 5, 12, 30, 59 }) { ShapedPlace s = Of(On(where, x, y, z, men).Plan()).FirstOrDefault(p => !large.Contains(p.Station)); if (s != null) off.Add(men + " men: " + At(s) + " isn't among them"); }
                    Check(off.Count == 0, "battle-shaped.best-view: " + where + ", fewer men get places that 60 men get, too, the best of them (" + (off.FirstOrDefault() ?? "1, 5, 12, 30 and 59 men") + ")");
                }
            }

            private static string Alike(IList<ShapedPlace> a, IList<ShapedPlace> b)
            {
                if (a.Count != b.Count) return a.Count + " places against " + b.Count;
                for (int i = 0; i < a.Count; i++) if (a[i].X != b[i].X || a[i].Y != b[i].Y || a[i].Z != b[i].Z || a[i].Station != b[i].Station || Math.Abs(a[i].View - b[i].View) > 1e-9 || Math.Abs(a[i].Fx - b[i].Fx) > 1e-9 || Math.Abs(a[i].Fy - b[i].Fy) > 1e-9) return "number " + (i + 1) + " is " + At(a[i]) + " looking to " + N(a[i].Fx) + " " + N(a[i].Fy) + " against " + At(b[i]) + " looking to " + N(b[i].Fx) + " " + N(b[i].Fy);
                return null;
            }

            private void WhereTheOrderIs()
            {
                void Places(string id, bool should, string what, Ask a)
                {
                    ShapedResult r = a.Plan(); int n = Of(r).Count;
                    Check(should ? n > 0 : n == 0 && !string.IsNullOrEmpty(r.Why), id + ": " + what + (should ? " brings places" : " brings none, and says why") + " (" + n + " places, " + (r.Why ?? "no reason") + ")");
                }
                // a wall of 3.2 m: 4.5 m beside its walk is within 6 m also when the height counts
                var low = new Keep(3.2); ShapedCastle c = Looked(low, low.Write(Path.Combine(_dir, "low")), Stage, null, out string fault);
                Check(c != null, "battle-shaped.any-ground: a castle with walls 3.2 m high is read (" + (fault ?? "no fault") + ")");
                Ask Low(double x, double y, double z) => new Ask { G = low, C = c, Where = At(new[] { x, y, z }), X = x, Y = y, Z = z, Men = 30, Reach = 80 };
                if (c != null)
                {
                    Places("contract 4", true, "an order on the low walk", Low(248, 225, 3.2));
                    Places("contract 4", true, "an order in the yard 4.5 m beside the low walk's edge", Low(Keep.I2 - 4.5, 225, 0));
                    Places("contract 4", true, "an order in the yard 2 m beside the low walk's edge", Low(Keep.I2 - 2, 225, 0));
                    Places("contract 4", true, "a point 3 m beside the low walk's edge at the walk's own height", Low(Keep.I2 - 3, 225, 3.2));
                    Places("contract 4", false, "an order in the yard 8 m beside the low walk's edge", Low(Keep.I2 - 8, 225, 0));
                    Places("contract 4", false, "an order in the middle of the yard", Low(200, 215, 0));
                    Places("contract 4", false, "an order in the field 30 m before the wall", Low(280, 225, 0));
                }
                Places("contract 4", false, "an order in the middle of the yard under walls of 8 m", On("", 200, 215, 0));
                Places("contract 4", false, "an order in the field 60 m before the wall", On("", 310, 215, 0));
                // a roof over the walk: up to 6 m down the floor is meant
                Ask on = On("on the east wall", 248, 225); List<ShapedPlace> floor = Of(on.Plan());
                foreach (double up in new[] { 1.0, 3, 5.5 })
                {
                    List<ShapedPlace> under = Of(on.With(q => q.Z = 8 + up).Plan());
                    Check(floor.Count > 0 && Alike(under, floor) == null, "battle-shaped.roof: pointed at a roof " + N(up) + " m over the walk, scatter means the walk under it (" + (Alike(under, floor) ?? "the same " + floor.Count + " places") + ")");
                }
                // a roof on which one could stand, but which no way leads to; then the same where nobody gets to the walk under it either
                foreach (int kind in new[] { 1, 2 })
                {
                    string what = kind == 1 ? "a roof over the walk that nobody can get onto" : "such a roof where nobody gets to the walk under it either";
                    var roofed = new Keep(8, 12, false, 0, false, false, kind); ShapedCastle rc = Looked(roofed, roofed.Write(Path.Combine(_dir, "roof " + kind)), Stage, null, out string bad);
                    if (rc == null) { Check(false, "battle-shaped.any-ground: my castle with " + what + " is read (" + bad + ")"); continue; }
                    Ask below = new Ask { G = roofed, C = rc, Where = "on the walk under the roof", X = 248, Y = 219, Z = 8, Men = 60, Reach = 40 }; ShapedResult walk = below.Plan(), over = below.With(q => q.Z = 12).Plan();
                    if (kind == 1)
                    {
                        string other = Alike(Of(over), Of(walk));
                        Check(Of(walk).Count > 0 && other == null && Of(over).All(p => p.Z < 11 || p.Z > 13), "battle-shaped.roof: pointed at " + what + ", scatter means the walk under it: the answer is that of an order on the walk itself, and nobody is sent onto the roof (" + (other ?? Of(over).Count + " places") + ")");
                    }
                    else
                        foreach (var (where, r) in new[] { ("pointed at " + what, over), ("on that walk itself", walk) })
                            Check(Of(r).Count == 0 && !string.IsNullOrEmpty(r?.Why), "battle-shaped.roof: " + where + ", nobody gets a place where he can't go: no places, on the roof or elsewhere, and it says why (" + (Of(r).Count == 0 ? "none" : Of(r).Count + " places, as " + At(Of(r)[0])) + ", " + (r?.Why ?? "no reason") + ")");
                }
                Places("contract 2", false, "a point 9 m over the walk, more than the 6 m a roof may be over its floor,", on.With(q => q.Z = 17));
                // on the tower the floor one points at counts, not the one below it
                ShapedPlace top = Of(On("", 250.5, 149.5, 14, 1, 20).Plan()).FirstOrDefault();
                List<ShapedPlace> high = Of(On("on the tower's top", 244, 156, 14, 8, 20).Plan());
                Check(high.Count == 8 && high.Count(p => p.Z > 13) >= 6 && top != null && top.Z > 13, "battle-shaped.way-counts: men scattered on the tower's top take places up there, not on the floor below (" + high.Count(p => p.Z > 13) + " of " + high.Count + ", " + At(top) + ")");
            }

            /// <summary>An order on a stair: the way on foot counts from there, up and down, and not from the walk that lies beside it.</summary>
            private void OrdersOnAStair()
            {
                var low = new Keep(3.2, 5); ShapedCastle c = Looked(low, low.Write(Path.Combine(_dir, "stair")), Stage, null, out string fault);
                if (c == null) { Check(false, "battle-shaped.any-ground: a castle with walls 3.2 m high is read (" + fault + ")"); return; }
                foreach (var (where, k, castle, x, y) in new (string, Keep, ShapedCastle, double, double)[]
                {
                    // 0.7 m up from the lowest edge: nearer to it the point belongs to the stair by a hair only
                    ("at the foot of the stair to a low wall", low, c, 155.2, 175.7), ("in the middle of the stair to a low wall", low, c, 155.2, 177.5), ("at the top of the stair to a low wall", low, c, 155.2, 179.8),
                    ("at the foot of the tower's stair", _keep, _castle, 246.8, 160), ("in the middle of the tower's stair", _keep, _castle, 243, 160), ("at the top of the tower's stair", _keep, _castle, 239.2, 160)
                })
                {
                    var a = new Ask { G = k, C = castle, Where = where, X = x, Y = y, Z = k.Floors(x, y).First(), Men = 400, Reach = 60 }; ShapedResult r = a.Plan();
                    string far = OnFoot(a, r);
                    Check(Of(r).Count > 0 && far == null, "battle-shaped.from-the-stair: an order " + where + " brings places, and none is farther on foot from there than the reach (" + (far ?? Of(r).Count + " places" + (r.Why == null ? "" : ", " + r.Why)) + ")");
                    if (Of(r).Count == 0 || far != null) continue;
                    // the build may count the stair's slope and take larger steps than I do; the walk beside the stair would make it 7 to 12 m short from the middle and the foot of the low one
                    Way w = a.OnFoot(); double Short(ShapedPlace p) => w.To(p.X, p.Y, p.Z) - p.Along;
                    ShapedPlace least = Of(r).OrderByDescending(Short).First(), most = Of(r).OrderBy(Short).First();
                    string Told(ShapedPlace p) => At(p) + " told as " + N(p.Along) + " m, I count " + N(w.To(p.X, p.Y, p.Z));
                    Check(Short(least) <= 3 && Short(most) >= -8, "battle-shaped.from-the-stair: for an order " + where + " the way counts from there, up and down (shortest against mine: " + Told(least) + "; longest: " + Told(most) + ")");
                }
            }

            /// <summary>An order in the yard beside a wall: the way counts from the place on the walk that is meant. Counted from the yard it would lead round by the stair on the castle's other side, some 300 m.</summary>
            private void OrdersInTheYard()
            {
                var low = new Keep(3.2, 5); ShapedCastle c = Looked(low, low.Write(Path.Combine(_dir, "yard")), Stage, null, out string fault);
                if (c == null) { Check(false, "battle-shaped.any-ground: a castle with walls 3.2 m high is read (" + fault + ")"); return; }
                foreach (double off in new[] { 2.0, 4.5 })
                {
                    var a = new Ask { G = low, C = c, Where = "in the yard " + N(off) + " m from the edge of the east wall's walk", X = Keep.I2 - off, Y = 225, Z = 0, Men = 3000, Reach = 40 }; ShapedResult r = a.Plan();
                    double way = low.From(a.X, a.Y, 0, 400).To(248.4, 225, 3.2); string far = OnFoot(a, r), gap = EveryGap(a, r);
                    Check(way > 65 && Of(r).Count > 0 && far == null, "battle-shaped.scatter-reach: an order " + a.Where + " brings places, none farther on foot from the walk beside it than 40 m; from the yard itself it is " + N(way) + " m to that walk (" + (far ?? Of(r).Count + " places" + (r.Why == null ? "" : ", " + r.Why)) + ")");
                    // one gap 12 m from the gate stays empty at the low wall: nothing to notice
                    Judge("battle-shaped.scatter-reach: and every gap within the reach from an order " + a.Where + " has its man", gap, 0.06, "all");
                }
                // the two sides of the limit: 6 m, measured straight and with the height, from the point to the walk's edge
                foreach (double far in new[] { 5.8, 6.2 })
                {
                    var a = new Ask { G = low, C = c, Where = "in the yard", X = Keep.I2 - Math.Sqrt(far * far - 3.2 * 3.2), Y = 225, Z = 0, Men = 30, Reach = 40 }; ShapedResult r = a.Plan(); int n = Of(r).Count;
                    Check(far < 6 ? n > 0 : n == 0 && !string.IsNullOrEmpty(r?.Why), "contract 4: an order in the yard " + N(far) + " m from the walk, straight and with the height, " + (far < 6 ? "means that walk" : "means none: no places of ours, and it says why") + " (" + n + " places, " + (r?.Why ?? "no reason") + ")");
                }
                // at the foot of a wall of 8 m its walk is too far up: scatter stays the game's
                foreach (double off in new[] { 1.2, 3 })
                {
                    ShapedResult r = On("at the foot of an 8 m wall", Keep.I2 - off, 225, 0, 30, 80).Plan();
                    Check(Of(r).Count == 0 && !string.IsNullOrEmpty(r?.Why), "contract 4: an order at the foot of a wall 8 m high, " + N(off) + " m beside its walk seen from above, doesn't mean that walk: no places of ours, and it says why (" + Of(r).Count + " places, " + (r?.Why ?? "no reason") + ")");
                }
            }

            /// <summary>A hill in the yard, higher than the wall about it: whoever stands on top sees the field, but it is bare ground that slopes, no floor.</summary>
            private void AHillInTheYard()
            {
                var k = new Keep(3.2, 12, true); string folder = k.Write(Path.Combine(_dir, "hill"));
                FieldMap map = MapFiles.Read(folder, 0, 0, Keep.Side, Keep.Side, 1, true, Stage, null);
                ShapedCastle c = Looked(k, folder, Stage, null, out string fault);
                double sees = Part(k, new ShapedPlace { X = 172, Y = 224, Z = Keep.Peak, Fx = -1 }), bare = map.HeightAt(179, 224) ?? -1;
                Check(c != null && Math.Abs(bare - Keep.Peak) < 0.2 && map.StandAt(179, 224).Count == 1 && sees > 0.05, "contract 1: my castle with a hill in its yard is read, one can stand on the hill, and from its brow one sees the field over the wall (" + (fault ?? map.Fault ?? "no fault") + "; " + N(bare) + " m high; " + N(100 * sees) + " in 100 of the field)");
                if (c == null) return;
                string wrong = null;
                foreach (var (where, x, y) in new[] { ("on the hill's top", 179.0, 224.0), ("at its brow", 173, 224), ("on its slope", 165, 224) })
                {
                    var a = new Ask { G = k, C = c, Where = where, X = x, Y = y, Z = k.Rise(x, y), Men = 40 }; ShapedResult r = a.Plan();
                    if (Of(r).Count > 0) wrong = wrong ?? a + ": " + Of(r).Count + " places, as " + At(Of(r)[0]);
                }
                var wall = new Ask { G = k, C = c, Where = "on the west wall", X = 152, Y = 224, Z = 3.2, Men = 3000, Reach = 200 }; List<ShapedPlace> all = Of(wall.Plan());
                ShapedPlace there = all.FirstOrDefault(p => k.Rise(p.X, p.Y) > 0.1);
                if (there != null) wrong = wrong ?? wall + ": " + At(there);
                Check(wrong == null && all.Count > 0, "battle-shaped.not-a-hillside: a hill in the yard, higher than the walls and nothing built on it, is no floor: an order on it brings no places, and an order on the wall sends nobody there (" + (wrong ?? all.Count + " places on the walls") + ")");
            }

            private void OtherFormations()
            {
                foreach (var (where, x, y, z) in new[] { ("on the east wall", 248.0, 225.0, 8.0), ("over the gate", 248, 201, 8), ("on the tower's top", 244, 156, 14) })
                {
                    var taken = new List<ShapedPlace>(); var told = new List<int>(); string wrong = null;
                    for (int f = 0; f < 6; f++)
                    {
                        Ask a = On(where, x, y, z, 40, 40); a.Taken = taken.ToList(); ShapedResult r = a.Plan();
                        wrong = wrong ?? NotTaken(a, r) ?? OneEach(a, r) ?? OnFoot(a, r);
                        told.Add(Of(r).Count); taken.AddRange(Of(r));
                    }
                    int all = Of(On(where, x, y, z, 3000, 40).Plan()).Count;
                    Check(wrong == null && told[0] > 0, "contract 4: six formations of 40 archers scattered " + where + " one after the other share the stations, none given twice (" + (wrong ?? string.Join(", ", told) + " places; one formation of 3000 gets " + all) + ")");
                    Check(told.Last() == 0 || taken.Count >= all * 0.8, "battle-shaped.scatter: together they get about as many stations as one large formation (" + taken.Count + " against " + all + ")");
                }
                ShapedResult full = On("on the tower's top", 244, 156, 14, 3000, 20).Plan(); Ask late = On("on the tower's top", 244, 156, 14, 30, 20); late.Taken = Of(full); ShapedResult nothing = late.Plan();
                Check(Of(full).Count > 0 && NotTaken(late, nothing) == null, "contract 4: where all stations are taken, the next formation gets none of them (" + Of(nothing).Count + " places, " + (NotTaken(late, nothing) ?? nothing.Why) + ")");
                Ask free = On("on the east wall", 248, 225); ShapedResult without = free.Plan(); free.Taken = new List<ShapedPlace>();
                Check(Alike(Of(free.Plan()), Of(without)) == null, "contract 1: an empty list of taken places is the same as none (" + (Alike(Of(free.Plan()), Of(without)) ?? "the same") + ")");
            }

            private void SameAgain()
            {
                var asks = Points().Select(p => On(p.Item1, p.Item2, p.Item3, p.Item4)).ToList();
                List<ShapedResult> first = asks.Select(a => a.Plan()).ToList();
                string off = null;
                for (int i = asks.Count - 1; i >= 0; i--) off = off ?? (Alike(Of(asks[i].Plan()), Of(first[i])) is string s ? asks[i] + ": " + s : null);
                Check(off == null, "contract 4: the same question gets the same answer, whatever was asked between (" + (off ?? asks.Count + " orders") + ")");
                ShapedCastle fresh = Looked(_keep, _folder, Stage, null, out _);
                off = null;
                for (int i = 0; i < asks.Count; i++) off = off ?? (Alike(Of(asks[i].With(q => q.C = fresh).Plan()), Of(first[i])) is string s ? asks[i] + ": " + s : null);
                Check(off == null, "contract 1: the same castle read once more gives the same answers (" + (off ?? asks.Count + " orders") + ")");
                // its sight lines a little at a time
                ShapedCastle slow = ShapedCastle.Read(_folder, Stage, null, out _); int calls = 0; bool early = false;
                for (bool done = false; !done && calls < 200000; calls++) { int left = 7; done = slow.Work(_keep, () => left-- > 0); early |= !done && slow.Ready; }
                Check(slow.Ready && calls > 3 && !early, "contract 1: looked through a little in each frame it is ready in the end, and not before Work says so (" + calls + " looks)");
                off = null;
                for (int i = 0; i < asks.Count; i++) off = off ?? (Alike(Of(asks[i].With(q => q.C = slow).Plan()), Of(first[i])) is string s ? asks[i] + ": " + s : null);
                Check(off == null, "contract 1: and then it gives the same answers as a castle looked through at one go (" + (off ?? asks.Count + " orders") + ")");
                // the map's marked spots
                var marked = new Keep { Marks = true }; ShapedCastle c = Looked(marked, marked.Write(Path.Combine(_dir, "marked")), Stage, null, out string fault);
                if (c == null) Check(false, "contract 4: my castle with marked spots is read (" + fault + ")");
                else Hold("with marked spots for archers, two of them where nobody sees out", from p in Points() from men in new[] { 12, 400 } select new Ask { G = marked, C = c, Where = p.Item1, X = p.Item2, Y = p.Item3, Z = p.Item4, Men = men }, Always);
            }

            // ---------------------------------------------------------------- told to face something

            /// <summary>So many enemies in rows of ten about this place, 1.5 m apart.</summary>
            private static List<double[]> Block(double x, double y, int men) => Enumerable.Range(0, men).Select(i => new[] { x + 1.5 * (i % 10 - 4.5), y + 1.5 * (i / 10 - men / 20.0) }).ToList();
            private static double[] Turned(double degrees) => new[] { Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180) };

            private static bool SeesFoe(Ground g, ShapedPlace p, double[] foe, double eye) { g.Stand(foe[0], foe[1], 0, out double z); return g.Free(p.X, p.Y, p.Z + eye, foe[0], foe[1], z + Breast); }
            /// <summary>Between these two an enemy counts for a place: farther ones are too far (battle-shaped.face-within), nearer ones the parapet hides, but not from a man who sees the ground at a gate.</summary>
            private const double Near = 7.5, Within = 120;
            private static bool Counts(Ground g, ShapedPlace p, double[] foe) => Far(foe[0], foe[1], p.X, p.Y) is double d && d <= Within && (d >= Near || g.Gates.Any(q => SeesGate(g, p, q) > 0));
            /// <summary>The share of these enemies he sees, those that are too far or too near taken as not seen.</summary>
            private static double SeesOf(Ground g, ShapedPlace p, List<double[]> foes) => foes.Count == 0 ? 0 : foes.Count(f => Counts(g, p, f) && SeesFoe(g, p, f, Eye)) / (double)foes.Count;

            private static string AtNearest(Ask a, ShapedResult r, List<double[]> foes)
            {
                int wrong = 0, asked = 0; string first = null;
                foreach (ShapedPlace p in Of(r))
                {
                    double[] plain = foes.Where(f => Counts(a.G, p, f) && Far(f[0], f[1], p.X, p.Y) <= Within - 2 && new[] { 1.45, Eye, 1.75 }.All(e => SeesFoe(a.G, p, f, e))).OrderBy(f => Far(f[0], f[1], p.X, p.Y)).FirstOrDefault();
                    if (plain == null) continue;
                    asked++;
                    double near = Far(plain[0], plain[1], p.X, p.Y);
                    // whoever is no farther than the nearest I plainly see is right to look at, seen by a hair or not
                    double off = foes.Where(f => Far(f[0], f[1], p.X, p.Y) <= near + 0.01).Select(f => Math.Acos(Math.Max(-1, Math.Min(1, (p.Fx * (f[0] - p.X) + p.Fy * (f[1] - p.Y)) / Far(f[0], f[1], p.X, p.Y)))) * 180 / Math.PI).Min();
                    if (off > 8) { wrong++; first = first ?? At(p) + " looks to " + N(p.Fx) + " " + N(p.Fy) + ", " + N(off) + " degrees beside the nearest he sees, at " + At(plain); }
                }
                return asked == 0 ? "nobody sees an enemy" : wrong == 0 ? null : wrong + " of " + asked + ", as " + first;
            }

            private void FacingTheEnemy()
            {
                Ask corner = On("at the north-east corner", 247.5, 247.5, 8, 12, 80);
                foreach (var (side, x, y) in new[] { ("east", 300.0, 220.0), ("north", 215, 300), ("north-east", 290, 290) })
                {
                    List<double[]> foes = Block(x, y, 50);
                    List<ShapedPlace> plain = Of(corner.Plan()); Ask a = corner.With(q => { q.Toward = new ShapedToward(foes, null); q.Where += ", the enemy in the " + side; }); ShapedResult r = a.Plan();
                    double with = Of(r).Sum(p => SeesOf(_keep, p, foes)), before = plain.Sum(p => SeesOf(_keep, p, foes));
                    int could = Of(a.With(q => q.Men = 3000).Plan()).Count(p => SeesOf(_keep, p, foes) > 0.33), they = Of(r).Count(p => SeesOf(_keep, p, foes) > 0.33);
                    Check(Of(r).Count == 12 && with >= before - 0.3 && could > 0 && they >= 0.75 * Math.Min(12, could), "battle-shaped.face-anew: told to face the enemy in the " + side + ", twelve men at the corner choose the places that see him (" + they + " of them see a third of him or more, " + could + " places do; together they see " + N(with) + " times all of him, without the order " + N(before) + ")");
                    string off = AtNearest(a, r, foes);
                    Check(off == null, "contract 5: facing the enemy in the " + side + ", each looks at the nearest enemy he sees (" + (off ?? "all " + Of(r).Count) + ")");
                    // the enemy counts as much as the view: who is left out is worth no more than who is sent, line by line to each of them
                    double With(ShapedPlace p) => p.View + SeesOf(_keep, p, foes) - p.Along / 1000;
                    string Told(ShapedPlace p) => At(p) + " with " + N(100 * With(p)) + " (a view of " + N(100 * p.View) + " in 100, sees " + N(100 * SeesOf(_keep, p, foes)) + " in 100 of him line by line, " + N(p.Along) + " m)";
                    var had = new HashSet<int>(Of(r).Select(p => p.Station));
                    ShapedPlace worst = Of(r).OrderBy(With).FirstOrDefault(), left = Of(a.With(q => q.Men = 60).Plan()).Where(p => !had.Contains(p.Station)).OrderByDescending(With).FirstOrDefault();
                    if (worst != null && left != null) Check(With(left) <= With(worst) + 0.15, "battle-shaped.face-lines: with the enemy in the " + side + ", the share a place sees of him counts as much as its view: the two together, less the way, are nowhere larger by 15 in 100 among the places left out than among the twelve taken (" + Told(worst) + " taken, " + Told(left) + " left out)");
                    var many = a.With(q => q.Men = 400);
                    Hold("facing the enemy in the " + side, new[] { a, many }, Always);
                }

                // a crowd: every so manieth stands for the rest, and the places see it all the same
                List<double[]> crowd = Block(290, 290, 400); Ask large = corner.With(q => { q.Toward = new ShapedToward(crowd, null); q.Where += ", four hundred enemies in the north-east"; });
                int see = Of(large.Plan()).Count(p => SeesOf(_keep, p, crowd) > 0.33), can = Of(large.With(q => q.Men = 3000).Plan()).Count(p => SeesOf(_keep, p, crowd) > 0.33);
                // every so manieth stands for the rest, so a man or three may stand where he sees fewer: nothing to notice as long as more than half see many
                int could4 = Math.Min(12, can), short4 = Math.Max(0, could4 - see);
                Judge("battle-shaped.face-lines: also of four hundred enemies twelve men at the corner choose the places that see many", can == 0 ? "no place sees many" : short4 == 0 ? null : short4 + " of " + could4 + " who could see a third of them or more don't", 0.45, see + " of them see a third or more, " + can + " places do");

                // the lines to him asked a few at a time, over many pictures, with one and the same ShapedToward
                foreach (int few in new[] { 5, 60 })
                {
                    var him = new ShapedToward(Block(300, 220, 50), null); ShapedResult r = null; int calls = 0; string early = null;
                    do
                    {
                        int left = few;
                        r = ShapedScatter.Plan(corner.X, corner.Y, corner.Z, corner.Men, corner.Shoot, corner.Reach, corner.G, corner.C, null, him, () => left-- > 0); calls++;
                        if (r?.Why == ShapedScatter.Later && Of(r).Count > 0) early = early ?? Of(r).Count + " places at call " + calls;
                    } while (r?.Why == ShapedScatter.Later && calls < 20000);
                    Check(calls > 2 && early == null && Of(r).Count > 0, "battle-shaped.face-lines: with time for " + few + " questions in each picture there are no places until all lines to the enemy are asked, and the reason says so; then they come (" + (early ?? calls + " calls, then " + Of(r).Count + " places, " + (r?.Why ?? "no reason")) + ")");
                    string other = Alike(Of(r), Of(corner.With(q => q.Toward = new ShapedToward(Block(300, 220, 50), null)).Plan()));
                    Check(other == null, "battle-shaped.face-lines: and they are the places that come out when all is asked at one go (" + (other ?? "the same " + Of(r).Count) + ")");
                }

                // 120 m: from the east wall nobody in the field beyond x 372 counts
                Ask wall = On("on the east wall", 248, 225, 8, 40, 25); List<ShapedPlace> alone = Of(wall.Plan());
                List<ShapedPlace> all = Of(wall.With(q => q.Men = 3000).Plan());
                foreach (double y in new[] { 215.0, 235 })
                {
                    double x = all.Max(p => p.X) + 121; while (all.Any(p => Far(p.X, p.Y, x, y) < 121)) x += 0.5;
                    var beyond = new List<double[]> { new[] { x, y } };
                    ShapedResult far = wall.With(q => q.Toward = new ShapedToward(beyond, null)).Plan();
                    Check(Alike(Of(far), alone) == null, "battle-shaped.face-within: an enemy more than 120 m from every place counts as not seen: the places are those of the view alone (" + (Alike(Of(far), alone) ?? "the same " + alone.Count) + ")");
                    var within = new List<double[]> { new[] { x - 12, y } };
                    ShapedResult near = wall.With(q => q.Toward = new ShapedToward(within, null)).Plan();
                    int look = Of(near).Count(p => (p.Fx * (within[0][0] - p.X) + p.Fy * (within[0][1] - p.Y)) / Far(within[0][0], within[0][1], p.X, p.Y) > 0.995);
                    Check(look > Of(near).Count / 4, "battle-shaped.face-within: the same enemy 12 m nearer counts, and they look at him (" + look + " of " + Of(near).Count + ")");
                }
                // nine in ten far beyond, one in ten near: the share is of all of them
                List<double[]> none = new List<double[]>();
                Check(Alike(Of(wall.With(q => q.Toward = new ShapedToward(none, null)).Plan()), alone) == null, "battle-shaped.face-anew: told to face the enemy with nobody on the field, the view alone counts (" + (Alike(Of(wall.With(q => q.Toward = new ShapedToward(none, null)).Plan()), alone) ?? "the same") + ")");

                // told again
                foreach (var (where, x, y, z) in new[] { ("at the north-east corner", 247.5, 247.5, 8.0), ("on the tower's top", 244, 156, 14) })
                {
                    Ask a = On(where, x, y, z, 10, 60); List<double[]> east = Block(300, 200, 50), other = where.Contains("tower") ? Block(210, 100, 50) : Block(215, 300, 50);
                    List<ShapedPlace> one = Of(a.With(q => q.Toward = new ShapedToward(east, null)).Plan()), two = Of(a.With(q => q.Toward = new ShapedToward(other, null)).Plan()), three = Of(a.With(q => q.Toward = new ShapedToward(Block(300, 200, 50), null)).Plan());
                    Check(Alike(one, three) == null, "battle-shaped.face-again: " + where + ", the same enemies give the same places again, whatever was asked between (" + (Alike(one, three) ?? "the same") + ")");
                    double stay = one.Sum(p => SeesOf(_keep, p, other)), go = two.Sum(p => SeesOf(_keep, p, other));
                    Check(go > stay, "battle-shaped.face-again: " + where + ", told again when the enemy stands elsewhere, the places follow him (they see " + N(go) + " times all of him, the old ones " + N(stay) + ")");
                    Check(Alike(Of(a.Plan()), Of(a.With(q => q.Toward = null).Plan())) == null && Alike(Of(a.Plan()), one) != null, "battle-shaped.face-undone: " + where + ", scatter given anew without it goes by the view alone again");
                }
                var chance = new Random(5); List<double[]> foes1 = Block(300, 225, 40), mixed = foes1.OrderBy(f => chance.Next()).ToList();
                string mix = Alike(Of(corner.With(q => q.Toward = new ShapedToward(foes1, null)).Plan()), Of(corner.With(q => q.Toward = new ShapedToward(mixed, null)).Plan()));
                Check(mix == null, "battle-shaped.face-again: the same forty enemies named in another order give the same places (" + (mix ?? "the same") + ")");
                // an enemy in the yard doesn't turn scatter to the inner edge
                List<double[]> yard = Block(225, 225, 50); Ask inside = wall.With(q => { q.Toward = new ShapedToward(yard, null); q.Where += ", the enemy in the yard"; });
                Hold("facing an enemy who stands in the yard", new[] { inside, inside.With(q => q.Men = 300) }, Always);
            }

            private void FacingAWay()
            {
                foreach (var (where, x, y, z, ways) in new[] { ("at the north-east corner", 247.5, 247.5, 8.0, new[] { 0.0, 45, 90 }), ("on the tower's top", 244, 156, 14, new[] { 0.0, -45, -90, -135 }), ("at the south-west corner", 152, 152, 8, new[] { 180.0, 225, 270 }) })
                    foreach (double way in ways)
                    {
                        double[] w = Turned(way); Ask a = On(where, x, y, z, 8, 40); a.Toward = new ShapedToward(null, w); List<ShapedPlace> l = Of(a.Plan());
                        int right = l.Count(p => p.Fx * w[0] + p.Fy * w[1] > Math.Cos(75 * Math.PI / 180) - 0.02);
                        Check(l.Count == 8 && right == 8, "battle-shaped.face-direction: told to face " + N(way) + " degrees " + where + ", eight men take places that look that way, 75 degrees to either side at most (" + right + " of " + l.Count + (right < l.Count ? ", as " + At(l.First(p => p.Fx * w[0] + p.Fy * w[1] <= Math.Cos(75 * Math.PI / 180) - 0.02)) : "") + ")");
                    }
                Ask c = On("at the north-east corner", 247.5, 247.5, 8, 8, 40);
                List<ShapedPlace> north = Of(c.With(q => q.Toward = new ShapedToward(null, Turned(90))).Plan()), east = Of(c.With(q => q.Toward = new ShapedToward(null, Turned(0))).Plan()), again = Of(c.With(q => q.Toward = new ShapedToward(null, Turned(90))).Plan());
                Check(north.Count(p => p.Y > 246) > north.Count / 2 && east.Count(p => p.X > 246) > east.Count / 2, "battle-shaped.face-direction: told north most stand on the north wall, told east most on the east wall (" + north.Count(p => p.Y > 246) + " and " + east.Count(p => p.X > 246) + " of 8)");
                Check(Alike(north, again) == null, "battle-shaped.face-direction: the same direction gives the same places again (" + (Alike(north, again) ?? "the same") + ")");
            }

            // ---------------------------------------------------------------- the game's own maps

            /// <summary>
            /// Every seventh of the game's castles and towns, and a few I know, each at one stage of its walls, whatever time it takes; with SCATTER_ALL=1 all of them, as far as 170 seconds go. One map at a time is held in memory.
            /// </summary>
            private void RealMaps()
            {
                string modules = RealMap.Modules(); bool whole = Environment.GetEnvironmentVariable("SCATTER_ALL") == "1";
                if (!Directory.Exists(modules)) { Console.WriteLine("  passed over: the game isn't installed here (" + modules + ")"); return; }
                string[] known = { "empire_castle_g", "taom_dale_castle_001_forceatmo", "taom_rohan_castle_helms_deep_forceatmo", "taom_gondor_town_minas_tirith_forceatmo", "taom_isengard_town_orthanc_forceatmo", "taom_gondor_town_osgiliath_w_forceatmo", "taom_gondor_town_osgiliath_e_forceatmo" };
                string[] folders = Directory.GetDirectories(modules).Select(m => Path.Combine(m, "SceneObj")).Where(Directory.Exists).SelectMany(Directory.GetDirectories).Where(f => new[] { "castle", "town", "siege" }.Any(Path.GetFileName(f).Contains) && !new[] { "interior", "keep", "house", "meeting", "wip_" }.Any(Path.GetFileName(f).Contains))
                    .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal).ToArray();
                var chance = new Random(9); var t = Stopwatch.StartNew();
                var always = new Tally(Always.Concat(new (string, string, Rule)[] { ("battle-shaped.looks-out", "each looks out: he need not turn more than 75 degrees to see the field", TurnedOut), ("battle-shaped.least-view", "nobody is sent where he sees less than 1.5 in 100 of the field past my own men, but for one who sees a gate's ground, who may even see nothing else, and for a slit's man", Enough) }));
                var gate = new Tally(new (string, string, Rule)[] { ("battle-shaped.gate-first", "all see it", GateFirst) });
                var best = new Tally(new (string, string, Rule)[] { ("battle-shaped.way-counts", "by the views and ways the build tells, few men are sent to the best places", BestFirst) });
                var unread = new List<string>(); var nothing = new List<string>(); var shut = new List<string>(); var fields = new List<string>(); var unseen = new List<string>(); int marked = 0, read = 0, over = 0, left = 0, empty = 0, byChance = 0;
                foreach (int i in Enumerable.Range(0, folders.Length).OrderBy(n => known.Contains(Path.GetFileName(folders[n])) ? 0 : 1 + (n + 5) % 7))
                {
                    string map = Path.GetFileName(folders[i]);
                    if (!whole && i % 7 != 2 && !known.Contains(map)) continue;
                    if (whole && t.ElapsedMilliseconds > 170000) { left++; continue; }
                    string levels = "level_" + (1 + i % 3) + " siege", name = map + " " + levels.Substring(0, 7);
                    RealMap m;
                    try { m = RealMap.Of(folders[i], levels); } catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException || e is OverflowException || e is XmlException) { unread.Add(name + ": my own reading stopped, " + e.Message); continue; }
                    if (m == null) continue;
                    ShapedCastle c = Looked(m, folders[i], levels, m.Closed, out string fault);
                    if (ShapedCastle.Read(folders[i], levels, m.Closed.Concat(m.GateGround).ToList(), out string whyShut) == null) shut.Add(name + ": " + whyShut);
                    if (c == null) { unread.Add(name + ": " + fault + (m.Fault == null ? "" : ", " + m.Fault)); continue; }
                    read++; fields.Add(name + " " + m.Pieces);
                    List<double[]> on = m.OnWalls();
                    Ask New(double[] p, int men) => new Ask { G = m, C = c, Where = name + " at " + At(p), X = p[0], Y = p[1], Z = p[2], Men = men, Reach = 80 };
                    foreach (double[] g in m.Gates)
                    {
                        double[] walk = on.Where(p => p[2] > g[2] + 3.5 && Far(p[0], p[1], g[0], g[1]) < 8).OrderBy(p => Far(p[0], p[1], g[0], g[1])).ThenBy(p => p[2]).FirstOrDefault();
                        if (walk == null) continue;
                        Ask a = New(walk, 60); ShapedResult r = a.Plan(); over++;
                        always.Add(a, r, name);
                        if (Of(r).Count == 0) { nothing.Add(a.Where + ": " + r?.Why); continue; }
                        int plain = Math.Min(20, PlainlyOver(a, 25).Count);
                        if (plain > 0) { Ask few = a.With(q => q.Men = plain); gate.Add(few, few.Plan(), name); }
                    }
                    // walls the map marks for archers, those farthest from any gate first; asked only where a man at the mark sees the field by my own measure
                    int asked = 0;
                    foreach (double[] mark in m.Archers.Take(25))
                    {
                        if (asked == 3) break;
                        if (mark[0] < m.X0 + 5 || mark[1] < m.Y0 + 5 || mark[0] > m.X1 - 5 || mark[1] > m.Y1 - 5 || !m.Stand(mark[0], mark[1], mark[2], out double z) || z < m.Bare(mark[0], mark[1]) + 2.5 || !SeesField(m, new ShapedPlace { X = mark[0], Y = mark[1], Z = z, Fx = 1 })) continue;
                        Ask a = New(new[] { mark[0], mark[1], z }, 60); ShapedResult r = a.Plan(); asked++; marked++;
                        always.Add(a, r, name);
                        if (Of(r).Count == 0) unseen.Add(a.Where + ", " + N(m.Gates.Select(q => Far(q[0], q[1], mark[0], mark[1])).DefaultIfEmpty(-1).Min()) + " m from a gate: " + r?.Why);
                    }
                    for (int k = 0; k < 2 && on.Count > 0; k++)
                    {
                        Ask a = New(on[chance.Next(on.Count)], k == 0 ? 400 : 60); ShapedResult r = a.Plan(); byChance++;
                        always.Add(a, r, name);
                        if (Of(r).Count == 0) { empty++; continue; }
                        if (m.Gates.Count == 0 || FromGate(a) > 45) { Ask near = a.With(q => { q.Reach = 20; q.Men = 60; }); best.Add(near, near.Plan(), name); }
                    }
                    Views.Clear(); Parts0.Clear(); Gated.Clear(); Ask.Forget(); GC.Collect();
                }
                if (left > 0) Console.WriteLine("  passed over: " + left + " more of the game's castles and towns: SCATTER_ALL looks at them for 170 s");
                Console.WriteLine("        " + read + " of the game's castles and towns read in " + t.ElapsedMilliseconds / 1000 + " s; " + over + " orders over a gate, " + byChance + " by chance, of which " + empty + " bring no places");
                Console.WriteLine("        the field: " + string.Join("; ", fields));
                Console.WriteLine("        with the gates' own ground given as shut these can't be read: " + (shut.Count == 0 ? "none" : string.Join("; ", shut)));
                Check(read > 0 && unread.Count == 0, "battle-shaped.any-ground: the game's castles and towns are read, each at one stage of its walls (" + read + "; not: " + (unread.Count == 0 ? "none" : string.Join("; ", unread)) + ")");
                Check(over > 0 && nothing.Count == 0, "battle-shaped.any-ground: an order on the walk over a gate brings places on every map (" + (nothing.Count == 0 ? over + " gates" : nothing.Count + " of " + over + " don't: " + string.Join("; ", nothing)) + ")");
                Check(unseen.Count == 0, "battle-shaped.garrison-reaches: every wall on which the map marks a place for an archer has shooting places (" + (unseen.Count == 0 ? marked + " marks" : unseen.Count + " of " + marked + " marks don't: " + string.Join("; ", unseen)) + ")");
                // a few men in a hundred who look aside, or see little, nobody notices on a wall
                always.Tell("on the game's own maps", 0, ("battle-shaped.looks-out", 0.07, 0), ("battle-shaped.no-inner", 0.05, 0), ("battle-shaped.least-view", 0.05, 2));
                gate.Tell("over a gate of the game's own maps, as many men as there are stations within 25 m that plainly see the ground before it, 20 at most");
                best.Tell("on the game's own maps, 45 m and more from a gate and with a reach of 20 m", 0.25);
            }

            // ---------------------------------------------------------------- the checks themselves

            /// <summary>A check that can't fail is worth nothing: a good answer is spoilt in one way after the other, and the rule for it must notice.</summary>
            private void Bites()
            {
                ShapedResult Spoilt(ShapedResult r, Action<List<ShapedPlace>> how, int canShoot = 0) { var l = Of(r).Select(p => new ShapedPlace { X = p.X, Y = p.Y, Z = p.Z, Fx = p.Fx, Fy = p.Fy, View = p.View, Along = p.Along, Station = p.Station, Floor = p.Floor }).ToList(); how(l); return new ShapedResult { Places = l, CanShoot = l.Count + canShoot, Why = r.Why }; }
                Ask a = On("on the south wall", 190, 152, 8, 60, 40); ShapedResult good = a.Plan();
                Ask gate = On("over the gate", 248, 201, 8, 4, 80); ShapedResult door = gate.Plan();
                Ask spare = On("on the south wall", 190, 152, 8, 3000, 40); ShapedResult full = spare.Plan();
                void Notices(string what, Rule rule, Ask q, ShapedResult right, ShapedResult wrong)
                {
                    string told = rule(q, wrong), before = rule(q, right);
                    Check(told != null && told != before, "the checks themselves: " + what + " is noticed (" + (told ?? "not at all") + ")");
                }
                Notices("a man in the air before the wall", Stands, a, good, Spoilt(good, l => l[3].Y -= 3));
                Notices("a man in the yard under the wall", OnFoot, a, good, Spoilt(good, l => { l[3].Y += 5; l[3].Z = 0; }));
                Notices("a man on the next wall, near as the crow flies", OnFoot, On("just east of the cut", 216, 248, 8, 20, 80), On("just east of the cut", 216, 248, 8, 20, 80).Plan(), Spoilt(On("just east of the cut", 216, 248, 8, 20, 80).Plan(), l => l[3].X = 206));
                Notices("a man 60 m away with a reach of 40", OnFoot, a, good, Spoilt(good, l => l[3].X = 190 + 45));
                Notices("two men half a metre apart", Apart, a, good, Spoilt(good, l => { l[3].X = l[4].X + 0.5; l[3].Y = l[4].Y; }));
                Notices("one station for two men", OneEach, a, good, Spoilt(good, l => l[3].Station = l[4].Station));
                Notices("a place that is no station", OneEach, a, good, Spoilt(good, l => l[3].Station = -1));
                Notices("one man too many", Numbers, a, good, Spoilt(good, l => l.AddRange(Enumerable.Range(0, 61 - l.Count).Select(i => l[0]))));
                Notices("a wrong count of those who can shoot", Numbers, a, good, Spoilt(good, l => { }, 1));
                Ask above = On("on the tower's top", 244, 156, 14, 30, 20); ShapedResult rim = above.Plan();
                Notices("a man on the tower's top who looks across the stair's opening", AcrossTheOpening, above, new ShapedResult { Places = new List<ShapedPlace>() }, Spoilt(rim, l => { l[0].X = 243; l[0].Y = 161.6; l[0].Z = 14; l[0].Fx = 0; l[0].Fy = -1; }));
                Notices("a man beside the stair's opening", BesideTheOpening, above, new ShapedResult { Places = new List<ShapedPlace>() }, Spoilt(rim, l => { l[0].X = 247.6; l[0].Y = 159.8; l[0].Z = 14; }));
                Notices("a man in the low space under the tower's stair", NotUnderAStair, new Ask { G = new Keep(8, 12, false, 0, false, false, 0, true), C = _castle, X = 244, Y = 156, Z = 8 }, new ShapedResult { Places = new List<ShapedPlace>() }, Spoilt(good, l => { l[3].X = 245; l[3].Y = 160; l[3].Z = 8; }));
                Notices("a man on the tower's stair", OffTheStairs, a, good, Spoilt(good, l => { l[3].X = 243; l[3].Y = 160; l[3].Z = 11; }));
                Notices("a man who waits", Numbers, a, good, Spoilt(good, l => l[3].Waits = true));
                Notices("a man who sees only the yard", LooksOut, a, good, Spoilt(good, l => { l[3].X = 200; l[3].Y = 215; l[3].Z = 0; }));
                Notices("a man who looks at the wall behind him", TurnedOut, a, good, Spoilt(good, l => { l[3].Fx = -l[3].Fx; l[3].Fy = -l[3].Fy; }));
                Notices("a view of 1 in 100", Enough, a, good, Spoilt(good, l => l[3].View = 0.01));
                Notices("a better place left out", BestFirst, spare, full, Spoilt(full, l => { var few = new HashSet<int>(Of(spare.With(q => q.Men = 30).Plan()).Select(p => p.Station)); foreach (ShapedPlace p in l.Where(q => !few.Contains(q.Station))) p.View = 0.9; }));
                Notices("a man at the gate who doesn't see it", GateFirst, gate, door, new ShapedResult { Places = Of(door).Concat(Of(On("on the west wall", 152, 215, 8, 1, 20).Plan())).ToList() });
                Notices("a man where the enemy stands", NotHeld, new Ask { G = new Held(_keep, (x, y, z) => x > 180), C = _castle, X = 190, Y = 152, Z = 8 }, new ShapedResult { Places = new List<ShapedPlace>() }, good);
                Notices("a place of another formation", NotTaken, a.With(q => q.Taken = Of(good).Skip(3).Take(1).ToList()), Spoilt(good, l => l.RemoveAll(p => Far(p.X, p.Y, Of(good)[3].X, Of(good)[3].Y) < 1)), good);
                double[] gap = _keep.Gaps.First(g => g[4] == -1 && g[2] == 8 && g[0] > 195);
                Notices("one gap without a man", (q, r) => EveryGap(q, r), spare, full, Spoilt(full, l => l.RemoveAll(p => Math.Abs(p.X - gap[0]) < 1.4 && p.Y < 160)));
                List<double[]> foes = Block(190, 100, 50); Ask facing = a.With(q => q.Toward = new ShapedToward(foes, null)); ShapedResult faced = facing.Plan();
                Notices("a man who looks past the enemy", (q, r) => AtNearest(q, r, foes), facing, faced, Spoilt(faced, l => { foreach (ShapedPlace p in l) { double x = p.Fx; p.Fx = p.Fy; p.Fy = -x; } }));
                Ask sparse = On("on the south wall", 190, 152, 8, 10, 20); ShapedResult thin = sparse.Plan();
                Notices("men who look to the side of what they see", ToTheMiddle, sparse, thin, Spoilt(thin, l => { foreach (ShapedPlace p in l) { double c = Math.Cos(Math.PI / 3), n = Math.Sin(Math.PI / 3), x = p.Fx; p.Fx = x * c - p.Fy * n; p.Fy = x * n + p.Fy * c; } }));
                Notices("a view cut by what others see from elsewhere", WholeViews, sparse, thin, Spoilt(thin, l => { foreach (ShapedPlace p in l) p.View *= 0.6; }));
                // the rule on men behind men
                List<ShapedPlace> row = Of(good).Where(p => p.Z == 8).Take(3).ToList(); double[] near0 = _keep.Gaps.Where(q => q[2] == 8).OrderBy(q => Far(q[0], q[1], row[0].X, row[0].Y)).First();
                row.Add(new ShapedPlace { X = row[0].X - near0[3], Y = row[0].Y - near0[4], Z = 8 });
                Check(InSecondRow(row) != null, "the checks themselves: a man put behind another is noticed (" + (InSecondRow(row) ?? "not at all") + ")");
            }

            // ---------------------------------------------------------------- the grounds

            /// <summary>Ground of mine for these checks: it answers as the scene would, and tells besides on which heights men can stand and what is the open field.</summary>
            private abstract class Ground : IShapedGround
            {
                public Func<double, double, double, bool> Enemy = (x, y, z) => false;
                public List<double[]> Gates = new List<double[]>();          // x, y, z, and which way is out
                public double X0, Y0, X1, Y1;
                /// <summary>How far a step may lead up or down, for each metre of it.</summary>
                public double Steep = 1.3;
                public abstract IEnumerable<double> Floors(double x, double y);
                public abstract bool Free(double ax, double ay, double az, double bx, double by, double bz);
                /// <summary>Whether this is the open field before the castle, and its height.</summary>
                public abstract bool Field(double x, double y, out double z);

                public bool Stand(double x, double y, double near, out double z)
                {
                    z = 0; bool any = false;
                    foreach (double h in Floors(x, y)) if (Math.Abs(h - near) <= 1.2 && (!any || Math.Abs(h - near) < Math.Abs(z - near))) { z = h; any = true; }
                    return any;
                }
                public bool Held(double x, double y, double z) => Enemy(x, y, z);
                /// <summary>How high the bare ground lies here, without what is built on it.</summary>
                public abstract double Bare(double x, double y);
                /// <summary>The ground without the enemies on it.</summary>
                public virtual Ground Itself => this;
                /// <summary>Not 0: ways are measured once for all of it, this far.</summary>
                public virtual double Whole => 0;
                /// <summary>The heights at which one can stand at a crossing of the squares of half a metre, as far as they count for a way.</summary>
                public virtual double[] Heights(int i, int j) => Floors(i * 0.5, j * 0.5).ToArray();

                /// <summary>Metres on foot from one place to every other within `most`: over squares of half a metre, sixteen ways out of each; uphill only what a stair allows.</summary>
                public Way From(double x, double y, double z, double most) => new Way(this, x, y, z, most);
            }

            private sealed class Way
            {
                private const double Cell = 0.5;
                private sealed class Node { public int I, J; public double Z, D = double.PositiveInfinity; public bool Done; }
                private static readonly int[][] Steps = (from i in Enumerable.Range(-2, 5) from j in Enumerable.Range(-2, 5) where i * i + j * j == 1 || i * i + j * j == 2 || i * i + j * j == 5 select new[] { i, j }).ToArray();
                private readonly Dictionary<long, Node[]> _at = new Dictionary<long, Node[]>();
                private readonly Ground _g;

                public Way(Ground g, double x, double y, double z, double most)
                {
                    _g = g;
                    var line = new List<Node>[(int)(most * 10) + 30];
                    void Put(Node n) { int b = (int)(n.D * 10); if (b < line.Length) (line[b] ?? (line[b] = new List<Node>())).Add(n); }
                    int ci = (int)Math.Round(x / Cell), cj = (int)Math.Round(y / Cell); bool any = false;
                    for (int r = 0; r <= 2 && !any; r++) for (int dj = -r; dj <= r; dj++) for (int di = -r; di <= r; di++) foreach (Node n in Nodes(ci + di, cj + dj)) if (Math.Abs(n.Z - z) < 1) { n.D = Far((ci + di) * Cell, (cj + dj) * Cell, x, y); Put(n); any = true; }
                    for (int b = 0; b < line.Length; b++)
                        for (int q = 0; line[b] != null && q < line[b].Count; q++)
                        {
                            Node n = line[b][q];
                            if (n.Done || (int)(n.D * 10) != b) continue;
                            n.Done = true;
                            if (n.D > most) continue;
                            foreach (int[] s in Steps)
                            {
                                int l = s[0] * s[0] + s[1] * s[1]; double d = l == 1 ? 0.5 : l == 2 ? 0.70710678 : 1.11803399;
                                foreach (Node m in Nodes(n.I + s[0], n.J + s[1]))
                                {
                                    if (n.D + d >= m.D - 1e-9 || Math.Abs(m.Z - n.Z) >= 0.12 + _g.Steep * d) continue;
                                    // over two squares only when there is ground between
                                    if (l == 5 && !(Near(n.I + s[0] / 2, n.J + s[1] / 2, (n.Z + m.Z) / 2) && Near(n.I + s[0] - s[0] / 2, n.J + s[1] - s[1] / 2, (n.Z + m.Z) / 2))) continue;
                                    m.D = n.D + d; m.Done = false; Put(m);
                                }
                            }
                        }
                }

                private bool Near(int i, int j, double z) { foreach (Node n in Nodes(i, j)) if (Math.Abs(n.Z - z) < 0.9) return true; return false; }

                private Node[] Nodes(int i, int j)
                {
                    long k = ((long)i << 32) + j;
                    if (!_at.TryGetValue(k, out Node[] l)) _at[k] = l = _g.Heights(i, j).Select(h => new Node { I = i, J = j, Z = h }).ToArray();
                    return l;
                }

                /// <summary>Metres on foot to this place; infinite when no way leads there.</summary>
                public double To(double x, double y, double z)
                {
                    double best = double.PositiveInfinity;
                    int ci = (int)Math.Round(x / Cell), cj = (int)Math.Round(y / Cell);
                    for (int r = 0; r <= 1 && best > 1e9; r++) for (int dj = -r; dj <= r; dj++) for (int di = -r; di <= r; di++) if (_at.TryGetValue(((long)(ci + di) << 32) + cj + dj, out Node[] l)) foreach (Node n in l) if (Math.Abs(n.Z - z) < 1) best = Math.Min(best, n.D);
                    return best;
                }
            }

            /// <summary>
            /// A castle of my own on level ground of 400 m: a square wall of 100 m with a walk behind teeth; a gate with its gateway in the east wall; a tower at its south-east corner with a closed floor at the walk's
            /// height (four slits) and an open top 6 m above it; one stair to the walk, in the west; the walk of the north wall is cut through at one place. It stands as a map's files, for the castle to be read
            /// from, and answers as the ground.
            /// </summary>
            private sealed class Keep : Ground
            {
                public const double Side = 400, Out0 = 150, Out1 = 250, Thick = 3.7, Rail = 0.7, W0 = Out0 + Thick, W1 = Out1 - Thick;
                public const double In0 = W0 + 0.5, In1 = W1 - 0.5;                                                                // the yard, half a metre off the walls
                public const double I0 = Out0 + Rail + 0.3, I1 = W0 - 0.4, I2 = W1 + 0.4, I3 = Out1 - Rail - 0.3;                  // the walk lies between I0 and I1, and between I2 and I3
                public const double T0 = 236, T1 = 252, T2 = 148, T3 = 164;                                                        // the tower's outer faces: x from T0 to T1, y from T2 to T3
                public const double Cut0 = 210, Cut1 = 214, Gate0 = 197.5, Gate1 = 202.5, Stair = 156.2, Landing = 180;
                public readonly double Run;
                public const double Tooth = 1.9, Gap = 1.4;
                public readonly double High;
                /// <summary>A hill in the yard, 8 m high, with a flat top of 14 by 14 m and slopes of 30 degrees; nothing is built on it.</summary>
                public readonly bool Hill;
                public const double Hill0 = 158, Hill1 = 200, Hill2 = 203, Hill3 = 245, Slope = 14, Peak = 8;
                /// <summary>How high the bare ground lies.</summary>
                public double Rise(double x, double y) => !Hill ? 0 : Peak * Math.Max(0, Math.Min(1, Math.Min(Math.Min(x - Hill0, Hill1 - x), Math.Min(y - Hill2, Hill3 - y)) / Slope));
                public bool Marks;
                /// <summary>The castle reaches 60 m farther to the west: its west wall stands 158 m from the gate, and the map marks a place for an archer on it.</summary>
                public readonly bool Wide;
                /// <summary>The whole yard is built over at the height of the walk, a terrace of some 8,000 m2 that hangs together with the walls.</summary>
                public readonly bool Deck;
                /// <summary>1: over 14 m of the east wall's walk lies a roof, 4 m up, on which one could stand but which no way leads to. 2: and the walk under it is cut off on both sides, so that nobody gets there on foot either.</summary>
                public readonly int Roof;
                /// <summary>The ground goes on under both stairs, from where they are a metre above it, as on some of the game's maps.</summary>
                public readonly bool Under;
                /// <summary>Where a place of the plain castle lies in the wide one: the middle is drawn out, the field in the west pressed together.</summary>
                public double West(double x) => !Wide || x <= 5 || x >= 200 ? x : x <= 140 ? 5 + (x - 5) * 75 / 135 : x <= 190 ? x - 60 : 130 + (x - 190) * 7;
                private readonly double _turn, _cos, _sin, _edge;
                /// <summary>From the castle's own places, as everything in here is written, to the map's, and back.</summary>
                public (double, double) ToMap(double x, double y) => (Side / 2 + (x - Side / 2) * _cos - (y - Side / 2) * _sin, Side / 2 + (x - Side / 2) * _sin + (y - Side / 2) * _cos);
                public (double, double) Own(double x, double y) => _sin == 0 ? (x, y) : (Side / 2 + (x - Side / 2) * _cos + (y - Side / 2) * _sin, Side / 2 - (x - Side / 2) * _sin + (y - Side / 2) * _cos);
                /// <summary>Whether this place of the map lies on a wall away from its corners and the tower.</summary>
                public bool OnStraightWall(double x, double y)
                {
                    (x, y) = Own(x, y);
                    bool sides = x < West(Out0) + 8 || x > Out1 - 8, ends = y < Out0 + 8 || y > Out1 - 8;
                    return sides != ends && !In(x, y, T0 - 8, T2 - 8, T1 + 8, T3 + 8);
                }
                /// <summary>The middles of all gaps between the teeth: x, y, the floor's height, and which way is out.</summary>
                public readonly List<double[]> Gaps = new List<double[]>();
                /// <summary>The slits of the tower's closed floor, in the same form.</summary>
                public readonly List<double[]> Slits = new List<double[]>();

                // the maps' own mark: ground of group 0 is the field, of group 1 the castle's, its walls included; a gate's leaf has a number of its own
                private struct Face { public double X0, Y0, X1, Y1, Z00, Z10, Z11, Z01; public int Group; }
                private readonly List<Face> _faces = new List<Face>();
                private readonly List<int>[] _near = new List<int>[41 * 41];
                private readonly List<double[]> _boxes = new List<double[]>();

                /// <summary>turn: by so many degrees, against the clock, the whole castle is turned about the map's middle; the field about it is smaller then.</summary>
                public Keep(double high = 8, double run = 12, bool hill = false, double turn = 0, bool wide = false, bool deck = false, int roof = 0, bool under = false)
                {
                    Wide = wide; Deck = deck; Roof = roof; Under = under;
                    _turn = turn * Math.PI / 180; _cos = turn == 0 ? 1 : Math.Cos(_turn); _sin = turn == 0 ? 0 : Math.Sin(_turn); _edge = turn == 0 ? 5 : 63;
                    High = high; Hill = hill; Run = run; X1 = Y1 = Side; Steep = Math.Max(0.8, high / run + 0.05);
                    Gates.Add(new[] { Out1 - 0.5, (Gate0 + Gate1) / 2, 0, 1, 0 });
                    Below(); Walks(); Walls(); Tower();
                    for (int i = 0; i < _faces.Count; i++) { Face f = _faces[i]; f.X0 = West(f.X0); f.X1 = West(f.X1); _faces[i] = f; }
                    foreach (double[] b in _boxes) { b[0] = West(b[0]); b[3] = West(b[3]); }
                    foreach (List<double[]> l in new[] { Gaps, Slits, Gates })
                        for (int i = 0; i < l.Count; i++) { double[] o = l[i]; var (mx, my) = ToMap(West(o[0]), o[1]); l[i] = new[] { mx, my, o[2], o[3] * _cos - o[4] * _sin, o[3] * _sin + o[4] * _cos }; }
                    for (int i = 0; i < _faces.Count; i++)
                        for (int gy = (int)(_faces[i].Y0 / 10); gy <= (int)(_faces[i].Y1 / 10); gy++) for (int gx = (int)(_faces[i].X0 / 10); gx <= (int)(_faces[i].X1 / 10); gx++) (_near[gy * 41 + gx] ?? (_near[gy * 41 + gx] = new List<int>())).Add(i);
                }

                // ---- what can be walked on

                private void Quad(double x0, double y0, double x1, double y1, double z00, double z10, double z11, double z01, int group = 0) => _faces.Add(new Face { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Z00 = z00, Z10 = z10, Z11 = z11, Z01 = z01, Group = group });

                private void Layer(IEnumerable<double> xs, IEnumerable<double> ys, double z, Func<double, double, bool> here)
                {
                    double[] x = xs.Distinct().OrderBy(v => v).ToArray(), y = ys.Distinct().OrderBy(v => v).ToArray();
                    double Up(double cx, double cy) => z == 0 ? Rise(cx, cy) : z;
                    for (int j = 0; j + 1 < y.Length; j++) for (int i = 0; i + 1 < x.Length; i++)
                        if (here((x[i] + x[i + 1]) / 2, (y[j] + y[j + 1]) / 2))
                            Quad(x[i], y[j], x[i + 1], y[j + 1], Up(x[i], y[j]), Up(x[i + 1], y[j]), Up(x[i + 1], y[j + 1]), Up(x[i], y[j + 1]), z == 0 && !In(x[i], y[j], Out0, Out0, Out1, Out1) ? 0 : 1);
                }

                public static bool In(double x, double y, double x0, double y0, double x1, double y1) => x > x0 && x < x1 && y > y0 && y < y1;

                /// <summary>Where the stair in the yard has risen by a metre.</summary>
                private double Metre => Landing - Run + Run / High;

                private void Below()
                {
                    double[] far = new double[] { 25, 50, 75, 100, 125, 170, 190, 215, 230, 270, 300, 325, 350, 375 }.Where(v => v > _edge && v < Side - _edge).Concat(new[] { _edge, Side - _edge }).ToArray();
                    // over a hill the squares are 2 m wide
                    double[] Fine(double start) => Hill ? Enumerable.Range(0, 22).Select(n => start + 2 * n).ToArray() : new double[0];
                    Layer(far.Concat(Fine(Hill0)).Concat(new[] { Out0 - 1, In0, Stair, T0 - 1, In1, Out1 + 1, T1 + 1 }), far.Concat(Fine(Hill2)).Concat(Under ? new[] { Metre } : new double[0]).Concat(new[] { T2 - 1, Out0 - 1, In0, T3 + 1, Landing - Run, Landing + 2, Gate0 + 0.4, Gate1 - 0.4, In1, Out1 + 1 }), 0, (x, y) =>
                    {
                        bool tower = In(x, y, T0 - 1, T2 - 1, T1 + 1, T3 + 1);
                        if (!In(x, y, Out0 - 1, Out0 - 1, Out1 + 1, Out1 + 1)) return !tower;
                        return In(x, y, In0, In0, In1, In1) && !tower && !In(x, y, In0, Landing - Run, Stair, Under ? Metre : Landing + 2);
                    });
                    Quad(In1, Gate0 + 0.4, Out1 - 2, Gate1 - 0.4, 0, 0, 0, 0, 1);
                    Quad(Out1 - 2, Gate0 + 0.4, Out1 + 1, Gate1 - 0.4, 0, 0, 0, 0, 502);
                    for (int k = 0; k < 8; k++) Quad(In0, Landing - Run + Run / 8 * k, Stair, Landing - Run + Run / 8 * (k + 1), High * k / 8, High * k / 8, High * (k + 1) / 8, High * (k + 1) / 8, 1);
                }

                private const double R0 = T0 + 1, R1 = T1 - 1, R2 = T2 + 1, R3 = T3 - 1;                                           // the tower's room; its stair climbs from S1 to S0, between S2 and S3
                private const double S0 = R0 + 2, S1 = R0 + 10, S2 = R2 + 10, S3 = R2 + 12;

                private void Walks()
                {
                    double[] by = { 170, 190, 200, 220, 230 };
                    double[] roofed = Roof > 0 ? new double[] { 208, 212, 226, 228 } : new double[0], under = Under ? new[] { S1 - 1.5 } : new double[0];
                    bool Off(double x, double y) => Roof == 2 && x > I2 && (y > 208 && y < 210 || y > 228 && y < 230);
                    double[] xs = by.Concat(under).Concat(new[] { I0, I1, In0, Stair, Cut0, Cut1, T0, R0, S0, S1, I2, I3, R1 }).ToArray(), ys = by.Concat(roofed).Concat(new[] { I0, I1, R2, S2, S3, R3, T3, Landing - Run, Landing, Landing + 2, 210, I2, I3 }).ToArray();
                    bool Built(double x, double y) => Deck && In(x, y, I1, I1, I2, I2) && !In(x, y, T0, T2, T1, T3) && !In(x, y, I1, Landing - Run, Stair, Landing);
                    bool Hole(double x, double y) => In(x, y, S0, S2, S1, S3);
                    bool Room(double x, double y) => In(x, y, R0, R2, R1, R3);
                    Layer(xs, ys, High, (x, y) => !Off(x, y) && (Room(x, y) ? !Hole(x, y) || Under && x < S1 - 1.5 : In(x, y, I0, I0, I3, I3) && !In(x, y, I1, I1, I2, I2) && !(y > I2 && x > Cut0 && x < Cut1) || In(x, y, I1, Landing, Stair, Landing + 2) || Built(x, y)));
                    if (Roof > 0) Layer(new[] { I2, I3 }, new[] { 212.0, 226 }, High + 4, (x, y) => true);
                    Layer(xs, ys, High + 6, (x, y) => Room(x, y) && !Hole(x, y));
                    for (int k = 0; k < 4; k++) Quad(S0 + 2 * k, S2, S0 + 2 + 2 * k, S3, High + 6 - 1.5 * k, High + 4.5 - 1.5 * k, High + 4.5 - 1.5 * k, High + 6 - 1.5 * k, 1);
                }

                // ---- what is solid

                private void Box(double x0, double y0, double z0, double x1, double y1, double z1) => _boxes.Add(new[] { x0, y0, z0, x1, y1, z1 });

                /// <summary>A wall from a to b along x or y, with its openings: from, to, lower and upper edge.</summary>
                private void Wall(bool alongX, double at0, double at1, double a, double b, double z0, double z1, params double[][] holes)
                {
                    void Piece(double s0, double s1, double lo, double hi) { if (s1 > s0 && hi > lo) { if (alongX) Box(s0, at0, lo, s1, at1, hi); else Box(at0, s0, lo, at1, s1, hi); } }
                    double s = a;
                    foreach (double[] h in holes.OrderBy(h => h[0])) { Piece(s, h[0], z0, z1); Piece(h[0], h[1], z0, h[2]); Piece(h[0], h[1], h[3], z1); s = h[1]; }
                    Piece(s, b, z0, z1);
                }

                private void Teeth(bool alongX, double at0, double at1, double a, double b, double floor, double outX, double outY)
                {
                    Wall(alongX, at0, at1, a, b, floor, floor + 0.6);
                    for (double s = a; s < b; s += Tooth + Gap)
                    {
                        Wall(alongX, at0, at1, s, Math.Min(b, s + Tooth), floor + 0.6, floor + 1.9);
                        double m = s + Tooth + Gap / 2, mid = (at0 + at1) / 2;
                        if (m + Gap / 2 <= b) Gaps.Add(new[] { alongX ? m : mid, alongX ? mid : m, floor, outX, outY });
                    }
                }

                private void Walls()
                {
                    double top = High - 0.001;
                    Box(0, 0, -5, Side, Side, -0.01);
                    if (Hill)
                        for (double y = Hill2; y < Hill3 - 0.1; y += 2) for (double x = Hill0; x < Hill1 - 0.1; x += 2)
                        {
                            double low = Math.Min(Math.Min(Rise(x, y), Rise(x + 2, y)), Math.Min(Rise(x, y + 2), Rise(x + 2, y + 2)));
                            if (low > 0.1) Box(x, y, 0, x + 2, y + 2, low - 0.05);
                        }
                    Box(Out0, Out0, 0, Out1, W0, top); Box(Out0, W1, 0, Out1, Out1, top); Box(Out0, Out0, 0, W0, Out1, top);
                    double lintel = Math.Min(4.5, High - 0.5);
                    Wall(false, W1, Out1, Out0, Out1, 0, top, new[] { Gate0, Gate1, 0, lintel });
                    Box(Out1 - 0.7, Gate0, 0, Out1 - 0.3, Gate1, lintel);
                    Teeth(true, Out0, Out0 + Rail, Out0, T0, High, 0, -1); Teeth(true, Out1 - Rail, Out1, Out0, Out1, High, 0, 1); Teeth(false, Out0, Out0 + Rail, Out0, Out1, High, -1, 0); Teeth(false, Out1 - Rail, Out1, T3, Out1, High, 1, 0);
                    Box(Cut0, W1, High, Cut1, Out1, High + 4);
                    for (int k = 0; k < 16; k++) Box(W0, Landing - Run + Run / 16 * k, 0, Stair, Landing - Run + Run / 16 * (k + 1), Math.Max(0.001, High * k / 16 - 0.05));
                    Box(W0, Landing, 0, Stair, Landing + 2, top);
                    if (Roof > 0) Box(W1, 211, High + 3.7, Out1, 227, High + 3.999);
                    if (Roof == 2) { Box(W1, 208, High, Out1, 210, High + 3); Box(W1, 228, High, Out1, 230, High + 3); }
                    if (Deck) { Box(W0, W0, High - 0.3, W1, Landing - Run, top); Box(Stair, Landing - Run, High - 0.3, W1, Landing, top); Box(W0, Landing, High - 0.3, W1, W1, top); }
                }

                private void Tower()
                {
                    double f = High, up = High + 6;
                    Box(T0, T2, 0, T1, T3, f - 0.001);
                    double[] Slit(double at, bool south) { Slits.Add(south ? new[] { at, T2 + 0.35, f, 0, -1 } : new[] { T1 - 0.35, at, f, 1, 0 }); return new[] { at - 0.15, at + 0.15, f + 0.9, f + 2.6 }; }
                    Wall(false, T1 - Rail, T1, T2, T3, f, up, Slit(T2 + 5, false), Slit(T2 + 10, false)); Wall(true, T2, T2 + Rail, T0, T1, f, up, Slit(T0 + 5, true), Slit(T0 + 11, true));
                    Wall(true, T3 - Rail, T3, T0, T1, f, up, new[] { I2 - 0.2, I3 + 0.2, f, f + 2.5 }); Wall(false, T0, T0 + Rail, T2, T3, f, up, new[] { I0 - 0.2, I1 + 0.2, f, f + 2.5 });
                    Box(T0, T2, up - 0.3, T1, S2, up - 0.001); Box(T0, S3, up - 0.3, T1, T3, up - 0.001); Box(T0, S2, up - 0.3, S0, S3, up - 0.001); Box(S1, S2, up - 0.3, T1, S3, up - 0.001);
                    for (int k = 0; k < 8; k++) Box(S0 + k, S2, up - 0.75 * (k + 1) - 0.4, S0 + 1 + k, S3, up - 0.75 * (k + 1) - 0.05);
                    Teeth(true, T2, T2 + Rail, T0, T1, up, 0, -1); Teeth(true, T3 - Rail, T3, T0, T1, up, 0, 1); Teeth(false, T0, T0 + Rail, T2, T3, up, -1, 0); Teeth(false, T1 - Rail, T1, T2, T3, up, 1, 0);
                }

                // ---- the answers

                public override IEnumerable<double> Floors(double x, double y)
                {
                    (x, y) = Own(x, y);
                    int gx = (int)(x / 10), gy = (int)(y / 10);
                    if (x < 0 || y < 0 || gx > 40 || gy > 40 || _near[gy * 41 + gx] == null) yield break;
                    var told = new List<double>();
                    foreach (int i in _near[gy * 41 + gx])
                    {
                        Face f = _faces[i];
                        if (x < f.X0 || x > f.X1 || y < f.Y0 || y > f.Y1) continue;
                        double u = (x - f.X0) / (f.X1 - f.X0), v = (y - f.Y0) / (f.Y1 - f.Y0), z = (f.Z00 * (1 - u) + f.Z10 * u) * (1 - v) + (f.Z01 * (1 - u) + f.Z11 * u) * v;
                        if (told.Any(t => Math.Abs(t - z) < 0.01)) continue;
                        told.Add(z);
                        yield return z;
                    }
                }

                public override double Whole => 260;
                private readonly Dictionary<long, double[]> _heights = new Dictionary<long, double[]>();
                /// <summary>Nobody goes round by the field: there is one gate.</summary>
                public override double[] Heights(int i, int j)
                {
                    long k = ((long)i << 32) + j;
                    if (!_heights.TryGetValue(k, out double[] h)) _heights[k] = h = Field(i * 0.5, j * 0.5, out _) ? new double[0] : Floors(i * 0.5, j * 0.5).ToArray();
                    return h;
                }

                public override bool Field(double x, double y, out double z)
                {
                    z = 0;
                    (x, y) = Own(x, y);
                    return In(x, y, _edge, _edge, Side - _edge, Side - _edge) && !In(x, y, West(Out0 - 1), Out0 - 1, Out1 + 1, Out1 + 1) && !In(x, y, T0 - 1, T2 - 1, T1 + 1, T3 + 1);
                }

                public override double Bare(double x, double y) { (x, y) = Own(x, y); return Rise(x, y); }

                public override bool Free(double ax, double ay, double az, double bx, double by, double bz)
                {
                    (ax, ay) = Own(ax, ay); (bx, by) = Own(bx, by);
                    double lx = Math.Min(ax, bx), hx = Math.Max(ax, bx), ly = Math.Min(ay, by), hy = Math.Max(ay, by), lz = Math.Min(az, bz), hz = Math.Max(az, bz);
                    foreach (double[] b in _boxes)
                    {
                        if (b[0] >= hx && b[0] > lx || b[3] <= lx || b[1] >= hy && b[1] > ly || b[4] <= ly || b[2] >= hz && b[2] > lz || b[5] <= lz) continue;
                        double t0 = 0, t1 = 1;
                        if (Cuts(ax, bx - ax, b[0], b[3], ref t0, ref t1) && Cuts(ay, by - ay, b[1], b[4], ref t0, ref t1) && Cuts(az, bz - az, b[2], b[5], ref t0, ref t1) && t1 - t0 > 1e-9) return false;
                    }
                    return true;
                }

                private static bool Cuts(double a, double d, double lo, double hi, ref double t0, ref double t1)
                {
                    if (Math.Abs(d) < 1e-12) return a > lo && a < hi;
                    double u = (lo - a) / d, v = (hi - a) / d;
                    if (u > v) { double w = u; u = v; v = w; }
                    t0 = Math.Max(t0, u); t1 = Math.Min(t1, v);
                    return t0 < t1;
                }

                /// <summary>What in this castle's walking ground no real map has; null: nothing.</summary>
                public string Unlike()
                {
                    var sides = new Dictionary<string, int>();
                    foreach (Face f in _faces)
                    {
                        string[] c = { N(f.X0) + " " + N(f.Y0) + " " + N(f.Z00), N(f.X1) + " " + N(f.Y0) + " " + N(f.Z10), N(f.X1) + " " + N(f.Y1) + " " + N(f.Z11), N(f.X0) + " " + N(f.Y1) + " " + N(f.Z01) };
                        for (int i = 0; i < 4; i++)
                        {
                            string a = c[i], b = c[(i + 1) % 4], side = string.CompareOrdinal(a, b) < 0 ? a + " to " + b : b + " to " + a;
                            sides.TryGetValue(side, out int n); sides[side] = n + 1;
                            if (n == 2) return "three pieces of ground meet at the edge from " + side;
                        }
                        var (mx, my) = ToMap((f.X0 + f.X1) / 2, (f.Y0 + f.Y1) / 2); bool field = Field(mx, my, out _);
                        // the gateway under the leaf has the gate's own number
                        if (f.Group != 502 && field == (f.Group % 10 == 1)) return "ground of group " + f.Group + (field ? " in the field" : " inside the castle") + ", at " + c[0];
                    }
                    return null;
                }

                // ---- as a map's files

                public string Write(string folder)
                {
                    Directory.CreateDirectory(folder);
                    var corners = new List<double[]>(); var number = new Dictionary<(long, long, long), int>();
                    int Corner(double x, double y, double z)
                    {
                        var k = ((long)Math.Round(x * 1000), (long)Math.Round(y * 1000), (long)Math.Round(z * 1000));
                        if (!number.TryGetValue(k, out int i)) { number[k] = i = corners.Count; var (mx, my) = ToMap(x, y); corners.Add(new[] { mx, my, z }); }
                        return i;
                    }
                    int[][] faces = _faces.Select(f => new[] { Corner(f.X0, f.Y0, f.Z00), Corner(f.X1, f.Y0, f.Z10), Corner(f.X1, f.Y1, f.Z11), Corner(f.X0, f.Y1, f.Z01) }).ToArray();
                    var edges = new Dictionary<(int, int), int>();
                    int Edge(int a, int b) { var k = (Math.Min(a, b), Math.Max(a, b)); if (!edges.TryGetValue(k, out int i)) edges[k] = i = edges.Count; return i; }
                    foreach (int[] f in faces) for (int k = 0; k < 4; k++) Edge(f[k], f[(k + 1) % 4]);
                    byte[] mesh = Bytes(w =>
                    {
                        w.Write("NMG9".ToCharArray());
                        w.Write(corners.Count); foreach (double[] c in corners) foreach (double v in c) w.Write((float)v);
                        w.Write(edges.Count); foreach (var e in edges.OrderBy(e => e.Value)) { w.Write(e.Key.Item1); w.Write(e.Key.Item2); w.Write(new byte[16]); }
                        w.Write(faces.Length);
                        for (int i = 0; i < faces.Length; i++)
                        {
                            w.Write(4); foreach (int c in faces[i]) w.Write(c);
                            for (int k = 0; k < 4; k++) w.Write(Edge(faces[i][k], faces[i][(k + 1) % 4]));
                            w.Write(0); w.Write(0); w.Write(_faces[i].Group); w.Write(0); w.Write(0xFFFFFFFFu); w.Write((byte)0);
                        }
                    });
                    File.WriteAllBytes(Path.Combine(folder, "navmesh.bin"), Bytes(w => { w.Write("RNM1".ToCharArray()); w.Write(0); w.Write(Block(mesh)); }));
                    File.WriteAllBytes(Path.Combine(folder, "flora.bin"), Bytes(w => { w.Write("FLR2".ToCharArray()); w.Write(0); w.Write(0); }));
                    Level(Path.Combine(folder, "terrain.bin"));
                    File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<?xml version=\"1.0\"?>\n<scene name=\"my_keep\" version=\"2\"><flora_bounding_rect min=\"5.000, 5.000\" max=\"395.000, 395.000\"/><levels><level name=\"base\" mask=\"1\"/><level name=\"level_1\" mask=\"2\"/><level name=\"level_2\" mask=\"4\"/><level name=\"level_3\" mask=\"8\"/>"
                        + "<level name=\"civilian\" mask=\"16\"/><level name=\"siege\" mask=\"32\"/></levels><entities>" + Things() + "</entities><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"400\" min_height=\"0\" max_height=\"65.535\"><layers/></terrain></scene>");
                    return folder;
                }

                /// <summary>What the map marks for its sides, in the form the game's own maps have: a gate in the middle, a stretch of wall to each side of it, where the two armies come from, and a few places for archers.</summary>
                private string Things()
                {
                    string V(params double[] v) => string.Join(", ", v.Select(d => d.ToString("0.000", CultureInfo.InvariantCulture)));
                    string P(double x, double y, double z) { var (mx, my) = ToMap(x, y); return V(mx, my, z); }
                    string R(double turn) => V(0, 0, turn + _turn);
                    const string Always = "<levels><level name=\"level_1\"/><level name=\"level_2\"/><level name=\"level_3\"/><level name=\"siege\"/></levels>";
                    string Script(string name, params (string, string)[] values) => "<script name=\"" + name + "\"><variables>" + string.Concat(values.Select(v => "<variable name=\"" + v.Item1 + "\" value=\"" + v.Item2 + "\"/>")) + "</variables></script>";
                    string Post(string tag, double x, double y, double z, double turn, double wide) => "<game_entity name=\"" + tag + "\" old_prefab_name=\"editor_cone\" mobility=\"1\"><tags><tag name=\"" + tag + "\"/></tags><transform position=\"" + V(x, y, z) + "\" rotation_euler=\"" + V(0, 0, turn) + "\" scale=\"" + V(wide, 1, 1)
                        + "\"/><scripts>" + Script("TacticalPosition", ("_width", V(wide)), ("_slope", "0.000"), ("_isInsurmountable", "false"), ("_isOuterEdge", "false"), ("_tacticalPositionType", "Regional"), ("_tacticalPositionSide", "BehaviorSideNotSet")) + "</scripts></game_entity>";
                    string Wall(string side, double y, int first) => "<game_entity name=\"my_wall_" + side + "\" old_prefab_name=\"\"><tags><tag name=\"" + side + "_wall_l1\"/></tags><transform position=\"" + P(Out1 - 2, y, 0) + "\" rotation_euler=\"" + R(1.571) + "\"/><scripts>"
                        + Script("WallSegment", ("_properGroundOutsideNavmeshID", "0"), ("_properGroundInsideNavmeshID", "0"), ("_underDebrisOutsideNavmeshID", "" + (first + 2)), ("_underDebrisInsideNavmeshID", "" + (first + 1)), ("_overDebrisOutsideNavmeshID", "" + (first + 4)), ("_overDebrisInsideNavmeshID", "" + (first + 5)),
                            ("_underDebrisGenericNavmeshID", "" + (first + 3)), ("_overDebrisGenericNavmeshID", "" + (first + 6)), ("_onSolidWallGenericNavmeshID", "" + (first + 7)), ("SideTag", side)) + "</scripts><children>"
                        + Post("middle_pos", 0, 0.5, High, 3.14, 10) + Post("wait_pos", 0, 9, 0, 3.14, 12) + Post("attacker_wait_pos", 0, -40, 0, 0, 10) + "</children>" + Always + "</game_entity>";
                    string Origin(string tag, double x) => "<game_entity prefab=\"empty_entity\"><tags><tag name=\"" + tag + "\"/></tags><transform position=\"" + P(x, 200, 0) + "\" rotation_euler=\"" + R(1.571) + "\"/></game_entity>";
                    string Archer(double x, double y, double z) => "<game_entity prefab=\"strategic_archer_point\"><transform position=\"" + V(x, y, z) + "\" rotation_euler=\"0.000, 0.000, 0.000\"/><scripts>" + Script("StrategicArea", ("_distanceToCheck", "50.000"), ("_ignoreHeight", "true")) + "</scripts>" + Always + "</game_entity>";
                    return "<game_entity prefab=\"my_gate\"><tags><tag name=\"outer_gate\"/></tags><transform position=\"" + P(Out1 - 0.5, 200, 0) + "\" rotation_euler=\"" + R(-1.571) + "\"/><scripts>" + Script("DestructableComponent", ("MaxHitPoint", "1000.000")) + Script("CastleGate", ("NavigationMeshId", "502"), ("NavigationMeshIdToDisableOnOpen", "512"), ("SideTag", "middle")) + "</scripts><children>"
                        + Post("middle_pos", 0, -8, 0, 0, 7) + Post("wait_pos", 0, -20, 0, 0, 10) + "</children>" + Always + "</game_entity>" + Wall("left", 180, 230) + Wall("right", 225, 330)
                        + Origin("middle_defender_origin", 200) + Origin("middle_attacker_origin", 320) + Origin("left_defender_origin", 200) + Origin("left_attacker_origin", 320) + Origin("right_defender_origin", 200) + Origin("right_attacker_origin", 320)
                        + (Marks ? string.Concat(Gaps.Where(g => g[4] == 1 && g[2] == High && g[0] > 220).Take(3).Select(g => Archer(g[0], g[1] - 0.8, High))) + Archer(200, 230, 0) + Archer(230, I2 + 0.3, High) : "") + (Wide ? Archer(West(151.6), 225, High) : "");
                }

                private static byte[] Bytes(Action<BinaryWriter> fill)
                {
                    var m = new MemoryStream();
                    using (var w = new BinaryWriter(m, Encoding.ASCII, true)) fill(w);
                    return m.ToArray();
                }

                /// <summary>A block with its head of 40 bytes, not packed.</summary>
                private static byte[] Block(byte[] data) => Bytes(w => { w.Write(0); w.Write(0); w.Write((long)data.Length); w.Write((long)data.Length + 40); w.Write(new byte[16]); w.Write(data); });

                /// <summary>The bare ground as the heights' file: a grey picture, black where it is level, a point each metre.</summary>
                private void Level(string path)
                {
                    const int n = (int)Side + 1;
                    var rows = new MemoryStream();
                    using (var z = new DeflateStream(rows, CompressionLevel.Fastest, true))
                        for (int y = 0; y < n; y++)
                        {
                            var line = new byte[1 + 2 * n];
                            for (int x = 0; x < n; x++) { int v = (int)Math.Round(Rise(x, y) * 1000); line[1 + 2 * x] = (byte)(v >> 8); line[2 + 2 * x] = (byte)v; }
                            z.Write(line, 0, line.Length);
                        }
                    var png = new MemoryStream();
                    void Big(uint v) { for (int s = 24; s >= 0; s -= 8) png.WriteByte((byte)(v >> s)); }
                    void Chunk(string mark, byte[] d) { Big((uint)d.Length); png.Write(Encoding.ASCII.GetBytes(mark), 0, 4); png.Write(d, 0, d.Length); Big(0); }
                    Big(0x89504E47); Big(0x0D0A1A0A);
                    Chunk("IHDR", new byte[] { 0, 0, n >> 8, n & 255, 0, 0, n >> 8, n & 255, 16, 0, 0, 0, 0 });
                    Chunk("IDAT", new byte[] { 0x78, 0x01 }.Concat(rows.ToArray()).Concat(new byte[4]).ToArray());
                    Chunk("IEND", new byte[0]);
                    byte[] square = Bytes(w => { w.Write((uint)png.Length); w.Write(png.ToArray()); });
                    File.WriteAllBytes(path, Bytes(w =>
                    {
                        w.Write("ZGR6".ToCharArray()); w.Write(new byte[8]);
                        foreach (string part in new[] { "HGHT", "PRT2", "PRT3", "PRT4", "PRT5" }) { w.Write(part.ToCharArray()); w.Write(0); w.Write(112u); w.Write(0); w.Write(0); }
                        w.Write(0u);
                        w.Write(Block(square));
                    }));
                }
            }

            /// <summary>
            /// A castle of the game's, its files only read. Where men can stand its walking ground says. What is solid I make up over it, for the walls themselves stand in other files: every wall is filled up to its
            /// walk, and beside each walk stands a wall of 0.6 m with teeth to 1.9 m; the closed floors of a tower have a slit every few metres.
            /// </summary>
            private sealed class RealMap : Ground
            {
                public string Folder, Fault;
                public List<int> Closed = new List<int>(), GateGround = new List<int>();
                public FieldMap Map;
                /// <summary>Where the map has a ladder, a tower or the ram ready.</summary>
                public List<double[]> Engines = new List<double[]>();
                /// <summary>Where the map marks a place for an archer, those farthest from every gate and wall section first.</summary>
                public List<double[]> Archers = new List<double[]>();
                private const double Cell = 0.5;
                private int _nx, _ny; private float[] _bare; private float[][] _solid, _floor; private bool[] _field; private float[] _low;

                public static string Modules()
                {
                    string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR");
                    return Path.Combine(string.IsNullOrWhiteSpace(game) ? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord" : game, "Modules");
                }

                /// <summary>Null when the map isn't there or marks no gate and no wall for this stage.</summary>
                public static RealMap Of(string folder, string levels)
                {
                    var m = new RealMap { Folder = folder };
                    if (!new[] { "navmesh.bin", "terrain.bin", "scene.xscene" }.All(f => File.Exists(Path.Combine(folder, f)))) return null;
                    var xml = new XmlDocument();
                    xml.Load(Path.Combine(folder, "scene.xscene"));
                    double[] V(string t) => t.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                    string stage = levels.Split(' ')[0];
                    var walls = new List<double[]>();
                    foreach (XmlElement e in xml.SelectNodes("/scene/entities/game_entity"))
                    {
                        string[] of = e.SelectNodes("levels/level").Cast<XmlElement>().Select(l => l.GetAttribute("name")).Where(l => l.StartsWith("level_")).ToArray();
                        if (of.Length > 0 && !of.Contains(stage) || !(e.SelectSingleNode("transform") is XmlElement t) || t.GetAttribute("position") == "") continue;
                        double[] at = V(t.GetAttribute("position"));
                        if (new[] { "siege_ladder", "siege_tower", "batteringram" }.Any((e.GetAttribute("prefab") + " " + e.GetAttribute("name")).Contains)) m.Engines.Add(at);
                        if (e.GetAttribute("prefab") == "strategic_archer_point" || e.GetAttribute("name") == "strategic_archer_point") m.Archers.Add(at);
                        foreach (XmlElement script in e.SelectNodes("scripts/script"))
                        {
                            void Close(string name, List<int> to) { if (int.TryParse((script.SelectSingleNode("variables/variable[@name='" + name + "']") as XmlElement)?.GetAttribute("value"), out int g) && g > 0 && !to.Contains(g)) to.Add(g); }
                            if (script.GetAttribute("name") == "CastleGate") { double turn = t.GetAttribute("rotation_euler") == "" ? 0 : V(t.GetAttribute("rotation_euler"))[2]; m.Gates.Add(new[] { at[0], at[1], at[2], -Math.Sin(turn), Math.Cos(turn) }); Close("NavigationMeshId", m.GateGround); }
                            if (script.GetAttribute("name") == "WallSegment") { walls.Add(at); foreach (string v in new[] { "_overDebrisOutsideNavmeshID", "_overDebrisInsideNavmeshID", "_overDebrisGenericNavmeshID" }) Close(v, m.Closed); }
                        }
                    }
                    double[][] all = m.Gates.Concat(walls).ToArray();
                    if (all.Length == 0) return null;
                    m.X0 = Math.Floor(all.Min(a => a[0]) - 130); m.Y0 = Math.Floor(all.Min(a => a[1]) - 130); m.X1 = Math.Ceiling(all.Max(a => a[0]) + 130); m.Y1 = Math.Ceiling(all.Max(a => a[1]) + 130);
                    m.Archers = m.Archers.OrderByDescending(p => all.Min(a => Far(a[0], a[1], p[0], p[1]))).ToList();
                    if (m.Archers.Count > 0)
                    {
                        // the map is looked at round the far ones too, unless that makes it larger than 640 m
                        double x0 = Math.Min(m.X0, Math.Floor(m.Archers.Min(p => p[0]) - 85)), x1 = Math.Max(m.X1, Math.Ceiling(m.Archers.Max(p => p[0]) + 85)), y0 = Math.Min(m.Y0, Math.Floor(m.Archers.Min(p => p[1]) - 85)), y1 = Math.Max(m.Y1, Math.Ceiling(m.Archers.Max(p => p[1]) + 85));
                        if (x1 - x0 <= 640) { m.X0 = x0; m.X1 = x1; }
                        if (y1 - y0 <= 640) { m.Y0 = y0; m.Y1 = y1; }
                    }
                    m._nx = (int)((m.X1 - m.X0) / Cell) + 1; m._ny = (int)((m.Y1 - m.Y0) / Cell) + 1;
                    m.Map = MapFiles.Read(folder, m.X0, m.Y0, m.X1, m.Y1, 2, true, levels, m.Closed);
                    m.Fault = m.Map.Fault;
                    m.Build();
                    return m;
                }

                private void Build()
                {
                    int all = _nx * _ny;
                    _bare = new float[all]; _solid = new float[all][]; _floor = new float[all][];
                    for (int j = 0; j < _ny; j++) for (int i = 0; i < _nx; i++)
                    {
                        double x = X0 + i * Cell, y = Y0 + j * Cell;
                        _bare[j * _nx + i] = (float)(Map.HeightAt(x, y) ?? -1000);
                        List<double> f = Map.StandAt(x, y);
                        if (f.Count > 0) _floor[j * _nx + i] = f.Select(v => (float)v).ToArray();
                    }
                    for (int j = 1; j + 1 < _ny; j++) for (int i = 1; i + 1 < _nx; i++)
                    {
                        int c = j * _nx + i; float bare = _bare[c];
                        if (_floor[c] != null)
                        {
                            float[] up = _floor[c].Where(f => f > bare + 2).ToArray();
                            if (up.Length == 1 && _floor[c].Length == 1) _solid[c] = new[] { bare, up[0] - 0.05f };
                            else if (up.Length > 0) _solid[c] = up.SelectMany(f => new[] { f - 0.3f, f - 0.05f }).ToArray();
                            continue;
                        }
                        float top = float.MinValue, under = float.MaxValue;
                        for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) if (_floor[c + dj * _nx + di] != null) foreach (float f in _floor[c + dj * _nx + di]) if (f > bare + 2) { top = Math.Max(top, f); under = Math.Min(under, f); }
                        if (top == float.MinValue) continue;
                        double along = (X0 + i * Cell + Y0 + j * Cell) * 0.8;
                        bool gap = along - Math.Floor(along / 3.3) * 3.3 < 1.4, slit = along - Math.Floor(along / 5) * 5 < 0.5;
                        float high = top + (gap ? 0.6f : 1.9f);
                        _solid[c] = under < top - 2.5f && slit ? new[] { bare, under + 0.9f, under + 2.3f, high } : new[] { bare, high };
                    }
                    // the open ground outside: what the map gives a group number that doesn't end in 1 (contract 3, Inside); a court between two gates is such ground, and through the gateway it hangs together with the field
                    Outside(Path.Combine(Folder, "navmesh.bin"));
                    // its pieces, and how large each is, in squares of half a metre
                    var piece = new int[all]; var size = new List<int> { 0 };
                    var line = new Queue<int>();
                    for (int s = 0; s < all; s++)
                    {
                        if (piece[s] != 0 || float.IsNaN(_low[s])) continue;
                        size.Add(0); piece[s] = size.Count - 1; line.Enqueue(s);
                        while (line.Count > 0)
                        {
                            int c = line.Dequeue(), ci = c % _nx, cj = c / _nx; size[piece[s]]++;
                            foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                            {
                                if (ci + di < 0 || ci + di >= _nx || cj + dj < 0 || cj + dj >= _ny) continue;
                                int d = c + dj * _nx + di;
                                if (piece[d] == 0 && !float.IsNaN(_low[d]) && Math.Abs(_low[d] - _low[c]) < 0.9) { piece[d] = piece[s]; line.Enqueue(d); }
                            }
                        }
                    }
                    // battle-shaped.field: each piece of at least 100 m2 straight before a gate, or on which a ladder, a tower or the ram stands; field-unknown: where the map shows neither, the largest and any at least a quarter as large
                    var field = new HashSet<int>(); const int least = 400;
                    foreach (double[] gate in Gates)
                        for (double o = 2; o <= 15; o += 0.5) { int c = At(gate[0] + o * gate[3], gate[1] + o * gate[4]); if (c >= 0 && piece[c] > 0 && size[piece[c]] >= least) { field.Add(piece[c]); break; } }
                    foreach (double[] e in Engines)
                    {
                        bool found = false;
                        for (int r = 0; r <= 8 && !found; r++) for (int dj = -r; dj <= r && !found; dj++) for (int di = -r; di <= r && !found; di++)
                        {
                            int c = At(e[0] + di * Cell, e[1] + dj * Cell);
                            if (c >= 0 && piece[c] > 0 && size[piece[c]] >= least) { field.Add(piece[c]); found = true; }
                        }
                    }
                    if (field.Count == 0) for (int n = 1; n < size.Count; n++) if (4 * size[n] >= size.Max()) field.Add(n);
                    Pieces = field.Count + " of " + (size.Count - 1) + " pieces of open ground, " + field.Sum(n => size[n]) / 4 + " m2";
                    _field = piece.Select(p => p > 0 && field.Contains(p)).ToArray();
                }
                private void Outside(string file)
                {
                    _low = new float[_nx * _ny];
                    for (int c = 0; c < _low.Length; c++) _low[c] = float.NaN;
                    byte[] b = File.ReadAllBytes(file), d = BitConverter.ToInt32(b, 8) == 0 ? b.Skip(48).ToArray() : Unpacked(b, 48, (int)BitConverter.ToInt64(b, 16));
                    int p = 4, corners = BitConverter.ToInt32(d, p); p += 4;
                    var at = new float[3 * corners]; Buffer.BlockCopy(d, p, at, 0, 12 * corners); p += 12 * corners;
                    p += 4 + 24 * BitConverter.ToInt32(d, p);
                    int faces = BitConverter.ToInt32(d, p); p += 4;
                    for (int f = 0; f < faces; f++)
                    {
                        int n = BitConverter.ToInt32(d, p); var c = new int[n]; Buffer.BlockCopy(d, p + 4, c, 0, 4 * n); p += 4 + 8 * n;
                        int group = BitConverter.ToInt32(d, p + 8); p += 21;
                        if (n < 3 || group % 10 == 1 || Closed.Contains(group)) continue;
                        double[] x = c.Select(q => (double)at[3 * q]).ToArray(), y = c.Select(q => (double)at[3 * q + 1]).ToArray(), z = c.Select(q => (double)at[3 * q + 2]).ToArray();
                        double ax = x[1] - x[0], ay = y[1] - y[0], az = z[1] - z[0], bx = x[2] - x[0], by = y[2] - y[0], bz = z[2] - z[0], nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
                        if (Math.Abs(nz) < 1e-6) continue;
                        int i0 = Math.Max(0, (int)Math.Ceiling((x.Min() - X0) / Cell)), i1 = Math.Min(_nx - 1, (int)Math.Floor((x.Max() - X0) / Cell)), j0 = Math.Max(0, (int)Math.Ceiling((y.Min() - Y0) / Cell)), j1 = Math.Min(_ny - 1, (int)Math.Floor((y.Max() - Y0) / Cell));
                        for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                        {
                            float[] floors = _floor[j * _nx + i]; if (floors == null) continue;
                            double px = X0 + i * Cell, py = Y0 + j * Cell; bool left = false, right = false;
                            for (int k = 0; k < n; k++) { double side = (x[(k + 1) % n] - x[k]) * (py - y[k]) - (y[(k + 1) % n] - y[k]) * (px - x[k]); if (side > 1e-6) left = true; if (side < -1e-6) right = true; }
                            if (left && right) continue;
                            double pz = z[0] - ((px - x[0]) * nx + (py - y[0]) * ny) / nz;
                            foreach (float h in floors) if (Math.Abs(h - pz) < 1 && !(_low[j * _nx + i] <= h)) _low[j * _nx + i] = h;
                        }
                    }
                }

                /// <summary>A packed block of a map's file (LZ4), read back.</summary>
                private static byte[] Unpacked(byte[] s, int i, int size)
                {
                    var o = new byte[size]; int n = 0;
                    int More(int l) { if (l == 15) { int x; do { x = s[i++]; l += x; } while (x == 255); } return l; }
                    while (n < size && i < s.Length)
                    {
                        int t = s[i++], plain = Math.Min(More(t >> 4), size - n);
                        Buffer.BlockCopy(s, i, o, n, plain); i += plain; n += plain;
                        if (n >= size || i + 1 >= s.Length) break;
                        int back = s[i] | s[i + 1] << 8; i += 2;
                        for (int again = More(t & 15) + 4; again > 0 && n < size; again--, n++) o[n] = o[n - back];
                    }
                    return o;
                }

                /// <summary>What counts as the field here, in words.</summary>
                public string Pieces;

                private int At(double x, double y)
                {
                    int i = (int)Math.Round((x - X0) / Cell), j = (int)Math.Round((y - Y0) / Cell);
                    return i < 0 || j < 0 || i >= _nx || j >= _ny ? -1 : j * _nx + i;
                }

                public override IEnumerable<double> Floors(double x, double y) => Map.StandAt(x, y);
                public override double[] Heights(int i, int j) { int c = At(i * 0.5, j * 0.5); return c < 0 || _floor[c] == null ? new double[0] : _floor[c].Select(f => (double)f).ToArray(); }
                public override bool Field(double x, double y, out double z) { int c = At(x, y); bool f = c >= 0 && _field[c]; z = f ? _low[c] : 0; return f; }

                public override bool Free(double ax, double ay, double az, double bx, double by, double bz)
                {
                    int n = Math.Max(1, (int)(Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)) / 0.3));
                    for (int k = 0; k <= n; k++)
                    {
                        double u = (double)k / n, z = az + (bz - az) * u;
                        int c = At(ax + (bx - ax) * u, ay + (by - ay) * u);
                        if (c < 0) continue;
                        if (z < _bare[c] - 0.1) return false;
                        float[] s = _solid[c];
                        if (s != null) for (int q = 0; q + 1 < s.Length; q += 2) if (z > s[q] && z < s[q + 1]) return false;
                    }
                    return true;
                }

                public override double Bare(double x, double y) { int c = At(x, y); return c < 0 ? 0 : _bare[c]; }

                /// <summary>Places on walls and towers, a few metres apart, to give the order at.</summary>
                public List<double[]> OnWalls()
                {
                    var l = new List<double[]>();
                    for (int j = 8; j < _ny - 8; j += 5) for (int i = 8; i < _nx - 8; i += 5) if (_floor[j * _nx + i] != null) foreach (float f in _floor[j * _nx + i]) if (f > _bare[j * _nx + i] + 3) l.Add(new[] { X0 + i * Cell, Y0 + j * Cell, f });
                    return l;
                }
            }
        }
    }
}
