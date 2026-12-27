using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>
    /// Those who wait stay off the walk as long as the yard has room (battle-shaped.too-many, wait-in-ranks), and the way between two names is found without stopping the picture (one-name,
    /// frame-time). With them a small tower's edge, a line straight across a walk, and a look at a thousand men.
    /// </summary>
    internal static class WalkFreeChecks
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal static void All()
        {
            Lane();
            Landings();
            Terraces();
            Worth();
            Ways();
            Town();
            Towers();
            Across();
            Thousand();
            Garrison();
        }

        // ---------------------------------------------------------------- where the garrison gets to

        /// <summary>A wall no way leads up to from the yard: nobody is sent there, unless the map itself marks places for archers on it.</summary>
        private static void Garrison()
        {
            int without = Behind(false).Castle.Stations.Count(s => !s.Inside), with = Behind(false, new[] { new double[] { 7, 0, 6, 1, 0 } }).Castle.Stations.Count(s => !s.Inside);
            Check.That("a wall no way leads up to: shooting places only where the map marks archers on it", without == 0 && with > 20, without + " without a mark, " + with + " with one");
            // two maps on which walls seemed cut off: in Minas they come down to ground that counts as outside, in the west of Osgiliath the way leads round far out
            foreach (var map in new[] { new { Name = "taom_mordor_town_minas_forceatmo", At = new[] { new[] { 693.9, 523.9 }, new[] { 750.5, 561.8 }, new[] { 728.1, 522.3 } } }, new { Name = "taom_gondor_town_osgiliath_w_forceatmo", At = new[] { new[] { 1042.7, 690.9 } } } })
            {
                string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord", folder = Path.Combine(game, "Modules", "TAOM_Map", "SceneObj", map.Name);
                if (!Directory.Exists(folder)) { Console.WriteLine("        no map " + map.Name + " here: left out"); continue; }
                ShapedCastle c = ShapedCastle.Read(folder, "level_3 siege", new int[0], out string fault);
                if (c == null) { Check.That(map.Name + " can be read", false, fault); continue; }
                List<double[]> offered = ((List<int[]>)typeof(ShapedCastle).GetField("_offered", Any).GetValue(c)).Select(l => c.Place(l[0])).ToList();
                foreach (double[] at in map.At)
                {
                    int near = offered.Count(p => Off(p, at) < 15);
                    Check.That(map.Name + ", the wall at " + at[0].ToString("0") + "," + at[1].ToString("0") + ": places on it are looked at", near >= 10, near + " places");
                }
            }
        }

        private static double Off(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));

        /// <summary>
        /// The stair from the walk comes down to a small court with room for a few, and from there more steps lead to a wide one. Whoever doesn't find room in the small one goes on to the wide one
        /// (battle-shaped.wait-reach).
        /// </summary>
        private static void Landings()
        {
            double[] Floors(double x, double y)
            {
                if (y > 0 && y < 3 && Math.Abs(x) < 20) return new double[] { 8 };
                if (y > 3.4) return new double[] { 0 };
                if (x > 10 && x < 12 && y <= 0 && y > -12) return new[] { 8 + y * 0.5 };
                if (x > 8 && x < 14 && y <= -12 && y > -18) return new double[] { 2 };
                if (x >= 14 && x < 18 && y > -16 && y < -14) return new[] { 2 - (x - 14) * 0.5 };
                return x >= 18 && x < 60 && y > -40 && y < -4 ? new double[] { 0 } : new double[0];
            }
            var c = new MadeCastle(72, Floors, (x, y) => y < 3.2, new double[0][], null, null);
            ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = new List<double[]> { new[] { -18, 2.5, 8.0 }, new[] { 18, 2.5, 8.0 } }, Men = 110, Shooters = 110, Across = 1.52, Deep = 1.56, Look = new double[] { 0, 1 } }, c, c.Castle);
            List<ShapedPlace> wait = r.Places.Where(p => p.Waits).ToList();
            int up = wait.Count(p => p.Z > 7), wide = wait.Count(p => p.Z < 1);
            Check.That("a small court at the stair's foot, a wide one behind it: nobody waits on the walk", wait.Count > 30 && up == 0 && wide > 10, wait.Count + " wait: " + up + " on the walk, " + wide + " in the wide court, " + (wait.Count - up - wide) + " in the small one");
            // the pieces of yard themselves: only those within the metres asked for, the nearest first
            int from = c.Castle.Near(11, 1.5, 8, 1);
            List<double[]> near = c.Castle.Yards(new List<int> { from }, c.Castle.Metres(from, 20)), all = c.Castle.Yards(new List<int> { from }, c.Castle.Metres(from, 75));
            Check.That("the yards one gets to on foot: the small one within 20 m, both within 75, the nearest first", near.Count == 1 && near[0][2] > 1 && all.Count == 2 && all[0][2] > 1 && all[1][2] < 1, near.Count + " and " + all.Count);
        }

        /// <summary>
        /// The only yard with room lies more than 75 m off on foot. While the walk has room they wait there behind the ranks; when it is full they go to that yard all the same, and nobody is left without a
        /// place (battle-shaped.wait-reach). And from a wall nobody is sent out through an open gate to wait before it on the field.
        /// </summary>
        private static void Worth()
        {
            foreach (double wide in new[] { 3.0, 14 })
            {
                // the stair comes down to a lane too narrow to stand in, 70 m long, and that to the yard
                double[] Floors(double x, double y)
                {
                    if (y > 0 && y < wide && Math.Abs(x) < 20) return new double[] { 8 };
                    if (y > wide + 0.4) return new double[] { 0 };
                    if (x > 10 && x < 12 && y <= 0 && y > -16) return new[] { 8 + y * 0.5 };
                    return x > 10 && x < 90 && y > -16.8 && y <= -16 || x >= 90 && x < 128 && y > -40 && y < -4 ? new double[] { 0 } : new double[0];
                }
                var c = new MadeCastle(132, Floors, (x, y) => y < wide + 0.2, new double[0][], null, null);
                ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = new List<double[]> { new[] { -18, wide - 0.6, 8.0 }, new[] { 18, wide - 0.6, 8.0 } }, Men = 110, Shooters = 110, Across = 1.52, Deep = 1.56, Look = new double[] { 0, 1 } }, c, c.Castle);
                List<ShapedPlace> wait = r.Places.Where(p => p.Waits).ToList();
                int up = wait.Count(p => p.Z > 7), far = wait.Count(p => p.X > 80);
                string told = wait.Count + " wait: " + up + " on the walk, " + far + " in the far yard; " + r.NoRoom + " without a place";
                if (wide < 10) Check.That("the only yard far off, the walk full: they go there, and nobody is left without a place", wait.Count > 30 && far > 30 && r.NoRoom == 0, told);
                else Check.That("the only yard far off, room on the walk: they wait there, and nobody goes to the yard", wait.Count > 30 && up == wait.Count && r.NoRoom == 0, told);
            }
            // a small yard at the stair's foot, and beside it an open gate to the field
            double[] Gate(double x, double y)
            {
                if (y > 0 && y < 3 && Math.Abs(x) < 20) return new double[] { 8 };
                if (y > 3.4 || x > 23 || x >= 20 && y > -26 && y < -20) return new double[] { 0 };
                if (x > 10 && x < 12 && y <= 0 && y > -16) return new[] { 8 + y * 0.5 };
                return x > 6 && x < 20 && y > -27 && y <= -16 ? new double[] { 0 } : new double[0];
            }
            var g = new MadeCastle(60, Gate, (x, y) => y < 3.2 && x < 21.5, new double[0][], null, null);
            ShapedResult q = ShapedLine.Plan(new ShapedAsk { Line = new List<double[]> { new[] { -18, 2.4, 8.0 }, new[] { 18, 2.4, 8.0 } }, Men = 160, Shooters = 160, Across = 1.52, Deep = 1.56, Look = new double[] { 0, 1 } }, g, g.Castle);
            int outside = q.Places.Count(p => p.Waits && (p.X > 21.5 || p.Y > 3.2));
            Check.That("a small yard with an open gate to the field beside it: nobody waits outside", q.Waiting > 20 && outside == 0, q.Waiting + " wait, " + outside + " of them outside; " + q.NoRoom + " without a place");
        }

        /// <summary>
        /// Walls high over their terraces: the first yard on the way down lies more than 75 m off on foot, or straight beside a near one lies another terrace with a long way to it. Nobody is sent that
        /// far to wait: he finds room within 75 m of the line's nearest point, or stays on the walk (battle-shaped.wait-reach).
        /// </summary>
        private static void Terraces()
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            foreach (var map in new[]
            {
                new { Name = "taom_gondor_town_minas_tirith_forceatmo", In = "TAOM_Map", Level = "level_2 siege", Lines = new[] { new[] { 771.06, 512.85, 759.73, 524.15, 26, 0.71, 0.71 }, new[] { 541.19, 572.8, 525.92, 568.02, 26, 0.3, -0.95 } } },
                new { Name = "battania_castle_c", In = "SandBoxCore", Level = "level_1 siege", Lines = new[] { new[] { 721.19, 824.04 } } }
            })
            {
                string folder = Path.Combine(game, "Modules", map.In, "SceneObj", map.Name);
                if (!Directory.Exists(folder)) { Console.WriteLine("        no map " + map.Name + " here: left out"); continue; }
                ShapedCastle c = ShapedCastle.Read(folder, map.Level, new int[0], out string fault);
                if (c == null) { Check.That(map.Name + " can be read", false, fault); continue; }
                var g = new WallLineChecks.Walls { C = c };
                c.Work(g, () => true);
                foreach (double[] l in map.Lines)
                foreach (double across in new[] { 0.76, 1.52 })
                {
                    // two ends, or a place on a walk: then 16 m along it
                    double[] at = l, look = l.Length > 5 ? new[] { l[5], l[6] } : null;
                    if (look == null)
                    {
                        ShapedCastle.Station s = c.Stations.Where(q => !q.Inside).OrderBy(q => Off(new[] { q.X, q.Y }, l)).First();
                        double turn = s.Out * 2 * Math.PI / ShapedCastle.Ways, ux = Math.Cos(turn), uy = Math.Sin(turn);
                        at = new[] { l[0] - uy * 8, l[1] + ux * 8, l[0] + uy * 8, l[1] - ux * 8, s.Z };
                        look = new[] { ux, uy };
                    }
                    var line = new List<double[]>();
                    for (int k = 0; k <= 32; k++)
                    {
                        double x = at[0] + (at[2] - at[0]) * k / 32, y = at[1] + (at[3] - at[1]) * k / 32;
                        int cell = c.Near(x, y, at[4], 4);
                        if (cell >= 0) line.Add(new[] { x, y, c.Place(cell)[2] });
                    }
                    int men = across < 1 ? 110 : 60;
                    ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = line, Men = men, Shooters = men, Across = across, Deep = across, Look = look }, g, c);
                    List<ShapedPlace> wait = r.Places.Where(p => p.Waits).ToList();
                    Dictionary<int, float> metres = c.Metres(line.Select(p => c.Near(p[0], p[1], p[2], 1.2)).ToList(), 400);
                    List<float> below = wait.Where(p => !c.IsFloor(c.Near(p.X, p.Y, p.Z, 1.2))).Select(p => { int i = c.Near(p.X, p.Y, p.Z, 1.2); return i >= 0 && metres.TryGetValue(c.Knot(i), out float d) ? d : 400; }).OrderBy(d => d).ToList();
                    Check.That(map.Name + ", a line at " + l[0].ToString("0") + "," + l[1].ToString("0") + " with " + across + " m from man to man: nobody goes farther to wait than 75 m on foot", r.Why == null && wait.Count > 10 && (below.Count == 0 || below[below.Count - 1] <= 78),
                        r.Why ?? wait.Count + " wait, " + (wait.Count - below.Count) + " of them up on a floor" + (below.Count == 0 ? "" : ", the others " + below[0].ToString("0") + " to " + below[below.Count - 1].ToString("0") + " m off") + ", " + r.NoRoom + " without a place");
                }
            }
        }

        // ---------------------------------------------------------------- room to wait

        /// <summary>A straight wall with a walk 6 m up, and behind it no more yard than a lane 6 m wide; one stair leads up from it.</summary>
        private static MadeCastle Behind(bool stair = true, IEnumerable<double[]> marks = null)
        {
            double Floor(double x, double y)
            {
                if (Math.Abs(y) > 60 || x < -4.4 || x > 7.6 && x < 8) return double.NaN;
                if (x > 8) return 0;
                if (x > 3.2) return 6;
                if (x < 1.6) return 0;
                return stair && y > -13 && y < 1.2 ? Math.Max(0, Math.Min(6, 6 + y * 0.5)) : double.NaN;
            }
            var blocks = new List<double[]> { new[] { 3.2, -60, 0, 8, 60, 5.95 }, new[] { 7.6, -60, 5.95, 8, 60, 6.7 } };
            for (int y = -59; y < 60; y += 2) blocks.Add(new[] { 7.6, y - 0.57, 5.95, 8, y + 0.57, 8.2 });
            return new MadeCastle(70, (x, y) => double.IsNaN(Floor(x, y)) ? new double[0] : new[] { Floor(x, y) }, (x, y) => x < 7.8, blocks, null, marks);
        }

        private static void Lane()
        {
            MadeCastle c = Behind();
            double[] foot = c.Castle.Below(5, 10, 6);
            Check.That("a lane behind the wall: a way leads down into it", foot != null && c.Castle.Floor(foot[0], foot[1], foot[2]) == 0);
            if (foot == null) return;
            double Nearest(List<double[]> l) => l.Count < 2 ? 99 : l.Select((a, i) => l.Skip(i + 1).Select(b => Off(a, b)).DefaultIfEmpty(99).Min()).Min();
            List<double[]> room = c.Castle.Room(foot, 90, 1.52, p => true);
            Check.That("a lane 6 m wide: 90 men find room to wait in it, one block behind the other", room.Count == 90 && room.All(p => c.Castle.Floor(p[0], p[1], p[2]) == 0), room.Count + " of 90");
            Check.That("in the lane they stand apart, and off the foot of the way up", Nearest(room) > 1.5 && room.All(p => Off(p, foot) > 2.9), "nearest two " + Nearest(room).ToString("0.00") + " m, nearest to the foot " + (room.Count == 0 ? 0 : room.Min(p => Off(p, foot))).ToString("0.0") + " m");
            // where forty wait already the next forty wait beyond them, and the ground isn't asked more often than it may
            List<double[]> others = c.Castle.Room(foot, 40, 1.52, p => true);
            int asks = 0;
            List<double[]> more = c.Castle.Room(foot, 40, 1.52, p => { asks++; return others.All(o => Off(o, p) > 1.4); });
            Check.That("in the lane beside others who wait: forty more find room", more.Count == 40 && more.All(p => others.All(o => Off(o, p) > 1.4)) && asks <= 3 * 40 + 100, more.Count + " of 40, " + asks + " times asked");

            // the whole line: archers on the walk, and whoever waits is in the lane
            var line = new List<double[]>();
            for (double y = -10; y <= 10; y += 0.5) line.Add(new[] { 7.0, y, 6 });
            foreach (int men in new[] { 60, 120 })
            {
                ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = line, Men = men, Shooters = men, Across = 1.52, Deep = 1.56, Look = new double[] { 1, 0 } }, c, c.Castle);
                int waits = r.Places.Count(p => p.Waits), up = r.Places.Count(p => p.Waits && c.Castle.Floor(p.X, p.Y, p.Z) != 0);
                Check.That(men + " archers along 20 m of the wall: whoever waits is in the lane, and the walk stays free", r.Why == null && waits > 0 && up == 0 && r.NoRoom == 0, r.Why ?? waits + " wait, " + up + " of them on the walk, " + r.NoRoom + " without ground");
            }
        }

        // ---------------------------------------------------------------- the way between two names

        /// <summary>The new search, asked by name: the code before had none that goes on from picture to picture.</summary>
        private static object Begin(ShapedCastle c, double[] a, double[] b) => typeof(ShapedCastle).GetMethod("Between", Any)?.Invoke(c, new object[] { a, b });
        private static T Of<T>(object route, string name) => (T)route.GetType().GetProperty(name, Any).GetValue(route);
        private static bool Work(object route, Func<bool> time) => (bool)route.GetType().GetMethod("Work", Any).Invoke(route, new object[] { time });

        private static void Ways()
        {
            MadeCastle c = MadeCastle.Square(6);
            foreach (double[][] pair in new[] { new[] { new double[] { 18, 5, 6 }, new double[] { 5, 18, 6 } }, new[] { new double[] { 18, -15, 6 }, new double[] { -15, 18, 6 } } })
            {
                double[] a = pair[0], b = pair[1];
                List<double[]> way = c.Castle.Walk(a, b);
                int off = way == null ? 0 : way.Count(p => c.Castle.Floor(p[0], p[1], p[2]) == 0);
                double leap = way == null ? 0 : Enumerable.Range(1, way.Count - 1).Select(i => Off(way[i], way[i - 1])).DefaultIfEmpty(0).Max();
                Check.That("from wall to wall: the way goes along the walk from the one to the other", way != null && way.Count > 5 && Off(way[0], a) < 2.5 && Off(way[way.Count - 1], b) < 2.5 && off == 0 && leap < 6,
                    way == null ? "none" : way.Count + " points, " + off + " off the walk, the longest step " + leap.ToString("0.0") + " m, " + Off(way[0], a).ToString("0.0") + " and " + Off(way[way.Count - 1], b).ToString("0.0") + " m from the two names; "
                    + string.Join(" ", way.Where(p => c.Castle.Floor(p[0], p[1], p[2]) == 0).Take(6).Select(p => p[0].ToString("0.0") + "," + p[1].ToString("0.0"))));
                object route = Begin(c.Castle, a, b);
                if (route == null) { Check.That("from wall to wall: the way can be looked for a little in each picture", false, "there is no such search"); continue; }
                // no time at all: it still goes on by a few steps each time it is called
                int calls = 0, most = 0, had = 0;
                for (; calls < 20000 && !Work(route, () => false); calls++) { most = Math.Max(most, Of<int>(route, "Looked") - had); had = Of<int>(route, "Looked"); }
                var slowly = Of<List<double[]>>(route, "Way");
                Check.That("from wall to wall: looked for a little in each picture it finds the same way", slowly != null && way != null && slowly.Count == way.Count && slowly.Select((p, i) => Off(p, way[i])).All(d => d < 1e-9) && most <= 64, calls + " pictures, at most " + most + " looked at in one");
            }
            // to where nobody gets on foot, and to the place one stands on
            MadeCastle cut = MadeCastle.Square(6, true);
            Check.That("to a wall nobody gets to there is no way, and the search ends", cut.Castle.Walk(new double[] { 18, 0, 6 }, new double[] { 0, -18, 6 }) == null);
            List<double[]> here = c.Castle.Walk(new double[] { 18, 0, 6 }, new double[] { 18, 0, 6 });
            Check.That("from a place to itself: one point", here != null && here.Count == 1);
        }

        /// <summary>Over a real town: as short as the search over all the ground within 400 m, and a small part of its work.</summary>
        private static void Town()
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            string folder = new[] { "SandBoxCore", "SandBox", "Native" }.Select(m => Path.Combine(game, "Modules", m, "SceneObj", "sturgia_town_a")).FirstOrDefault(Directory.Exists);
            if (folder == null) { Console.WriteLine("        no map sturgia_town_a here: ways over a town are left out"); return; }
            ShapedCastle c = ShapedCastle.Read(folder, "level_3 siege", new[] { 28, 71, 81, 91 }, out string fault);
            if (c == null) { Check.That("the town can be read", false, fault); return; }
            // walls and towers' floors on a grid of 12 m
            var walls = new List<double[]>();
            for (double x = 640; x < 900; x += 12)
                for (double y = 690; y < 940; y += 12)
                    for (double z = 150; z > -30; z -= 2.4)
                    {
                        int i = c.Near(x, y, z, 1.2);
                        if (i < 0 || !c.IsFloor(i)) continue;
                        walls.Add(c.Place(i));
                        break;
                    }
            long before = 0, now = 0;
            int ways = 0, longer = 0, none = 0;
            double slowest = 0, old = 0;
            string worst = "";
            for (int k = 0; k < walls.Count && ways < 12; k++)
            {
                double[] a = walls[k], b = walls[(k * 7 + walls.Count / 2) % walls.Count];
                int from = c.Start(a[0], a[1], a[2]), to = c.Start(b[0], b[1], b[2]);
                if (from < 0 || to < 0 || c.Part(from) != c.Part(to) || Off(a, b) < 20) continue;
                var t = Stopwatch.StartNew();
                ShapedWays all = c.From(a[0], a[1], a[2], 400);
                List<int> back = all.Back(to);
                double one = t.Elapsed.TotalMilliseconds;
                if (back == null) continue;
                ways++;
                before += all.All.Count();
                old = Math.Max(old, one);
                object route = Begin(c, a, b);
                if (route == null) { now += all.All.Count(); continue; }
                t.Restart();
                Work(route, () => true);
                slowest = Math.Max(slowest, t.Elapsed.TotalMilliseconds);
                now += Of<int>(route, "Looked");
                if (Of<List<double[]>>(route, "Way") == null) none++;
                else if (Of<double>(route, "Metres") > all.To(to) * 1.05 + 1) { longer++; worst += ", " + Of<double>(route, "Metres").ToString("0") + " instead of " + all.To(to).ToString("0") + " m"; }
            }
            Check.That("ways from wall to wall over a town: at most a fifth of the ground is looked at that was before", ways >= 6 && now * 5 <= before, ways + " ways, " + now + " knots and cells instead of " + before + "; the slowest " + slowest.ToString("0.0") + " ms instead of " + old.ToString("0.0") + " ms");
            Check.That("ways from wall to wall over a town: each is found, and as short as over all the ground", ways >= 6 && none == 0 && longer == 0, none + " not found, " + longer + " longer" + worst);
        }

        // ---------------------------------------------------------------- the light ones

        private static void Towers()
        {
            foreach (double r in new[] { 1.6, 2.4, 3.2, 5 })
            {
                double Far(double x, double y) => Math.Sqrt(x * x + y * y);
                var c = new MadeCastle(50, (x, y) => Far(x, y) < r ? 8 : Far(x, y) > r + 0.8 ? 0 : double.NaN, (x, y) => Far(x, y) < r + 0.4, new List<double[]>());
                List<double[]> edge = c.Castle.Outer(0, 0, 8);
                double length = edge == null ? 0 : Enumerable.Range(1, edge.Count - 1).Sum(i => Off(edge[i], edge[i - 1]));
                int quarters = edge == null ? 0 : edge.Select(p => (p[0] > 0 ? 1 : 0) + (p[1] > 0 ? 2 : 0)).Distinct().Count();
                Check.That("a round tower " + 2 * r + " m wide: its edge goes all the way round", quarters == 4 && length > 0.7 * 2 * Math.PI * (r - 0.65), quarters + " quarters, " + length.ToString("0.0") + " m");
            }
        }

        /// <summary>
        /// A platform 16 m square nobody gets down from, and a line that runs from its edge straight inwards, so that the men look along it. Behind it the ground lies to both sides, not only in one row. Beside
        /// the front and before it nobody waits: across a walk there is nothing else, and then men have no place.
        /// </summary>
        private static void Across()
        {
            var c = new MadeCastle(50, (x, y) => Math.Abs(x) < 8 && Math.Abs(y) < 8 ? 6 : Math.Abs(x) > 8.4 || Math.Abs(y) > 8.4 ? 0 : double.NaN, (x, y) => Math.Abs(x) < 8.2 && Math.Abs(y) < 8.2, new[] { new[] { -8.0, -8, 0, 8, 8, 5.95 } });
            var line = new List<double[]>();
            for (double y = -7.6; y < -4.4; y += 0.4) line.Add(new[] { 0.2, y, 6 });
            ShapedResult r = ShapedLine.Plan(new ShapedAsk { Line = line, Men = 40, Shooters = 0, Across = 1.52, Deep = 1.56, Look = new double[] { 0, -1 } }, c, c.Castle);
            int aside = r.Places.Count(p => Math.Abs(p.X) > 3);
            Check.That("a line from a platform's edge straight inwards: whoever has no place along it finds ground behind it, to both sides", r.Why == null && r.NoRoom == 0 && r.Places.Count >= 40 && aside > 5, r.Why ?? r.Places.Count + " places for 40, " + r.NoRoom + " without ground, " + aside + " more than 3 m aside");
        }

        /// <summary>A line from a wall over open ground, a thousand men, and three hundred of them fallen.</summary>
        private static void Thousand()
        {
            var places = new List<ShapedPlace> { new ShapedPlace { X = -5, Y = 0, Z = 6, Floor = 3, Station = 0, View = 0.2 } };
            for (int row = 0; row < 4; row++) for (int i = 0; i < 250; i++) places.Add(new ShapedPlace { X = i * 0.76, Y = -row * 0.9, Fy = 1, Row = row, Along = i * 0.76 });
            var chance = new Random(9);
            List<int> has = Enumerable.Range(0, places.Count).OrderBy(i => chance.Next()).Take(701).OrderBy(i => i).ToList();
            List<double[]> men = has.Select(i => new[] { places[i].X, places[i].Y, places[i].Z }).ToList();
            List<bool> bows = has.Select(i => i % 3 == 0).ToList();
            double least = double.MaxValue;
            for (int i = 0; i < 12; i++) { var t = Stopwatch.StartNew(); ShapedSeats.Keep(places, men, bows, has); least = Math.Min(least, t.Elapsed.TotalMilliseconds); }
            Check.That("a look at seven hundred men with three hundred gaps is over in time", least < 2, least.ToString("0.00") + " ms");
            int looks = 0;
            for (; looks < 200; looks++) { int[] next = ShapedSeats.Keep(places, men, bows, has); if (next.SequenceEqual(has)) break; has = next.ToList(); }
            Check.That("look by look the gaps close, and then all is quiet", looks < 200 && Enumerable.Range(1, 250).All(p => has.Contains(p)), looks + " looks");
        }
    }
}
