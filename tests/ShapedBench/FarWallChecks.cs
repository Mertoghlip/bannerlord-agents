using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;

namespace ShapedBench
{
    /// <summary>
    /// Walls far from every gate have as much field before them as others (battle-shaped.best-view, field); each slit gets its man as long as men are left (slit); no large castle is lost to a limit;
    /// an order on a stair counts its metres from there; and the yard is the court the garrison stands in.
    /// </summary>
    internal static class FarWallChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            Far("sturgia_town_c", 28, 71, 81, 91);
            Far("taom_isengard_town_orthanc_forceatmo");
            Far("taom_gondor_town_osgiliath_e_forceatmo");
            Slits();
            Behind();
            Large();
            Stair();
            Court();
            Marked();
        }

        private static T Of<T>(object o, string field) => (T)o.GetType().GetField(field, Any).GetValue(o);

        private static string Folder(string scene)
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            string folder = new[] { "SandBoxCore", "SandBox", "TAOM_Map" }.Select(m => Path.Combine(game, "Modules", m, "SceneObj", scene)).FirstOrDefault(Directory.Exists);
            if (folder == null) Console.WriteLine("        no map " + scene + " here: left out");
            return folder;
        }

        /// <summary>How high this face of the map lies at a point; NaN: the point isn't on it.</summary>
        private static double High(float[] v, int[] face, double x, double y)
        {
            for (int t = 1; t + 1 < face.Length; t++)
            {
                int a = 3 * face[0], b = 3 * face[t], d = 3 * face[t + 1];
                double area = (v[b] - v[a]) * (double)(v[d + 1] - v[a + 1]) - (v[b + 1] - v[a + 1]) * (double)(v[d] - v[a]);
                if (Math.Abs(area) < 1e-9) continue;
                double p = ((v[b] - x) * (v[d + 1] - y) - (v[b + 1] - y) * (v[d] - x)) / area, q = ((v[d] - x) * (v[a + 1] - y) - (v[d + 1] - y) * (v[a] - x)) / area, r = 1 - p - q;
                if (p >= 0 && q >= 0 && r >= 0) return p * v[a + 2] + q * v[b + 2] + r * v[d + 2];
            }
            return double.NaN;
        }

        /// <summary>A real map's ground with nothing on it that hides the view.</summary>
        private sealed class Bare : IShapedGround
        {
            internal ShapedCastle C;
            public bool Stand(double x, double y, double near, out double z) { int i = C.Near(x, y, near, 1.2); z = i < 0 ? 0 : C.Place(i)[2]; return i >= 0; }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) => true;
            public bool Held(double x, double y, double z) => false;
        }

        /// <summary>
        /// Maps on which walls stand far from every gate: how much field each shooting place is credited with, against the map's own faces, which know no limit. On the castle of my storm of December 25 nothing
        /// was ever missing, so it proves nothing here.
        /// </summary>
        private static void Far(string scene, params int[] closed)
        {
            string folder = Folder(scene);
            if (folder == null) return;
            var ground = new CastleGround(folder, "level_3 siege", closed, null, null, 60);
            var c = (ShapedCastle)typeof(ShapedCastle).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0].Invoke(new object[] { ground.Ground() });
            typeof(ShapedCastle).GetMethod("Lay", Any).Invoke(c, null);
            c.Work(new Bare { C = c }, () => true);
            // the pieces of ground that are the field, by squares of 8 m: those of which a face near the castle lies in it
            var faces = Of<List<int[]>>(ground, "_faces");
            var groups = Of<List<int>>(ground, "_faceGroup");
            var v = Of<float[]>(ground, "_v");
            int[] piece = MapReach.Pieces(v, faces, i => groups[i] % 10 != 1);
            var field = new HashSet<int>();
            bool[] theirs = Of<bool[]>(c, "_field");
            for (int i = 0; i < piece.Length; i++)
            {
                int cell = piece[i] < 0 ? -1 : c.Near(faces[i].Average(k => v[3 * k]), faces[i].Average(k => v[3 * k + 1]), faces[i].Average(k => v[3 * k + 2]), 0.5);
                if (cell >= 0 && theirs[cell]) field.Add(piece[i]);
            }
            var at = new Dictionary<long, List<int>>();
            long Key(double x, double y) => (long)Math.Floor(x / 8) * 100000 + (long)Math.Floor(y / 8);
            for (int i = 0; i < piece.Length; i++)
            {
                if (!field.Contains(piece[i])) continue;
                double x0 = faces[i].Min(k => v[3 * k]), x1 = faces[i].Max(k => v[3 * k]), y0 = faces[i].Min(k => v[3 * k + 1]), y1 = faces[i].Max(k => v[3 * k + 1]);
                for (double x = Math.Floor(x0 / 8) * 8; x <= x1; x += 8)
                    for (double y = Math.Floor(y0 / 8) * 8; y <= y1; y += 8) { if (!at.TryGetValue(Key(x, y), out List<int> l)) at[Key(x, y)] = l = new List<int>(); l.Add(i); }
            }
            bool On(double x, double y, double below)
            {
                if (!at.TryGetValue(Key(x, y), out List<int> l)) return false;
                foreach (int i in l) if (High(v, faces[i], x, y) <= below) return true;
                return false;
            }
            // the castle keeps its field in squares of 4 m, so a point counts when there is field within 2 m of it
            bool About(double x, double y, double below) => On(x, y, below) || On(x + 2, y, below) || On(x - 2, y, below) || On(x, y + 2, below) || On(x, y - 2, below);
            var mains = Of<List<double[]>>(ground, "_mains");
            byte[] ahead = Of<byte[][]>(c, "_side")[0];
            int near = 0, far = 0, poor = 0;
            double gotNear = 0, gotFar = 0, rightNear = 0, rightFar = 0;
            foreach (ShapedCastle.Station s in c.Stations)
            {
                double[] middle = c.Place(s.Cell);
                if (s.Inside || ahead[s.Cell] == 255 || Math.Abs(middle[0] - s.X) + Math.Abs(middle[1] - s.Y) > 0.01) continue;      // a place the map marks looks as the map says
                double away = mains.Min(m => Math.Sqrt((m[0] - s.X) * (m[0] - s.X) + (m[1] - s.Y) * (m[1] - s.Y)));
                if (away > 40 && away < 90) continue;
                int right = 0;
                for (int n = -5; n <= 5; n++)
                    foreach (double reach in new double[] { 15, 30, 50, 80 }) { double turn = (ahead[s.Cell] + n) * Math.PI / 12; if (About(s.X + Math.Cos(turn) * reach, s.Y + Math.Sin(turn) * reach, s.Z + 6)) right++; }
                if (right < 4) continue;
                if (away <= 40) { near++; gotNear += s.Field; rightNear += right; continue; }
                far++; gotFar += s.Field; rightFar += right;
                if (s.Field < 0.8 * right) poor++;
            }
            Check.That(scene + ", walls more than 90 m from every gate and breach: they are credited with the field that lies before them", far >= 20 && gotFar >= 0.95 * rightFar && poor * 20 <= far && Math.Abs(gotFar / Math.Max(1, rightFar) - gotNear / Math.Max(1, rightNear)) < 0.1,
                far + " places, " + (gotFar / Math.Max(1, rightFar)).ToString("0.00") + " of the right field, " + poor + " with less than 0.8; close to the gates " + near + " places, " + (gotNear / Math.Max(1, rightNear)).ToString("0.00"));
        }

        /// <summary>A walk behind a wall shut up to 3 m, with seven slits of 30 cm, 1.4 m from one to the next.</summary>
        private static void Slits()
        {
            double Floor(double x, double y)
            {
                if (Math.Abs(y) > 60 || x > 7.6 && x < 8) return double.NaN;
                if (x > 8 || x < 1.6) return 0;
                if (x > 3.2) return 6;
                return y > -13 && y < 1.2 ? Math.Max(0, Math.Min(6, 6 + y * 0.5)) : double.NaN;
            }
            List<double> slits = Enumerable.Range(0, 7).Select(i => 5 + 1.4 * i).ToList();
            var blocks = new List<double[]> { new[] { 3.2, -60, 0, 8, 60, 5.95 }, new[] { 7.6, -60, 5.95, 8, 60, 6.85 }, new[] { 7.6, -60, 8.3, 8, 60, 9 } };
            for (int i = 0; i <= slits.Count; i++) blocks.Add(new[] { 7.6, i == 0 ? -60 : slits[i - 1] + 0.15, 5.95, 8, i == slits.Count ? 60 : slits[i] - 0.15, 9 });
            var c = new MadeCastle(70, Floor, (x, y) => x < 7.8, blocks);
            List<ShapedCastle.Station> outer = c.Castle.Stations.Where(s => !s.Inside).ToList();
            var fill = new ShapedFill(0.7, null, c.Castle);
            fill.Take(outer, 200, null, null, 0);
            int held = slits.Count(y => fill.Chosen.Any(m => Math.Abs(m.Y - y) < 0.5)), more = slits.Count(y => fill.Chosen.Count(m => Math.Abs(m.Y - y) < 0.5) > 1);
            Check.That("seven slits side by side and archers enough: a man at each, and one only", held == 7 && more == 0 && fill.Chosen.Count == 7, held + " of 7 held, " + fill.Chosen.Count + " men; places at " + string.Join(" ", outer.Select(s => s.Y.ToString("0.0")).Distinct()));
        }

        /// <summary>A slit whose man stands in the view of one in a gap: he takes more than he sees, and gets it all the same, but last.</summary>
        private static void Behind()
        {
            ShapedCastle.Station At(double x, double y, bool slit, params int[] ways)
            {
                var s = new ShapedCastle.Station { X = x, Y = y, Z = 6, Fx = Math.Cos(ways[0] * Math.PI / 12), Fy = Math.Sin(ways[0] * Math.PI / 12), Field = 44, Low = 0, Slit = slit };
                foreach (int k in ways) for (int b = 0; b < (slit ? 2 : 4); b++) s.Sees.Set(k * ShapedCastle.Bands + b);
                return s;
            }
            ShapedCastle.Station gap = At(0, 0, false, 0, 1, 23, 2, 22, 3, 21), one = At(0.9, 0, true, 6), other = At(20, 0, false, 0, 1, 23);
            var fill = new ShapedFill(0.7, null);
            fill.Take(new[] { one, gap, other }, 3, null, null, 0);
            Check.That("a slit in another man's view is filled when men are left, after all the others", fill.Chosen.Count == 3 && ReferenceEquals(fill.Chosen[2].At, one), fill.Chosen.Count + " men, the slit " + (fill.Chosen.FindIndex(m => ReferenceEquals(m.At, one)) + 1) + ".");
            fill = new ShapedFill(0.7, null);
            fill.Take(new[] { one, gap, other }, 2, null, null, 0);
            Check.That("a slit in another man's view: with two men it isn't filled", fill.Chosen.Count == 2 && fill.Chosen.All(m => !ReferenceEquals(m.At, one)));
        }

        /// <summary>
        /// A built platform 90 m square is a floor from edge to edge, though its middle lies far from any low ground. And Isengard, whose ring wall has more than 8,000 m2 with all that hangs together with it, has
        /// its places all along the ring.
        /// </summary>
        private static void Large()
        {
            double Out(double x, double y) => Math.Max(Math.Abs(x), Math.Abs(y));
            var c = new MadeCastle(70, (x, y) => Out(x, y) < 45 ? 6 : Out(x, y) > 45.4 ? 0 : double.NaN, (x, y) => Out(x, y) < 45.2, new[] { new[] { -45.0, -45, 0, 45, 45, 5.95 } });
            int on = 0, of = 0;
            for (double x = -44; x < 45; x += 4) for (double y = -44; y < 45; y += 4) { of++; if (c.Castle.Floor(x, y, 6) != 0) on++; }
            Check.That("a built platform of 8,100 m2 is a floor from edge to edge", on == of, on + " of " + of + " points");
            string folder = Folder("taom_isengard_town_orthanc_forceatmo");
            if (folder == null) return;
            ShapedCastle ring = ShapedCastle.Read(folder, "level_3 siege", new int[0], out string fault);
            if (ring == null) { Check.That("Isengard can be read", false, fault); return; }
            List<double[]> offered = Of<List<int[]>>(ring, "_offered").Select(l => ring.Place(l[0])).ToList();
            List<int> places = new[] { new[] { 690.0, 1232 }, new[] { 714.0, 1280 }, new[] { 747.0, 1325 }, new[] { 787.0, 1362 }, new[] { 833.0, 1393 } }.Select(p => offered.Count(o => (o[0] - p[0]) * (o[0] - p[0]) + (o[1] - p[1]) * (o[1] - p[1]) < 400 && o[2] > 12)).ToList();
            Check.That("Isengard's ring wall has places all along it", places.All(n => n >= 20), string.Join(" ", places) + " looked at within 20 m of five points along it");
        }

        /// <summary>An order given halfway up a stair: the archers go where it leads, and the nearest place is the one nearest on foot, not the one right above. And a place may see nothing but a gate's ground.</summary>
        private static void Stair()
        {
            MadeCastle c = MadeCastle.Square(6);
            ShapedResult r = ShapedScatter.Plan(15.2, -2, 3, 30, 30, 80, c, c.Castle);
            ShapedPlace first = r.Places.OrderBy(p => p.Along).FirstOrDefault();
            Check.That("an order on a stair: its metres on foot count from the stair, up to its head and on from there", r.Why == null && first != null && first.X > 16 && first.Y > 1 && first.Along > 4, r.Why ?? "the nearest place at " + first.X.ToString("0.0") + "," + first.Y.ToString("0.0") + ", " + first.Along.ToString("0.0") + " m on foot");
            MadeCastle gate = MadeCastle.Gatehouse(true);
            r = ShapedScatter.Plan(0, 1, 8, 1, 1, 80, gate, gate.Castle);
            Check.That("a place that sees only a gate's ground is a shooting place with a view of nothing", r.Places.Count == 1 && r.Places[0].Station >= 0 && r.Places[0].View == 0 && r.CanShoot == 1, r.Why ?? "view " + r.Places[0].View.ToString("0.000"));
        }

        /// <summary>
        /// A small court with a stair to its wall, and beside it a court four times as wide that nothing leads into. The gate, or a place marked for an archer, says which of them is the castle's yard: from it one
        /// gets onto the wall.
        /// </summary>
        private static void Court()
        {
            double Floor(double x, double y)
            {
                if (x > 20 || y < -14) return 0;
                if (x > 19.6) return double.NaN;
                if (Math.Abs(y) < 10 && x > 0) return x > 16 ? 6 : x > 14.4 && y > -8 && y < 5.199 ? Math.Max(0, Math.Min(6, 6 - (4 - y) * 0.5)) : 0;
                return x > 6 && x < 10 && y < 0 || x > -36 && x < -4 && y > -10 ? 0 : double.NaN;
            }
            var blocks = new List<double[]> { new[] { 16, -10, 0, 19.6, 10, 5.95 }, new[] { 19.6, -10, 0, 20, 10, 7 } };
            for (int a = -9; a < 10; a += 2) blocks.Add(new[] { 19.6, a - 0.57, 0, 20, a + 0.57, 8.2 });
            foreach (bool gate in new[] { true, false })
            {
                var c = new MadeCastle(40, (x, y) => { double h = Floor(x, y); return double.IsNaN(h) ? new double[0] : new[] { h }; }, (x, y) => x < 19.6 && y > -14, blocks,
                    gate ? new[] { new double[] { 8, -12, 0, 0, -1 } } : null, gate ? null : new[] { new double[] { 4, 0, 0, 1, 0 } });
                int places = c.Castle.Stations.Count(s => !s.Inside && s.X > 16);
                Check.That("two courts, and " + (gate ? "the gate leads into" : "an archer's place lies in") + " the smaller: that one is the yard, and from it one gets onto its wall", places > 10 && c.Castle.Below(18, 0, 6) != null, places + " places on the wall");
            }
        }

        /// <summary>Osgiliath, where the map marks places for archers up to 195 m from the nearest gate or piece of wall: the ground under them is read, and that around them.</summary>
        private static void Marked()
        {
            string folder = Folder("taom_gondor_town_osgiliath_w_forceatmo");
            if (folder == null) return;
            var ground = new CastleGround(folder, "level_3 siege", new int[0], null, null, 60);
            CastleCells c = ground.Ground();
            var mains = Of<List<double[]>>(ground, "_mains");
            var faces = Of<List<int[]>>(ground, "_faces");
            var v = Of<float[]>(ground, "_v");
            // some marks have no walking ground at all under them
            List<double[]> far = c.Marks.Where(k => mains.All(m => Math.Sqrt((m[0] - k[0]) * (m[0] - k[0]) + (m[1] - k[1]) * (m[1] - k[1])) > 130) && faces.Any(f => Math.Abs(High(v, f, k[0], k[1]) - k[2]) < 1)).ToList();
            bool Read(double x, double y, double z)
            {
                int ix = (int)((x - c.X0) / CastleCells.Size), iy = (int)((y - c.Y0) / CastleCells.Size);
                if (x < c.X0 || y < c.Y0 || ix >= c.Nx || iy >= c.Ny) return false;
                for (int i = c.First[iy * c.Nx + ix]; i < c.First[iy * c.Nx + ix + 1]; i++) if (Math.Abs(c.Z[i] - z) < 1.2) return true;
                return false;
            }
            int read = far.Count(k => Read(k[0], k[1], k[2]));
            Check.That("Osgiliath: the archers' places far from every gate and wall section have their ground", far.Count >= 10 && read == far.Count, read + " of " + far.Count);
        }
    }
}
