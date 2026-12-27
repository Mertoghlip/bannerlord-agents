using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BannerlordAgents.Battle;

namespace ShapedBench
{
    /// <summary>
    /// Who gets which place, on made-up walks and on the ground (battle-shaped.first-goes-farthest, shields-in-front, comes-behind, foot-behind, who-waits-comes, other-floor-double). The
    /// men's ways are walked through here: a man passes another when that one stands on his way already as he gets there.
    /// </summary>
    internal static class WhoChecks
    {
        internal static void All()
        {
            Stairs();
            Walkers();
            Kinds();
            Kept();
            Rests();
            Open();
            Times();
        }

        // ---------------------------------------------------------------- walks

        /// <summary>A walk 6 m above the yard, straight, bent or closed to a ring; the men come up at one place of it.</summary>
        private sealed class Walk
        {
            private readonly double[][] _corners;
            internal readonly double Length;
            internal readonly bool Ring;
            internal double Door;                      // metres along the walk
            internal const double High = 6;

            internal Walk(bool ring, params double[][] corners)
            {
                Ring = ring;
                _corners = ring ? corners.Concat(new[] { corners[0] }).ToArray() : corners;
                for (int i = 0; i + 1 < _corners.Length; i++) Length += Side(i);
            }

            private double Side(int i) => Math.Sqrt(Math.Pow(_corners[i + 1][0] - _corners[i][0], 2) + Math.Pow(_corners[i + 1][1] - _corners[i][1], 2));

            /// <summary>x, y and the way along it at so many metres.</summary>
            internal double[] At(double s)
            {
                if (Ring) s = (s % Length + Length) % Length;
                for (int i = 0; ; i++)
                {
                    double l = Side(i), dx = (_corners[i + 1][0] - _corners[i][0]) / l, dy = (_corners[i + 1][1] - _corners[i][1]) / l;
                    if (s > l && i + 2 < _corners.Length) { s -= l; continue; }
                    return new[] { _corners[i][0] + dx * s, _corners[i][1] + dy * s, dx, dy };
                }
            }

            /// <summary>Metres along it from the stair to this place, to the right of it with a plus.</summary>
            internal double From(double s)
            {
                double d = s - Door;
                if (Ring) { if (d > Length / 2) d -= Length; if (d < -Length / 2) d += Length; }
                return d;
            }

            /// <summary>So many shooting places, from one end to the other or once round.</summary>
            internal List<ShapedPlace> Places(int n, bool turned)
            {
                var l = new List<ShapedPlace>();
                for (int i = 0; i < n; i++)
                {
                    double s = Ring ? Length * i / n : Length * i / (n - 1);
                    double[] p = At(s);
                    l.Add(new ShapedPlace { X = p[0], Y = p[1], Z = High, Fx = p[3], Fy = -p[2], View = 0.1 + 0.01 * (i * 7 % 10), Along = turned ? Length - s : s, Floor = 3, Station = i });
                }
                return l;
            }
        }

        /// <summary>The men in the order in which they come: x, y, z, and the metres to the stair's top. how: straight on, across, along the walk's foot to the one or the other side, or a block in the yard.</summary>
        private static List<double[]> Come(Walk w, int n, string how)
        {
            double[] top = w.At(w.Door);
            double inX = -top[3], inY = top[2], dx = inX, dy = inY;     // into the yard: to the left of the walk
            if (how == "along") { dx = top[2]; dy = top[3]; }
            if (how == "back") { dx = -top[2]; dy = -top[3]; }
            var l = new List<double[]>();
            for (int i = 0; i < n; i++)
            {
                if (how == "yard")
                {
                    double deep = 7 + i / 6 * 0.9, aside = (i % 6 - 2.5) * 0.9;
                    l.Add(new[] { top[0] + inX * deep + top[2] * aside, top[1] + inY * deep + top[3] * aside, 0, Math.Sqrt(deep * deep + aside * aside) + 3 });
                    continue;
                }
                double way = 0.5 + i * 0.9, off = how == "across" ? 0 : 1.6;     // the stair falls 0.8 m in each metre, then the yard begins
                l.Add(new[] { top[0] + dx * way + inX * off, top[1] + dy * way + inY * off, Math.Max(0, Walk.High - 0.8 * way), way });
            }
            return l;
        }

        /// <summary>
        /// How many men have to pass one who stands already. Two who walk side by side don't count: he stands when he had more than 0.3 m less to walk. On the far side of a ring, where both ways
        /// round are nearly as long, a man goes the one that is free.
        /// </summary>
        private static int Pass(Walk w, IList<double[]> men, IList<ShapedPlace> places, int[] who, bool turned)
        {
            double[] to = who.Select(p => w.From(turned ? w.Length - places[p].Along : places[p].Along)).ToArray();
            int n = 0;
            bool Meets(int b, double way)
            {
                for (int a = 0; a < to.Length; a++)
                    if (a != b && to[a] * way >= 0 && Math.Abs(to[a]) < Math.Abs(way) - 0.01 && men[a][3] < men[b][3] - 0.3) return true;
                return false;
            }
            for (int b = 0; b < to.Length; b++)
            {
                if (!Meets(b, to[b])) continue;
                double round = to[b] - Math.Sign(to[b]) * w.Length;
                if (!w.Ring || Math.Abs(round) > Math.Abs(to[b]) + 4 || Meets(b, round)) n++;
            }
            return n;
        }

        private static void Stairs()
        {
            var straight = new Walk(false, new double[] { 0, 0 }, new double[] { 40, 0 });
            var bent = new Walk(false, new double[] { 0, 0 }, new double[] { 30, 0 }, new double[] { 30, -14 }, new double[] { 8, -14 });
            var court = new Walk(true, new double[] { 0, 0 }, new double[] { 0, 18 }, new double[] { 26, 18 }, new double[] { 26, 0 });
            foreach (var what in new[] { new { W = straight, Name = "a walk", Doors = new double[] { 0, 40, 20, 13, 31.4 } }, new { W = bent, Name = "a walk with corners", Doors = new double[] { 0, 66, 30, 40, 50 } }, new { W = court, Name = "a ring round a court", Doors = new double[] { 0, 31, 70, 9, 83 } } })
                foreach (double door in what.Doors)
                {
                    what.W.Door = door;
                    string where = what.Name + ", the stair at " + door + " of " + what.W.Length.ToString("0") + " m";
                    int file = 0, yard = 0, twice = 0, runs = 0;
                    string worst = "";
                    foreach (string how in new[] { "across", "along", "back", "yard" })
                        foreach (int n in new[] { 12, 30, 41 })
                            foreach (int places in new[] { n, n + 9 })
                                foreach (bool turned in new[] { false, true })
                                {
                                    List<ShapedPlace> p = what.W.Places(places, turned);
                                    List<double[]> men = Come(what.W, n, how);
                                    int[] who = ShapedOrder.Who(p, men, men.Select(m => true).ToList());
                                    if (who.Any(q => q < 0) || who.Distinct().Count() != n) twice++;
                                    else
                                    {
                                        int pass = Pass(what.W, men, p, who, turned);
                                        if (how == "yard") yard += pass; else file += pass;
                                        if (pass > 0) worst += ", " + how + " " + n + " men " + places + " places" + (turned ? " turned " : " ") + pass;
                                    }
                                    runs++;
                                }
                    Check.That(where + ": everybody has a place of his own", twice == 0, twice + " of " + runs);
                    Check.That(where + ": who comes in a file up the stair passes nobody", file == 0, file + " men" + worst);
                    Check.That(where + ": who comes from the yard below it passes nobody", yard == 0, yard + " men");
                }
        }

        /// <summary>Men who are on the walk already.</summary>
        private static void Walkers()
        {
            var w = new Walk(false, new double[] { 0, 0 }, new double[] { 40, 0 });
            List<ShapedPlace> places = w.Places(30, false);
            var men = places.Select(p => new[] { p.X, p.Y, p.Z }).ToList();
            var bows = men.Select(m => true).ToList();
            Check.That("on a walk: whoever stands on a place keeps it", ShapedOrder.Who(places, men, bows).Select((p, m) => p == m).All(b => b));
            // the same places 9 m on: everybody goes on, nobody past another
            var on = places.Select(p => new[] { p.X - 9, p.Y, p.Z }).ToList();
            Check.That("on a walk: whoever goes on along it keeps his order", ShapedOrder.Who(places, on, bows).Select((p, m) => p == m).All(b => b));
            var crowd = Enumerable.Range(0, 30).Select(i => new[] { -2 - 0.9 * i, 0, 6 }).ToList();
            Check.That("on a walk: whoever comes along it from its end fills it from the far end", ShapedOrder.Who(places, crowd, bows).Select((p, m) => p == 29 - m).All(b => b));
            // ten stand on its middle, twenty come up at its end: those go on to the far end, in their order
            w.Door = 0;
            var mixed = Enumerable.Range(0, 10).Select(i => new[] { places[8 + i].X, 0, 6 }).Concat(Come(w, 20, "across").Select(m => new[] { m[0], m[1], m[2] })).ToList();
            int[] who = ShapedOrder.Who(places, mixed, bows);
            Check.That("on a walk: whoever stands on it makes room to the far end, and the others fill it from there", Enumerable.Range(0, 30).All(m => who[m] == (m < 10 ? 20 + m : 29 - m)), string.Join(" ", who));
        }

        // ---------------------------------------------------------------- bows and shields

        private static List<ShapedPlace> Rows(int across, int deep, int from, int floor, double z, bool shooting)
        {
            var l = new List<ShapedPlace>();
            for (int r = 0; r < deep; r++)
                for (int i = 0; i < across; i++)
                    l.Add(new ShapedPlace { X = i * 1.5, Y = -r * 1.5, Z = z, Fy = 1, Row = from + r, Along = i * 1.5, Floor = floor, Station = shooting && from + r == 0 ? i : -1, View = shooting && from + r == 0 ? 0.2 + 0.01 * i : 0 });
            return l;
        }

        private static List<ShapedPlace> Yard(int n, int row)
        {
            var l = new List<ShapedPlace>();
            for (int i = 0; i < n; i++) l.Add(new ShapedPlace { X = i % 6 * 1.5, Y = -15 - i / 6 * 1.5, Z = 0, Fy = 1, Row = row + i / 6, Waits = true, Along = i % 6 * 1.5 });
            return l;
        }

        /// <summary>Of men on so many places of each kind: the sharing out, and the same from nothing by Keep.</summary>
        private static void Both(string what, List<ShapedPlace> places, List<double[]> men, List<bool> bows, Func<int[], bool> right)
        {
            Check.That(what + " (when the line is given)", right(ShapedOrder.Who(places, men, bows)));
            Check.That(what + " (when they join later)", right(ShapedSeats.Keep(places, men, bows, men.Select(m => -1).ToList())));
        }

        private static void Kinds()
        {
            List<ShapedPlace> ground = Rows(10, 3, 0, 0, 0, false);
            var men = Enumerable.Range(0, 30).Select(i => new[] { i % 10 * 1.5, i / 10 * 1.5 + 2, 0.0 }).ToList();
            var bows = men.Select((m, i) => i % 2 == 0).ToList();
            int[] who = ShapedOrder.Who(ground, men, bows);
            Check.That("on the ground: the front is all shields, and no archer stands before one", Enumerable.Range(0, 30).All(m => ground[who[m]].Row == 0 ? !bows[m] : true) && men.Select((m, i) => i).Where(i => !bows[i]).Max(i => ground[who[i]].Row) <= men.Select((m, i) => i).Where(i => bows[i]).Min(i => ground[who[i]].Row));

            int Count(int[] w, List<bool> b, bool bow, Func<ShapedPlace, bool> of, List<ShapedPlace> p) => Enumerable.Range(0, w.Length).Count(m => w[m] >= 0 && b[m] == bow && of(p[w[m]]));
            Func<ShapedPlace, bool> shooting = p => p.Station >= 0, deep = p => !p.Waits && p.Row > 1, close = p => !p.Waits && p.Row == 1, waits = p => p.Waits;
            foreach (int floor in new[] { 1, 2 })
            {
                // ten shooting places, three rows behind them, and room to wait
                List<ShapedPlace> wall = Rows(10, 4, 0, floor, 6, true);
                wall.AddRange(Yard(24, 4));
                List<double[]> Crowd(int n) => Enumerable.Range(0, n).Select(i => new[] { i % 8 * 0.9, -14 - i / 8 * 0.9, 0.0 }).ToList();
                string with = ", floor " + floor;
                var few = Enumerable.Range(0, 30).Select(i => i % 5 == 0).ToList();
                Both("on a wall with 6 archers and 24 others: no other gets a shooting place" + with, wall, Crowd(30), few, w => Count(w, few, true, shooting, wall) == 6 && Count(w, few, false, shooting, wall) == 0 && w.All(p => p >= 0));
                var many = Enumerable.Range(0, 40).Select(i => i % 5 != 0).ToList();
                Both("on a wall with 32 archers and 8 others: archers stand one row deep, the rest of them wait" + with, wall, Crowd(40), many, w => Count(w, many, true, shooting, wall) == 10 && Count(w, many, true, deep, wall) == 0 && Count(w, many, true, close, wall) + Count(w, many, false, close, wall) == 10 && w.All(p => p >= 0));
                var none = Enumerable.Range(0, 50).Select(i => false).ToList();
                Both("on a wall without archers: shooting places come last" + with, wall, Crowd(50), none, w => Count(w, none, false, shooting, wall) == 0 && w.All(p => p >= 0));
                var most = Enumerable.Range(0, 64).Select(i => true).ToList();
                Both("on a wall with archers for every place: only when nothing else is left they stand deeper" + with, wall, Crowd(64), most, w => Count(w, most, true, waits, wall) == 24 && Count(w, most, true, deep, wall) == 20 && w.Distinct().Count() == 64);
            }

            // a stretch of wall from which nobody can shoot, beside one with shooting places: the ranks there have their shields in front
            List<ShapedPlace> bare = Rows(8, 2, 0, 5, 6, true);
            foreach (ShapedPlace p in Rows(8, 2, 0, 5, 6, false)) { p.X += 20; p.Along += 20; bare.Add(p); }
            bare = bare.OrderBy(p => p.Row).ThenBy(p => p.Along).ToList();
            var half = Enumerable.Range(0, 32).Select(i => i % 4 != 0).ToList();
            int[] by = ShapedOrder.Who(bare, Enumerable.Range(0, 32).Select(i => new[] { 10 + i % 8 * 0.9, -14 - i / 8 * 0.9, 0.0 }).ToList(), half);
            Check.That("a stretch of wall from which nobody can shoot: shields in front there, archers at the shooting places beside it", Count(by, half, true, shooting, bare) == 8 && Count(by, half, false, p => p.Row == 0 && p.Station < 0, bare) == 8);

            // a line from the yard onto a wall: shields before the archers below, archers at the shooting places above
            List<ShapedPlace> both = Rows(8, 2, 0, 5, 6, true);
            foreach (ShapedPlace p in Rows(8, 2, 0, 0, 0, false)) { p.X += 20; p.Along += 20; both.Add(p); }
            both = both.OrderBy(p => p.Row).ThenBy(p => p.Along).ToList();
            var some = Enumerable.Range(0, 32).Select(i => i % 4 != 0).ToList();
            int[] on = ShapedOrder.Who(both, Enumerable.Range(0, 32).Select(i => new[] { 10 + i % 8 * 0.9, -14 - i / 8 * 0.9, 0.0 }).ToList(), some);
            Check.That("a line from the yard onto a wall: archers at the shooting places, shields at the front below", Count(on, some, true, shooting, both) == 8 && Count(on, some, false, p => p.Row == 0 && p.Station < 0, both) == 8);
        }

        // ---------------------------------------------------------------- when somebody falls

        private static void Kept()
        {
            // two walks at one height, only the floor's number tells them apart; one man waits
            var two = new List<ShapedPlace>
            {
                new ShapedPlace { X = 0, Y = 0, Z = 8, Floor = 1, Station = 0, View = 0.2 }, new ShapedPlace { X = 0, Y = -1, Z = 8, Floor = 1, Row = 1 },
                new ShapedPlace { X = 0, Y = 6, Z = 8, Floor = 2, Station = 1, View = 0.2 }, new ShapedPlace { X = 0, Y = -30, Z = 0, Row = 2, Waits = true }
            };
            int[] now = ShapedSeats.Keep(two, new List<double[]> { new[] { 0.0, 0, 8 }, new[] { 0.0, -1, 8 }, new[] { 0.0, -30, 0 } }, new[] { true, true, true }, new[] { 0, 1, 3 });
            Check.That("two walks at one height: to a free place on the other one comes one who waits", now[1] == 1 && now[2] == 2, string.Join(" ", now));
            now = ShapedSeats.Keep(two, new List<double[]> { new[] { 0.0, 0, 8 }, new[] { 0.0, -1, 8 } }, new[] { true, true }, new[] { 0, 1 });
            Check.That("two walks at one height: when nobody waits, one from the other walk comes", now[1] == 2, string.Join(" ", now));
            // farther along the same walk the nearest man comes; on another floor of the same tower, 4 m up, one who waits
            two[2] = new ShapedPlace { X = 14, Y = 0, Z = 9, Floor = 1, Station = 1, View = 0.2 };
            now = ShapedSeats.Keep(two, new List<double[]> { new[] { 0.0, 0, 8 }, new[] { 0.0, -1, 8 }, new[] { 0.0, -30, 0 } }, new[] { true, true, true }, new[] { 0, 1, 3 });
            Check.That("one walk: the nearest man on it comes, and who waited comes up behind", now[1] == 2 && now[2] == 1, string.Join(" ", now));
            two[2] = new ShapedPlace { X = 0, Y = 0, Z = 12, Floor = 1, Station = 1, View = 0.2 };
            now = ShapedSeats.Keep(two, new List<double[]> { new[] { 0.0, 0, 8 }, new[] { 0.0, -1, 8 }, new[] { 0.0, -30, 0 } }, new[] { true, true, true }, new[] { 0, 1, 3 });
            Check.That("two floors of a tower with one number: to the other one comes one who waits", now[1] == 1 && now[2] == 2, string.Join(" ", now));

            // the whole way counts double: 8 m along the walk is nearer than 5 m to the side of one who stands 2 m lower
            var one = new List<ShapedPlace> { new ShapedPlace { X = 0, Y = 0, Z = 8, Floor = 1, Station = 0, View = 0.2 } };
            now = ShapedSeats.Keep(one, new List<double[]> { new[] { 5.0, 0, 6 }, new[] { 8.0, 0, 8 } }, new[] { true, true }, new[] { -1, -1 });
            Check.That("for whoever stands on another floor the whole way counts double", now[1] == 0, string.Join(" ", now));
            now = ShapedOrder.Who(one, new List<double[]> { new[] { 5.0, 0, 6 }, new[] { 8.0, 0, 8 } }, new[] { true, true });
            Check.That("for whoever stands on another floor the whole way counts double, when the line is given too", now[1] == 0, string.Join(" ", now));

            // a line from the yard onto a wall: whoever falls in the front below is followed by the man behind him, that one in the next look, and at the end one who waits comes
            List<ShapedPlace> both = Rows(6, 2, 0, 5, 6, true);
            foreach (ShapedPlace p in Rows(6, 3, 0, 0, 0, false)) { p.X += 21; p.Along += 21; both.Add(p); }
            both.AddRange(Yard(4, 3));
            int Below(int row) => both.FindIndex(p => p.Floor == 0 && !p.Waits && p.Row == row && p.X == 24);
            int fell = Below(0);
            var there = Enumerable.Range(0, both.Count).Where(i => i != fell).ToList();
            var stand = there.Select(i => new[] { both[i].X, both[i].Y, both[i].Z }).ToList();
            var some = there.Select(i => both[i].Floor != 0).ToList();
            int behind = there.IndexOf(Below(1)), last = there.IndexOf(Below(2));
            var looks = new List<int[]>();
            for (int i = 0; i < 8; i++) { looks.Add(ShapedSeats.Keep(both, stand, some, there)); there = looks[i].ToList(); }
            Check.That("a line from the yard onto a wall: a gap below is closed by the man behind it, and his in the next look", looks[0][behind] == Below(0) && !looks[0].Contains(Below(1)) && looks[1][last] == Below(1), string.Join(" ", looks[0]) + ", then " + string.Join(" ", looks[1]));
            Check.That("a line from the yard onto a wall: at the end one who waited stands in the last rank, and all is quiet", looks[7].SequenceEqual(looks[6]) && looks[7].Contains(Below(2)) && looks[7].Count(p => both[p].Waits) == 3);

            // the front of a rank stays with the shields: past a nearer archer comes the nearest man without a bow who stands behind, an archer only when there is none. On open ground, and on a
            // stretch of wall from which nobody can shoot, whose number is another one or the same as that of the shooting places beside it
            foreach (int floor in new[] { 0, 9, 5 })
            {
                string on = floor == 0 ? "on open ground" : floor == 9 ? "on a wall nobody can shoot from" : "on a stretch of wall nobody can shoot from";
                List<ShapedPlace> line = Rows(6, 2, 0, 5, 6, true);
                foreach (ShapedPlace p in Rows(6, 3, 0, floor, floor == 0 ? 0 : 6, false)) { p.X += 21; p.Along += 21; line.Add(p); }
                int In(int row, double x) => line.FindIndex(p => p.X == x && p.Row == row);
                int gone = In(0, 24);
                List<int> have = Enumerable.Range(0, line.Count).Where(i => i != gone).ToList();
                List<double[]> spot = have.Select(i => new[] { line[i].X, line[i].Y, line[i].Z }).ToList();
                bool Only(int[] w, int from, int to) => w[have.IndexOf(from)] == to && Enumerable.Range(0, have.Count).Count(m => w[m] != have[m]) == 1;
                now = ShapedSeats.Keep(line, spot, have.Select(i => i < 12 || line[i].Row == 1).ToList(), have);
                Check.That(on + ": into a gap in the front comes the shield behind, past an archer who stands nearer", Only(now, In(2, 24), gone), string.Join(" ", now));
                now = ShapedSeats.Keep(line, spot, have.Select(i => i < 12 || line[i].Row > 0).ToList(), have);
                Check.That(on + ": with archers only behind the gap, the nearest of them comes", Only(now, In(1, 24), gone), string.Join(" ", now));
                // an archer joins: the front isn't for him while a shield stands behind it
                var joins = new List<double[]>(spot) { new[] { 24.0, 3, line[gone].Z } };
                now = ShapedSeats.Keep(line, joins, have.Select(i => i < 12).Concat(new[] { true }).ToList(), have.Concat(new[] { -1 }).ToList());
                Check.That(on + ": an archer who joins goes behind, and the shield steps up", now[have.IndexOf(In(1, 24))] == gone && now[have.Count] == In(1, 24), string.Join(" ", now));
                now = ShapedSeats.Keep(line, joins, have.Select(i => true).Concat(new[] { true }).ToList(), have.Concat(new[] { -1 }).ToList());
                Check.That(on + ": an archer who joins takes the front when there are no shields behind it", now[have.Count] == gone, string.Join(" ", now));
            }

            // a full wall, and each man in turn falls
            List<ShapedPlace> wall = Rows(10, 4, 0, 2, 6, true);
            wall.AddRange(Yard(12, 4));
            var bows = wall.Select(p => p.Waits || p.Row < 2).ToList();
            int most = 0, holes = 0, deep = 0;
            for (int gone = 0; gone < wall.Count; gone++)
            {
                var men = wall.Select(p => new[] { p.X, p.Y, p.Z }).ToList();
                var has = Enumerable.Range(0, wall.Count).ToList();
                var shoots = new List<bool>(bows);
                men.RemoveAt(gone); has.RemoveAt(gone); shoots.RemoveAt(gone);
                now = ShapedSeats.Keep(wall, men, shoots, has);
                most = Math.Max(most, now.Where((p, m) => p != has[m]).Count());
                if (!wall[gone].Waits && wall[gone].Row < 2 && !now.Contains(gone)) holes++;
                deep += now.Where((p, m) => shoots[m] && !wall[p].Waits && wall[p].Row > 1).Count();
            }
            Check.That("on a full wall whoever falls: two men walk at most, and nobody is missed in the first two rows", most <= 2 && holes == 0, most + " walk, " + holes + " holes");
            Check.That("on a full wall whoever falls: no archer comes into the farther rows, he waits", deep == 0, deep + " of them");
        }

        /// <summary>Given its own result again and again, after a few looks nothing changes any more, and in no look more than six leave a place.</summary>
        private static void Rests()
        {
            var chance = new Random(11);
            int longest = 0, most = 0, never = 0, runs = 0;
            foreach (double share in new[] { 0, 0.1, 0.5, 0.9, 1 })
                for (int run = 0; run < 40; run++, runs++)
                {
                    List<ShapedPlace> places = Rows(18, 1 + chance.Next(4), 0, chance.Next(2) * 2, 6, chance.Next(4) > 0);
                    places.AddRange(Rows(5, 2, 0, 7, 6, true).Select(p => { p.Y += 9; if (p.Station >= 0) p.Station += 50; return p; }));
                    places.AddRange(Yard(chance.Next(40), 5));
                    int n = chance.Next(1, places.Count + 12);
                    var men = Enumerable.Range(0, n).Select(i => new[] { chance.Next(30), chance.Next(-20, 12), chance.Next(2) * 6.0 }).ToList();
                    var bows = men.Select(m => chance.NextDouble() < share).ToList();
                    // some have a place already, whatever place it is
                    var free = Enumerable.Range(0, places.Count).OrderBy(i => chance.Next()).ToList();
                    var has = men.Select((m, i) => i < free.Count && chance.Next(3) > 0 ? free[i] : -1).ToList();
                    int look = 0;
                    for (; look < 60; look++)
                    {
                        int[] now = ShapedSeats.Keep(places, men, bows, has);
                        if (now.Where(p => p >= 0).GroupBy(p => p).Any(g => g.Count() > 1)) never++;
                        int left = now.Where((p, m) => has[m] >= 0 && p != has[m]).Count();
                        if (now.SequenceEqual(has)) break;
                        most = Math.Max(most, left);
                        has = now.ToList();
                    }
                    if (look == 60) never++;
                    longest = Math.Max(longest, look);
                    int archers = bows.Count(b => b), stations = places.Count(p => p.Station >= 0);
                    if (has.Where((p, m) => p >= 0 && bows[m] && places[p].Station >= 0).Count() != Math.Min(archers, stations)) never++;
                }
            Check.That("on a wall: after a few looks all is quiet, with few archers, with many and with none, and every archer there is a place for shoots", never == 0, runs + " walls, " + longest + " looks at most, " + never + " never");
            Check.That("on a wall: no more than six leave a place in one look, whoever changes places with one counted once", most <= 12, most + " at most");
        }

        /// <summary>
        /// On open ground no two men have a shorter way by changing places, so none of their ways cross either, but for some that run nearly side by side. In rows of more than 160 men there is no time to
        /// hold each against each: there two of them may be left who would save 3 m together, on ways of 30 to 130 m each.
        /// </summary>
        private static void Open()
        {
            foreach (int n in new[] { 60, 150, 300 })
                foreach (double degrees in new double[] { 0, 180, 360 })
                {
                    double r = degrees == 0 ? 0 : 0.76 * n / (degrees * Math.PI / 180);
                    var row = new List<ShapedPlace>();
                    for (int i = 0; i < n; i++)
                    {
                        double a = degrees * Math.PI / 180 * ((degrees < 360 ? i / (n - 1.0) : i / (double)n) - 0.5);
                        row.Add(degrees == 0 ? new ShapedPlace { X = 0.76 * (i - n / 2.0), Fy = 1, Along = 0.76 * i } : new ShapedPlace { X = r * Math.Sin(a), Y = r * Math.Cos(a), Fx = Math.Sin(a), Fy = Math.Cos(a), Along = 0.76 * i });
                    }
                    foreach (double[] from in new[] { new double[] { 0, -30 }, new[] { -0.4 * n, -25 }, new[] { 0.5, 0.1 * r } })
                    {
                        var chance = new Random(5);
                        var men = Enumerable.Range(0, n).Select(i => new[] { from[0] + (i % 15 - 7) * 1.5 + 0.1 * chance.NextDouble(), from[1] - i / 15 * 1.5 + 0.1 * chance.NextDouble(), 0.0 }).ToList();
                        int[] who = ShapedOrder.Who(row, men, men.Select(m => false).ToList());
                        double Way(int m, int p) => Math.Sqrt((men[m][0] - row[p].X) * (men[m][0] - row[p].X) + (men[m][1] - row[p].Y) * (men[m][1] - row[p].Y));
                        double most = 0;
                        for (int i = 0; i < n; i++) for (int k = 0; k < i; k++) most = Math.Max(most, Way(i, who[i]) + Way(k, who[k]) - Way(i, who[k]) - Way(k, who[i]));
                        Check.That(n + " men into " + (degrees == 0 ? "a line" : "an arc of " + degrees + " degrees") + " from " + from[0].ToString("0") + "," + from[1].ToString("0") + ": no two of them would gain by changing places", who.Distinct().Count() == n && most < (n <= 160 ? 0.01 : 3), most.ToString("0.000") + " m at most");
                    }
                }
        }

        /// <summary>The shortest of so many tries: what else runs on the laptop doesn't count.</summary>
        private static double Shortest(int tries, Action a)
        {
            double least = double.MaxValue;
            for (int i = 0; i < tries; i++) { var t = Stopwatch.StartNew(); a(); least = Math.Min(least, t.Elapsed.TotalMilliseconds); }
            return least;
        }

        private static void Times()
        {
            var court = new Walk(true, new double[] { 0, 0 }, new double[] { 0, 60 }, new double[] { 90, 60 }, new double[] { 90, 0 });
            foreach (int n in new[] { 100, 300 })
            {
                List<ShapedPlace> p = court.Places(n, false);
                List<double[]> men = Come(court, n, "across");
                var bows = men.Select(m => true).ToList();
                double wall = Shortest(20, () => ShapedOrder.Who(p, men, bows));
                Check.That(n + " men onto a wall are shared out in time", wall < 2, wall.ToString("0.00") + " ms");
                List<ShapedPlace> ground = Rows(n, 3, 0, 0, 0, false);
                var line = Enumerable.Range(0, 3 * n).Select(i => new[] { i % 25 * 1.5, -30 - i / 25 * 1.5, 0.0 }).ToList();
                var none = line.Select(m => false).ToList();
                double open = Shortest(10, () => ShapedOrder.Who(ground, line, none));
                Check.That(3 * n + " men along an open line are shared out in time", open < (n == 100 ? 4 : 10), open.ToString("0.00") + " ms");
            }
        }
    }
}
