using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>
    /// Lines that touch a castle's walls, over a real map's walking ground. What hides the view is made up, because the solid shapes of the map aren't at hand here: nothing, or whatever a check
    /// says. (Contract battle-shaped, section 2: a stretch of wall without a station, the middle of a wide walk, places others hold.)
    /// </summary>
    internal static class WallLineChecks
    {
        private const string Scene = "sturgia_town_a", Levels = "level_3 siege";
        private static readonly int[] Closed = { 28, 71, 81, 91 };

        internal sealed class Walls : IShapedGround
        {
            internal ShapedCastle C;
            internal Func<double, double, double, bool> Blind = (x, y, z) => false;
            internal int Asked;
            internal double Far = 1000;                // nobody sees farther
            public bool Stand(double x, double y, double near, out double z)
            {
                Asked++;
                int i = C.Near(x, y, near, 1.2);
                z = i < 0 ? near : C.Place(i)[2];
                return i >= 0;
            }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) { Asked++; return !Blind(ax, ay, az) && (ax - bx) * (ax - bx) + (ay - by) * (ay - by) < Far * Far; }
            public bool Held(double x, double y, double z) => false;

            /// <summary>The ground the cursor hits from above.</summary>
            internal double[] Under(double x, double y)
            {
                for (double z = 150; z > -30; z -= 2.4) { int i = C.Near(x, y, z, 1.2); if (i >= 0) return new[] { x, y, C.Place(i)[2] }; }
                return null;
            }
        }

        private static string Folder()
        {
            string game = Environment.GetEnvironmentVariable("BANNERLORD_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Mount & Blade II Bannerlord";
            return new[] { "SandBoxCore", "SandBox", "Native" }.Select(m => Path.Combine(game, "Modules", m, "SceneObj", Scene)).FirstOrDefault(Directory.Exists);
        }

        private static Walls Read(Func<double, double, double, bool> blind = null, double far = 1000)
        {
            var g = new Walls { C = ShapedCastle.Read(Folder(), Levels, Closed, out string _) };
            if (blind != null) g.Blind = blind;
            g.Far = far;
            g.C.Work(g, () => true);
            return g;
        }

        /// <summary>The same for other checks; null where the map isn't here.</summary>
        internal static Walls Real() => Folder() == null ? null : Read();

        private static ShapedAsk Ask(int men, int shooters, List<double[]> line, double across = 1.52)
            => new ShapedAsk { Line = line, Men = men, Shooters = shooters, Across = across, Deep = across > 1 ? 1.56 : 0.9, Look = new double[] { 1, 0 } };

        private static double Length(List<double[]> l) => Enumerable.Range(1, l.Count - 1).Sum(i => Math.Sqrt((l[i][0] - l[i - 1][0]) * (l[i][0] - l[i - 1][0]) + (l[i][1] - l[i - 1][1]) * (l[i][1] - l[i - 1][1])));
        private static double Off(IEnumerable<double[]> l, double x, double y, double z) => l.Min(q => Math.Sqrt((q[0] - x) * (q[0] - x) + (q[1] - y) * (q[1] - y)) + (Math.Abs(q[2] - z) > 2.5 ? 99 : 0));
        private static string Rows(ShapedResult r) => r.Why ?? r.Places.Count + " places, " + r.Places.Count(p => p.Station >= 0) + " at stations, rows " + string.Join("/", r.Places.Where(p => !p.Waits).GroupBy(p => p.Row).OrderBy(g => g.Key).Select(g => g.Count())) + ", " + r.Waiting + " wait, " + r.NoRoom + " without, " + r.CanShoot + " can shoot";

        internal static void All()
        {
            if (Folder() == null) { Console.WriteLine("        no map " + Scene + " here: lines on walls are left out"); return; }
            Walls g = Read();
            Lines(g);
            Short(g);
            Bare(g);
            Middle(g);
            Beside(g);
            Gate();
        }

        /// <summary>Stations from which nothing but a gate's ground is seen: a line beside them gets them.</summary>
        private static void Gate()
        {
            Walls g = Read(null, 14.5);
            List<ShapedCastle.Station> over = g.C.Stations.Where(s => s.Gate > 0 && s.Sees.Count == 0).ToList();
            int looked = 0, empty = 0;
            foreach (ShapedCastle.Station s in over)
            {
                var line = new List<double[]>();
                for (double t = -1.5; t <= 1.5; t += 0.5) line.Add(new[] { s.X - s.Fx * 0.5 - s.Fy * t, s.Y - s.Fy * 0.5 + s.Fx * t, s.Z });
                if (!line.All(p => g.C.Floor(p[0], p[1], p[2]) == s.Floor)) continue;
                g.C.Want(line);
                g.C.Work(g, () => true);
                ShapedResult r = ShapedLine.Plan(Ask(3, 3, line), g, g.C);
                looked++;
                if (r.CanShoot == 0 || r.Places.All(p => p.Station < 0)) empty++;
            }
            Check.That("beside " + looked + " openings from which only a gate's ground is seen a line gives its archers their places", looked > 0 && empty == 0, empty + " without; " + over.Count + " such openings");
        }

        /// <summary>As many places as men, over yard and wall alike, and no two on one spot.</summary>
        private static void Lines(Walls g)
        {
            List<double[]> Draw(params double[] way)
            {
                var l = new List<double[]>();
                for (int i = 0; i + 3 < way.Length; i += 2)
                {
                    double dx = way[i + 2] - way[i], dy = way[i + 3] - way[i + 1], length = Math.Sqrt(dx * dx + dy * dy);
                    for (double t = 0; t < length; t += 0.5) { double[] p = g.Under(way[i] + dx * t / length, way[i + 1] + dy * t / length); if (p != null) l.Add(p); }
                }
                return l;
            }
            ShapedResult r = ShapedLine.Plan(Ask(17, 17, Draw(761.8, 826.4, 758, 809.6, 754.4, 788.7, 761, 782.1, 768.6, 773.1), 0.76), g, g.C);
            Check.That("a line over yard and wall, 17 archers: one place for each", r.Places.Count == 17, Rows(r));
            var chance = new Random(11);
            var bad = new List<string>();
            int lines = 0, mixed = 0;
            List<ShapedCastle.Station> near = g.C.Stations.Where(s => !s.Inside).ToList();
            for (int n = 0; n < 150; n++)
            {
                // half of them begin close to a wall, so that enough run over yard and wall
                ShapedCastle.Station by = near[chance.Next(near.Count)];
                double x = n % 2 == 0 ? by.X + 16 * chance.NextDouble() - 8 : 650 + 220 * chance.NextDouble(), y = n % 2 == 0 ? by.Y + 16 * chance.NextDouble() - 8 : 700 + 220 * chance.NextDouble(), way = chance.NextDouble() * 6.3;
                var at = new List<double> { x, y };
                for (int k = 0; k < 3; k++) { way += chance.NextDouble() - 0.5; x += 14 * Math.Cos(way); y += 14 * Math.Sin(way); at.Add(x); at.Add(y); }
                List<double[]> line = Draw(at.ToArray());
                if (line.Count < 2) continue;
                int men = 5 + chance.Next(120);
                ShapedAsk ask = Ask(men, n % 3 == 0 ? men : chance.Next(men), line, n % 2 == 0 ? 0.76 : 1.52);
                g.Asked = 0;
                r = ShapedLine.Plan(ask, g, g.C);
                OpenChecks.Looked("a line over a town, " + men + " men", g.Asked);
                if (r.Why != null) continue;
                lines++;
                if (r.Places.Any(p => p.Station >= 0) && r.Places.Any(p => p.Floor == 0 && !p.Waits)) mixed++;
                double least = 0.9 * Math.Min(ask.Across, ask.Deep) - 1e-6;
                bool close = false;
                for (int i = 0; i < r.Places.Count && !close; i++)
                    for (int k = 0; k < i && !close; k++)
                        close = Math.Abs(r.Places[i].Z - r.Places[k].Z) < 1.5 && Math.Pow(r.Places[i].X - r.Places[k].X, 2) + Math.Pow(r.Places[i].Y - r.Places[k].Y, 2) < least * least;
                string wrong = r.Places.Count != men - r.NoRoom ? r.Places.Count + " places for " + men : close ? "two too close" : r.CanShoot > ask.Shooters ? "more can shoot than there are" : r.Places.GroupBy(p => p.Row).Any(q => q.Count() > r.Places.Count(p => p.Row == 0)) ? "a row wider than the first" : null;
                if (wrong != null) bad.Add(string.Join(" ", at.Select(v => v.ToString("0.0"))) + ": " + wrong + " (" + Rows(r) + ")");
            }
            Check.That(lines + " lines over a town, " + mixed + " of them over yard and wall: a place for each man and no more, no two too close", bad.Count == 0 && mixed > 5, bad.Count + (bad.Count == 0 ? "" : ", so " + string.Join(" | ", bad.Take(3))));
        }

        /// <summary>The outer edge of the longest walk, about so many metres of it.</summary>
        private static List<double[]> Walk(Walls g, double metres)
        {
            List<double[]> best = null;
            double most = 0;
            foreach (int floor in g.C.Stations.Where(s => !s.Inside).Select(s => s.Floor).Distinct())
            {
                ShapedCastle.Station s = g.C.Stations.First(q => !q.Inside && q.Floor == floor);
                List<double[]> l = g.C.Outer(s.X, s.Y, s.Z);
                if (l == null || l.Count < 2 || Length(l) <= most) continue;
                most = Length(l);
                best = l;
            }
            return best == null ? null : ShapedFiles.Trim(best, metres, null);
        }

        /// <summary>A line of a metre and a half on a wall gives its archers the stations there.</summary>
        private static void Short(Walls g)
        {
            List<double[]> walk = Walk(g, 1.6);
            ShapedResult r = ShapedLine.Plan(Ask(4, 4, walk), g, g.C);
            Check.That("a line of 1.6 m on a wall: its archers stand at stations", r.Places.Count(p => p.Station >= 0) >= 1 && r.CanShoot >= 1, Rows(r));
        }

        /// <summary>From a third of the walk nobody sees out: ranks there, and nobody of them counts as one who can shoot.</summary>
        private static void Bare(Walls g)
        {
            List<double[]> walk = Walk(g, 36);
            List<double[]> middle = ShapedFiles.Trim(walk, 14, null);
            Walls blind = Read((x, y, z) => Off(middle, x, y, z - 1.6) < 5);
            blind.C.Want(walk);
            blind.C.Work(blind, () => true);
            ShapedResult r = ShapedLine.Plan(Ask(70, 70, walk), blind, blind.C);
            int there = r.Places.Count(p => p.Row == 0 && p.Station < 0 && !p.Waits && Off(middle, p.X, p.Y, p.Z) < 1.5);
            Check.That("a stretch of wall without a station: men in ranks along it", there >= 4, there + " in front there; " + Rows(r));
            Check.That("a stretch of wall without a station: nobody there counts as able to shoot", r.CanShoot == r.Places.Count(p => p.Station >= 0), Rows(r));
            Walls dark = Read((x, y, z) => true);
            r = ShapedLine.Plan(Ask(30, 30, walk), dark, dark.C);
            Check.That("a wall without any station: ranks along the line, and nobody can shoot", r.Places.Count(p => p.Row == 0 && !p.Waits) >= 15 && r.CanShoot == 0, Rows(r));
            foreach (int archers in new[] { 300, 280, 100, 0 })
            {
                r = ShapedLine.Plan(Ask(300, archers, walk), dark, dark.C);
                List<ShapedPlace> on = r.Places.Where(p => p.Floor != 0 && !p.Waits).ToList();
                Check.That("a wall without any station, " + archers + " archers of 300: archers no more than two deep, foot soldiers no more than four", on.Max(p => p.Row) < (archers == 300 ? 2 : 4) && on.Count(p => p.Row > 1) <= 300 - archers, Rows(r));
            }
        }

        /// <summary>A line along the middle of a wide walk: its archers go to the edge before it.</summary>
        private static void Middle(Walls g)
        {
            int looked = 0, empty = 0, without = 0;
            foreach (ShapedCastle.Station s in g.C.Stations)
            {
                if (s.Inside || s.Number % 7 != 0) continue;
                // three to five metres back from the edge, still on its floor
                for (double back = 3; back <= 5; back++)
                {
                    var line = new List<double[]>();
                    for (double t = -4; t <= 4; t += 0.5) line.Add(new[] { s.X - s.Fx * back - s.Fy * t, s.Y - s.Fy * back + s.Fx * t, s.Z });
                    if (!line.All(p => g.C.Floor(p[0], p[1], p[2]) == s.Floor && !g.C.Stair(p[0], p[1], p[2]))) continue;
                    ShapedAsk ask = Ask(8, 8, line);
                    ask.Look = new[] { s.Fx, s.Fy };
                    ask.Edge = "outer";
                    ShapedResult r = ShapedLine.Plan(ask, g, g.C);
                    looked++;
                    if (r.Places.All(p => p.Station < 0)) empty++;
                    if (r.Places.Count(p => p.Station >= 0) < 3) without++;
                }
            }
            Check.That(looked + " lines along the middle of wide floors: their archers stand at stations", looked > 0 && empty == 0, empty + " without any, " + without + " with fewer than three");
        }

        /// <summary>Places another formation holds at stations count as men who see and hide.</summary>
        private static void Beside(Walls g)
        {
            List<ShapedCastle.Station> all = g.C.Stations.Where(s => !s.Inside).ToList();
            ShapedCastle.Station a = null, b = null;
            foreach (ShapedCastle.Station s in all) { b = all.FirstOrDefault(q => q != s && Math.Abs(q.Z - s.Z) < 0.5 && Math.Sqrt((q.X - s.X) * (q.X - s.X) + (q.Y - s.Y) * (q.Y - s.Y)) is double d && d > 0.8 && d < 1.8 && ShapedCastle.Hides(s, q.X, q.Y, q.Z).Both(s.Sees).Count > 1); if (b != null) { a = s; break; } }
            if (a == null) { Check.That("two stations are found, one before the other's view", false); return; }
            ShapedPlace At(int station) => new ShapedPlace { X = a.X, Y = a.Y, Z = a.Z, View = 0.2, Station = station };
            double View(ShapedPlace taken)
            {
                var fill = new ShapedFill(0.7, new List<ShapedPlace> { taken }, g.C);
                fill.Take(new List<ShapedCastle.Station> { b }, 1, s => 1, null, 0);
                return fill.Chosen.Count == 0 ? -1 : fill.Chosen[0].View;
            }
            Check.That("beside another formation's shooter: what the new man takes from his view counts", View(At(a.Number)) < View(At(-1)) - 0.005, View(At(a.Number)).ToString("0.000") + " against " + View(At(-1)).ToString("0.000"));
            bool had = a.Slit, too = b.Slit;
            a.Slit = b.Slit = true;
            double fx = b.Fx, fy = b.Fy;
            int Both()
            {
                var fill = new ShapedFill(0.7, null, g.C);
                return fill.Take(new List<ShapedCastle.Station> { a, b }, 2, s => 1, null, 0);
            }
            b.Fx = a.Fx;
            b.Fy = a.Fy;
            Check.That("another formation's man at a slit: nobody of mine beside him at the same one", View(At(a.Number)) < 0 && View(At(-1)) >= 0);
            Check.That("two places at one slit get one man", Both() == 1, Both());
            b.Fx = -a.Fy;
            b.Fy = a.Fx;
            Check.That("two slits close to each other in two sides of a tower get a man each, also beside another formation's", Both() == 2 && View(At(a.Number)) >= 0, Both());
            b.Fx = fx;
            b.Fy = fy;
            a.Slit = had;
            b.Slit = too;
        }
    }
}
