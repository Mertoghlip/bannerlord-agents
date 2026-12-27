using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>
    /// Over which edge the archers of a line stand (contract battle-shaped, section 2): on a wall between two courts all over the same one, along the middle of a wide walk where I look, and always at the edge,
    /// never behind it. And a roof no way leads to, where it is wider than the wall, or the walk under it is cut off as well. The castles are made as a real map has them (section 1): the yard, the walk and the
    /// stair up to it carry the mark of the inside, the field doesn't.
    /// </summary>
    internal static class OneEdgeChecks
    {
        internal static void All()
        {
            TwoCourts();
            Wide();
            AtTheEdge();
            Roofs();
        }

        private static List<double[]> Line(double z, params double[] way)
        {
            var l = new List<double[]>();
            for (int i = 0; i + 1 < way.Length; i += 2) l.Add(new[] { way[i], way[i + 1], z });
            return l;
        }

        /// <summary>A walk from south to north, 80 m long, 8 m up and so wide, its west edge at 0. At its south end, along its west side, a stair leads up to it from the yard.</summary>
        private static MadeCastle Walk(double wide, Func<double, double, bool> inside, double half = 56) => new MadeCastle(half, (x, y) => Ground(wide, x, y), inside, new double[0][], null, null);

        /// <summary>The heights of the ground there: the walk, the stair beside it, else yard and field with a strip of wall between them and the walk. The stair climbs half a metre on each.</summary>
        private static double[] Ground(double wide, double x, double y)
        {
            if (Math.Abs(y) < 40 && x > 0 && x < wide) return new double[] { 8 };
            if (x > -1.6 && x < 0 && y > -38 && y < -21) return new[] { Math.Min(8, (y + 38) * 0.5) };
            return x < -0.4 || x > wide + 0.4 || Math.Abs(y) > 40.4 ? new double[] { 0 } : new double[0];
        }

        private static ShapedAsk Ask(int men, int shooters, List<double[]> line, double[] look, string edge = null) => new ShapedAsk { Line = line, Men = men, Shooters = shooters, Across = 1.52, Deep = 1.56, Look = look, Edge = edge };

        /// <summary>Whoever stands at the front, or shoots, and isn't right; null: all are, and at least so many are there.</summary>
        private static string Wrong(ShapedResult r, int least, Func<ShapedPlace, bool> right)
        {
            List<ShapedPlace> men = r.Places.Where(p => p.Row == 0 && !p.Waits).ToList(), bad = men.Where(p => !right(p)).ToList();
            return r.Why ?? (men.Count < least ? "only " + men.Count + " stand at the front" : bad.Count == 0 ? null : bad.Count + " of " + men.Count + ", so one at " + bad[0].X.ToString("0.0") + " " + bad[0].Y.ToString("0.0") + " " + bad[0].Z.ToString("0.0")
                + " who looks to " + bad[0].Fx.ToString("0.0") + " " + bad[0].Fy.ToString("0.0"));
        }

        // ---------------------------------------------------------------- the same ground on both sides

        private static void TwoCourts()
        {
            // the field begins far off: whoever looks over either edge looks into a court
            MadeCastle c = Walk(3.2, (x, y) => Math.Abs(x) < 52 && Math.Abs(y) < 52, 64);
            foreach (int look in new[] { 1, -1 })
                foreach (bool back in new[] { false, true })
                {
                    var line = new List<double[]>();
                    for (double y = -10; y <= 10.01; y += 0.5) line.Add(new[] { 1.6 + 0.1 * Math.Sin(2 * y), y, 8 });
                    if (back) line.Reverse();
                    string no = Wrong(ShapedLine.Plan(Ask(16, 16, line, new[] { look, 0.2 }), c, c.Castle), 12, p => p.Fx * look > 0.3 && (p.X - 1.6) * look > 0);
                    Check.That("archers on a wall between two courts, I look " + (look > 0 ? "east" : "west") + (back ? ", drawn from the other end" : "") + ": all stand over that edge", no == null, no);
                }
        }

        // ---------------------------------------------------------------- the middle of a wide walk

        private static void Wide()
        {
            foreach (double wide in new[] { 6.0, 10 })
            {
                MadeCastle c = Walk(wide, (x, y) => x < wide + 0.2);
                foreach (int look in new[] { 1, -1 })
                {
                    string no = Wrong(ShapedLine.Plan(Ask(12, 12, Line(8, wide / 2, -10, wide / 2, 10), new[] { look, 0.1 }), c, c.Castle), 10, p => p.Fx * look > 0.3 && (look > 0 ? p.X > wide - 1.9 : p.X < 1.9));
                    Check.That("archers along the middle of a walk " + wide + " m wide, I look " + (look > 0 ? "out" : "into the yard") + ": they stand at that edge", no == null, no);
                }
            }
        }

        // ---------------------------------------------------------------- at the edge

        /// <summary>More archers than fit at the edge: the others stand in the row behind them or wait, and nobody has his place at the other side of the walk.</summary>
        private static void AtTheEdge()
        {
            MadeCastle c = Walk(3.6, (x, y) => x < 3.8);
            foreach (string edge in new[] { null, "outer" })
            {
                double x = edge == null ? 1.8 : 0.6;
                string no = Wrong(ShapedLine.Plan(Ask(30, 30, Line(8, x, -5, x, 5), new double[] { 1, 0 }, edge), c, c.Castle), 5, p => p.X > 3.6 - 1.9 && p.Fx > 0.3);
                Check.That("thirty archers along ten metres of a narrow walk, " + (edge == null ? "drawn along its middle" : "\"outer\" said at its inner edge") + ": whoever shoots stands at the parapet", no == null, no);
            }
        }

        // ---------------------------------------------------------------- roofs

        private static void Roofs()
        {
            // over ten metres of the walk a roof 4 m higher; from: how far west it reaches; up: the stair is there
            MadeCastle Roofed(double from, bool up)
            {
                double[] Floors(double x, double y)
                {
                    double[] on = !up && x > -1.6 && x < 0 && y > -38 && y < -21 ? new double[] { 0 } : Ground(3.2, x, y);
                    return Math.Abs(y) < 5 && x > from && x < 3.2 ? on.Concat(new double[] { 12 }).ToArray() : on;
                }
                return new MadeCastle(56, Floors, (x, y) => x < 3.4, new double[0][], null, null);
            }
            void On(string what, MadeCastle c, double x)
            {
                foreach (int shooters in new[] { 0, 6 })
                {
                    string no = Wrong(ShapedLine.Plan(Ask(6, shooters, Line(12, x, -4.5, x, 4.5), new double[] { 1, 0 }), c, c.Castle), 4, p => Math.Abs(p.Z - 8) < 1 && p.X > -0.1);
                    Check.That("a line on a roof no way leads to, " + what + ", " + (shooters > 0 ? "archers" : "foot soldiers") + ": they stand on the walk under it", no == null, no);
                }
            }
            On("right over the walk", Roofed(0, true), 2.2);
            MadeCastle over = Roofed(-2.8, true);
            On("where it reaches out over the yard", over, -1.2);
            On("the walk cut off as well", Roofed(0, false), 2.2);
            string at = Wrong(ShapedScatter.Plan(-1.2, 0, 12, 8, 8, 12, over, over.Castle), 6, p => Math.Abs(p.Z - 8) < 1);
            Check.That("scattered there: they go to the shooting places on the walk", at == null, at);
            // a wall without any way up, and no roof there: whoever points at it means it
            MadeCastle alone = Roofed(0, false);
            string stays = Wrong(ShapedLine.Plan(Ask(6, 0, Line(8, 2.2, 8, 2.2, 24), new double[] { 1, 0 }), alone, alone.Castle), 4, p => Math.Abs(p.Z - 8) < 1);
            Check.That("a wall is no roof: they stand on it", stays == null, stays);
        }
    }
}
