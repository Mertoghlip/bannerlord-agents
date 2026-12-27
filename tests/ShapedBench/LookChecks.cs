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
    /// Which way the men on a line look (contract battle-shaped, section 2: "Where they look" and "Pieces"). Settled once for the whole of a line, also when several formations share it, it is laid anew or its
    /// men are told to look elsewhere; the same from whichever end the line was drawn; and on a wall with one kind of ground on both sides one side for each piece.
    /// </summary>
    internal static class LookChecks
    {
        internal static void All()
        {
            MadeBattle.Ready();
            try { Shared(); Anew(); Ordered(); Alike(); }
            finally { MadeBattle.Over(); }
            EitherEnd();
            Strip();
            BetweenYards();
            Aslant();
            OverWalls();
        }

        // ---------------------------------------------------------------- lines, and what is wrong with a plan

        private static List<double[]> Line(params double[] way)
        {
            var l = new List<double[]>();
            for (int i = 0; i + 1 < way.Length; i += 2) l.Add(new[] { way[i], way[i + 1], 0 });
            return l;
        }

        /// <summary>Round a point, from one angle to another, east 0 and north 90.</summary>
        private static List<double[]> Arc(double x, double y, double r, double from, double to)
        {
            var l = new List<double[]>();
            for (double a = from; a <= to; a += 3) l.Add(new[] { x + r * Math.Cos(a * Math.PI / 180), y + r * Math.Sin(a * Math.PI / 180), 0 });
            return l;
        }

        private static List<double[]> Back(List<double[]> line) => Enumerable.Reverse(line).ToList();
        private static double Dot(ShapedPlace p, double x, double y) { double l = Math.Sqrt(x * x + y * y); return l < 1e-9 ? 1 : (p.Fx * x + p.Fy * y) / l; }
        private static double Far(ShapedPlace a, ShapedPlace b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        /// <summary>The men at the front who don't look the way they should; want: which way that is at a place, null where it doesn't matter. Null: all do, and somebody is there.</summary>
        private static string Wrong(IEnumerable<ShapedPlace> places, Func<ShapedPlace, double[]> want, double least = 0.7)
        {
            List<ShapedPlace> front = places.Where(p => p.Row == 0 && !p.Waits && want(p) != null).ToList(), bad = front.Where(p => Dot(p, want(p)[0], want(p)[1]) < least).ToList();
            return front.Count == 0 ? "nobody stands there" : bad.Count == 0 ? null : bad.Count + " of " + front.Count + " look elsewhere, so one at " + bad[0].X.ToString("0.0") + " " + bad[0].Y.ToString("0.0") + " towards " + bad[0].Fx.ToString("0.0") + " " + bad[0].Fy.ToString("0.0");
        }

        // ---------------------------------------------------------------- several formations on one line

        /// <summary>A line, my look, where I stand, and which way everybody on it looks then.</summary>
        private sealed class Case { internal string What; internal List<double[]> Line; internal double[] Look, From; internal Func<ShapedPlace, double[]> Want; }

        private static readonly double[] Middle = { 0, 110 };

        private static IEnumerable<Case> Cases()
        {
            // the first leg runs east, the second north: whoever looks north on the first looks west on the second
            yield return new Case { What = "a corner", Line = Line(0, 50, 30, 50, 30, 80), Look = new[] { 0.05, 1 }, Want = p => p.X < 27 ? new double[] { 0, 1 } : p.Y > 53 ? new double[] { -1, 0 } : null };
            yield return new Case { What = "a ring round me", Line = Arc(Middle[0], Middle[1], 12, 15, 345), Look = new double[] { 1, 0 }, From = new[] { Middle[0], Middle[1], 0 }, Want = p => new[] { p.X - Middle[0], p.Y - Middle[1] } };
            yield return new Case { What = "a ring round the enemy", Line = Arc(Middle[0], Middle[1], 12, 15, 345), Look = new double[] { 1, 0 }, From = new double[] { 0, 60, 0 }, Want = p => new[] { Middle[0] - p.X, Middle[1] - p.Y } };
            yield return new Case { What = "an arc round a breach, my look half aside", Line = Arc(Middle[0], Middle[1], 15, -10, 190), Look = new[] { 0.7, -0.7 }, Want = p => new[] { Middle[0] - p.X, Middle[1] - p.Y } };
        }

        private static readonly int[][] Groups = { new[] { 0, 1 }, new[] { 0, 1, 4 }, new[] { 0, 5, 4, 1 } };

        private static List<ShapedPart> Work(MadeBattle b, int[] who, List<double[]> line, double[] look, double[] from) => b.Shaped.Work(who.Select(b.Of).ToList(), line, Shape.Line, look, from, null);

        private static void Shared()
        {
            var b = new MadeBattle();                  // nobody is moved: the places are only worked out
            foreach (Case c in Cases())
            {
                var bad = new List<string>();
                foreach (int[] who in new[] { new[] { 0 } }.Concat(Groups))
                    foreach (bool back in new[] { false, true })
                    {
                        List<ShapedPart> parts = Work(b, who, back ? Back(c.Line) : c.Line, c.Look, c.From);
                        string no = parts.Count != who.Length ? "not everybody has a share" : Wrong(parts.SelectMany(p => p.Plan.Places), c.Want);
                        if (no != null) bad.Add(who.Length + " formations" + (back ? ", drawn from the other end" : "") + ": " + no);
                    }
                Check.That(c.What + ": one formation or several, all look to the same side of it", bad.Count == 0, string.Join("; ", bad));
            }
        }

        /// <summary>The line stands: more men come to one of its formations, some of another fall, and then all are told to look the other way.</summary>
        private static void Anew()
        {
            foreach (Case c in Cases().Where(c => c.From == null))
            {
                var b = new MadeBattle();
                int[] who = Groups[0];
                b.Shaped.Give(Work(b, who, c.Line, c.Look, c.From), Shape.Line);
                IEnumerable<ShapedPlace> All() => who.SelectMany(s => BattleShaped.On(b.Of(s))?.Plan.Places ?? new List<ShapedPlace>());
                string no = OrderChecks.More(b, who[1]) ?? Wrong(All(), c.Want);
                Check.That(c.What + ", ten men more come to one of two formations: the side stays", no == null, no);

                b = new MadeBattle();
                b.Shaped.Give(Work(b, who, c.Line, c.Look, c.From), Shape.Line);
                Formation f = b.Of(who[1]);
                ShapedHeld was = BattleShaped.On(f);
                foreach (Agent a in f.GetUnitsWithoutDetachedOnes().Take(6).ToList()) a.Formation = b.Of(7);
                for (int i = 0; i < 12; i++) b.Frame(0.5f);
                Check.That(c.What + ", six of the other are gone and it is stretched over the rest: the side stays", !ReferenceEquals(BattleShaped.On(f), was) && Wrong(All(), c.Want) == null, ReferenceEquals(BattleShaped.On(f), was) ? "it wasn't laid anew" : Wrong(All(), c.Want));

                b = new MadeBattle();
                b.Shaped.Give(Work(b, who, c.Line, c.Look, c.From), Shape.Line);
                foreach (int s in who) b.Shaped.Faces(b.Of(s), new Vec2(-(float)c.Look[0], -(float)c.Look[1]));
                for (int i = 0; i < 10; i++) b.Frame(0.02f);
                Func<ShapedPlace, double[]> other = p => c.Want(p) is double[] w ? new[] { -w[0], -w[1] } : null;
                Check.That(c.What + ", both told to look the other way: they turn together", Wrong(All(), other) == null, Wrong(All(), other));
            }
        }

        /// <summary>The same corner by orders of my lieutenant's: ahead on the first leg, to the left on the second.</summary>
        private static void Ordered()
        {
            const string corner = "\"along\": [[60, -30], [60, 0], [90, 0]], \"shape\": \"line\", \"face\": [1, 0.05]";
            foreach (int[] who in Groups)
            {
                var b = new MadeBattle();
                string no = OrderChecks.Given(b.Say(who.Select(s => MadeBattle.Order(b.Name(s), corner)).ToArray()), who.Length) ?? OrderChecks.Quiet(b);
                double[] Want(ShapedPlace p)
                {
                    double[] at = b.Ground.FromMap(p.X, p.Y);
                    double[] way = at[1] < -3 ? new double[] { 1, 0 } : at[0] > 63 ? new double[] { 0, -1 } : null;
                    return way == null ? null : b.Field.Frame.TurnToMap(way);
                }
                no = no ?? Wrong(who.SelectMany(s => BattleShaped.On(b.Of(s))?.Plan.Places ?? new List<ShapedPlace>()), Want);
                Check.That("the same corner in one answer for " + who.Length + " formations: all look to the same side of it", no == null, no);
            }
        }

        /// <summary>Any line, shared or not: everybody looks as one formation alone would there.</summary>
        private static void Alike()
        {
            var chance = new Random(5);
            var b = new MadeBattle();
            int men = 0, wrong = 0, lines = 0;
            for (int n = 0; n < 60; n++)
            {
                List<double[]> line = Any(chance, 0, 90, 14, 4);
                double look = chance.NextDouble() * 6.3;
                double[] way = { Math.Cos(look), Math.Sin(look) };
                List<ShapedPlace> alone = Front(Work(b, new[] { 7 }, line, way, null)[0].Plan);
                bool bad = false;
                foreach (ShapedPlace p in Work(b, Groups[n % Groups.Length], line, way, null).SelectMany(x => Front(x.Plan)))
                {
                    ShapedPlace q = alone.OrderBy(o => Far(o, p)).First();
                    if (Far(p, q) > 2) continue;
                    men++;
                    if (Dot(p, q.Fx, q.Fy) < 0) { wrong++; bad = true; }
                }
                if (bad) lines++;
            }
            Check.That("60 bent lines, each shared by two to four: everybody looks as one formation alone would there", wrong == 0 && men > 500, wrong + " of " + men + " men, on " + lines + " lines");
        }

        private static List<ShapedPlace> Front(ShapedResult r) => r.Places.Where(p => p.Row == 0 && !p.Waits).ToList();

        /// <summary>A bent line that never comes back to itself: so many legs of so many metres, each turned a little further to the same side.</summary>
        private static List<double[]> Any(Random chance, double x, double y, double leg, int legs)
        {
            double way = chance.NextDouble() * 6.3, bend = (chance.NextDouble() - 0.5) * 2;
            var l = new List<double[]> { new[] { x, y, 0 } };
            for (int i = 0; i < legs; i++)
            {
                x += leg * Math.Cos(way);
                y += leg * Math.Sin(way);
                l.Add(new[] { x, y, 0 });
                way += bend * chance.NextDouble();
            }
            return l;
        }

        // ---------------------------------------------------------------- from either end

        private static ShapedAsk Ask(int men, List<double[]> line, double[] look, double across = 1.52) => new ShapedAsk { Line = line, Men = men, Across = across, Deep = across > 1 ? 1.56 : 0.76, Look = look };

        /// <summary>
        /// The same line drawn from its two ends: men of the front who stand at one place and look apart. Right beside a place where the side changes one can fall on either side of it: those don't count.
        /// </summary>
        private static int Apart(List<double[]> line, int men, double[] look, double across, IShapedGround ground, ShapedCastle castle, ref int compared)
        {
            List<ShapedPlace> one = Front(ShapedLine.Plan(Ask(men, line, look, across), ground, castle)), other = Front(ShapedLine.Plan(Ask(men, Back(line), look, across), ground, castle));
            int bad = 0;
            foreach (ShapedPlace p in one)
            {
                bool Near(ShapedPlace q, double metres) => Far(p, q) < metres && Math.Abs(p.Z - q.Z) < 1.5;
                ShapedPlace there = other.Where(q => Near(q, 1)).OrderBy(q => Far(p, q)).FirstOrDefault();
                if (there == null || one.Any(q => Near(q, 2.5) && Dot(q, p.Fx, p.Fy) < 0.2) || other.Any(q => Near(q, 2.5) && Dot(q, there.Fx, there.Fy) < 0.2)) continue;
                compared++;
                if (Dot(p, there.Fx, there.Fy) < 0) bad++;
            }
            return bad;
        }

        private static void EitherEnd()
        {
            var lines = new Dictionary<string, KeyValuePair<List<double[]>, double[]>>
            {
                ["straight along my look"] = new KeyValuePair<List<double[]>, double[]>(Line(0, 0, 0, 30), new double[] { 0, 1 }),
                ["straight along my look, aslant"] = new KeyValuePair<List<double[]>, double[]>(Line(0, 0, 30, 30), new double[] { 1, 1 }),
                ["straight along my look, towards me"] = new KeyValuePair<List<double[]>, double[]>(Line(0, 0, 0, 30), new double[] { 0, -1 }),
                ["a corner"] = new KeyValuePair<List<double[]>, double[]>(Line(0, 0, 30, 0, 30, 30), new[] { 0.05, 1 }),
                ["a zigzag"] = new KeyValuePair<List<double[]>, double[]>(Line(0, 0, 15, 15, 30, 0, 45, 15), new[] { 0.3, -1 }),
                ["an arc of 200 degrees"] = new KeyValuePair<List<double[]>, double[]>(Arc(0, 0, 15, -10, 190), new[] { 0.7, -0.7 }),
                ["a ring"] = new KeyValuePair<List<double[]>, double[]>(Arc(0, 0, 12, 15, 345), new double[] { 1, 0 })
            };
            foreach (KeyValuePair<string, KeyValuePair<List<double[]>, double[]>> l in lines)
            {
                int men = 0, bad = Apart(l.Value.Key, 40, l.Value.Value, 1.52, new Plain(), null, ref men);
                Check.That("drawn from either end, " + l.Key + ": the men look the same way", bad == 0 && men > 5, bad + " of " + men + " look the other way");
            }
            var chance = new Random(9);
            int all = 0, wrong = 0;
            for (int n = 0; n < 300; n++)
            {
                double way = chance.NextDouble() * 6.3;
                wrong += Apart(Any(chance, 0, 0, 9, 4), 30, new[] { Math.Cos(way), Math.Sin(way) }, 1.52, new Plain(), null, ref all);
            }
            Check.That("300 bent lines, each drawn from either end: the men look the same way", wrong == 0 && all > 3000, wrong + " of " + all + " look the other way");
        }

        // ---------------------------------------------------------------- the strip beside a castle's cells

        /// <summary>A castle of one height for each point, in which the map marks a place for an archer here: so one gets up to that wall (battle-shaped.roof).</summary>
        private static MadeCastle Marked(double half, Func<double, double, double> floor, Func<double, double, bool> inside, double x, double y, double z)
            => new MadeCastle(half, (u, v) => { double h = floor(u, v); return double.IsNaN(h) ? new double[0] : new[] { h }; }, inside, new double[0][], null, new[] { new[] { x, y, z, 1, 0 } });

        /// <summary>
        /// A walk from south to north, 8 m up, the yard to its west and the field to its east. Its ground ends at x = 2.95 and y = 29.75 either way, a little before the middle of the last cells: there the castle
        /// knows no ground, and the game lets men stand.
        /// </summary>
        private sealed class Walk : IShapedGround
        {
            private const double High = 8, East = 2.95, North = 29.75;
            internal readonly MadeCastle Made = Marked(48, (x, y) => Math.Abs(y) < North && x > 0 && x < East ? High : x < -0.4 || x > 3.4 || Math.Abs(y) > 30.4 ? 0 : double.NaN, (x, y) => x < 3.2, 1.4, -25, High);
            public bool Stand(double x, double y, double near, out double z)
            {
                if (x < 0 || x > East || Math.Abs(y) > North) return Made.Stand(x, y, near, out z);
                z = High;
                return Math.Abs(near - High) <= 1.2;
            }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) => Made.Free(ax, ay, az, bx, by, bz);
            public bool Held(double x, double y, double z) => false;
        }

        private static List<double[]> Up(List<double[]> line, double z) => line.Select(p => new[] { p[0], p[1], z }).ToList();

        /// <summary>Drawn from either end, with a look to each side: everybody looks this way.</summary>
        private static void Both(string what, IShapedGround ground, ShapedCastle castle, List<double[]> line, int men, double[][] looks, Func<ShapedPlace, double[], double[]> want, double least = 0.7)
        {
            var bad = new List<string>();
            foreach (double[] look in looks)
                foreach (bool back in new[] { false, true })
                {
                    ShapedResult r = ShapedLine.Plan(Ask(men, back ? Back(line) : line, look), ground, castle);
                    string no = r.Why ?? Wrong(r.Places, p => want(p, look), least);
                    if (no != null) bad.Add("look " + look[0] + " " + look[1] + (back ? ", drawn from the other end" : "") + ": " + no);
                }
            Check.That(what, bad.Count == 0, string.Join("; ", bad));
        }

        private static void Strip()
        {
            var g = new Walk();
            double[][] looks = { new double[] { 0, 1 }, new double[] { -1, 0 } };
            double[] East(ShapedPlace p, double[] look) => new double[] { 1, 0 };
            Both("along a wall, two metres of it on the last hand's breadth of ground: everybody looks out", g, g.Made.Castle, Up(Line(2.7, -10, 2.7, -1, 2.85, -1, 2.85, 1, 2.7, 1, 2.7, 10), 8), 14, looks, East);
            Both("the same for six metres", g, g.Made.Castle, Up(Line(2.7, -10, 2.7, -3, 2.85, -3, 2.85, 3, 2.7, 3, 2.7, 10), 8), 14, looks, East);
            Both("up to where the walk's ground ends: the last man looks out too", g, g.Made.Castle, Up(Line(2.3, 12, 2.3, 28.9), 8), 12, looks, East);
        }

        // ---------------------------------------------------------------- a wall with the yard on both sides

        private static void BetweenYards()
        {
            // a walk 3.2 m wide, 8 m up, from south to north; the field begins far off
            MadeCastle made = Marked(64, (x, y) => Math.Abs(y) < 30 && x > 0 && x < 3.1 ? 8 : x < -0.4 || x > 3.6 || Math.Abs(y) > 30.4 ? 0 : double.NaN, (x, y) => Math.Abs(x) < 52 && Math.Abs(y) < 52, 1.4, -25, 8);
            double[][] looks = { new[] { 1, 0.2 }, new[] { -1, 0.2 } };
            double[] AsILook(ShapedPlace p, double[] look) => new double[] { Math.Sign(look[0]), 0 };
            List<double[]> Wave(double wide, double length)
            {
                var l = new List<double[]>();
                for (double y = -10; y <= 10.01; y += 0.25) l.Add(new[] { 1.6 + wide * Math.Sin(y * 2 * Math.PI / length), y, 8 });
                return l;
            }
            Both("a wall between two yards, drawn along its middle with an unsteady hand: all look to the side I look to", made, made.Castle, Wave(0.1, 3), 14, looks, AsILook);
            Both("the same, now nearer to the one edge and now to the other", made, made.Castle, Wave(0.55, 4), 14, looks, AsILook, 0.4);
            Both("nearer to its west edge: all look west, wherever I look", made, made.Castle, Up(Line(0.9, -10, 0.9, 10), 8), 14, looks, (p, look) => new double[] { -1, 0 });
            Both("half of it along each edge: each half looks over its own", made, made.Castle, Up(Line(0.8, -16, 0.8, -2, 2.4, 2, 2.4, 16), 8), 22, looks, (p, look) => p.Y < -4 ? new double[] { -1, 0 } : p.Y > 4 ? new double[] { 1, 0 } : null);
        }

        // ---------------------------------------------------------------- over a whole castle

        /// <summary>
        /// Along a wall of a small castle, first nearer to the yard and for its last metre in the middle of the walk. Seen aslant over the yard the field lies behind it: that makes the yard's edge none over
        /// the field.
        /// </summary>
        private static void Aslant()
        {
            MadeCastle c = MadeCastle.Square(6);       // its stairs lead up to walls of this height
            Both("a line slantwise along a wall, five metres of it nearer to the yard: all look into the yard, the last man too", c, c.Castle, Up(Line(16.3, -5.9, 17.9, -11.4), 6), 8, new[] { new[] { 1, 0.03 }, new double[] { -1, 0 } }, (p, look) => new[] { -1, -0.3 });
            Both("in the middle of the walk, right beside a corner of the yard: all look over the field when I do", c, c.Castle, Up(Line(17.8, -4, 17.8, -15), 6), 14, new[] { new[] { 1, 0.03 } }, (p, look) => new double[] { 1, 0 });
        }

        /// <summary>Few men who look back between others close beside them: whoever stands so was turned about man by man, and not with his piece of the line. How many there are.</summary>
        private static int Turned(ShapedResult r)
        {
            List<ShapedPlace> men = Front(r).OrderBy(p => p.Along).ToList();
            bool Beside(int i) => i > 0 && i < men.Count && Far(men[i], men[i - 1]) < 1.2 && Math.Abs(men[i].Z - men[i - 1].Z) < 1;
            int from = 0, turned = 0;
            for (int i = 1; i <= men.Count; i++)
            {
                if (Beside(i) && Dot(men[i], men[i - 1].Fx, men[i - 1].Fy) > -0.2) continue;
                if (i - from < 4 && (Beside(i) || Beside(from))) turned += i - from;
                from = i;
            }
            return turned;
        }

        /// <summary>Lines over yard, stairs and walls of a square castle, each drawn from either end.</summary>
        private static void OverWalls()
        {
            MadeCastle c = MadeCastle.Square(6);       // its stairs lead up to walls of this height
            double[] At(double x, double y) { for (double z = 12; z > -3; z -= 2) { int i = c.Castle.Near(x, y, z, 1.2); if (i >= 0) return new[] { x, y, c.Castle.Place(i)[2] }; } return null; }
            var chance = new Random(21);
            int men = 0, wrong = 0, lines = 0, turned = 0;
            string first = null, second = null;
            for (int n = 0; n < 500; n++)
            {
                List<double[]> way = Any(chance, 36 * chance.NextDouble() - 18, 36 * chance.NextDouble() - 18, 9, 3), line = new List<double[]>();
                for (int i = 0; i + 1 < way.Count; i++)
                    for (int k = i == 0 ? 0 : 1; k <= 20; k++) line.Add(At(way[i][0] + (way[i + 1][0] - way[i][0]) * k / 20, way[i][1] + (way[i + 1][1] - way[i][1]) * k / 20));
                if (line.Any(p => p == null || Math.Max(Math.Abs(p[0]), Math.Abs(p[1])) > 19)) continue;
                double look = chance.NextDouble() * 6.3;
                int bad = Apart(line, 60, new[] { Math.Cos(look), Math.Sin(look) }, 0.76, c, c.Castle, ref men), back = Turned(ShapedLine.Plan(Ask(60, line, new[] { Math.Cos(look), Math.Sin(look) }, 0.76), c, c.Castle));
                turned += back;
                if (back > 0) second = second ?? string.Join(" ", way.Select(p => p[0].ToString("0.0") + " " + p[1].ToString("0.0")));
                lines++;
                wrong += bad;
                if (bad > 0) first = first ?? string.Join(" ", way.Select(p => p[0].ToString("0.0") + " " + p[1].ToString("0.0")));
            }
            Check.That(lines + " lines over yard and walls, each drawn from either end: the men look the same way", wrong == 0 && lines > 40 && men > 500, wrong + " of " + men + " look the other way" + (first == null ? "" : ", so along " + first));
            Check.That(lines + " lines over yard and walls: nobody looks back between the men beside him", turned == 0, turned + " do" + (second == null ? "" : ", so along " + second));
        }
    }
}
