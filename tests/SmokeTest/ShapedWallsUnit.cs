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
        private static void ShapedWallsUnitTests(string root) => new ShapedWallsBench(root).Run();

        private sealed class ShapedWallsBench
        {
            private readonly string _root;
            private int _folders;
            public ShapedWallsBench(string root) { _root = root; }

            public void Run()
            {
                foreach (Action part in new Action[] { Probe })
                {
                    try { part(); }
                    catch (Exception e) { Check(false, "contract: " + part.Method.Name + " ran to its end without an exception (" + e + ")"); }
                }
            }

            private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            private static string Say(ShapedPlace p) => "[" + N(p.X - Keep.OX) + " " + N(p.Y - Keep.OY) + " " + N(p.Z) + " looks " + N(p.Fx) + " " + N(p.Fy) + (p.Row > 0 ? " row " + p.Row : "") + (p.Waits ? " waits" : "") + " view " + N(p.View) + " along " + N(p.Along) + " floor " + p.Floor + "]";

            private void Probe()
            {
                var k = new Keep();
                ShapedCastle c = null;
                string game = @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
                foreach (string levels in new[] { "level_1 siege", "level_2 siege", "level_3 siege" }) foreach (int[] shut in new[] { new int[0], new[] { 342, 331, 341, 351, 242, 231, 241, 251 } })
                    {
                        ShapedCastle r = ShapedCastle.Read(Path.Combine(game, "Modules", "SandBoxCore", "SceneObj", "empire_castle_g"), levels, shut, out string f);
                        Console.WriteLine("  empire_castle_g " + levels + " shut " + shut.Length + ": " + (r == null ? "null" : "there, ready " + r.Ready) + ", fault " + f);
                    }
                foreach (string with in new[] { "", "rect", "rect gate walls origins points" })
                {
                    string folder = Path.Combine(_root, "walls" + _folders++);
                    k.Write(folder, with);
                    if (with == "") foreach (int[] shut in new[] { new int[0], new[] { 7 } })
                        {
                            FieldMap m = MapFiles.Read(folder, 60, 60, 280, 280, 1, true, "level_1 siege", shut);
                            Console.WriteLine("  shut " + shut.Length + ": map fault " + m.Fault + "; height " + m.HeightAt(150, 230) + "; walk " + m.Walk?.Count(v => v == 1) + " " + m.Walk?.Count(v => v == 2) + " " + m.Walk?.Count(v => v == 3) + "; stands yard " + string.Join(",", m.StandAt(150, 230)) + " walk " + string.Join(",", m.StandAt(150, 202)) + " stair " + string.Join(",", m.StandAt(126, 206)) + " field " + string.Join(",", m.StandAt(150, 150)));
                        }
                    c = ShapedCastle.Read(folder, "level_1 siege", new[] { 7 }, out string fault);
                    Console.WriteLine("  " + k.Told + ", " + with + ": castle " + (c == null ? "null" : "there") + ", fault " + fault);
                }
                if (c == null) return;
                bool done = c.Work(k, () => true);
                Console.WriteLine("  done " + done + " ready " + c.Ready + " free asked " + k.Asked);
                foreach (double y in new[] { 1.2, 2.8, 4.3 })
                {
                    ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = new List<double[]> { new[] { 38.0 + Keep.OX, y + Keep.OY, 8 }, new[] { 58.0 + Keep.OX, y + Keep.OY, 8 } }, Men = 40, Shooters = 40, Across = 0.76, Deep = 0.76, Look = new[] { 0.0, -1 } }, k, c);
                    Console.WriteLine("  y " + y + ": why " + r.Why + " length " + r.Length + " stands " + r.Stands + " leftout " + r.LeftOut + " held " + r.Held + " waiting " + r.Waiting + " other " + r.OtherFloors + " can " + r.CanShoot + " places " + r.Places?.Count);
                    foreach (ShapedPlace p in r.Places ?? new List<ShapedPlace>()) Console.WriteLine("    " + Say(p));
                }
            }

            // ---------------------------------------------------------------- a castle of my own

            private sealed class Floor { public string Name; public double X0, Y0, X1, Y1, Z0, Z1; public char Rises; public int Group; public double Z(double x, double y) => Rises == 'x' ? Z0 + (Z1 - Z0) * (x - X0) / (X1 - X0) : Rises == 'y' ? Z0 + (Z1 - Z0) * (y - Y0) / (Y1 - Y0) : Z0; }

            private sealed class Keep : IShapedGround
            {
                public readonly List<Floor> Floors = new List<Floor>();
                public readonly List<double[]> Stones = new List<double[]>();
                public Func<double, double, double, bool> Enemy = (x, y, z) => false;
                public int Asked;
                /// <summary>My castle's corner on the map: a map's file has no heights below 0.</summary>
                public const double OX = 100, OY = 200;
                public string Told;

                public void Lay(string name, double x0, double y0, double x1, double y1, double z, int group = 0) => Floors.Add(new Floor { Name = name, X0 = x0 + OX, Y0 = y0 + OY, X1 = x1 + OX, Y1 = y1 + OY, Z0 = z, Z1 = z, Group = group });
                public void Ramp(string name, double x0, double y0, double x1, double y1, double z0, double z1, char rises) => Floors.Add(new Floor { Name = name, X0 = x0 + OX, Y0 = y0 + OY, X1 = x1 + OX, Y1 = y1 + OY, Z0 = z0, Z1 = z1, Rises = rises });
                public void Stone(double x0, double y0, double z0, double x1, double y1, double z1) => Stones.Add(new[] { x0 + OX, y0 + OY, z0, x1 + OX, y1 + OY, z1 });

                public Keep()
                {
                    Lay("field", -60, -130, 200, -1.5, 0);
                    Lay("gateway", 120, -1.5, 126, 5.5, 0, 7);
                    Lay("yard", 0, 7.5, 140, 70, 0); Lay("yard", 0, 5.5, 20, 7.5, 0); Lay("yard", 34, 5.5, 140, 7.5, 0);
                    Stone(-60, 0, 0, 120, 5, 8); Stone(126, 0, 0, 200, 5, 8); Stone(120, 0, 5, 126, 5, 8); Stone(120, 1, 0, 126, 1.5, 5);
                    Stone(-1, 5, 0, 0, 71, 12); Stone(140, 5, 0, 141, 71, 12); Stone(0, 70, 0, 140, 71, 12);
                    Lay("walk", 0, 0.9, 140, 4.7, 8);
                    Teeth(0, 140, 0, 0.5, 8, true);
                    // the stair
                    Ramp("stair", 20, 5.5, 32, 7.5, 0, 8, 'x');
                    Lay("landing", 32, 4.7, 34, 7.5, 8);
                    for (int i = 0; i < 12; i++) Stone(20 + i, 5.5, 0, 21 + i, 7.5, i * 8 / 12.0 - 0.2);
                }

                /// <summary>A parapet with teeth: 1.8 m of tooth, 1.9 m high, then a gap of 1.3 m over a parapet of 0.6 m.</summary>
                public void Teeth(double a0, double a1, double b0, double b1, double z, bool alongX)
                {
                    void One(double from, double to, double high) { if (to - from < 0.01) return; if (alongX) Stone(from, b0, z, to, b1, z + high); else Stone(b0, from, z, b1, to, z + high); }
                    One(a0, a1, 0.6);
                    for (double a = a0; a < a1; a += 3.1) One(a, Math.Min(a1, a + 1.8), 1.9);
                }

                public bool Stand(double x, double y, double near, out double z)
                {
                    z = 0; bool found = false;
                    foreach (Floor f in Floors)
                    {
                        if (x < f.X0 - 1e-6 || x > f.X1 + 1e-6 || y < f.Y0 - 1e-6 || y > f.Y1 + 1e-6) continue;
                        double h = f.Z(x, y);
                        if (Math.Abs(h - near) > 1.2 || found && Math.Abs(h - near) >= Math.Abs(z - near)) continue;
                        z = h; found = true;
                    }
                    return found;
                }

                public bool Held(double x, double y, double z) => Enemy(x, y, z);

                public bool Free(double ax, double ay, double az, double bx, double by, double bz)
                {
                    Asked++;
                    double[] a = { ax, ay, az }, d = { bx - ax, by - ay, bz - az };
                    foreach (double[] s in Stones)
                    {
                        double from = 0, to = 1;
                        for (int i = 0; i < 3 && from < to; i++)
                        {
                            if (Math.Abs(d[i]) < 1e-12) { if (a[i] <= s[i] || a[i] >= s[i + 3]) from = 2; continue; }
                            double t0 = (s[i] - a[i]) / d[i], t1 = (s[i + 3] - a[i]) / d[i];
                            if (t0 > t1) { double t = t0; t0 = t1; t1 = t; }
                            from = Math.Max(from, t0); to = Math.Min(to, t1);
                        }
                        if (from < to - 1e-9) return false;
                    }
                    // the ground itself
                    return Math.Min(az, bz) >= -1e-6;
                }

                // ---------- its files

                /// <summary>Level ground of 600 by 600 m: its heights as a grey picture that is black all over.</summary>
                private static void Heights(string folder)
                {
                    var png = new MemoryStream();
                    void Big(uint v) { for (int q = 24; q >= 0; q -= 8) png.WriteByte((byte)(v >> q)); }
                    void Chunk(string mark, byte[] d) { Big((uint)d.Length); png.Write(Encoding.ASCII.GetBytes(mark), 0, 4); png.Write(d, 0, d.Length); Big(0); }
                    var rows = new MemoryStream();
                    using (var z = new System.IO.Compression.DeflateStream(rows, System.IO.Compression.CompressionLevel.Fastest, true)) z.Write(new byte[61 * (1 + 2 * 61)], 0, 61 * (1 + 2 * 61));
                    Big(0x89504E47); Big(0x0D0A1A0A);
                    Chunk("IHDR", new byte[] { 0, 0, 0, 61, 0, 0, 0, 61, 16, 0, 0, 0, 0 }); Chunk("IDAT", new byte[] { 0x78, 1 }.Concat(rows.ToArray()).Concat(new byte[4]).ToArray()); Chunk("IEND", new byte[0]);
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "terrain.bin"))))
                    {
                        w.Write("ZGR6".ToCharArray()); w.Write(new byte[8]);
                        foreach (string part in new[] { "HGHT", "PRT2", "PRT3", "PRT4", "PRT5" }) { w.Write(part.ToCharArray()); w.Write(0); w.Write(112u); w.Write(0L); }
                        w.Write(0u); byte[] d = BitConverter.GetBytes((uint)png.Length).Concat(png.ToArray()).ToArray();
                        w.Write(0L); w.Write((long)d.Length); w.Write((long)d.Length + 40); w.Write(new byte[16]); w.Write(d);
                    }
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "flora.bin")))) { w.Write("FLR2".ToCharArray()); w.Write(0); w.Write(0); }
                }

                public void Write(string folder, string with)
                {
                    Directory.CreateDirectory(folder);
                    double[] Lines(IEnumerable<double> own, double from, double to)
                    {
                        var l = own.Distinct().OrderBy(v => v).ToList();
                        var all = new List<double>();
                        for (int i = 0; i < l.Count; i++)
                        {
                            all.Add(l[i]);
                            if (i + 1 == l.Count) break;
                            double most = l[i] >= from && l[i + 1] <= to ? 2 : 8;
                            int n = (int)Math.Ceiling((l[i + 1] - l[i]) / most - 1e-9);
                            for (int j = 1; j < n; j++) all.Add(l[i] + (l[i + 1] - l[i]) * j / n);
                        }
                        return all.ToArray();
                    }
                    double[] xs = Lines(Floors.SelectMany(f => new[] { f.X0, f.X1 }), OX, OX + 140), ys = Lines(Floors.SelectMany(f => new[] { f.Y0, f.Y1 }), OY - 30, OY + 10);
                    var corners = new List<float[]>(); var no = new Dictionary<(int, int, int), int>();
                    int Corner(double x, double y, double z) { var key = ((int)Math.Round(x * 1000), (int)Math.Round(y * 1000), (int)Math.Round(z * 1000)); if (!no.TryGetValue(key, out int i)) { no[key] = i = corners.Count; corners.Add(new[] { (float)x, (float)y, (float)z }); } return i; }
                    var faces = new List<(int[] c, int g)>();
                    foreach (Floor f in Floors)
                        for (int i = 0; i + 1 < xs.Length; i++) for (int j = 0; j + 1 < ys.Length; j++)
                            {
                                if (xs[i] < f.X0 - 1e-9 || xs[i + 1] > f.X1 + 1e-9 || ys[j] < f.Y0 - 1e-9 || ys[j + 1] > f.Y1 + 1e-9) continue;
                                int C(double x, double y) => Corner(x, y, f.Z(x, y));
                                faces.Add((new[] { C(xs[i], ys[j]), C(xs[i + 1], ys[j]), C(xs[i + 1], ys[j + 1]), C(xs[i], ys[j + 1]) }, f.Group));
                            }
                    var edges = new Dictionary<(int, int), int>();
                    int Edge(int a, int b) { var key = (Math.Min(a, b), Math.Max(a, b)); if (!edges.TryGetValue(key, out int i)) edges[key] = i = edges.Count; return i; }
                    foreach (var f in faces) for (int q = 0; q < 4; q++) Edge(f.c[q], f.c[(q + 1) % 4]);
                    byte[] data;
                    using (var m = new MemoryStream())
                    {
                        using (var w = new BinaryWriter(m, Encoding.ASCII, true))
                        {
                            w.Write("NMG9".ToCharArray());
                            w.Write(corners.Count); foreach (float[] c in corners) foreach (float v in c) w.Write(v);
                            w.Write(edges.Count); foreach (var e in edges.OrderBy(e => e.Value)) { w.Write(e.Key.Item1); w.Write(e.Key.Item2); w.Write(new byte[16]); }
                            w.Write(faces.Count);
                            foreach (var f in faces)
                            {
                                w.Write(4); foreach (int c in f.c) w.Write(c);
                                for (int q = 0; q < 4; q++) w.Write(Edge(f.c[q], f.c[(q + 1) % 4]));
                                w.Write(0); w.Write(0); w.Write(f.g); w.Write(0); w.Write(0xFFFFFFFFu); w.Write((byte)0);
                            }
                        }
                        data = m.ToArray();
                    }
                    using (var w = new BinaryWriter(File.Create(Path.Combine(folder, "navmesh.bin")))) { w.Write("RNM1".ToCharArray()); w.Write(0); w.Write(0L); w.Write((long)data.Length); w.Write((long)data.Length + 40); w.Write(new byte[16]); w.Write(data); }
                    string Entity(string name, string tags, string script, double x, double y, double z, double turned, string level) => "<game_entity prefab=\"" + name + "\">" + (tags == "" ? "" : "<tags>" + string.Concat(tags.Split(' ').Select(t => "<tag name=\"" + t + "\"/>")) + "</tags>")
                        + "<transform position=\"" + string.Join(", ", new[] { x + OX, y + OY, z }.Select(v => v.ToString("0.000", CultureInfo.InvariantCulture))) + "\" rotation_euler=\"0.000, 0.000, " + turned.ToString("0.000", CultureInfo.InvariantCulture) + "\"/>" + script + "<levels><level name=\"" + level + "\"/><level name=\"siege\"/></levels></game_entity>";
                    string Script(string name, params string[] values) => "<scripts><script name=\"" + name + "\"><variables>" + string.Concat(Enumerable.Range(0, values.Length / 2).Select(i => "<variable name=\"" + values[2 * i] + "\" value=\"" + values[2 * i + 1] + "\"/>")) + "</variables></script></scripts>";
                    var things = new StringBuilder();
                    if (with.Contains("gate")) things.Append(Entity("empire_castle_gate_outer", "outer_gate", Script("CastleGate", "NavigationMeshId", "7", "NavigationMeshIdToDisableOnOpen", "-1", "SideTag", "middle"), 123, 1.2, 0, 0, "level_1"));
                    if (with.Contains("walls")) for (int i = 0; i < 14; i++) things.Append(Entity("empire_castle_wall_a_l1", "", Script("WallSegment", "_properGroundOutsideNavmeshID", "-1", "_properGroundInsideNavmeshID", "-1", "_onSolidWallGenericNavmeshID", "-1", "SideTag", ""), 5 + 10 * i, 2.5, 0, 0, "level_1"));
                    if (with.Contains("origins")) foreach (string side in new[] { "left", "middle", "right" }) { double x = side == "left" ? 20 : side == "right" ? 120 : 70; things.Append(Entity("defender_origin", side + "_defender_origin", "", x, 40, 0, Math.PI, "level_1")).Append(Entity("attacker_origin", side + "_attacker_origin", "", x, -80, 0, 0, "level_1")); }
                    if (with.Contains("points")) for (int i = 0; i < 10; i++) things.Append(Entity("strategic_archer_point", "", Script("StrategicArea", "_distanceToCheck", "50.000"), 5 + i * 9.3, 0.9, 8, Math.PI, "level_1"));
                    File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<?xml version=\"1.0\"?>\n<scene name=\"keep\" version=\"2\">" + (with.Contains("rect") ? "<flora_bounding_rect min=\"40.000, 70.000\" max=\"300.000, 270.000\"/>" : "") + "<levels><level name=\"base\" mask=\"1\"/><level name=\"level_1\" mask=\"2\"/><level name=\"level_2\" mask=\"4\"/><level name=\"level_3\" mask=\"8\"/><level name=\"civilian\" mask=\"16\"/><level name=\"siege\" mask=\"32\"/></levels><entities>" + things
                        + "</entities><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"600\" min_height=\"0\" max_height=\"10\"><layers/></terrain></scene>");
                    Heights(folder);
                    Told = corners.Count + " corners, " + faces.Count + " faces";
                }
            }
        }
    }
}
