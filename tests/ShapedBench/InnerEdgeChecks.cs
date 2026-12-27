using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>
    /// A line drawn nearer to the side of a wall that faces the castle is filled there first, with men who look inward (battle-shaped.nearer-edge, my words of Dec 26, 2026). The blind checks found on
    /// Dec 27 that archers got no place over the yard when nobody had asked the castle for those beside the line before. So nothing is asked here before the plan.
    /// </summary>
    internal static class InnerEdgeChecks
    {
        internal static void All() { Square(); Others(); Map(); }

        private static ShapedAsk Ask(List<double[]> line, int men, int shooters, double across) => new ShapedAsk { Line = line, Men = men, Shooters = shooters, Across = across, Deep = 1.56, Look = new double[] { 1, 0.2 } };

        /// <summary>Four equal walls, their walk 3.6 m broad: a line right beside the inner edge on each, from either end, and one beside the outer edge.</summary>
        private static void Square()
        {
            const int Men = 5;                                         // so few that the inner edge has a shooting place for each: more than it holds go to the outer one, and that is right
            foreach (int shooters in new[] { Men, 0 })
            {
                var wrong = new List<string>();
                int stations = 0;
                for (int q = 0; q < 4; q++)
                    foreach (bool back in new[] { false, true })
                    {
                        MadeCastle c = MadeCastle.Square(6);          // its stairs lead up to walls of this height
                        List<double[]> Line(double x) { var l = new List<double[]>(); for (double y = 6.4; y < 14.5; y += 0.5) { double[] p = MadeCastle.Turned(x, y, q); l.Add(new[] { p[0], p[1], 6 }); } if (back) l.Reverse(); return l; }
                        double[] outward = MadeCastle.Turned(1, 0, q);
                        foreach (double x in new[] { 16.4, 19.2 })
                        {
                            ShapedResult r = ShapedLine.Plan(Ask(Line(x), Men, shooters, 1), c, c.Castle);
                            double to = x < 18 ? -1 : 1;
                            int aside = r.Places.Count(p => (p.Fx * outward[0] + p.Fy * outward[1]) * to < 0.5), here = r.Places.Count(p => Math.Abs(p.X * outward[0] + p.Y * outward[1] - x) < 1);
                            if (x < 18) stations += r.Places.Count(p => p.Station >= 0 && c.Castle.Stations[p.Station].Inside);
                            if (r.Why != null || r.Places.Count < Men || aside > 0 || here < Men) wrong.Add("wall " + q + (back ? ", drawn back" : "") + ", " + (x < 18 ? "inner" : "outer") + " edge: " + (r.Why ?? r.Places.Count + " places, " + here + " at that edge, " + aside + " look elsewhere"));
                        }
                    }
                Check.That((shooters > 0 ? "archers" : "infantry") + " along either edge of four walls: beside the inner one they stand there and look into the yard, beside the outer one out", wrong.Count == 0 && (shooters == 0 || stations == 8 * Men), stations + " shooting places over the yard" + (wrong.Count > 0 ? "; " + string.Join("; ", wrong.Take(4)) : ""));
            }
        }

        /// <summary>
        /// While my line takes several pictures somebody else plans one: what is wanted beside his line keeps its turn and isn't answered by my drawing's memory, which says no to everything once the
        /// picture's time is up. Each place is looked at only once in a battle.
        /// </summary>
        private static void Others()
        {
            List<double[]> Line(int q) { var l = new List<double[]>(); for (double y = 6.4; y < 14.5; y += 0.5) { double[] p = MadeCastle.Turned(16.4, y, q); l.Add(new[] { p[0], p[1], 6 }); } return l; }
            int There(MadeCastle c, int q) { double[] o = MadeCastle.Turned(1, 0, q); return c.Castle.Stations.Count(s => s.Inside && s.X * o[0] + s.Y * o[1] > 16); }
            MadeCastle alone = MadeCastle.Square(6), both = MadeCastle.Square(6);
            alone.Castle.Want(Line(0));
            alone.Castle.Work(alone, () => true);
            both.Castle.Want(Line(0));
            var mine = new ShapedMemory(both);
            mine.Turn(() => false);
            try { ShapedLine.Plan(Ask(Line(1), 5, 5, 1), mine, both.Castle); } catch (Exception) { }          // broken off when its time is up: what matters is what it leaves behind
            both.Castle.Work(both, () => true);
            Check.That("another line's places over the yard keep their turn while I draw mine: none of them is lost", There(alone, 0) > 5 && There(both, 0) == There(alone, 0), There(both, 0) + " of " + There(alone, 0));
        }

        /// <summary>
        /// On a real town's walls: straight lines right beside the inner edge, where the walk goes on straight so far. Not near a gate: nothing hides anything in this ground, so archers there would see the
        /// ground before the gate right through the wall, and such places come first on either edge.
        /// </summary>
        private static void Map()
        {
            WallLineChecks.Walls g = WallLineChecks.Real();
            if (g == null) return;
            int lines = 0, outward = 0, inward = 0, bad = 0, tried = 0, stations = 0;
            string first = null;
            foreach (ShapedCastle.Station s in g.C.Stations.Where(s => !s.Inside).ToList())
            {
                if (s.Number % 3 != 0 || g.C.Gates.Any(q => (q[0] - s.X) * (q[0] - s.X) + (q[1] - s.Y) * (q[1] - s.Y) < 50 * 50) || !g.C.Edge(s.X, s.Y, s.Z, true, out double ix, out double iy, out double metres) || metres < 1.6 || metres > 6) continue;
                tried++;
                double x = s.X + ix * (metres - 0.6), y = s.Y + iy * (metres - 0.6);
                var line = new List<double[]>();
                for (double t = -4; t <= 4.01; t += 0.5)
                {
                    double px = x - iy * t, py = y + ix * t;
                    if (g.C.Floor(px, py, s.Z) != s.Floor || !g.C.Edge(px, py, s.Z, true, out double jx, out double jy, out double near) || near > 1.4 || jx * ix + jy * iy < 0.8 || g.C.Edge(px, py, s.Z, false, out double _, out double _, out double far) && far < near + 0.6) { if (line.Count >= 12) break; line.Clear(); continue; }
                    line.Add(new[] { px, py, s.Z });
                }
                if (line.Count < 12 || lines >= 60) continue;          // 5.5 m and more
                lines++;
                ShapedResult r = ShapedLine.Plan(Ask(line, 3, 3, 1), g, g.C);
                int o = r.Places.Count(p => p.Fx * ix + p.Fy * iy < 0);
                outward += o;
                stations += r.Places.Count(p => p.Station >= 0 && g.C.Stations[p.Station].Inside);
                inward += r.Places.Count - o;
                if (o * 2 <= r.Places.Count && r.Why == null) continue;
                bad++;
                string Edges(double[] q) => (g.C.Edge(q[0], q[1], q[2], true, out double _, out double _, out double n) ? n.ToString("0.0") : "-") + "/" + (g.C.Edge(q[0], q[1], q[2], false, out double _, out double _, out double f) ? f.ToString("0.0") : "-");
                var close = new List<ShapedCastle.Station>();
                foreach (double[] q in line) foreach (ShapedCastle.Station t in g.C.Stations) if (t.Inside && Math.Abs(t.Z - q[2]) < 1 && (t.X - q[0]) * (t.X - q[0]) + (t.Y - q[1]) * (t.Y - q[1]) < 2.25 && !close.Contains(t)) close.Add(t);
                Console.WriteLine("        " + s.X.ToString("0.0") + " " + s.Y.ToString("0.0") + " " + s.Z.ToString("0.0") + ", inwards " + ix.ToString("0.0") + " " + iy.ToString("0.0") + ", " + line.Count + " points from " + line[0][0].ToString("0.0") + " " + line[0][1].ToString("0.0") + "; metres to the inner and the outer edge " + string.Join(" ", line.Select(Edges)) + "; over the yard beside it: "
                    + string.Join(" ", close.Select(t => t.X.ToString("0.0") + "," + t.Y.ToString("0.0") + ":" + t.Sees.Count + "/" + t.Field)) + "; sent to " + string.Join(" ", r.Places.Select(p => p.X.ToString("0.0") + "," + p.Y.ToString("0.0") + (p.Station < 0 ? " none" : g.C.Stations[p.Station].Inside ? " in" : " out") + " v" + p.View.ToString("0.00"))));
                first = first ?? s.X.ToString("0") + " " + s.Y.ToString("0") + " " + s.Z.ToString("0") + ": " + (r.Why ?? o + " of " + r.Places.Count + " look out");
            }
            Check.That("lines beside the inner edge of a real town's walls: the archers look into it", lines >= 8 && bad == 0 && outward == 0 && stations == inward, lines + " lines of " + tried + " places with an inner edge, " + inward + " men look in, " + stations + " of them at shooting places, " + outward + " out" + (bad > 0 ? "; " + bad + " lines look out, so at " + first : ""));
        }
    }
}
