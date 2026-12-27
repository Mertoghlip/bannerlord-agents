using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Battle;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using Shape = TaleWorlds.MountAndBlade.ArrangementOrder.ArrangementOrderEnum;

namespace ShapedBench
{
    /// <summary>
    /// Which floor and which edge of a wall is meant (contract battle-shaped, section 2): a roof nobody gets onto means the floor under it; an edge that is said gets the line; half a metre decides which
    /// edge is the nearer one; and an opening in a tower's floor is no edge over the field.
    /// </summary>
    internal static class WallEdgeChecks
    {
        internal static void All()
        {
            Roof();
            Nearer();
            Bank();
            Towers();
            Court();
            Opening();
            Said();
            MadeBattle.Ready();
            try { Ordered(); Mine(); }
            finally { MadeBattle.Over(); }
        }

        private static List<double[]> Line(double z, params double[] way)
        {
            var l = new List<double[]>();
            for (int i = 0; i + 1 < way.Length; i += 2) l.Add(new[] { way[i], way[i + 1], z });
            return l;
        }

        private static ShapedAsk Ask(int men, List<double[]> line, double[] look, int shooters = 0, string edge = null, double across = 1.52) => new ShapedAsk { Line = line, Men = men, Shooters = shooters, Across = across, Deep = across > 1 ? 1.56 : 0.76, Look = look, Edge = edge };

        /// <summary>Whoever of them isn't where he should be, or doesn't look there; null: all are, and somebody is there.</summary>
        private static string Wrong(ShapedResult r, Func<ShapedPlace, bool> right)
        {
            List<ShapedPlace> men = r.Places.Where(p => !p.Waits).ToList(), bad = men.Where(p => !right(p)).ToList();
            return r.Why ?? (men.Count == 0 ? "nobody stands there" : bad.Count == 0 ? null : bad.Count + " of " + men.Count + ", so one at " + At(bad[0]) + " who looks to " + bad[0].Fx.ToString("0.0") + " " + bad[0].Fy.ToString("0.0"));
        }

        private static string At(ShapedPlace p) => p.X.ToString("0.0") + " " + p.Y.ToString("0.0") + " " + p.Z.ToString("0.0");

        // ---------------------------------------------------------------- a roof

        /// <summary>
        /// A walk 8 m up from south to north, the yard to its west and the field to its east, and over ten metres of it a roof 4 m higher. open: a way leads up there as well. To the walk one gets on foot: the
        /// map marks a place for an archer on it.
        /// </summary>
        private static MadeCastle Roofed(bool open)
        {
            double[] Floors(double x, double y)
            {
                if (Math.Abs(y) < 20 && x > 0 && x < 3.2) return Math.Abs(y) < 5 ? new double[] { 8, 12 } : new double[] { 8 };
                return x < -0.4 || x > 3.6 || Math.Abs(y) > 20.4 ? new double[] { 0 } : new double[0];
            }
            var marks = new List<double[]> { new[] { 1.6, -10, 8, 1, 0 } };
            if (open) marks.Add(new[] { 1.6, 0, 12, 1, 0 });
            return new MadeCastle(48, Floors, (x, y) => x < 3.4, new double[0][], null, marks);
        }

        private static void Roof()
        {
            MadeCastle c = Roofed(false), up = Roofed(true);
            foreach (KeyValuePair<string, List<double[]>> l in new Dictionary<string, List<double[]>>
            {
                ["along the roof"] = Line(12, 2.2, -4.5, 2.2, 4.5),
                ["from the roof onto the walk behind it"] = Line(12, 2.2, -4.5, 2.2, 4.5).Concat(Line(8, 2.2, 5.5, 2.2, 14)).ToList()
            })
            {
                string no = Wrong(ShapedLine.Plan(Ask(6, l.Value, new double[] { 1, 0 }), c, c.Castle), p => Math.Abs(p.Z - 8) < 1);
                Check.That("a line drawn " + l.Key + ", onto which no way leads: they stand on the walk under it", no == null, no);
            }
            string there = Wrong(ShapedLine.Plan(Ask(6, Line(12, 2.2, -4.5, 2.2, 4.5), new double[] { 1, 0 }), up, up.Castle), p => Math.Abs(p.Z - 12) < 1);
            Check.That("where a way leads up to it, they stand on the roof", there == null, there);
            string below = Wrong(ShapedScatter.Plan(1.6, 0, 12, 8, 8, 12, c, c.Castle), p => Math.Abs(p.Z - 8) < 1);
            Check.That("scattered at the roof: they go to the shooting places on the walk", below == null, below);
        }

        // ---------------------------------------------------------------- the nearer edge

        /// <summary>A castle of one height for each point, in which the map marks a place for an archer here: so one gets up to that wall (battle-shaped.roof).</summary>
        private static MadeCastle Marked(double half, Func<double, double, double> floor, Func<double, double, bool> inside, double x, double y, double z)
            => new MadeCastle(half, (u, v) => { double h = floor(u, v); return double.IsNaN(h) ? new double[0] : new[] { h }; }, inside, new double[0][], null, new[] { new[] { x, y, z, 1, 0 } });

        /// <summary>A walk 3.2 m wide: less than half a metre nearer my look decides, from half a metre on the edge.</summary>
        private static void Nearer()
        {
            MadeCastle c = Marked(48, (x, y) => Math.Abs(y) < 30 && x > 0 && x < 3.2 ? 8 : x < -0.4 || x > 3.6 || Math.Abs(y) > 30.4 ? 0 : double.NaN, (x, y) => x < 3.4, 1.4, -25, 8);
            // so far from the middle of the walk towards the field: the one edge is twice that nearer than the other
            foreach (double off in new[] { 0.45, 0.3, 0.2, 0.1, -0.1, -0.2, -0.3, -0.45 })
                foreach (int look in new[] { 1, -1 })
                {
                    int want = Math.Abs(off) > 0.25 ? Math.Sign(off) : look;
                    string no = Wrong(ShapedLine.Plan(Ask(12, Line(8, 1.6 + off, -10, 1.6 + off, 10), new double[] { look, 0 }), c, c.Castle), p => p.Fx * want > 0.7);
                    Check.That("the edge over the " + (off > 0 ? "field " : "yard ") + (2 * Math.Abs(off)).ToString("0.0") + " m nearer, I look to the " + (look > 0 ? "field" : "yard") + ": " + (Math.Abs(off) > 0.25 ? "the edge decides" : "my look decides"), no == null, no);
                }
        }

        /// <summary>
        /// Close outside the parapet lies a bank, hardly lower than the walk, and behind it the ground falls to the field. Over a bank so near the floor seems to go on, but nobody steps across: the parapet is the
        /// edge, and as many archers stand along it as along the same wall without a bank (battle-shaped.at-the-edge).
        /// </summary>
        private static void Bank()
        {
            int Shoot(double wide, double down)
            {
                MadeCastle c = Marked(48, (x, y) => Math.Abs(y) < 30 && x > 0 && x < 3.2 ? 8 : Math.Abs(y) < 30 && x > 3.2 && x < 3.2 + wide ? 8 - down : x < -0.4 || x > 3.6 || Math.Abs(y) > 30.4 ? 0 : double.NaN, (x, y) => x < 3.2, 1.4, -25, 8);
                ShapedResult r = ShapedLine.Plan(Ask(12, Line(8, 2.8, -10, 2.8, 10), new double[] { 1, 0 }, 12), c, c.Castle);
                return r.Places.Count(p => p.Station >= 0 && p.X > 1.5 && p.Fx > 0.7);
            }
            int plain = Shoot(0, 0);
            Check.That("a parapet without a bank: the archers have their shooting places along it", plain >= 10, plain + " of 12");
            foreach (double wide in new[] { 1.0, 2 })
                foreach (double down in new[] { 1.3, 1.6, 1.9 })
                {
                    int now = Shoot(wide, down);
                    Check.That("a bank " + wide + " m wide and " + down.ToString("0.0") + " m lower right outside the parapet: as many archers have a shooting place there", now >= plain - 1, now + " instead of " + plain);
                }
        }

        /// <summary>
        /// A straight line along the outer edge of a narrow walk runs through a tower 8 m wide that stands out to the field: inside it the inner edge is the nearer one, but the line wasn't drawn nearer to it, and
        /// its men go on looking out. The same towards the yard. A line that is itself drawn over to the other edge turns its men there, in a tower too (battle-shaped.walk-widens).
        /// </summary>
        private static void Towers()
        {
            foreach (int side in new[] { 1, -1 })      // the tower stands out to the field, or to the yard
            {
                double X(double x) => side > 0 ? x : 2.4 - x;
                MadeCastle c = Marked(48, (x, y) => X(x) > 0 && X(x) < (Math.Abs(y) < 4 ? 10 : 2.4) && Math.Abs(y) < 30 ? 8 : x < (side > 0 ? -0.4 : -8) || x > (side > 0 ? 10.4 : 2.8) || Math.Abs(y) > 30.4 || Math.Abs(y) > 4.4 && (x < -0.4 || x > 2.8) ? 0 : double.NaN, (x, y) => x < 1.2 || x < 2.4 && Math.Abs(y) < 30 || side > 0 && x < 10 && Math.Abs(y) < 4, 1.2, -25, 8);
                foreach (int shooters in new[] { 12, 0 })
                    foreach (int look in new[] { 1, -1 })
                        foreach (bool back in new[] { false, true })
                        {
                            List<double[]> line = Line(8, X(1.9), -12, X(1.9), 12);
                            if (back) line.Reverse();
                            string no = Wrong(ShapedLine.Plan(Ask(12, line, new double[] { look, 0 }, shooters), c, c.Castle), p => p.Row > 0 || p.Fx * side > -0.3);
                            Check.That("a line along the edge over the " + (side > 0 ? "field" : "yard") + " through a tower on that side, " + (shooters > 0 ? "archers" : "foot soldiers") + ", I look to the " + (look > 0 ? "field" : "yard") + (back ? ", drawn from the other end" : "") + ": nobody turns to the other side", no == null, no);
                        }
                List<double[]> over = Line(8, X(1.9), -24, X(1.9), -14, X(0.5), -11, X(0.5), 10);
                string turned = Wrong(ShapedLine.Plan(Ask(14, over, new double[] { side, 0 }, 14), c, c.Castle), p => p.Row > 0 || (p.Y < -15 ? p.Fx * side > 0.3 : p.Y < -9 || p.Fx * side < 0.3));
                Check.That("a line drawn from the edge over the " + (side > 0 ? "field" : "yard") + " to the other one and on through the tower: from there on it is that one", turned == null, turned);
            }
        }

        /// <summary>
        /// Behind the wall lies the court of a gate: open field like the ground before it, and from the wall one sees the gate's own ground there. Archers go by the same side as foot soldiers: the nearer edge in
        /// the mean, and along the middle the one my look leans to (battle-shaped.one-side).
        /// </summary>
        private static void Court()
        {
            foreach (double wide in new[] { 2.8, 4.4 })
            {
                // from west to east: the yard, a wall with the inner gate that looks to the east, its court 26 m wide, the wall, the field
                double[] Floors(double x, double y)
                {
                    if (Math.Abs(y) < 30 && x > 0 && x < wide || Math.Abs(y) < 30 && x > -30 && x < -26) return new double[] { 8 };
                    return x < -30.4 || x > -25.6 && x < -0.4 || x > wide + 0.4 || Math.Abs(y) > 30.4 || Math.Abs(y) < 2 && x < 0 ? new double[] { 0 } : new double[0];
                }
                var c = new MadeCastle(60, Floors, (x, y) => x < -28 || x > 0 && x < wide && Math.Abs(y) < 30, new double[0][], new[] { new double[] { -28, 0, 0, 1, 0 } }, new[] { new[] { wide / 2, -25, 8, 1, 0 } });
                foreach (int shooters in new[] { 12, 0 })
                    foreach (double off in new[] { 0.0, 0.8, -0.8 })
                        foreach (int look in new[] { 1, -1 })
                        {
                            int want = off != 0 ? Math.Sign(off) : look;
                            string no = Wrong(ShapedLine.Plan(Ask(12, Line(8, wide / 2 + off, -10, wide / 2 + off, 10), new double[] { look, 0 }, shooters), c, c.Castle), p => p.Row > 0 || p.Fx * want > 0.3);
                            Check.That("a wall " + wide.ToString("0.0") + " m wide with a gate's court behind it, " + (shooters > 0 ? "archers " : "foot soldiers ") + (off == 0 ? "along the middle" : "nearer to the " + (off > 0 ? "field" : "court")) + ", I look to the " + (look > 0 ? "field" : "court") + ": all look to the " + (want > 0 ? "field" : "court"), no == null, no);
                        }
            }
        }

        // ---------------------------------------------------------------- an opening in the floor

        /// <summary>A tower's top 12 m up with a stair in its middle, an opening of 2 by 6 m. Before its lower end one stands nearer to the opening than to the parapet.</summary>
        private static void Opening()
        {
            double Floor(double x, double y)
            {
                if (Math.Abs(x) < 1 && Math.Abs(y) < 3) return 9 + y;      // the stair, up from south to north
                double far = Math.Max(Math.Abs(x), Math.Abs(y) - 0.4);
                return far < 6 ? 12 : far > 6.6 ? 0 : double.NaN;
            }
            var c = new MadeCastle(56, Floor, (x, y) => Math.Abs(x) < 6.2 && Math.Abs(y) < 6.6, new double[0][]);
            foreach (double[] look in new[] { new double[] { 0, -1 }, new double[] { 0, 1 } })
            {
                string no = Wrong(ShapedLine.Plan(Ask(4, Line(12, -1.4, -3.9, 1.4, -3.9), look, 0, null, 0.76), c, c.Castle), p => p.Fy < -0.7);
                Check.That("on a tower before the stair's opening, I look " + (look[1] < 0 ? "to the parapet" : "over the opening") + ": they look over the parapet", no == null, no);
            }
            // two walls that hang together at their ends, and between them a yard only 5 m wide: that is no opening
            c = Marked(56, (x, y) => Math.Abs(x) < 2.4 && Math.Abs(y) < 12 ? 0 : Math.Abs(x) < 2.8 && Math.Abs(y) < 12.4 ? double.NaN : Math.Abs(x) < 6 && Math.Abs(y) < 16 ? 8 : Math.Abs(x) > 6.6 || Math.Abs(y) > 16.6 ? 0 : double.NaN, (x, y) => Math.Abs(x) < 6.2 && Math.Abs(y) < 16.2, 4.2, 14, 8);
            string over = Wrong(ShapedLine.Plan(Ask(6, Line(8, 3.4, -5, 3.4, 5), new double[] { 1, 0 }), c, c.Castle), p => p.Fx < -0.7);
            Check.That("at the edge of a yard 5 m wide with the same walk beyond it: they look into the yard", over == null, over);
        }

        // ---------------------------------------------------------------- an edge that is said

        private static void Said()
        {
            double Out(ShapedPlace p) => Math.Max(Math.Abs(p.X), Math.Abs(p.Y));       // the walk goes from 16 to 19.6
            double[][] looks = { new double[] { 1, 0 }, new double[] { -1, 0 }, new double[] { 0, 1 } };
            foreach (int shooters in new[] { 0, 4 })
                foreach (bool back in new[] { false, true })
                {
                    const int high = 6;                        // its stairs lead up to walls of this height
                    MadeCastle c = MadeCastle.Square(high);
                    string who = (shooters > 0 ? "archers" : "foot soldiers") + (back ? ", drawn from the other end" : "");
                    List<double[]> Way(params double[] way) { List<double[]> l = Line(high, way); if (back) l.Reverse(); return l; }
                    var bad = new List<string>();
                    foreach (double[] look in looks) bad.Add(Wrong(ShapedLine.Plan(Ask(Math.Max(4, 5 - shooters), Way(16.5, 6, 16.5, 15), look, shooters, "outer"), c, c.Castle), p => p.Row > 0 || p.X > 18.7 && p.Fx > 0.5));
                    Check.That("a line at the inner edge, and \"outer\" is said: they stand at the parapet and look out, " + who, bad.All(b => b == null), bad.FirstOrDefault(b => b != null));
                    bad.Clear();
                    foreach (double[] look in looks) bad.Add(Wrong(ShapedLine.Plan(Ask(Math.Max(4, 5 - shooters), Way(19.1, 6, 19.1, 15), look, shooters, "inner"), c, c.Castle), p => p.Row > 0 || p.X < 17.1 && p.Fx < -0.5));
                    Check.That("a line at the parapet, and \"inner\" is said: they stand over the yard and look into it, " + who, bad.All(b => b == null), bad.FirstOrDefault(b => b != null));
                    if (shooters > 0) continue;
                    ShapedResult round = ShapedLine.Plan(Ask(16, Way(16.5, 9, 16.5, 16.5, 9, 16.5), looks[0], 0, "outer"), c, c.Castle);
                    string no = Wrong(round, p => p.Row > 0 || Out(p) > 18.5 && (p.X > p.Y + 2 ? p.Fx > 0.7 : p.Y <= p.X + 2 || p.Fy > 0.7));
                    Check.That("the same round a corner: along the parapet of both walls, " + who, no == null && round.Places.Count(p => p.Row == 0 && p.X > 18.5) > 3 && round.Places.Count(p => p.Row == 0 && p.Y > 18.5) > 3, no ?? "not on both walls");
                    round = ShapedLine.Plan(Ask(10, Way(19.1, 6, 19.1, 19.1, 6, 19.1), looks[0], 0, "inner"), c, c.Castle);
                    no = Wrong(round, p => p.Row > 0 || Out(p) < 17.1);
                    Check.That("and \"inner\" from the parapet round the corner: along the yard's edge of both walls, " + who, no == null && round.Places.Count(p => p.Row == 0 && p.X > 15.9) > 2 && round.Places.Count(p => p.Row == 0 && p.Y > 15.9) > 2, no ?? "not on both walls");
                }
        }

        // ---------------------------------------------------------------- by an order

        /// <summary>A battle in a square castle whose walls have been looked through.</summary>
        internal static MadeBattle InCastle(double high = 6)
        {
            MadeCastle c = MadeCastle.Square(high);
            var b = new MadeBattle();
            double[] Cell(double x, double y) { for (double z = 8; z > -3; z -= 2) { int i = c.Castle.Near(x, y, z, 1.2); if (i >= 0) return c.Castle.Place(i); } return null; }
            MadeBattle.Here = (x, y) => Math.Max(Math.Abs(x), Math.Abs(y)) > 60 || Cell(x, y) != null;
            MadeBattle.High = (x, y) => Math.Max(Math.Abs(x), Math.Abs(y)) > 60 ? 0 : Cell(x, y)?[2] ?? 0;
            MadeBattle.Set(b.Shaped, "_castle", c.Castle);
            return b;
        }

        private static void Ordered()
        {
            foreach (string edge in new[] { "outer", "inner" })
            {
                MadeBattle b = InCastle();
                double x = edge == "outer" ? 16.5 : 19.1;
                double[] from = b.Ground.FromMap(x, 6), to = b.Ground.FromMap(x, 15.9);
                string Point(double[] p) => "[" + p[0].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ", " + p[1].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "]";
                List<string> told = b.Say(MadeBattle.Order(b.Name(4), "\"along\": [" + Point(from) + ", " + Point(to) + "], \"shape\": \"line\", \"edge\": \"" + edge + "\""));
                for (int i = 0; i < 10; i++) b.Frame(0.1f);
                ShapedHeld h = BattleShaped.On(b.Of(4));
                string no = h == null ? "they stand along no line: " + string.Join(" | ", told) + " " + b.Broken() : Wrong(h.Plan, p => p.Row > 0 || (edge == "outer" ? p.X > 18.7 && p.Fx > 0.7 : p.X < 16.9 && p.Fx < -0.7));
                Check.That("my lieutenant orders a line along the other side of the walk with \"edge\": \"" + edge + "\": they stand at that edge", no == null, no);
                if (h == null) continue;
                // told to look the other way the line stays where it is
                b.Shaped.Faces(b.Of(4), new Vec2(edge == "outer" ? -1 : 1, 0));
                for (int i = 0; i < 10; i++) b.Frame(0.1f);
                h = BattleShaped.On(b.Of(4));
                no = h == null ? "they stand along no line" : Wrong(h.Plan, p => p.Row > 0 || (edge == "outer" ? p.X > 18.5 && p.Fx < -0.7 : p.X < 17.1 && p.Fx > 0.7));
                Check.That("then told to look the other way: they turn where they stand", no == null, no);
            }
        }

        /// <summary>A line I drew myself says no edge: it stays where I drew it, whatever its men are told to face.</summary>
        private static void Mine()
        {
            MadeBattle b = InCastle();
            Formation f = b.Of(4);
            b.Shaped.Give(b.Shaped.Work(new List<Formation> { f }, Line(6, 16.5, 6, 16.5, 15.9), Shape.Line, new double[] { 1, 0 }, null, null), Shape.Line);
            string no = Wrong(BattleShaped.On(f)?.Plan ?? new ShapedResult { Why = "they stand along no line" }, p => p.Row > 0 || p.X < 17 && p.Fx < -0.7);
            Check.That("a line I drew at the inner edge: they stand there and look into the yard", no == null, no);
            b.Shaped.Faces(f, new Vec2(1, 0));
            for (int i = 0; i < 10; i++) b.Frame(0.1f);
            no = Wrong(BattleShaped.On(f)?.Plan ?? new ShapedResult { Why = "they stand along no line" }, p => p.Row > 0 || p.X < 17 && p.Fx > 0.7);
            Check.That("told to face the field: the line stays, its men turn", no == null, no);
        }
    }
}
