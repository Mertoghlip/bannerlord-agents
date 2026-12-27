using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;

namespace ShapedBench
{
    /// <summary>
    /// A wall 8 m high along 200 m, the field before it and the yard behind, and a stair along its inner side near each end under which the ground goes on. It is written as the game writes its maps and read
    /// from there: only so does one see how the reader takes two floors that part from each other. Whoever finds no room in the front waits below, and nobody stands on a stair (battle-shaped.too-many,
    /// battle-shaped.left-out).
    /// </summary>
    internal static class WayDownChecks
    {
        private const double High = 8, Foot = 20, Far = 188;

        internal static void All()
        {
            foreach (double length in new[] { 8.0, 12, 16 })
            {
                Stairs(length, false, 1);
                Stairs(length, true, 1);
                Stairs(length, false, 2);
            }
        }

        /// <summary>group: the number of the stairs' own ground; only one that ends in 1 counts as inside the castle.</summary>
        private static void Stairs(double length, bool lane, int group)
        {
            string what = "stairs " + length + " m long over ground" + (group % 10 == 1 ? "" : ", not counted as inside") + ", " + (lane ? "behind the wall only a lane 2 m wide that leads to a court: " : "a wide yard behind the wall: ");
            WallLineChecks.Walls g = Read(Map(length, lane, group), out string fault);
            Check.That(what + "it can be read", g != null, fault);
            if (g == null) return;
            double[] below = g.C.Below(46, 2.75, High);
            Check.That(what + "from the walk one comes down to the yard at the stair's foot, not farther along beside it", below != null && Math.Abs(below[2]) < 0.1 && below[0] < Foot + 1, below == null ? "nowhere" : below[0].ToString("0.0") + " " + below[1].ToString("0.0"));

            // 90 archers along 20 m of the wall
            var line = new List<double[]> { new[] { 36.0, 1, High }, new[] { 56.0, 1, High } };
            ShapedResult r = ShapedLine.Plan(Ask(90, 90, line), g, g.C);
            List<ShapedPlace> wait = r.Places.Where(p => p.Waits).ToList();
            Check.That(what + "whoever finds no room in the front waits below, not close under the stair and not before its foot", r.Why == null && wait.Count >= 20 && wait.All(p => p.Z < 1 && !On(p, length) && !Before(p)),
                r.Why ?? wait.Count + " wait, " + wait.Count(p => p.Z >= 1) + " of them above, " + wait.Count(p => p.Z < 1 && On(p, length)) + " close under the stair and " + wait.Count(Before) + " before its foot");

            // up the first stair, from the yard to 2 m beyond its head
            line = new List<double[]>();
            for (double x = Foot - 4; x <= Foot + length + 2.01; x += 0.5) line.Add(g.Under(x, 6.5));
            r = ShapedLine.Plan(Ask(12, 0, line), g, g.C);
            int on = r.Places.Count(p => On(p, length));
            Check.That(what + "a line up the stair leaves all of it out, and nobody stands on it or close under it", r.LeftOut > length - 1 && r.LeftOut < length + 3 && on == 0, r.LeftOut.ToString("0.0") + " m left out, " + on + " of " + r.Places.Count + " men there");
        }

        /// <summary>In the way of whoever comes down the first stair.</summary>
        private static bool Before(ShapedPlace p) => p.Z < 1 && p.X > Foot - 2 && p.X < Foot + 0.2 && p.Y > 5.5 && p.Y < 7.5;

        /// <summary>Does he stand on one of the stairs, or under it where it is less than 2 m above him?</summary>
        private static bool On(ShapedPlace p, double length)
        {
            double up = Math.Min(Math.Abs(p.X - Foot), Math.Abs(Far - p.X)), step = High * up / length;
            return p.Y > 5.5 && p.Y < 7.5 && p.X > Foot && p.X < Far && step > 0.2 && step < High - 0.2 && (p.Z > step - 0.6 || step < 1.8);
        }

        private static ShapedAsk Ask(int men, int shooters, List<double[]> line) => new ShapedAsk { Line = line, Men = men, Shooters = shooters, Across = 1.52, Deep = 1.56, Look = new double[] { 0, -1 } };

        // ---------------------------------------------------------------- the map

        private sealed class Face { internal double[][] At; internal int Group; }

        /// <summary>A face of level ground, or one that climbs from one end to the other. Faces hang together where they have a side in common, so each is cut where another begins.</summary>
        private static Face Flat(double x0, double y0, double x1, double y1, double z0, double z1, int group = 1)
            => new Face { At = new[] { new[] { x0, y0, z0 }, new[] { x1, y0, z1 }, new[] { x1, y1, z1 }, new[] { x0, y1, z0 } }, Group = group };

        private static List<Face> Map(double length, bool lane, int group)
        {
            double[] cuts = { 0, Foot, Foot + length, Foot + length + 3, Far - length - 3, Far - length, Far, 200 };
            var l = new List<Face> { Flat(0, -60, 200, -0.4, 0, 0, 10) };             // the field
            for (int i = 0; i + 1 < cuts.Length; i++)
            {
                l.Add(Flat(cuts[i], 0, cuts[i + 1], 5.5, High, High));
                l.Add(Flat(cuts[i], 5.5, cuts[i + 1], 7.5, 0, 0));
                if (!lane) l.Add(Flat(cuts[i], 7.5, cuts[i + 1], 60, 0, 0));
            }
            if (lane) { l.Add(Flat(-60, 5.5, 0, 7.5, 0, 0)); l.Add(Flat(-60, 7.5, 0, 60, 0, 0)); }
            l.Add(Flat(cuts[1], 5.5, cuts[2], 7.5, 0, High, group));
            l.Add(Flat(cuts[2], 5.5, cuts[3], 7.5, High, High));
            l.Add(Flat(cuts[4], 5.5, cuts[5], 7.5, High, High));
            l.Add(Flat(cuts[5], 5.5, cuts[6], 7.5, High, 0, group));
            return l;
        }

        /// <summary>Written to a folder of its own and read from there as any castle is.</summary>
        private static WallLineChecks.Walls Read(List<Face> faces, out string fault)
        {
            string folder = Path.Combine(Path.GetTempPath(), "shaped-bench-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "scene.xscene"), "<scene><entities><game_entity name=\"nothing\"/></entities><terrain node_dimension_x=\"2\" node_dimension_y=\"2\" node_size=\"200\" min_height=\"0\" max_height=\"10\"></terrain></scene>");
                File.WriteAllBytes(Path.Combine(folder, "navmesh.bin"), Written(faces));
                ShapedCastle c = ShapedCastle.Read(folder, null, new int[0], out fault);
                if (c == null) return null;
                var g = new WallLineChecks.Walls { C = c };
                c.Work(g, () => true);
                return g;
            }
            finally { Directory.Delete(folder, true); }
        }

        /// <summary>The walking ground in the game's own form, not packed: corners, no sides, faces.</summary>
        private static byte[] Written(List<Face> faces)
        {
            var body = new MemoryStream();
            var b = new BinaryWriter(body);
            b.Write(Encoding.ASCII.GetBytes("NMG9"));
            b.Write(4 * faces.Count);
            foreach (Face f in faces) foreach (double[] p in f.At) foreach (double v in p) b.Write((float)v);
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
            w.Write(0L);                                       // as it is
            w.Write(body.Length);
            w.Write(body.Length + 0x28);
            w.Write(new byte[0x28 - 24]);
            w.Write(body.ToArray());
            return file.ToArray();
        }
    }
}
