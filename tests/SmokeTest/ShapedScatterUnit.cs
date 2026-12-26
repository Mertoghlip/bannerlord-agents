using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static void ShapedScatterUnitTests(string root) => new ScatterBench(Path.Combine(root, "scatter")).Run();

        private sealed class ScatterBench
        {
            private readonly string _dir;
            public ScatterBench(string dir) { _dir = dir; }

            private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

            public void Run()
            {
                var k = new Keep();
                string folder = Path.Combine(_dir, "keep");
                k.Write(folder);
                FieldMap map = MapFiles.Read(folder, 0, 0, 320, 320, 1, true, "level_1 siege", null);
                Console.WriteLine("map fault " + map.Fault + " walk " + (map.Walk == null ? "null" : string.Join(" ", map.Walk.GroupBy(b => b).OrderBy(g => g.Key).Select(g => g.Key + ":" + g.Count()))) + " at wall " + string.Join(",", map.StandAt(218, 190)) + " tower " + string.Join(",", map.StandAt(213, 105)));
                Console.WriteLine("heights " + map.HeightAt(218, 190) + " " + map.HeightAt(160, 160) + " " + map.HeightAt(300, 160));
                bool West(double a, double b, double z) => z < 7.9 || a < 106;
                foreach (var (what, run, only, fine) in new (string, double, Func<double, double, double, bool>, double)[]
                {
                    ("run 4", 4, null, 1000), ("run 6", 6, null, 1000), ("run 8", 8, null, 1000), ("run 12", 12, null, 1000), ("run 16", 16, null, 1000), ("run 8, west wall only", 8, West, 1000), ("run 16, west wall only", 16, West, 1000), ("run 8, west wall only, field gone", 8, (a, b, z) => West(a, b, z) && a > 99 && a < 221 && b > 99 && b < 221, 1000),
                    ("run 8, west wall only, half the yard and no field", 8, (a, b, z) => West(a, b, z) && a > 99 && a < 180 && b > 99 && b < 180, 5), ("run 8, west wall only, small yard and no field", 8, (a, b, z) => West(a, b, z) && a > 99 && a < 121 && b > 120 && b < 180, 5)
                })
                {
                    var tk = new Keep(8, run) { Only = only, Fine = fine };
                    string tf = Path.Combine(_dir, "try " + what);
                    tk.Write(tf);
                    ShapedCastle tc = ShapedCastle.Read(tf, "level_1 siege", null, out string tw);
                    FieldMap tm = MapFiles.Read(tf, 0, 0, 320, 320, 1, true, "level_1 siege", null);
                    Console.WriteLine("try " + what + ": " + (tc == null ? "null" : "castle") + ", " + tw + "; map " + tm.Fault + " " + string.Join(" ", tm.Walk.GroupBy(q => q).OrderBy(g => g.Key).Select(g => g.Key + ":" + g.Count())));
                }
                k = new Keep(8, 4); folder = Path.Combine(_dir, "keep 4"); k.Write(folder);
                foreach (var closed in new ICollection<int>[] { null, new[] { 502 } })
                {
                    ShapedCastle c = ShapedCastle.Read(folder, "level_1 siege", closed, out string fault);
                    Console.WriteLine("read: " + (c == null ? "null" : "castle") + ", fault " + fault);
                    if (c == null) continue;
                    var t = Stopwatch.StartNew();
                    int calls = 0; k.Lines = 0; k.Asked = 0;
                    while (!c.Work(k, () => true) && calls < 100000) calls++;
                    Console.WriteLine("worked: " + calls + " calls, ready " + c.Ready + ", " + k.Lines + " lines, " + k.Asked + " looks, " + t.ElapsedMilliseconds + " ms");
                    foreach (var (x, y, z, men, reach) in new[] { (218.0, 190.0, 8.0, 60, 80.0), (218, 160, 8, 20, 80), (214, 106, 8, 40, 20), (160, 160, 0, 40, 80), (190, 218, 8, 500, 80), (218, 190, 8, 3000, 200) })
                    {
                        t.Restart();
                        ShapedResult r = ShapedScatter.Plan(x, y, z, men, men, reach, k, c);
                        Console.WriteLine("-- at " + x + " " + y + " " + z + ", " + men + " men, reach " + reach + ": why " + r.Why + ", places " + (r.Places?.Count.ToString() ?? "null") + ", can shoot " + r.CanShoot + ", waiting " + r.Waiting + ", other floors " + r.OtherFloors + ", length " + N(r.Length) + ", " + t.ElapsedMilliseconds + " ms");
                        if (r.Places == null) continue;
                        Console.WriteLine("   rows " + string.Join(" ", r.Places.GroupBy(p => p.Row + (p.Waits ? "w" : "") + (p.Station < 0 ? "n" : "")).Select(g => g.Key + ":" + g.Count())));
                        foreach (ShapedPlace p in r.Places.Take(men < 100 ? 70 : 25)) Console.WriteLine("   " + N(p.X) + " " + N(p.Y) + " " + N(p.Z) + "  f " + N(p.Fx) + " " + N(p.Fy) + "  view " + p.View.ToString("0.000", CultureInfo.InvariantCulture) + " row " + p.Row + " along " + N(p.Along) + " floor " + p.Floor + " st " + p.Station + (p.Waits ? " waits" : ""));
                    }
                }
            }

            // ---------------------------------------------------------------- my own castle

            /// <summary>
            /// A castle of my own on level ground: a square wall of 120 m, 8 m high, with a walk behind teeth; a gate with its gateway in the east wall; a tower at its south-east corner with a closed floor
            /// at the walk's height (four slits) and an open top 6 m above it; one stair to the walk in the west; the walk of the north wall is cut through at one place. It stands as a map's files for the
            /// castle to be read from, and answers as the ground.
            /// </summary>
            private sealed class Keep : IShapedGround
            {
                public const double Side = 320, Out0 = 100, Out1 = 220, Thick = 3.7, Rail = 0.7;
                public readonly double High;
                public int Lines, Asked;
                public int Kind; public bool FineAll; public double Lift; public int Group0; public double Fine = 1000; public string Extra = ""; public Func<double, double, double, bool> Only;
                public Func<double, double, double, bool> Enemy = (x, y, z) => false;

                private struct Face { public double X0, Y0, X1, Y1, Z00, Z10, Z11, Z01; public int Group; }
                private readonly List<Face> _faces = new List<Face>();
                private readonly List<int>[] _near = new List<int>[33 * 33];
                private readonly List<double[]> _boxes = new List<double[]>();

                public readonly double Run;
                public Keep(double high = 8, double run = 16)
                {
                    High = high; Run = run;
                    Ground();
                    Walks();
                    Walls();
                    Tower();
                    for (int i = 0; i < _faces.Count; i++)
                        for (int gy = (int)(_faces[i].Y0 / 10); gy <= (int)(_faces[i].Y1 / 10); gy++) for (int gx = (int)(_faces[i].X0 / 10); gx <= (int)(_faces[i].X1 / 10); gx++) (_near[gy * 33 + gx] ?? (_near[gy * 33 + gx] = new List<int>())).Add(i);
                }

                // ---- what can be walked on

                private void Quad(double x0, double y0, double x1, double y1, double z00, double z10, double z11, double z01, int group = 0) => _faces.Add(new Face { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Z00 = z00, Z10 = z10, Z11 = z11, Z01 = z01, Group = group });

                private void Layer(IEnumerable<double> xs, IEnumerable<double> ys, double z, Func<double, double, bool> here)
                {
                    double[] x = xs.Distinct().OrderBy(v => v).ToArray(), y = ys.Distinct().OrderBy(v => v).ToArray();
                    for (int j = 0; j + 1 < y.Length; j++) for (int i = 0; i + 1 < x.Length; i++) if (here((x[i] + x[i + 1]) / 2, (y[j] + y[j + 1]) / 2)) Quad(x[i], y[j], x[i + 1], y[j + 1], z, z, z, z);
                }

                private static bool In(double x, double y, double x0, double y0, double x1, double y1) => x > x0 && x < x1 && y > y0 && y < y1;

                private const double I0 = Out0 + Rail, I1 = Out0 + Thick, I2 = Out1 - Thick, I3 = Out1 - Rail;                     // the walk lies between I0 and I1, and between I2 and I3
                private const double T0 = 206, T1 = 222, T2 = 98, T3 = 114;                                                        // the tower's outer faces: x from T0 to T1, y from T2 to T3
                public const double Cut0 = 180, Cut1 = 184, Gate0 = 157.5, Gate1 = 162.5;

                private void Ground()
                {
                    double[] far = { 5, 20, 40, 60, 80, 120, 180, 200, 240, 260, 280, 300, 315 };
                    Layer(far.Concat(new[] { 99, I1, 106, 140, 160, 205, I2, 221, 223 }), far.Concat(new[] { 97, 99, I1, 115, 156 - Run, 158, Gate0, Gate1, 205, I2, 221 }), 0, (x, y) =>
                    {
                        bool tower = In(x, y, 205, 97, 223, 115);
                        if (!In(x, y, 99, 99, 221, 221)) return !tower;
                        return In(x, y, I1, I1, I2, I2) && !tower && !In(x, y, I1, 156 - Run, 106, 158);
                    });
                    Quad(I2, Gate0, 218, Gate1, 0, 0, 0, 0);
                    Quad(218, Gate0, 221, Gate1, 0, 0, 0, 0, 502);
                    for (int k = 0; k < 8; k++) Quad(I1, 156 - Run + Run / 8 * k, 106, 156 - Run + Run / 8 * (k + 1), High * k / 8, High * k / 8, High * (k + 1) / 8, High * (k + 1) / 8);
                }

                private void Walks()
                {
                    double[] by = { 120, 130, 140, 150, 160, 170, 190, 200 };
                    double[] xs = by.Concat(new[] { I0, I1, 106, Cut0, Cut1, T0, 206.7, 209, 217, I2, I3, 221.3 }).ToArray(), ys = by.Concat(new[] { I0, I1, 98.7, 109, 111, 113.3, T3, 156, 158, 180, I2, I3 }).ToArray();
                    bool Hole(double x, double y) => In(x, y, 209, 109, 217, 111);
                    bool Room(double x, double y) => In(x, y, 206.7, 98.7, 221.3, 113.3);
                    Layer(xs, ys, High, (x, y) => Room(x, y) ? !Hole(x, y) : In(x, y, I0, I0, I3, I3) && !In(x, y, I1, I1, I2, I2) && !(y > I2 && x > Cut0 && x < Cut1) || In(x, y, I1, 156, 106, 158));
                    Layer(xs, ys, High + 6, (x, y) => Room(x, y) && !Hole(x, y));
                    for (int k = 0; k < 4; k++) Quad(209 + 2 * k, 109, 211 + 2 * k, 111, High + 6 - 1.5 * k, High + 4.5 - 1.5 * k, High + 4.5 - 1.5 * k, High + 6 - 1.5 * k);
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

                public const double Tooth = 1.9, Gap = 1.4;
                /// <summary>The middles of all gaps between the teeth: x, y, the floor's height, and which way is out.</summary>
                public readonly List<double[]> Gaps = new List<double[]>();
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
                    Box(Out0, Out0, 0, Out1, I1, top); Box(Out0, I2, 0, Out1, Out1, top); Box(Out0, Out0, 0, I1, Out1, top);
                    Wall(false, I2, Out1, Out0, Out1, 0, top, new[] { Gate0, Gate1, 0, 4.5 });
                    Box(219.3, Gate0, 0, 219.7, Gate1, 4.5);
                    Teeth(true, Out0, I0, Out0, T0, High, 0, -1); Teeth(true, I3, Out1, Out0, Out1, High, 0, 1); Teeth(false, Out0, I0, Out0, Out1, High, -1, 0); Teeth(false, I3, Out1, T3, Out1, High, 1, 0);
                    Box(Cut0, I2, High, Cut1, Out1, High + 4);
                    for (int k = 0; k < 16; k++) Box(I1, 156 - Run + Run / 16 * k, 0, 106, 156 - Run + Run / 16 * (k + 1), Math.Max(0.001, High * k / 16 - 0.05));
                    Box(I1, 156, 0, 106, 158, top);
                }

                private void Tower()
                {
                    double f = High, up = High + 6;
                    Box(T0, T2, 0, T1, T3, f - 0.001);
                    double[] Slit(double at) => new[] { at - 0.15, at + 0.15, f + 0.9, f + 2.6 };
                    Wall(false, 221.3, T1, T2, T3, f, up, Slit(103), Slit(108)); Wall(true, T2, 98.7, T0, T1, f, up, Slit(211), Slit(217));
                    Wall(true, 113.3, T3, T0, T1, f, up, new[] { I2, I3, f, f + 2.5 }); Wall(false, T0, 206.7, T2, T3, f, up, new[] { I0, I1, f, f + 2.5 });
                    Box(T0, T2, up - 0.3, T1, 109, up - 0.001); Box(T0, 111, up - 0.3, T1, T3, up - 0.001); Box(T0, 109, up - 0.3, 209, 111, up - 0.001); Box(217, 109, up - 0.3, T1, 111, up - 0.001);
                    for (int k = 0; k < 8; k++) Box(209 + k, 109, up - 0.75 * (k + 1) - 0.4, 210 + k, 111, up - 0.75 * (k + 1) - 0.05);
                    Teeth(true, T2, 98.7, T0, T1, up, 0, -1); Teeth(true, 113.3, T3, T0, T1, up, 0, 1); Teeth(false, T0, 206.7, T2, T3, up, -1, 0); Teeth(false, 221.3, T1, T2, T3, up, 1, 0);
                }

                // ---- the answers

                public IEnumerable<double> Floors(double x, double y)
                {
                    int gx = (int)(x / 10), gy = (int)(y / 10);
                    if (x < 0 || y < 0 || gx > 32 || gy > 32 || _near[gy * 33 + gx] == null) yield break;
                    foreach (int i in _near[gy * 33 + gx])
                    {
                        Face f = _faces[i];
                        if (x < f.X0 || x > f.X1 || y < f.Y0 || y > f.Y1) continue;
                        double u = (x - f.X0) / (f.X1 - f.X0), v = (y - f.Y0) / (f.Y1 - f.Y0);
                        yield return (f.Z00 * (1 - u) + f.Z10 * u) * (1 - v) + (f.Z01 * (1 - u) + f.Z11 * u) * v;
                    }
                }

                public bool Stand(double x, double y, double near, out double z)
                {
                    Asked++;
                    z = 0; bool any = false;
                    foreach (double h in Floors(x, y)) if (Math.Abs(h - near) <= 1.2 && (!any || Math.Abs(h - near) < Math.Abs(z - near))) { z = h; any = true; }
                    return any;
                }

                public bool Free(double ax, double ay, double az, double bx, double by, double bz)
                {
                    Lines++;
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

                public bool Held(double x, double y, double z) => Enemy(x, y, z);

                // ---- as a map's files

                public void Write(string folder)
                {
                    Directory.CreateDirectory(folder);
                    var corners = new List<double[]>(); var number = new Dictionary<string, int>();
                    int Corner(double x, double y, double z)
                    {
                        string k = Math.Round(x * 1000) + " " + Math.Round(y * 1000) + " " + Math.Round(z * 1000);
                        if (!number.TryGetValue(k, out int i)) { number[k] = i = corners.Count; corners.Add(new[] { x, y, z }); }
                        return i;
                    }
                    var all = new List<Face>();
                    foreach (Face f in _faces)
                    {
                        if (Only != null && !Only((f.X0 + f.X1) / 2, (f.Y0 + f.Y1) / 2, (f.Z00 + f.Z11) / 2)) continue;
                        int nx = (int)Math.Ceiling((f.X1 - f.X0) / Fine - 1e-9), ny = (int)Math.Ceiling((f.Y1 - f.Y0) / Fine - 1e-9);
                        double At(double u, double v) => (f.Z00 * (1 - u) + f.Z10 * u) * (1 - v) + (f.Z01 * (1 - u) + f.Z11 * u) * v + Lift;
                        for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) all.Add(new Face { X0 = f.X0 + (f.X1 - f.X0) * i / nx, X1 = f.X0 + (f.X1 - f.X0) * (i + 1) / nx, Y0 = f.Y0 + (f.Y1 - f.Y0) * j / ny, Y1 = f.Y0 + (f.Y1 - f.Y0) * (j + 1) / ny, Z00 = At(1.0 * i / nx, 1.0 * j / ny), Z10 = At((i + 1.0) / nx, 1.0 * j / ny), Z11 = At((i + 1.0) / nx, (j + 1.0) / ny), Z01 = At(1.0 * i / nx, (j + 1.0) / ny), Group = f.Group == 0 ? Group0 : f.Group });
                    }
                    List<Face> _faces2 = all;
                    int[][] faces = all.Select(f => new[] { Corner(f.X0, f.Y0, f.Z00), Corner(f.X1, f.Y0, f.Z10), Corner(f.X1, f.Y1, f.Z11), Corner(f.X0, f.Y1, f.Z01) }).ToArray();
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
                            w.Write(Kind); w.Write(0); w.Write(_faces2[i].Group); w.Write(0); w.Write(0xFFFFFFFFu); w.Write((byte)0);
                        }
                    });
                    File.WriteAllBytes(Path.Combine(folder, "navmesh.bin"), Bytes(w => { w.Write("RNM1".ToCharArray()); w.Write(0); w.Write(Block(mesh)); }));
                    File.WriteAllBytes(Path.Combine(folder, "flora.bin"), Bytes(w => { w.Write("FLR2".ToCharArray()); w.Write(0); w.Write(0); }));
                    Level(Path.Combine(folder, "terrain.bin"));
                    string Entity(string prefab, string tag, double x, double y, double z, string scripts = "") => "<game_entity prefab=\"" + prefab + "\"><tags><tag name=\"" + tag + "\"/></tags><transform position=\"" + string.Join(", ", new[] { x, y, z }.Select(v => v.ToString("0.000", CultureInfo.InvariantCulture))) + "\" rotation_euler=\"0.000, 0.000, -1.571\"/>" + scripts
                        + "<levels><level name=\"level_1\"/><level name=\"level_2\"/><level name=\"level_3\"/><level name=\"siege\"/></levels></game_entity>";
                    File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<?xml version=\"1.0\"?>\n<scene name=\"my_keep\" version=\"2\"><flora_bounding_rect min=\"5.000, 5.000\" max=\"315.000, 315.000\"/><levels><level name=\"base\" mask=\"1\"/><level name=\"level_1\" mask=\"2\"/><level name=\"level_2\" mask=\"4\"/><level name=\"level_3\" mask=\"8\"/><level name=\"civilian\" mask=\"16\"/><level name=\"siege\" mask=\"32\"/></levels><entities>"
                        + Entity("my_gate", "outer_gate", 219.5, 160, 0, "<scripts><script name=\"CastleGate\"><variables><variable name=\"NavigationMeshId\" value=\"502\"/><variable name=\"NavigationMeshIdToDisableOnOpen\" value=\"512\"/><variable name=\"SideTag\" value=\"middle\"/></variables></script></scripts>")
                        + Entity("empty_entity", "middle_defender_origin", 160, 160, 0) + Entity("empty_entity", "middle_attacker_origin", 300, 160, 0)
                        + Extra + "</entities><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"320\" min_height=\"" + N(Lift) + "\" max_height=\"" + N(Lift + 65.535) + "\"><layers/></terrain></scene>");
                }

                private static byte[] Bytes(Action<BinaryWriter> fill)
                {
                    var m = new MemoryStream();
                    using (var w = new BinaryWriter(m, Encoding.ASCII, true)) fill(w);
                    return m.ToArray();
                }

                /// <summary>A block with its head of 40 bytes, not packed.</summary>
                private static byte[] Block(byte[] data) => Bytes(w => { w.Write(0); w.Write(0); w.Write((long)data.Length); w.Write((long)data.Length + 40); w.Write(new byte[16]); w.Write(data); });

                /// <summary>Level ground as the heights' file: a grey picture, black all over.</summary>
                private static void Level(string path)
                {
                    const int n = (int)Side + 1;
                    var rows = new MemoryStream();
                    using (var z = new DeflateStream(rows, CompressionLevel.Fastest, true)) z.Write(new byte[n * (1 + 2 * n)], 0, n * (1 + 2 * n));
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
        }
    }
}
