using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// The line I draw on a castle's wall and the shooting stations (contract battle-shaped, sections 1 to 3 and 9; the entries of area battle-shaped). Written from the entries and the
        /// contract alone, without seeing the code; each check begins with the id of the entry it tests, or with "contract". The castles are small ones of my own, written as a map's files
        /// into the test folder, and the game's own castle maps, which are only read.
        /// </summary>
        private static void ShapedWallsUnitTests(string root) => new ShapedWallsBench(root).Run();

        private sealed class ShapedWallsBench
        {
            private const double Pi = Math.PI;
            private readonly string _root;
            private int _folders;
            public ShapedWallsBench(string root) { _root = root; }
            private string New() { string f = Path.Combine(_root, "walls" + _folders++); Directory.CreateDirectory(f); return f; }

            public void Run()
            {
                foreach (Action part in new Action[] { Probe, Waits })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e + ")"); }
                }
            }
            private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            private static double X(ShapedPlace p) => p.X - Keep.OX;
            private static double Y(ShapedPlace p) => p.Y - Keep.OY;
            private static string Say(ShapedPlace p) => "[" + N(X(p)) + " " + N(Y(p)) + " " + N(p.Z) + " looks " + N(p.Fx) + " " + N(p.Fy) + (p.Row > 0 ? " row " + p.Row : "") + (p.Waits ? " waits" : "") + " view " + N(p.View) + " along " + N(p.Along) + " floor " + p.Floor + " station " + p.Station + "]";
            private static List<double[]> Line(params double[] v) => Enumerable.Range(0, v.Length / 3).Select(i => new[] { v[3 * i] + Keep.OX, v[3 * i + 1] + Keep.OY, v[3 * i + 2] }).ToList();

            private void Probe()
            {
                string modules = @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord\Modules";
                var clock = System.Diagnostics.Stopwatch.StartNew();
                foreach (var m in new[] { (map: "SandBoxCore/SceneObj/empire_castle_g", level: 2, closed: new[] { 342, 331, 341, 351, 242, 231, 241, 251 }), (map: "SandBoxCore/SceneObj/vlandia_castle_a", level: 1, closed: new int[0]) })
                {
                    var k = new Real(Path.Combine(modules, m.map), m.level, m.closed);
                    Console.WriteLine("  " + k.Name + ": " + (k.Castle == null ? "null" : "there") + " " + k.Fault + "; " + k.Why + "; ends " + k.Ends.Count(e => e.field) + " to the field, " + k.Ends.Count(e => !e.field) + " to the yard; " + clock.Elapsed.TotalSeconds.ToString("0.0") + " s");
                    if (k.Castle == null) continue;
                    for (int i = 0; i < 100000 && !k.Castle.Work(k, () => true); i++) { }
                    Console.WriteLine("  worked: " + k.Castle.Ready + " " + clock.Elapsed.TotalSeconds.ToString("0.0") + " s");
                    // a straight piece of 16 m along a walk's outer end
                    int tried = 0;
                    foreach (var e in k.Ends.Where(e => e.field).OrderBy(e => e.a[0] * 7.13 % 1))
                    {
                        double dx = -e.oy, dy = e.ox, z = e.a[2]; double mx = (e.a[0] + e.b[0]) / 2 - e.ox * 0.4, my = (e.a[1] + e.b[1]) / 2 - e.oy * 0.4;
                        if (!Enumerable.Range(-20, 41).All(i => k.Stand(mx + dx * i * 0.4, my + dy * i * 0.4, z, out _))) continue;
                        double wide = 0; while (wide < 9 && k.Stand(mx - e.ox * (wide + 0.4), my - e.oy * (wide + 0.4), z, out _)) wide += 0.4;
                        if (wide > 6) continue;
                        foreach (var t in new[] { (at: 0.0, men: 30), (at: 0.0, men: 120), (at: wide - 0.2, men: 60) })
                        {
                            var line = new List<double[]> { new[] { mx - dx * 8 - e.ox * t.at, my - dy * 8 - e.oy * t.at, z }, new[] { mx + dx * 8 - e.ox * t.at, my + dy * 8 - e.oy * t.at, z } };
                            ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = line, Men = t.men, Shooters = t.men, Across = 0.76, Deep = 0.76, Look = new[] { e.ox, e.oy } }, k, k.Castle);
                            Console.WriteLine("  walk " + N(wide) + " wide at " + N(mx) + " " + N(my) + " " + N(z) + ", line " + N(t.at) + " in, " + t.men + " men: " + r.Why + " waiting " + r.Waiting + " other " + r.OtherFloors + " can " + r.CanShoot + " places " + r.Places?.Count + "; "
                                + string.Join("; ", (r.Places ?? new List<ShapedPlace>()).GroupBy(p => (p.Row, p.Waits, st: p.Station >= 0, z: Math.Round(p.Z), face: Math.Sign(Math.Round(p.Fx * e.ox + p.Fy * e.oy)))).Select(g => "row " + g.Key.Row + (g.Key.Waits ? " waits" : g.Key.st ? " st" : "") + " z" + g.Key.z + " out" + g.Key.face + ": " + g.Count() + " (" + g.Select(p => (Math.Round(p.X, 1), Math.Round(p.Y, 1))).Distinct().Count() + ")")));
                        }
                        if (++tried == 6) break;
                    }
                }
            }

            private void Waits()
            {
                foreach (bool open in new[] { false, true })
                {
                    Keep k = new Keep(openStair: open).Read(New());
                    Console.WriteLine("  castle, stair " + (open ? "open" : "solid") + ": " + (k.Castle == null ? "null" : "there") + " " + k.Fault);
                    foreach (double y in new[] { 1.2, 4.3 }) foreach (int men in new[] { 40, 70, 120 })
                        {
                            ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = Line(36, y, 8, 56, y, 8), Men = men, Shooters = men, Across = 0.76, Deep = 0.76, Look = new[] { 0.0, -1 } }, k, k.Castle);
                            Console.WriteLine("  line at " + y + ", " + men + " men: waiting " + r.Waiting + " other " + r.OtherFloors + " can " + r.CanShoot + "; " + string.Join("; ", r.Places.GroupBy(p => (p.Row, p.Waits, st: p.Station >= 0, z: Math.Round(p.Z), face: Math.Sign(p.Fy))).Select(g => "row " + g.Key.Row + (g.Key.Waits ? " waits" : g.Key.st ? " st" : "") + " z" + g.Key.z + " fy" + g.Key.face + ": " + g.Count() + (g.Key.Waits ? " " + string.Join(" ", g.Take(30).Select(p => N(X(p)) + "," + N(Y(p)))) : ""))));
                        }
                }
            }

            // ---------------------------------------------------------------- a castle of my own

            /// <summary>A piece of ground, level or rising evenly along x or y. Shut: the map's file has it, but it lies inside a wall or under a stair, where nobody can stand.</summary>
            private sealed class Floor
            {
                public string Name; public double X0, Y0, X1, Y1, Z0, Z1; public char Rises; public int Group; public bool Shut;
                public List<double[]> Holes = new List<double[]>();
                public bool Stair => Rises != '\0';
                public double Z(double x, double y) => Rises == 'x' ? Z0 + (Z1 - Z0) * (x - X0) / (X1 - X0) : Rises == 'y' ? Z0 + (Z1 - Z0) * (y - Y0) / (Y1 - Y0) : Z0;
                public bool Has(double x, double y) => x > X0 - 1e-6 && x < X1 + 1e-6 && y > Y0 - 1e-6 && y < Y1 + 1e-6 && !Holes.Any(h => x > h[0] + 1e-6 && x < h[2] - 1e-6 && y > h[1] + 1e-6 && y < h[3] - 1e-6);
            }

            /// <summary>
            /// A castle in numbers. All places are told from its south-western corner: x along the wall, y into the castle. The field lies before y = 0. The wall is 5 m thick and 200 m long;
            /// its walk lies 8 m high, from y = 0.9 to y = 4.7, behind a parapet with teeth, open towards the yard. Two stairs lead up. A tower stands across the walk with a closed floor
            /// 4 m high that has one slit, a floor on the walk's height with two windows, and an open top 12 m high.
            /// </summary>
            private sealed class Keep : IShapedGround
            {
                /// <summary>My castle's corner on the map: a map's file has no heights beside its ground.</summary>
                public const double OX = 100, OY = 200;
                public const double Outer = 0.9, Inner = 4.7, Walk = 8;
                public readonly List<Floor> Floors = new List<Floor>();
                public readonly List<double[]> Stones = new List<double[]>();
                public Func<double, double, double, bool> Enemy = (x, y, z) => false;
                public ShapedCastle Castle;
                public string Fault;
                /// <summary>Every shooting station anybody was ever given here, by its number.</summary>
                public readonly Dictionary<int, ShapedPlace> Known = new Dictionary<int, ShapedPlace>();

                public Floor Lay(string name, double x0, double y0, double x1, double y1, double z, int group = 0, bool shut = false) { var f = new Floor { Name = name, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Z0 = z, Z1 = z, Group = group, Shut = shut }; Floors.Add(f); return f; }
                public void Ramp(string name, double x0, double y0, double x1, double y1, double z0, double z1, char rises) => Floors.Add(new Floor { Name = name, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Z0 = z0, Z1 = z1, Rises = rises });
                public void Stone(double x0, double y0, double z0, double x1, double y1, double z1) { if (x1 > x0 && y1 > y0 && z1 > z0) Stones.Add(new[] { x0, y0, z0, x1, y1, z1 }); }

                /// <param name="open">Where the parapet is left out: x from and to.</param>
                /// <param name="gap">Where the wall itself is broken down, x from and to; null: it is whole.</param>
                public Keep(double[][] open = null, double[] gap = null, bool stairOnGround = true, bool openStair = true, bool tower = true, Action<Keep, Floor> more = null)
                {
                    Lay("field", -60, -130, 260, -1.5, 0);
                    Floor field = Floors[0], yard = Lay("yard", 0, 5.5, 200, 70, 0);
                    Lay("gateway", 160, -1.5, 166, 5.5, 0, 7);
                    double[] g = gap ?? new[] { 300.0, 300 };
                    // the wall's body, with the gateway and what is broken down left out
                    foreach (double[] p in Without(-60, 260, new[] { 160.0, 166 }, g)) Stone(p[0], 0, 0, p[1], 5, Walk);
                    Stone(160, 0, 5, 166, 5, Walk); Stone(160, 1, 0, 166, 1.5, 5);
                    Stone(-1, 5, 0, 0, 71, 12); Stone(200, 5, 0, 201, 71, 12); Stone(0, 70, 0, 200, 71, 12);
                    double[] t = tower ? new[] { 65.0, 75 } : new[] { 300.0, 300 };
                    foreach (double[] p in Without(0, 200, t, g)) Lay("walk", p[0], Outer, p[1], Inner, Walk);
                    foreach (double[] p in Without(0, 200, new[] { new[] { t[0] - 1, t[1] + 1 }, g }.Concat(open ?? new double[0][]).ToArray())) Teeth(p[0], p[1], 0, 0.5, Walk, true);
                    // two stairs, each on ground of its own
                    Stair(yard, 20, 1, stairOnGround, openStair);
                    Stair(yard, 188, -1, stairOnGround, openStair);
                    // a block of stone in the yard, 3 m high, with no way up
                    yard.Holes.Add(new[] { 120.0, 30, 124, 34 }); Lay("block", 120, 30, 124, 34, 3); Stone(120, 30, 0, 124, 34, 2.95);
                    if (tower) Tower(yard);
                    more?.Invoke(this, field);
                }

                private static List<double[]> Without(double from, double to, params double[][] left)
                {
                    var l = new List<double[]>(); double at = from;
                    foreach (double[] o in left.Where(o => o[1] > from && o[0] < to).OrderBy(o => o[0])) { if (o[0] > at) l.Add(new[] { at, o[0] }); at = Math.Max(at, o[1]); }
                    if (at < to) l.Add(new[] { at, to });
                    return l;
                }

                private void Stair(Floor yard, double foot, int way, bool onGround, bool open)
                {
                    double top = foot + 12 * way, end = top + 2 * way;
                    Ramp("stair", Math.Min(foot, top), 5.5, Math.Max(foot, top), 7.5, way > 0 ? 0 : Walk, way > 0 ? Walk : 0, 'x');
                    Lay("landing", Math.Min(top, end), Inner, Math.Max(top, end), 7.5, Walk);
                    yard.Holes.Add(new[] { Math.Min(foot, end), 5.5, Math.Max(foot, end), 7.5 });
                    // men can stand below an open stair from where there is room for their heads
                    if (onGround && open) { double room = foot + 4 * way; Lay("under the stair", Math.Min(room, end), 5.5, Math.Max(room, end), 7.5, 0); Lay("under the stair", Math.Min(foot, room), 5.5, Math.Max(foot, room), 7.5, 0, 0, true); }
                    else if (onGround) Lay("under the stair", Math.Min(foot, end), 5.5, Math.Max(foot, end), 7.5, 0, 0, true);
                    for (int i = 0; i < 12; i++) Stone(Math.Min(foot + i * way, foot + (i + 1) * way), 5.5, open ? Math.Max(0, i * Walk / 12 - 0.5) : 0, Math.Max(foot + i * way, foot + (i + 1) * way), 7.5, i * Walk / 12 - 0.2);
                    Stone(Math.Min(top, end), 5, open ? Walk - 0.5 : 0, Math.Max(top, end), 7.5, Walk - 0.2);
                }

                /// <summary>From x = 64 to 76 and y = -4 to 9.5, its walls 1 m thick. The stairs lie one behind the other at its back.</summary>
                private void Tower(Floor yard)
                {
                    yard.Holes.Add(new[] { 64.0, 5.5, 76, 9.5 });
                    Stone(64, -4, 0, 76, 0, 3.9); Stone(64, 5, 0, 76, 9.5, 3.9);
                    foreach (double z in new[] { 4.0, 8.0 })
                    {
                        // front, back and sides; the walk's doors are in the sides, on its own height
                        if (z == 4) { Stone(64, -4, z, 69.85, -3, z + 4); Stone(70.15, -4, z, 76, -3, z + 4); Stone(69.85, -4, z, 70.15, -3, z + 1); Stone(69.85, -4, z + 2.4, 70.15, -3, z + 4); }
                        else foreach (double[] w in new[] { new[] { 64.0, 67, 0 }, new[] { 67, 68.2, 1 }, new[] { 68.2, 71.8, 0 }, new[] { 71.8, 73, 1 }, new[] { 73, 76.0, 0 } })
                                if (w[2] == 0) Stone(w[0], -4, z, w[1], -3, z + 4); else { Stone(w[0], -4, z, w[1], -3, z + 0.9); Stone(w[0], -4, z + 2.5, w[1], -3, z + 4); }
                        Stone(64, 8.5, z, 76, 9.5, z + 4);
                        foreach (double x in new[] { 64.0, 75 }) if (z == 4) Stone(x, -3, z, x + 1, 8.5, z + 4); else { Stone(x, -3, z, x + 1, Outer, z + 4); Stone(x, Inner, z, x + 1, 8.5, z + 4); Stone(x, Outer, z + 2.4, x + 1, Inner, z + 4); }
                    }
                    Lay("tower 4", 65, -3, 75, 5.5, 4); Lay("tower 4", 65, 5.5, 66, 7, 4);
                    Ramp("tower stair", 66, 5.5, 73, 7, 4, 8, 'x');
                    Lay("tower 8", 65, -3, 75, 5.5, 8); Lay("tower 8", 73, 5.5, 75, 8.5, 8);
                    Stone(65, -3, 7.7, 75, 5.5, 7.95); Stone(73, 5.5, 7.7, 75, 8.5, 7.95);
                    Ramp("tower stair", 66, 7, 73, 8.5, 12, 8, 'x');
                    Lay("tower 12", 65, -3, 75, 7, 12); Lay("tower 12", 65, 7, 66, 8.5, 12);
                    Stone(65, -3, 11.7, 75, 7, 11.95); Stone(65, 7, 11.7, 66, 8.5, 11.95);
                    Teeth(64, 76, -4, -3.5, 12, true); Teeth(-3.5, 9.5, 64, 64.5, 12, false); Teeth(-3.5, 9.5, 75.5, 76, 12, false); Stone(64, 9, 12, 76, 9.5, 12.6);
                }

                /// <summary>An outwork before the wall, with teeth in front and at its sides, and a stair of its own down or up from the walk.</summary>
                public void Outwork(Floor field, double x0, double x1, double front, double back, double z, double stairX)
                {
                    field.Holes.Add(new[] { x0, front - 0.6, x1, -1.5 });
                    Lay("outwork", x0 + 0.5, front, x1 - 0.5, back, z);
                    if (back < 0) Ramp("outwork stair", stairX, back, stairX + 2, 0, z, Walk, 'y');
                    Lay("outwork stair head", stairX, 0, stairX + 2, Outer, Walk);
                    Lay("under an outwork", x0, front - 0.6, x1, -1.5, 0, 0, true);
                    Stone(x0, front - 0.5, 0, x1, back, z - 0.05); Stone(stairX, back, 0, stairX + 2, 0, Math.Min(z, Walk) - 0.3);
                    Teeth(x0, x1, front - 0.5, front, z, true); Teeth(front, back, x0, x0 + 0.5, z, false); Teeth(front, back, x1 - 0.5, x1, z, false);
                }

                /// <summary>A parapet with teeth: 1.8 m of tooth, 1.9 m high, then a gap of 1.3 m over 0.6 m of stone, as at Dale (battle-game.wall-teeth).</summary>
                private void Teeth(double a0, double a1, double b0, double b1, double z, bool alongX)
                {
                    void One(double from, double to, double high) { if (alongX) Stone(from, b0, z, to, b1, z + high); else Stone(b0, from, z, b1, to, z + high); }
                    One(a0, a1, 0.6);
                    double first = Math.Ceiling(a0 / 3.1 - 1e-9) * 3.1;
                    if (first - 1.3 > a0) One(a0, first - 1.3, 1.9);
                    for (double a = first; a < a1; a += 3.1) One(a, Math.Min(a1, a + 1.8), 1.9);
                }

                // ---------- what it answers

                public Floor At(double x, double y, double near)
                {
                    Floor best = null; double off = 1.2;
                    foreach (Floor f in Floors)
                    {
                        if (f.Shut || !f.Has(x, y)) continue;
                        double d = Math.Abs(f.Z(x, y) - near);
                        if (d <= off) { best = f; off = d; }
                    }
                    return best;
                }
                public bool Stand(double x, double y, double near, out double z) { Floor f = At(x - OX, y - OY, near); z = f == null ? 0 : f.Z(x - OX, y - OY); return f != null; }
                public bool Held(double x, double y, double z) => Enemy(x - OX, y - OY, z);
                public bool Free(double ax, double ay, double az, double bx, double by, double bz) => Clear(ax - OX, ay - OY, az, bx - OX, by - OY, bz);

                public bool Clear(double ax, double ay, double az, double bx, double by, double bz)
                {
                    if (az < -1e-6 || bz < -1e-6) return false;
                    double dx = bx - ax, dy = by - ay, dz = bz - az;
                    foreach (double[] s in Stones)
                    {
                        double from = 0, to = 1;
                        if (Cut(ax, dx, s[0], s[3], ref from, ref to) && Cut(ay, dy, s[1], s[4], ref from, ref to) && Cut(az, dz, s[2], s[5], ref from, ref to) && from < to - 1e-9) return false;
                    }
                    return true;
                }
                private static bool Cut(double a, double d, double lo, double hi, ref double from, ref double to)
                {
                    if (Math.Abs(d) < 1e-12) return a > lo && a < hi;
                    double t0 = (lo - a) / d, t1 = (hi - a) / d;
                    if (t0 > t1) { double t = t0; t0 = t1; t1 = t; }
                    if (t0 > from) from = t0;
                    if (t1 < to) to = t1;
                    return from < to;
                }

                // ---------- how far it is on foot

                /// <summary>From some points over the ground, each step to one of 16 neighbours a metre or two away: the length of the way to each point of a metre's grid, by grid and floor. It comes out up to 3% too long.</summary>
                public Dictionary<(int, int, int), double> Ways(IEnumerable<double[]> starts, double most = 1e9)
                {
                    var done = new Dictionary<(int, int, int), double>(); var open = new SortedSet<(double d, int x, int y, int z)>();
                    void Put(double x, double y, double z, double d)
                    {
                        Floor f = At(x, y, z); if (f == null || d > most) return;
                        var key = Node(x, y, f.Z(x, y));
                        if (done.TryGetValue(key, out double was) && was <= d) return;
                        done[key] = d; open.Add((d, key.Item1, key.Item2, key.Item3));
                    }
                    foreach (double[] s in starts) for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) { double x = Math.Floor(s[0]) + i, y = Math.Floor(s[1]) + j; Put(x, y, s[2], Math.Sqrt((x - s[0]) * (x - s[0]) + (y - s[1]) * (y - s[1]))); }
                    while (open.Count > 0)
                    {
                        var n = open.Min; open.Remove(n);
                        if (done[(n.x, n.y, n.z)] < n.d) continue;
                        double z = At(n.x, n.y, n.z / 2.0)?.Z(n.x, n.y) ?? n.z / 2.0;
                        for (int dx = -2; dx <= 2; dx++) for (int dy = -2; dy <= 2; dy++)
                            {
                                int a = Math.Abs(dx), b = Math.Abs(dy);
                                if (a + b == 0 || a + b == 2 && a != b || a + b == 4) continue;
                                if (a + b == 3 && At(n.x + dx / 2.0, n.y + dy / 2.0, z) == null) continue;
                                Floor f = At(n.x + dx, n.y + dy, z); if (f == null) continue;
                                double h = f.Z(n.x + dx, n.y + dy);
                                if (Math.Abs(h - z) > 0.75 * Math.Sqrt(a * a + b * b)) continue;
                                if (!Clear(n.x, n.y, z + 1.2, n.x + dx, n.y + dy, h + 1.2)) continue;
                                Put(n.x + dx, n.y + dy, h, n.d + Math.Sqrt(a * a + b * b + (h - z) * (h - z)));
                            }
                    }
                    return done;
                }
                private static (int, int, int) Node(double x, double y, double z) => ((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(z * 2));
                /// <summary>The way to a place, by the nearest points of the grid; null where none of them was reached.</summary>
                public static double? Way(Dictionary<(int, int, int), double> ways, double x, double y, double z)
                {
                    double? best = null;
                    for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -2; k <= 2; k++)
                                if (ways.TryGetValue(((int)Math.Round(x) + i, (int)Math.Round(y) + j, (int)Math.Round(z * 2) + k), out double d))
                                {
                                    double w = d + Math.Sqrt(Math.Pow(Math.Round(x) + i - x, 2) + Math.Pow(Math.Round(y) + j - y, 2));
                                    if (best == null || w < best) best = w;
                                }
                    return best;
                }
                private Dictionary<(int, int, int), double> _fromYard;
                /// <summary>Whether men get there on foot from the yard's middle.</summary>
                public bool Reached(double x, double y, double z) => Way(_fromYard ?? (_fromYard = Ways(new[] { new[] { 100.0, 40, 0 } })), x, y, z) != null;

                // ---------- its files

                /// <summary>Written as a map's files, read by the module, and all sight lines worked out.</summary>
                public Keep Read(string folder, string levels = "level_1 siege", int[] closed = null)
                {
                    Write(folder);
                    Castle = ShapedCastle.Read(folder, levels, closed ?? new[] { 7 }, out Fault);
                    if (Castle != null) for (int i = 0; i < 100000 && !Castle.Work(this, () => true); i++) { }
                    return this;
                }

                private void Write(string folder)
                {
                    Directory.CreateDirectory(folder);
                    double[] Lines(IEnumerable<double> own, double from, double to)
                    {
                        List<double> l = own.Distinct().OrderBy(v => v).ToList(); var all = new List<double>();
                        for (int i = 0; i < l.Count; i++)
                        {
                            all.Add(l[i]);
                            if (i + 1 == l.Count) break;
                            int n = (int)Math.Ceiling((l[i + 1] - l[i]) / (l[i] >= from && l[i + 1] <= to ? 2 : 8) - 1e-9);
                            for (int j = 1; j < n; j++) all.Add(l[i] + (l[i + 1] - l[i]) * j / n);
                        }
                        return all.ToArray();
                    }
                    double[] xs = Lines(Floors.SelectMany(f => new[] { f.X0, f.X1 }.Concat(f.Holes.SelectMany(h => new[] { h[0], h[2] }))), 0, 200), ys = Lines(Floors.SelectMany(f => new[] { f.Y0, f.Y1 }.Concat(f.Holes.SelectMany(h => new[] { h[1], h[3] }))), -35, 10);
                    var corners = new List<double[]>(); var no = new Dictionary<(int, int, int), int>();
                    int Corner(double x, double y, double z) { var key = ((int)Math.Round(x * 1000), (int)Math.Round(y * 1000), (int)Math.Round(z * 1000)); if (!no.TryGetValue(key, out int i)) { no[key] = i = corners.Count; corners.Add(new[] { x + OX, y + OY, z }); } return i; }
                    var faces = new List<(int[] c, int g)>();
                    foreach (Floor f in Floors)
                        for (int i = 0; i + 1 < xs.Length; i++) for (int j = 0; j + 1 < ys.Length; j++)
                                if (f.Has((xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2))
                                    faces.Add((new[] { Corner(xs[i], ys[j], f.Z(xs[i], ys[j])), Corner(xs[i + 1], ys[j], f.Z(xs[i + 1], ys[j])), Corner(xs[i + 1], ys[j + 1], f.Z(xs[i + 1], ys[j + 1])), Corner(xs[i], ys[j + 1], f.Z(xs[i], ys[j + 1])) }, f.Group));
                    var edges = new Dictionary<(int, int), int>();
                    int Edge(int a, int b) { var key = (Math.Min(a, b), Math.Max(a, b)); if (!edges.TryGetValue(key, out int i)) edges[key] = i = edges.Count; return i; }
                    foreach (var f in faces) for (int q = 0; q < 4; q++) Edge(f.c[q], f.c[(q + 1) % 4]);
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "navmesh.bin"))))
                    {
                        w.Write("RNM1".ToCharArray()); w.Write(0);
                        w.Write(Block(b =>
                        {
                            b.Write("NMG9".ToCharArray());
                            b.Write(corners.Count); foreach (double[] c in corners) foreach (double v in c) b.Write((float)v);
                            b.Write(edges.Count); foreach (var e in edges.OrderBy(e => e.Value)) { b.Write(e.Key.Item1); b.Write(e.Key.Item2); b.Write(new byte[16]); }
                            b.Write(faces.Count);
                            foreach (var f in faces)
                            {
                                b.Write(4); foreach (int c in f.c) b.Write(c);
                                for (int q = 0; q < 4; q++) b.Write(Edge(f.c[q], f.c[(q + 1) % 4]));
                                b.Write(0); b.Write(0); b.Write(f.g); b.Write(0); b.Write(0xFFFFFFFFu); b.Write((byte)0);
                            }
                        }));
                    }
                    File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<?xml version=\"1.0\"?>\n<scene name=\"keep\"><levels>" + string.Concat(new[] { "base", "level_1", "level_2", "level_3", "civilian", "siege" }.Select((n, i) => "<level name=\"" + n + "\" mask=\"" + (1 << i) + "\"/>"))
                        + "</levels><entities/><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"600\" min_height=\"0\" max_height=\"10\"><layers/></terrain></scene>");
                    // level ground of 600 by 600 m: its heights are a grey picture that is black all over
                    var png = new MemoryStream();
                    void Big(uint v) { for (int q = 24; q >= 0; q -= 8) png.WriteByte((byte)(v >> q)); }
                    void Chunk(string mark, byte[] d) { Big((uint)d.Length); png.Write(Encoding.ASCII.GetBytes(mark), 0, 4); png.Write(d, 0, d.Length); Big(0); }
                    var rows = new MemoryStream();
                    using (var z = new System.IO.Compression.DeflateStream(rows, System.IO.Compression.CompressionLevel.Fastest, true)) z.Write(new byte[61 * 123], 0, 61 * 123);
                    Big(0x89504E47); Big(0x0D0A1A0A);
                    Chunk("IHDR", new byte[] { 0, 0, 0, 61, 0, 0, 0, 61, 16, 0, 0, 0, 0 }); Chunk("IDAT", new byte[] { 0x78, 1 }.Concat(rows.ToArray()).Concat(new byte[4]).ToArray()); Chunk("IEND", new byte[0]);
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "terrain.bin"))))
                    {
                        w.Write("ZGR6".ToCharArray()); w.Write(new byte[8]);
                        foreach (string part in new[] { "HGHT", "PRT2", "PRT3", "PRT4", "PRT5" }) { w.Write(part.ToCharArray()); w.Write(0); w.Write(112u); w.Write(0L); }
                        w.Write(0u); w.Write(Block(b => { b.Write((uint)png.Length); b.Write(png.ToArray()); }));
                    }
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "flora.bin")))) { w.Write("FLR2".ToCharArray()); w.Write(0); w.Write(0); }
                }

                private static byte[] Block(Action<BinaryWriter> fill)
                {
                    var d = new MemoryStream(); using (var w = new BinaryWriter(d, Encoding.ASCII, true)) fill(w);
                    var m = new MemoryStream(); using (var w = new BinaryWriter(m, Encoding.ASCII, true)) { w.Write(0L); w.Write(d.Length); w.Write(d.Length + 40); w.Write(new byte[16]); w.Write(d.ToArray()); }
                    return m.ToArray();
                }
            }

            // ---------------------------------------------------------------- the game's own castles

            /// <summary>
            /// A castle map of the game: its walking ground from navmesh.bin, its heights from the module's own reader. What stands on it isn't in these files, so the stones are mine: every wall
            /// is solid down to the ground, and wherever a walk or floor ends towards the field stands a parapet with teeth like Dale's. Towards the yard it is open.
            /// </summary>
            private sealed class Real : IShapedGround
            {
                private const double Cell = 0.5;
                public readonly string Name; public string Fault, Why; public ShapedCastle Castle;
                private readonly FieldMap _map;
                private readonly List<double[]> _corners = new List<double[]>();
                private readonly List<(int[] c, int group)> _faces = new List<(int[], int)>();
                private readonly Dictionary<(int, int), List<int>> _at = new Dictionary<(int, int), List<int>>();
                private readonly Dictionary<(int, int), List<double[]>> _solid = new Dictionary<(int, int), List<double[]>>();
                public bool[] Inside, Field, High;
                public Func<double, double, double, bool> Enemy = (x, y, z) => false;
                /// <summary>The edges at which a high floor ends: from, to, its height, the way out, and whether the field lies there.</summary>
                public readonly List<(double[] a, double[] b, double ox, double oy, bool field, int face)> Ends = new List<(double[], double[], double, double, bool, int)>();

                public Real(string folder, int level, ICollection<int> closed)
                {
                    Name = Path.GetFileName(folder) + ", level " + level;
                    Load(Path.Combine(folder, "navmesh.bin"), level);
                    double x0 = _corners.Min(c => c[0]), x1 = _corners.Max(c => c[0]), y0 = _corners.Min(c => c[1]), y1 = _corners.Max(c => c[1]);
                    _map = MapFiles.Read(folder, x0, y0, x1, y1, 8, true, "level_" + level + " siege", closed);
                    for (int f = 0; f < _faces.Count; f++)
                    {
                        double[][] c = _faces[f].c.Select(i => _corners[i]).ToArray();
                        for (int i = (int)Math.Floor(c.Min(v => v[0]) / Cell); i <= (int)Math.Floor(c.Max(v => v[0]) / Cell); i++) for (int j = (int)Math.Floor(c.Min(v => v[1]) / Cell); j <= (int)Math.Floor(c.Max(v => v[1]) / Cell); j++)
                                (_at.TryGetValue((i, j), out List<int> l) ? l : _at[(i, j)] = new List<int>()).Add(f);
                    }
                    // for my own look at what is yard and what is field every piece with a number of its own is shut: gates, rubble, ladders, drawbridges
                    var shut = new HashSet<int>(_faces.Select(f => f.group).Where(g => g > 2));
                    Parts(shut);
                    Stones();
                    Castle = ShapedCastle.Read(folder, "level_" + level + " siege", closed, out Fault);
                }

                private void Load(string path, int level)
                {
                    byte[] b = File.ReadAllBytes(path); int n = (int)BitConverter.ToInt64(b, 16);
                    byte[] d = BitConverter.ToInt32(b, 8) == 0 ? b.Skip(48).ToArray() : Unpack(b, 48, n);
                    int o = 4, nc = BitConverter.ToInt32(d, o); o += 4;
                    for (int i = 0; i < nc; i++, o += 12) _corners.Add(new double[] { BitConverter.ToSingle(d, o), BitConverter.ToSingle(d, o + 4), BitConverter.ToSingle(d, o + 8) });
                    o += 4 + 24 * BitConverter.ToInt32(d, o);
                    int nf = BitConverter.ToInt32(d, o); o += 4;
                    for (int i = 0; i < nf; i++)
                    {
                        int k = BitConverter.ToInt32(d, o); o += 4;
                        int[] c = Enumerable.Range(0, k).Select(q => BitConverter.ToInt32(d, o + 4 * q)).ToArray(); o += 8 * k;
                        int group = BitConverter.ToInt32(d, o + 8); uint levels = BitConverter.ToUInt32(d, o + 16); o += 21;
                        if ((levels & (1u << level)) != 0 && (levels & 32) != 0) _faces.Add((c, group));
                    }
                }

                /// <summary>The game's packed blocks (LZ4).</summary>
                private static byte[] Unpack(byte[] s, int i, int n)
                {
                    var o = new byte[n]; int at = 0;
                    while (i < s.Length)
                    {
                        int t = s[i++], l = t >> 4; if (l == 15) { int x; do { x = s[i++]; l += x; } while (x == 255); }
                        Buffer.BlockCopy(s, i, o, at, l); i += l; at += l;
                        if (i >= s.Length || at >= n) break;
                        int back = s[i] | s[i + 1] << 8; i += 2; int m = t & 15; if (m == 15) { int x; do { x = s[i++]; m += x; } while (x == 255); }
                        for (m += 4; m > 0; m--, at++) o[at] = o[at - back];
                    }
                    return o;
                }

                private double? Z(int f, double x, double y, double room = 1e-4)
                {
                    int[] c = _faces[f].c;
                    for (int k = 0; k < c.Length; k++) { double[] a = _corners[c[k]], b = _corners[c[(k + 1) % c.Length]]; if ((b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (x - a[0]) < -room) return null; }
                    // the plane through three corners, for a piece of four the nearer half
                    double[] p = _corners[c[0]], q = _corners[c[1]], r = _corners[c[2]];
                    if (c.Length == 4 && (r[0] - p[0]) * (y - p[1]) - (r[1] - p[1]) * (x - p[0]) > 0) { q = r; r = _corners[c[3]]; }
                    double det = (q[0] - p[0]) * (r[1] - p[1]) - (r[0] - p[0]) * (q[1] - p[1]); if (Math.Abs(det) < 1e-9) return p[2];
                    double u = ((x - p[0]) * (r[1] - p[1]) - (r[0] - p[0]) * (y - p[1])) / det, v = ((q[0] - p[0]) * (y - p[1]) - (x - p[0]) * (q[1] - p[1])) / det;
                    return p[2] + u * (q[2] - p[2]) + v * (r[2] - p[2]);
                }
                private IEnumerable<int> Here(double x, double y) => _at.TryGetValue(((int)Math.Floor(x / Cell), (int)Math.Floor(y / Cell)), out List<int> l) ? l : (IEnumerable<int>)new int[0];
                public int Face(double x, double y, double near, out double z)
                {
                    int best = -1; z = 0; double off = 1.2;
                    foreach (int f in Here(x, y)) { double? h = Z(f, x, y); if (h != null && Math.Abs(h.Value - near) <= off) { best = f; z = h.Value; off = Math.Abs(z - near); } }
                    return best;
                }
                public bool Stand(double x, double y, double near, out double z) => Face(x, y, near, out z) >= 0;
                public bool Held(double x, double y, double z) => Enemy(x, y, z);
                public double Slope(int f) { int[] c = _faces[f].c; double[] a = _corners[c[0]], b = _corners[c[1]], d = _corners[c[2]]; double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2], vx = d[0] - a[0], vy = d[1] - a[1], vz = d[2] - a[2], nz = ux * vy - uy * vx; return nz < 1e-9 ? 0 : Math.Sqrt(Math.Pow(uy * vz - uz * vy, 2) + Math.Pow(uz * vx - ux * vz, 2)) / nz; }
                private double[] Middle(int f) => Enumerable.Range(0, 3).Select(i => _faces[f].c.Average(c => _corners[c][i])).ToArray();

                /// <summary>Which ground hangs together with the gates shut: the largest piece is the field, whatever else is large and low is the yard. High: more than 2.5 m above the bare ground.</summary>
                private void Parts(ICollection<int> closed)
                {
                    int n = _faces.Count; var part = Enumerable.Repeat(-1, n).ToArray(); var by = new Dictionary<(int, int), List<int>>();
                    for (int f = 0; f < n; f++) for (int k = 0; k < _faces[f].c.Length; k++) { int a = _faces[f].c[k], b = _faces[f].c[(k + 1) % _faces[f].c.Length]; var e = (Math.Min(a, b), Math.Max(a, b)); (by.TryGetValue(e, out List<int> l) ? l : by[e] = new List<int>()).Add(f); }
                    int parts = 0; var size = new List<int>();
                    for (int s = 0; s < n; s++)
                    {
                        if (part[s] >= 0 || closed != null && closed.Contains(_faces[s].group)) continue;
                        var open = new Stack<int>(); open.Push(s); part[s] = parts; int count = 0;
                        while (open.Count > 0)
                        {
                            int f = open.Pop(); count++;
                            for (int k = 0; k < _faces[f].c.Length; k++) { int a = _faces[f].c[k], b = _faces[f].c[(k + 1) % _faces[f].c.Length]; foreach (int g in by[(Math.Min(a, b), Math.Max(a, b))]) if (part[g] < 0 && (closed == null || !closed.Contains(_faces[g].group))) { part[g] = parts; open.Push(g); } }
                        }
                        parts++; size.Add(count);
                    }
                    High = Enumerable.Range(0, n).Select(f => { double[] m = Middle(f); double? h = _map.HeightAt(m[0], m[1]); return h != null && m[2] - h > 2.5; }).ToArray();
                    int walls = Enumerable.Range(0, parts).OrderByDescending(p => Enumerable.Range(0, n).Count(f => part[f] == p && High[f])).First();
                    int most = Enumerable.Range(0, parts).Where(p => p != walls).OrderByDescending(p => size[p]).FirstOrDefault();
                    Inside = part.Select(p => p == walls).ToArray(); Field = part.Select(p => p == most && parts > 1).ToArray();
                    Why = parts + " pieces (" + string.Join(" ", size.OrderByDescending(v => v).Take(6)) + "); inside " + size[walls] + ", field " + (parts > 1 ? size[most] : 0) + ", high " + High.Count(h => h) + " of " + n;
                    _by = by;
                }
                private Dictionary<(int, int), List<int>> _by;

                private void Solid(double x, double y, double from, double to) { var key = ((int)Math.Floor(x / Cell), (int)Math.Floor(y / Cell)); (_solid.TryGetValue(key, out List<double[]> l) ? l : _solid[key] = new List<double[]>()).Add(new[] { from, to }); }

                private void Stones()
                {
                    // below a high floor all is stone, down to the next floor below it or to the ground; between two floors a slab
                    foreach (var cell in _at.ToList())
                    {
                        double x = (cell.Key.Item1 + 0.5) * Cell, y = (cell.Key.Item2 + 0.5) * Cell;
                        List<(double z, int f)> l = cell.Value.Select(f => (z: Z(f, x, y, 0.05), f)).Where(p => p.z != null).Select(p => (p.z.Value, p.f)).OrderBy(p => p.Item1).ToList();
                        for (int i = 0; i < l.Count; i++) if (High[l[i].f]) Solid(x, y, i == 0 ? -1e9 : l[i].z - 0.35, l[i].z - 0.1);
                    }
                    double along = 0;
                    foreach (var e in _by.Where(e => e.Value.Count == 1 && High[e.Value[0]] && Inside[e.Value[0]]))
                    {
                        int f = e.Value[0]; int[] c = _faces[f].c; int k = Enumerable.Range(0, c.Length).First(q => Math.Min(c[q], c[(q + 1) % c.Length]) == e.Key.Item1 && Math.Max(c[q], c[(q + 1) % c.Length]) == e.Key.Item2);
                        double[] a = _corners[c[k]], b = _corners[c[(k + 1) % c.Length]]; double dx = b[0] - a[0], dy = b[1] - a[1], l = Math.Sqrt(dx * dx + dy * dy); if (l < 1e-3) continue;
                        double ox = dy / l, oy = -dx / l, mx = (a[0] + b[0]) / 2, my = (a[1] + b[1]) / 2, mz = (a[2] + b[2]) / 2;
                        // what lies beyond it: the first ground at least 2.5 m lower, up to 12 m out; a floor on its own height first means that it doesn't end here
                        bool ends = false, field = false;
                        for (double d = 0.3; d <= 12; d += 0.4)
                        {
                            double x = mx + ox * d, y = my + oy * d;
                            if (d < 3 && Here(x, y).Any(g => Inside[g] && Z(g, x, y) is double h && Math.Abs(h - mz) < 1.5)) break;
                            int low = Here(x, y).Where(g => Z(g, x, y) is double h && h < mz - 2.5).DefaultIfEmpty(-1).First();
                            if (low < 0) continue;
                            ends = true; field = Field[low]; break;
                        }
                        if (!ends) continue;
                        Ends.Add((a, b, ox, oy, field, f));
                        if (field) for (double t = 0; t <= l; t += 0.2) { bool tooth = (along + t) % 3.1 < 1.8; double x = a[0] + dx / l * t + ox * 0.45, y = a[1] + dy / l * t + oy * 0.45, z = a[2] + (b[2] - a[2]) * t / l; Solid(x, y, -1e9, z + (tooth ? 1.9 : 0.6)); }
                        along += l;
                    }
                }

                public bool Free(double ax, double ay, double az, double bx, double by, double bz)
                {
                    double l = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)); int n = Math.Max(1, (int)Math.Ceiling(l / 0.25));
                    for (int i = 1; i < n; i++)
                    {
                        double t = (double)i / n, x = ax + (bx - ax) * t, y = ay + (by - ay) * t, z = az + (bz - az) * t;
                        if (_solid.TryGetValue(((int)Math.Floor(x / Cell), (int)Math.Floor(y / Cell)), out List<double[]> s)) foreach (double[] v in s) if (z > v[0] && z < v[1]) return false;
                        if (i % 8 == 0 && _map.HeightAt(x, y) is double h && z < h - 0.3) return false;
                    }
                    return true;
                }
            }
        }
    }
}
