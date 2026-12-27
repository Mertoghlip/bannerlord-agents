using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;

namespace ShapedBench
{
    /// <summary>
    /// Lines over a castle's stair, written as the game writes its maps, with the bare ground's heights, and asked for on the ground exactly as its faces have it: whether an agent gives the line by its
    /// corners or my hand draws a point every half metre, nobody stands or waits on the stair, and its metres count as left out (battle-shaped.left-out).
    /// </summary>
    internal static class CornerChecks
    {
        private const double High = 8, Foot = 20;

        internal static void All()
        {
            foreach (double length in new[] { 8.0, 12, 16 })
                foreach (string under in new[] { "ground under it", "ground under it from 2.5 m up", "no ground under it" })
                {
                    Made m = Read(Map(length, under), out string fault);
                    string what = "a stair " + length + " m long, " + under + ": ";
                    Check.That(what + "it can be read", m != null, fault);
                    if (m == null) continue;
                    var corners = new List<double[]> { P(8, 6.5, 0), P(Foot, 6.5, 0), P(Foot + length / 2, 6.5, High / 2), P(Foot + length, 6.5, High), P(Foot + length + 1, 6.5, High), P(Foot + length + 1, 1.2, High), P(Foot + length + 18, 1.2, High) };
                    // with ground right under a steep stair such a line can run along that ground: its heights are only straight between two places
                    if (under != "ground under it" || length > 8) One(what + "a line given by its corners, as an agent gives it", m, length, Given(corners));
                    One(what + "the same line, a point every half metre", m, length, Fine(m, corners));
                    Chance(what, m, length);
                }
        }

        private static double[] P(double x, double y, double z) => new[] { x, y, z };

        private static void One(string what, Made m, double length, List<double[]> line)
        {
            ShapedResult r = ShapedLine.Plan(Ask(34, 0, line, 0, -1), m, m.C);
            List<ShapedPlace> on = r.Places.Where(p => On(p, length)).ToList();
            Check.That(what + ": the stair is left out, and nobody stands on it", on.Count == 0 && r.LeftOut > length - 1, r.LeftOut.ToString("0.0") + " m left out, " + on.Count + " on it" + (on.Count == 0 ? "" : ", so " + Of(on[0])) + (r.Why == null ? "" : "; " + r.Why));
        }

        private static void Chance(string what, Made m, double length)
        {
            var chance = new Random(11);
            int lines = 0, on = 0;
            string first = null;
            for (int n = 0; n < 150; n++)
            {
                double x = 8 + (length + 34) * chance.NextDouble(), y = 0.4 + 24 * chance.NextDouble() * chance.NextDouble(), way = 6.3 * chance.NextDouble(), l = 4 + 16 * chance.NextDouble(), look = 6.3 * chance.NextDouble();
                List<double[]> line = Fine(m, new List<double[]> { P(x, y, 0), P(x + l * Math.Cos(way), y + l * Math.Sin(way), 0) });
                if (line == null) continue;
                int men = 10 + chance.Next(80);
                ShapedResult r = ShapedLine.Plan(Ask(men, n % 3 == 0 ? 0 : n % 3 == 1 ? men : men / 2, line, Math.Cos(look), Math.Sin(look)), m, m.C);
                lines++;
                ShapedPlace p = r.Places.FirstOrDefault(q => On(q, length));
                if (p == null) continue;
                on++;
                first = first ?? Of(p) + " of " + men + " men, line " + string.Join(" ", new[] { line[0], line[line.Count - 1] }.Select(q => q[0].ToString("0.0") + "/" + q[1].ToString("0.0") + "/" + q[2].ToString("0.0")));
            }
            Check.That(what + lines + " lines by chance: nobody stands or waits on the stair", on == 0 && lines > 60, on + " lines with somebody on it" + (first == null ? "" : ", so " + first));
        }

        private static string Of(ShapedPlace p) => p.X.ToString("0.00") + " " + p.Y.ToString("0.00") + " " + p.Z.ToString("0.00") + " row " + p.Row + (p.Waits ? " waits" : "");

        /// <summary>From a quarter of a metre over the yard to a quarter below the walk.</summary>
        private static bool On(ShapedPlace p, double length) => p.Y > 5.5 && p.Y < 7.5 && p.X > Foot && p.X < Foot + length && Math.Abs(p.Z - High * (p.X - Foot) / length) < 0.3 && p.Z > 0.25 && p.Z < High - 0.25;

        private static ShapedAsk Ask(int men, int shooters, List<double[]> line, double lx, double ly) => new ShapedAsk { Line = line, Men = men, Shooters = shooters, Across = 1.31, Deep = 1.56, Look = new[] { lx, ly } };

        /// <summary>As the order of an agent hands it on: a point about every 3 m, its height straight between two corners.</summary>
        private static List<double[]> Given(List<double[]> corners)
        {
            var l = new List<double[]> { corners[0] };
            for (int i = 0; i + 1 < corners.Count; i++)
            {
                double[] a = corners[i], b = corners[i + 1];
                int n = Math.Max(1, (int)(Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1])) / 3));
                for (int k = 1; k <= n; k++) l.Add(P(a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n, a[2] + (b[2] - a[2]) * k / n));
            }
            return l;
        }

        /// <summary>A point every half metre, each at the highest ground there; null where there is none.</summary>
        private static List<double[]> Fine(Made m, List<double[]> corners)
        {
            var l = new List<double[]>();
            for (int i = 0; i + 1 < corners.Count; i++)
            {
                double dx = corners[i + 1][0] - corners[i][0], dy = corners[i + 1][1] - corners[i][1], d = Math.Sqrt(dx * dx + dy * dy);
                int n = Math.Max(1, (int)(d / 0.5));
                for (int k = i == 0 ? 0 : 1; k <= n; k++)
                {
                    double x = corners[i][0] + dx * k / n, y = corners[i][1] + dy * k / n;
                    double? z = m.Top(x, y);
                    if (z == null) return null;
                    l.Add(P(x, y, z.Value));
                }
            }
            return l;
        }

        // ---------------------------------------------------------------- the map

        private sealed class Face
        {
            internal double X0, Y0, X1, Y1, Z0, Z1;    // it climbs from its west end to its east end
            internal int Group;
            internal double? At(double x, double y) => x < X0 || x > X1 || y < Y0 || y > Y1 ? (double?)null : Z0 + (Z1 - Z0) * (x - X0) / (X1 - X0);
        }

        /// <summary>The castle, and its ground exactly as the faces have it.</summary>
        private sealed class Made : IShapedGround
        {
            internal ShapedCastle C;
            internal List<Face> Faces;
            internal double? Top(double x, double y) { double? best = null; foreach (Face f in Faces) if (f.At(x, y) is double z && (best == null || z > best)) best = z; return best; }
            public bool Stand(double x, double y, double near, out double z)
            {
                z = near;
                double most = 1.2;
                bool got = false;
                foreach (Face f in Faces) if (f.At(x, y) is double h && Math.Abs(h - near) <= most) { most = Math.Abs(h - near); z = h; got = true; }
                return got;
            }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) => true;
            public bool Held(double x, double y, double z) => false;
        }

        private static Face Flat(double x0, double y0, double x1, double y1, double z, int group = 1, double? to = null) => new Face { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Z0 = z, Z1 = to ?? z, Group = group };

        /// <summary>A wall 8 m high along 100 m with a walk 5.5 m wide, the field before it and the yard behind, and one stair along its inner side: one long face, joined to the yard at its foot and to a landing at its head.</summary>
        private static List<Face> Map(double length, string under)
        {
            double head = Foot + length;
            var l = new List<Face> { Flat(0, 0, Foot, 5.5, High), Flat(Foot, 0, head, 5.5, High), Flat(head, 0, head + 4, 5.5, High), Flat(head + 4, 0, 100, 5.5, High), Flat(head, 5.5, head + 4, 7.5, High), Flat(Foot, 5.5, head, 7.5, 0, 1, High) };
            l.Add(Flat(0, 5.5, Foot, 7.5, 0));
            foreach (double[] x in new[] { new[] { 0, Foot }, new[] { Foot, head }, new[] { head, head + 4 }, new[] { head + 4, 100 } }) l.Add(Flat(x[0], 7.5, x[1], 60, 0));
            l.Add(Flat(head + 4, 5.5, 100, 7.5, 0));
            if (under == "ground under it") l.Add(Flat(Foot, 5.5, head, 7.5, 0));
            else if (under == "ground under it from 2.5 m up") l.Add(Flat(Foot + length * 2.5 / High, 5.5, head, 7.5, 0));
            l.Add(Flat(0, -60, 100, -0.4, 0, 10));
            return l;
        }

        private static Made Read(List<Face> faces, out string fault)
        {
            string folder = Path.Combine(Path.GetTempPath(), "shaped-bench-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<scene><entities><game_entity name=\"nothing\"/></entities><terrain node_dimension_x=\"1\" node_dimension_y=\"1\" node_size=\"200\" min_height=\"0\" max_height=\"10\"></terrain></scene>");
                File.WriteAllBytes(Path.Combine(folder, "navmesh.bin"), Walking(faces));
                File.WriteAllBytes(Path.Combine(folder, "terrain.bin"), Bare());
                ShapedCastle c = ShapedCastle.Read(folder, null, new int[0], out fault);
                if (c == null) return null;
                var m = new Made { C = c, Faces = faces };
                c.Work(m, () => true);
                return m;
            }
            finally { Directory.Delete(folder, true); }
        }

        /// <summary>A part of a file in the game's own form, not packed.</summary>
        private static void Block(BinaryWriter w, byte[] body)
        {
            w.Write(0L);
            w.Write((long)body.Length);
            w.Write((long)body.Length + 0x28);
            w.Write(new byte[0x28 - 24]);
            w.Write(body);
        }

        private static byte[] Walking(List<Face> faces)
        {
            var body = new MemoryStream();
            var b = new BinaryWriter(body);
            b.Write(Encoding.ASCII.GetBytes("NMG9"));
            b.Write(4 * faces.Count);
            foreach (Face f in faces)
                foreach (double[] p in new[] { P(f.X0, f.Y0, f.Z0), P(f.X1, f.Y0, f.Z1), P(f.X1, f.Y1, f.Z1), P(f.X0, f.Y1, f.Z0) }) foreach (double v in p) b.Write((float)v);
            b.Write(0);
            b.Write(faces.Count);
            for (int i = 0; i < faces.Count; i++)
            {
                b.Write(4);
                for (int k = 0; k < 4; k++) b.Write(4 * i + k);
                for (int k = 0; k < 4; k++) b.Write(0);
                b.Write(0L);
                b.Write(faces[i].Group);
                b.Write(0);
                b.Write(0);
                b.Write((byte)0);
            }
            var file = new MemoryStream();
            var w = new BinaryWriter(file);
            w.Write(Encoding.ASCII.GetBytes("RNM1"));
            w.Write(0);
            Block(w, body.ToArray());
            return file.ToArray();
        }

        /// <summary>Bare ground at height 0 throughout: one square, a picture of nine black points.</summary>
        private static byte[] Bare()
        {
            var packed = new MemoryStream();
            packed.Write(new byte[] { 0x78, 0x9C }, 0, 2);
            using (var d = new DeflateStream(packed, CompressionMode.Compress, true)) d.Write(new byte[3 * 7], 0, 3 * 7);
            var picture = new MemoryStream();
            void Big(int v) { for (int s = 24; s >= 0; s -= 8) picture.WriteByte((byte)(v >> s)); }
            void Part(string mark, byte[] d) { Big(d.Length); picture.Write(Encoding.ASCII.GetBytes(mark), 0, 4); picture.Write(d, 0, d.Length); Big(0); }
            Big(unchecked((int)0x89504E47)); Big(0x0D0A1A0A);
            Part("IHDR", new byte[] { 0, 0, 0, 3, 0, 0, 0, 3, 16, 0, 0, 0, 0 });
            Part("IDAT", packed.ToArray());
            Part("IEND", new byte[0]);
            var body = new MemoryStream();
            var b = new BinaryWriter(body);
            b.Write((int)picture.Length);
            b.Write(picture.ToArray());
            var file = new MemoryStream();
            var w = new BinaryWriter(file);
            w.Write(Encoding.ASCII.GetBytes("ZGR6"));
            w.Write(new byte[8]);
            w.Write(Encoding.ASCII.GetBytes("HGHT"));
            w.Write(0);
            w.Write(12 + 5 * 20);
            w.Write(new byte[8 + 4 * 20]);
            w.Write(0);                                // the one square begins at once
            Block(w, body.ToArray());
            return file.ToArray();
        }
    }
}
