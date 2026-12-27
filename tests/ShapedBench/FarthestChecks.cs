using System;
using System.Collections.Generic;
using System.Linq;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>
    /// Whoever comes first onto a wall goes farthest (battle-shaped.first-goes-farthest), also when some stand on the walk already, when it goes round a corner, and when some trail far behind the others.
    /// All of them have a bow: a walk shared with men who have none is another matter, for the archers' places come first there.
    /// </summary>
    internal static class FarthestChecks
    {
        private const double High = 6;

        internal static void All()
        {
            About();
            Corner();
            Chance();
            Stairs();
            Trailing();
        }

        // ---------------------------------------------------------------- a walk, straight or with one corner

        /// <summary>The point so many metres along it, and which way it goes on there: to the right, and after the corner down.</summary>
        private static double[] At(double s, double corner) => s <= corner ? new[] { s, 0, 1, 0 } : new[] { corner, corner - s, 0, -1 };

        private static List<ShapedPlace> Places(int n, double length, double corner)
            => Enumerable.Range(0, n).Select(i => new { S = length * i / (n - 1), I = i }).Select(p =>
            {
                double[] at = At(p.S, corner);
                return new ShapedPlace { X = at[0], Y = at[1], Z = High, Fx = at[3], Fy = -at[2], View = 0.1 + 0.01 * (p.I * 7 % 10), Along = p.S, Floor = 3, Station = p.I };
            }).ToList();

        /// <summary>Those who stand on the walk, by their metres along it, and behind them a file that comes up a stair straight across it.</summary>
        private static List<double[]> Men(IEnumerable<double> walkers, int file, double door, double gap, double corner)
        {
            double[] top = At(door, corner);
            return walkers.Select(s => new[] { At(s, corner)[0], At(s, corner)[1], High })
                .Concat(Enumerable.Range(0, file).Select(i => 0.4 + gap * i).Select(way => new[] { top[0] - top[3] * way, top[1] + top[2] * way, Math.Max(0, High - 0.8 * way) })).ToList();
        }

        /// <summary>How many have to pass a man who stands at his place already, by more than half a second's walk. from: where each one's way along the walk begins; later: how far he has to that point.</summary>
        private static int Pass(double[] to, double[] from, double[] later)
        {
            int n = 0;
            for (int b = 0; b < to.Length; b++)
                for (int a = 0; a < to.Length; a++)
                {
                    double there = to[a] - from[b], whole = to[b] - from[b];
                    if (a == b || there * whole <= 0 || Math.Abs(there) > Math.Abs(whole) - 0.01 || later[a] + Math.Abs(to[a] - from[a]) >= later[b] + Math.Abs(there) - 0.3) continue;
                    n++;
                    break;
                }
            return n;
        }

        private static int[] Who(List<ShapedPlace> places, List<double[]> men, ShapedCastle castle = null) => ShapedOrder.Who(places, men, men.Select(m => true).ToList(), castle);

        /// <summary>Three stand about one place of a walk, 21 places 2 m apart, and eighteen come up at its end.</summary>
        private static void About()
        {
            int[] who = Who(Places(21, 40, 99), Men(new[] { 9.2, 10.9, 9.9 }, 18, 0, 0.9, 99));
            Check.That("three men about one place of a walk go on in their order", who[0] == 18 && who[1] == 20 && who[2] == 19, who[0] + " " + who[1] + " " + who[2] + ", not 18 20 19");
        }

        /// <summary>One stands right at a walk's corner, and the others come up at its end.</summary>
        private static void Corner()
        {
            int[] who = Who(Places(23, 44, 30), Men(new[] { 30.0 }, 22, 0, 0.9, 30));
            Check.That("whoever stands right at a corner of the walk goes on round it to the end", who[0] == 22, "to place " + who[0] + " of 0 to 22");
        }

        /// <summary>Two hundred walks made up by chance: their length, a corner or none, the places on them, where the stair comes up, and who stands on the longer side already.</summary>
        private static void Chance()
        {
            var chance = new Random(23);
            double Any(double from, double to) => from + chance.NextDouble() * (to - from);
            int pass = 0, walks = 0, twice = 0;
            string which = "";
            for (int run = 0; run < 200; run++)
            {
                double corner = run % 2 == 0 ? 99 : Any(20, 32), length = corner < 99 ? corner + Any(12, 24) : Any(20, 32), door;
                do door = Any(0, length); while (Math.Abs(door - corner) < 4);
                int n = (int)(length / Any(1.2, 2.2)) + 1, free = run % 4 < 2 ? 0 : chance.Next(n / 4);     // in every other pair of walks some places more than men
                List<ShapedPlace> places = Places(n, length, corner);
                int side = door < length / 2 ? 1 : -1, room = places.Count(p => (p.Along - door) * side > 0) - free;
                double end = side > 0 ? length - door : door, near = Any(4, end);
                List<double> on = Enumerable.Range(0, Math.Min(2 + chance.Next(5), Math.Min(room, n - free - 4))).Select(i => door + side * Math.Min(end, near + Any(0, 5))).ToList();
                double gap = Any(0.8, 1.2);
                List<double[]> men = Men(on, n - free - on.Count, door, gap, corner);
                int[] who = Who(places, men);
                if (who.Any(p => p < 0) || who.Distinct().Count() != who.Length) { twice++; continue; }
                int bad = Pass(who.Select(p => places[p].Along).ToArray(), men.Select((m, i) => i < on.Count ? on[i] : door).ToArray(), men.Select((m, i) => i < on.Count ? 0 : 0.4 + gap * (i - on.Count)).ToArray());
                if (bad == 0) continue;
                pass += bad;
                if (walks++ < 6) which += ", walk " + run + " " + bad;
            }
            Check.That("two hundred walks made up by chance: everybody has a place of his own", twice == 0, twice + " walks");
            Check.That("two hundred walks made up by chance: nobody has to pass a man who stands already", pass == 0, pass + " men on " + walks + " walks" + which);
        }

        /// <summary>
        /// Two hundred stairs made up by chance: gentle or steep, straight up to the walk, slantwise or along the wall beside it, and all of it turned and moved somewhere on the map, also where its
        /// numbers are below nothing. Nobody stands on the walk yet. On the last steps two men stand hardly lower than the walk.
        /// </summary>
        private static void Stairs()
        {
            var chance = new Random(41);
            double Any(double from, double to) => from + chance.NextDouble() * (to - from);
            int pass = 0, walks = 0, first = 0, twice = 0;
            string which = "";
            for (int run = 0; run < 200; run++)
            {
                double corner = run % 2 == 0 ? 99 : Any(20, 32), length = corner < 99 ? corner + Any(12, 24) : Any(20, 32), door;
                do door = Any(0, length); while (Math.Abs(door - corner) < 4);
                int n = (int)(length / Any(1.2, 2.2)) + 1, men = n - (run % 4 < 2 ? 0 : chance.Next(n / 4));
                double[] at = At(door, corner);
                // the stair's top lies beside the walk, and from there it leads down to any side of the yard
                double aside = Any(0.8, 1.8), way = Any(-Math.PI / 2, Math.PI / 2), nx = -at[3], ny = at[2], dx = nx * Math.Cos(way) + at[2] * Math.Sin(way), dy = ny * Math.Cos(way) + at[3] * Math.Sin(way);
                double steep = Any(0.4, 1.1), start = Any(0.05, 0.6), gap = Any(0.6, 1.1), turn = Any(0, 2 * Math.PI), mx = Any(-300, 300), my = Any(-300, 300);
                double[] Map(double x, double y) => new[] { x * Math.Cos(turn) - y * Math.Sin(turn) + mx, x * Math.Sin(turn) + y * Math.Cos(turn) + my };
                double[] later = Enumerable.Range(0, men).Select(i => start + gap * i).ToArray();
                List<ShapedPlace> places = Places(n, length, corner);
                foreach (ShapedPlace p in places)
                {
                    double[] to = Map(p.X, p.Y), looks = Map(p.X + p.Fx, p.Y + p.Fy);
                    p.X = to[0]; p.Y = to[1]; p.Fx = looks[0] - to[0]; p.Fy = looks[1] - to[1];
                }
                int[] who = Who(places, later.Select(d => { double[] to = Map(at[0] + nx * aside + dx * d, at[1] + ny * aside + dy * d); return new[] { to[0], to[1], Math.Max(0, High - steep * d) }; }).ToList());
                if (who.Any(p => p < 0) || who.Distinct().Count() != who.Length) { twice++; continue; }
                double[] along = who.Select(p => places[p].Along).ToArray();
                int bad = Pass(along, later.Select(d => door).ToArray(), later);
                if (Enumerable.Range(1, men - 1).Any(m => (along[m] - door) * (along[0] - door) > 0 && Math.Abs(along[m] - door) > Math.Abs(along[0] - door))) first++;
                if (bad == 0) continue;
                pass += bad;
                if (walks++ < 6) which += ", stair " + run + " " + bad;
            }
            Check.That("two hundred stairs made up by chance: nobody has to pass a man who stands already", pass == 0 && twice == 0, pass + " men on " + walks + " walks" + which);
            Check.That("two hundred stairs made up by chance: nobody goes farther than the first man on his side", first == 0, first + " times");
        }

        // ---------------------------------------------------------------- the castle knows the ways on foot

        /// <summary>
        /// A wall with one stair: fifteen men are on it, and five trail behind, 30 to 50 m off in the yard. They come last, so the places near the stair are theirs. The walk is broad and the ways are known only from
        /// one square of 2 m to the next, so only those count who pass a man 2 m before their place who has stood there for 3 m of their way.
        /// </summary>
        private static void Trailing()
        {
            MadeCastle c = MadeCastle.TwoGates(false);
            List<ShapedPlace> places = Enumerable.Range(0, 20).Select(i => new ShapedPlace { X = 6.9, Y = i - 9.5, Z = High, Fx = 1, View = 0.2, Along = i, Floor = c.Castle.Floor(6.9, i - 9.5, High), Station = i }).ToList();
            List<double[]> men = Enumerable.Range(0, 15).Select(i => -1 - 0.7 * i).Select(y => new[] { 2.4, y, High + 0.5 * y }).Concat(Enumerable.Range(0, 5).Select(i => new[] { -8, -40 - 4.0 * i, 0 })).ToList();
            ShapedWays ways = c.Castle.From(6, -1, High, 200);
            double[] later = men.Select(m => ways.To(c.Castle.Start(m[0], m[1], m[2]))).ToArray();
            Check.That("a wall with one stair, five men trailing behind: the ways are there", places.All(p => p.Floor != 0) && later.All(m => m > 0), string.Join(" ", later.Select(m => m.ToString("0"))));
            int[] who = Who(places, men, c.Castle);
            double[] to = who.Select(p => p < 0 ? 99 : places[p].Y + 1).ToArray();
            int pass = Enumerable.Range(0, men.Count).Count(b => Enumerable.Range(0, men.Count).Any(a => to[a] * to[b] > 0 && Math.Abs(to[a]) < Math.Abs(to[b]) - 2 && later[a] < later[b] - 3));
            Check.That("a wall with one stair, five men trailing behind: they take the places near the stair, past nobody", who.All(p => p >= 0) && pass == 0, pass + " pass somebody; the five go to " + string.Join(" ", to.Skip(15).Select(y => y.ToString("0.0"))));
        }
    }
}
