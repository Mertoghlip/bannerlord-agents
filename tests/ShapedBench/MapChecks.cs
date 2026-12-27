using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BannerlordAgents.Battle;
using BannerlordAgents.Common;
using TaleWorlds.MountAndBlade;

namespace ShapedBench
{
    /// <summary>
    /// What is a floor, which floors are one, where men wait and who goes where, on castle maps out of the game's own files (battle-shaped.not-a-hillside, who-waits-comes, too-many,
    /// first-goes-farthest). A map that isn't installed is passed over. Sight lines aren't looked at here: every place at an edge counts as a shooting place.
    /// </summary>
    internal static class MapChecks
    {
        private sealed class Map : IShapedGround
        {
            internal ShapedCastle Castle;
            internal CastleCells Cells;
            internal int[] Floor;
            internal bool[] Stair;

            private static T Of<T>(object o, string field) => (T)o.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(o);

            internal static Map Read(string scene, string levels, params int[] closed)
            {
                string game = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(typeof(Mission).Assembly.Location)));
                string folder = new[] { "SandBox", "SandBoxCore", "TAOM_Map", "TAOM" }.Select(m => Path.Combine(game, "Modules", m, "SceneObj", scene)).FirstOrDefault(Directory.Exists);
                if (folder == null) { Console.WriteLine("        " + scene + " isn't installed: passed over"); return null; }
                ShapedCastle c = ShapedCastle.Read(folder, levels, closed, out string fault);
                Check.That(scene + ": the castle can be read", c != null, fault);
                return c == null ? null : new Map { Castle = c, Cells = Of<CastleCells>(c, "_c"), Floor = Of<int[]>(c, "_floor"), Stair = Of<bool[]>(c, "_stair") };
            }

            public bool Stand(double x, double y, double near, out double z) { int i = Castle.Near(x, y, near, 1.2); z = i < 0 ? 0 : Cells.Z[i]; return i >= 0 && Cells.Clear[i] >= 0.25; }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) => true;
            public bool Held(double x, double y, double z) => false;

            /// <summary>The highest ground here, as the cursor would hit it.</summary>
            internal double[] Top(double x, double y) { for (double z = 400; z > -50; z--) { int i = Castle.Near(x, y, z, 0.6); if (i >= 0) return new[] { x, y, (double)Cells.Z[i] }; } return new[] { x, y, 0 }; }
        }

        internal static void All()
        {
            Hillside();
            Numbers();
        }

        private static void Hillside()
        {
            Map m = Map.Read("sturgia_castle_siege_001", "level_3 siege", 28, 71, 81, 91);
            if (m == null) return;
            // a line over a bare slope inside, and archers among the men
            List<double[]> line = new[] { new[] { 532.4, 732.6 }, new[] { 541.7, 707 }, new[] { 558.7, 692.3 }, new[] { 562.1, 684.9 } }.Select(p => m.Top(p[0], p[1])).ToList();
            int on = 0, floor = 0;
            for (int i = 0; i + 1 < line.Count; i++)
                for (double t = 0; t < 1; t += 0.05)
                {
                    double[] p = m.Top(line[i][0] + (line[i + 1][0] - line[i][0]) * t, line[i][1] + (line[i + 1][1] - line[i][1]) * t);
                    on++;
                    if (m.Castle.Floor(p[0], p[1], p[2]) != 0) floor++;
                }
            Check.That("a bare hillside is no floor", floor * 5 < on, floor + " of " + on + " points");
            int marks = m.Cells.Marks.Count, own = 0;
            m.Castle.Work(m, () => true);
            foreach (double[] k in m.Cells.Marks) if (m.Castle.Stations.Any(s => Math.Abs(s.X - k[0]) < 0.01 && Math.Abs(s.Y - k[1]) < 0.01)) own++;
            Check.That("sturgia_castle_siege_001: places the map marks for archers are shooting places at their own points", marks > 0 && own > 0, own + " of " + marks);
            Rooms(m, "sturgia_castle_siege_001");
            Way(m, "sturgia_castle_siege_001");
        }

        /// <summary>A floor's number holds for one walk: what lies over itself, or hangs together only by a stair, has two.</summary>
        private static void Numbers()
        {
            Map m = Map.Read("taom_rohan_castle_helms_deep_forceatmo", "level_3 siege");
            if (m == null) return;
            int over = 0;
            for (int c = 0; c + 1 < m.Cells.First.Length; c++)
                for (int a = m.Cells.First[c]; a < m.Cells.First[c + 1]; a++)
                    for (int b = a + 1; b < m.Cells.First[c + 1]; b++) if (m.Floor[a] != 0 && m.Floor[a] == m.Floor[b] && Math.Abs(m.Cells.Z[a] - m.Cells.Z[b]) > 2) over++;
            Check.That("no floor has the number of another one above it", over == 0, (over * 0.16).ToString("0.0") + " m2");
        }

        /// <summary>Room to wait below, also where others wait already.</summary>
        private static void Rooms(Map m, string name)
        {
            m.Castle.Work(m, () => true);
            int asks = 0, twice = 0, close = 0, outside = 0, none = 0, found = 0;
            IReadOnlyList<ShapedCastle.Station> all = m.Castle.Stations;
            for (int k = 0; k < all.Count; k += Math.Max(1, all.Count / 8))
            {
                double[] foot = m.Castle.Below(all[k].X, all[k].Y, all[k].Z);
                if (foot == null) { none++; continue; }
                int at = m.Castle.Near(foot[0], foot[1], foot[2], 1);
                if (m.Cells.Digit[at] != 1) outside++;
                List<double[]> others = m.Castle.Room(foot, 90, 1.52, p => true);
                var asked = new HashSet<string>();
                int n = 0;
                List<double[]> room = m.Castle.Room(foot, 100, 1.52, p =>
                {
                    n++;
                    asked.Add(p[0].ToString("0.00") + " " + p[1].ToString("0.00"));
                    return others.All(o => (o[0] - p[0]) * (o[0] - p[0]) + (o[1] - p[1]) * (o[1] - p[1]) > 0.7);
                });
                asks = Math.Max(asks, n);
                twice = Math.Max(twice, n - 2 * asked.Count);
                close += room.Concat(others).Count(p => (p[0] - foot[0]) * (p[0] - foot[0]) + (p[1] - foot[1]) * (p[1] - foot[1]) < 8.9);
                found += room.Count;
            }
            foreach (ShapedCastle.Station s in all) if (m.Castle.Below(s.X, s.Y, s.Z) == null) none++;
            Check.That(name + ": from every shooting place one comes down to ground inside", none == 0 && outside == 0, none + " lead nowhere, " + outside + " to other ground");
            Check.That(name + ": the search for room to wait asks the ground no more than 400 times for 100 men", asks <= 400 && twice <= 0, asks + " times");
            Check.That(name + ": the foot of the way up stays free, and there is room beside others who wait", close == 0 && found > 0, close + " too close, room for " + found);
        }

        /// <summary>Men in the yard go up onto a wall; their ways on foot are the map's own.</summary>
        private static void Way(Map m, string name)
        {
            IReadOnlyList<ShapedCastle.Station> all = m.Castle.Stations;
            int before = 0, men = 0, slow = 0;
            foreach (int k in new[] { all.Count / 5, all.Count / 2, all.Count * 4 / 5 })
            {
                ShapedResult r = ShapedScatter.Plan(all[k].X, all[k].Y, all[k].Z, 24, 24, 80, m, m.Castle);
                double[] foot = m.Castle.Below(all[k].X, all[k].Y, all[k].Z);
                if (r.Why != null || foot == null) continue;
                List<double[]> yard = m.Castle.Room(foot, r.Places.Count, 1, p => true);
                if (yard.Count < r.Places.Count) continue;
                var t = System.Diagnostics.Stopwatch.StartNew();
                int[] who = ShapedOrder.Who(r.Places, yard, yard.Select(p => true).ToList(), m.Castle);
                slow = Math.Max(slow, (int)t.ElapsedMilliseconds);
                Check.That(name + ": each man in the yard has his own place on the wall", who.All(p => p >= 0) && who.Distinct().Count() == who.Length);
                var ways = who.Select(p => m.Castle.From(r.Places[p].X, r.Places[p].Y, r.Places[p].Z, 200)).ToList();
                double To(int man, int a) => ways[a].To(m.Castle.Start(yard[man][0], yard[man][1], yard[man][2]));
                for (int b = 0; b < who.Length; b++, men++)
                {
                    List<int> path = ways[b].Back(m.Castle.Start(yard[b][0], yard[b][1], yard[b][2]));
                    if (path == null) continue;
                    double whole = To(b, b);
                    for (int a = 0; a < who.Length; a++)
                    {
                        ShapedPlace p = r.Places[who[a]];
                        int at = a == b ? -1 : path.FindIndex(c => { double[] q = m.Castle.Place(c); return (q[0] - p.X) * (q[0] - p.X) + (q[1] - p.Y) * (q[1] - p.Y) < 0.16 && Math.Abs(q[2] - p.Z) < 1; });
                        if (at < 0 || To(a, a) >= whole - ways[b].To(path[at]) - 1) continue;
                        before++;
                        break;
                    }
                }
            }
            Check.That(name + ": hardly anybody from the yard has to pass a man who stands already", before * 20 <= men, before + " of " + men + "; shared out in " + slow + " ms at most");
        }
    }
}
