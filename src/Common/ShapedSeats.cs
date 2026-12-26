using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// On walls each man has a place of his own, not his file and rank: when one falls, one other man comes to the place that is free, and nobody else moves. Neighbouring numbers in the
    /// game's files can lie a hundred metres apart on a castle's walls.
    /// </summary>
    internal static class ShapedSeats
    {
        /// <summary>At most so many men change places in one look, so that a wall never empties at once.</summary>
        private const int Most = 6;

        /// <summary>
        /// has: for each man the number of the place he has, -1 for none. Gives the same with what has changed: free shooting places go to the nearest man who can shoot and has none, whoever
        /// has nothing left to shoot gives his to one who has, newcomers get what is free, and who waits comes up behind the shooters.
        /// </summary>
        internal static int[] Keep(IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots, IList<int> has)
        {
            var now = new int[men.Count];
            var who = new int[places.Count];
            for (int p = 0; p < who.Length; p++) who[p] = -1;
            for (int m = 0; m < now.Length; m++)
            {
                now[m] = has[m];
                if (now[m] < 0 || now[m] >= places.Count || who[now[m]] >= 0) { now[m] = -1; continue; }
                who[now[m]] = m;
            }
            int moved = 0;
            // the shooting places first, the one that adds most view before the others
            var free = new List<int>();
            for (int p = 0; p < places.Count; p++) if (Shooting(places[p]) && who[p] < 0) free.Add(p);
            free.Sort((a, b) => places[a].View != places[b].View ? places[b].View.CompareTo(places[a].View) : a.CompareTo(b));
            foreach (int p in free)
            {
                if (moved >= Most) break;
                int m = Nearest(places[p], men, i => shoots[i] && (now[i] < 0 || !Shooting(places[now[i]])), i => Stairs(places, now[i], p));
                if (m < 0) break;
                if (now[m] >= 0) { who[now[m]] = -1; moved++; }
                now[m] = p;
                who[p] = m;
            }
            // nothing left to shoot at a shooting place
            for (int p = 0; p < places.Count && moved < Most; p++)
            {
                int had = who[p];
                if (had < 0 || !Shooting(places[p]) || shoots[had]) continue;
                int m = Nearest(places[p], men, i => shoots[i] && (now[i] < 0 || !Shooting(places[now[i]])), i => Stairs(places, now[i], p));
                if (m < 0) break;
                int from = now[m];
                now[m] = p; who[p] = m;
                now[had] = from;
                if (from >= 0) who[from] = had;
                moved++;
            }
            // whoever has no place yet: behind the shooters before waiting below, a shooting place only when nothing else is left
            for (int m = 0; m < now.Length; m++)
            {
                if (now[m] >= 0) continue;
                int best = -1;
                double least = double.MaxValue;
                for (int p = 0; p < places.Count; p++)
                {
                    if (who[p] >= 0) continue;
                    double d = Far(places[p], men[m]) + (Shooting(places[p]) ? 1e9 : places[p].Waits ? 1e6 : 0);
                    if (d < least) { least = d; best = p; }
                }
                if (best < 0) break;
                now[m] = best;
                who[best] = m;
            }
            // and who waits comes up into the row behind them
            for (int p = 0; p < places.Count && moved < Most; p++)
            {
                if (who[p] >= 0 || places[p].Waits || Shooting(places[p])) continue;
                int m = Nearest(places[p], men, i => now[i] >= 0 && places[now[i]].Waits, null);
                if (m < 0) break;
                who[now[m]] = -1;
                now[m] = p;
                who[p] = m;
                moved++;
            }
            return now;
        }

        /// <summary>The same line laid anew: whoever stood at a shooting place that is one again, or where a place still is, keeps it. had: the numbers in the old places, -1 for none.</summary>
        internal static int[] Carry(IList<ShapedPlace> old, IList<ShapedPlace> places, IList<int> had)
        {
            var by = new Dictionary<int, int>();
            var near = new Dictionary<long, List<int>>();
            for (int p = 0; p < places.Count; p++)
            {
                if (Shooting(places[p])) { by[places[p].Station] = p; continue; }
                long key = Square(places[p].X, places[p].Y);
                if (!near.TryGetValue(key, out List<int> l)) near[key] = l = new List<int>();
                l.Add(p);
            }
            var taken = new bool[places.Count];
            var now = new int[had.Count];
            for (int m = 0; m < now.Length; m++)
            {
                now[m] = -1;
                if (had[m] < 0 || had[m] >= old.Count) continue;
                ShapedPlace o = old[had[m]];
                int best = -1;
                if (Shooting(o)) { if (by.TryGetValue(o.Station, out int p)) best = p; }
                else
                {
                    double least = 1;
                    for (int u = -1; u <= 1; u++)
                        for (int v = -1; v <= 1; v++)
                            if (near.TryGetValue(Square(o.X + u, o.Y + v), out List<int> l))
                                foreach (int p in l) { double d = (places[p].X - o.X) * (places[p].X - o.X) + (places[p].Y - o.Y) * (places[p].Y - o.Y); if (!taken[p] && d < least && Math.Abs(places[p].Z - o.Z) < 1.5) { least = d; best = p; } }
                }
                if (best < 0 || taken[best]) continue;
                taken[best] = true;
                now[m] = best;
            }
            return now;
        }

        private static long Square(double x, double y) { return ((long)Math.Floor(x) << 32) ^ (uint)(int)Math.Floor(y); }

        private static bool Shooting(ShapedPlace p) { return p.Station >= 0; }

        /// <summary>He stands behind the shooters on one walk, and the place lies on another: the way there leads over the stairs at the walls' ends. Whoever waits below comes before him.</summary>
        private static bool Stairs(IList<ShapedPlace> places, int from, int to) { return from >= 0 && !places[from].Waits && Math.Abs(places[from].Z - places[to].Z) > 1.5; }

        private static int Nearest(ShapedPlace to, IList<double[]> men, Func<int, bool> may, Func<int, bool> last)
        {
            int best = -1;
            double least = double.MaxValue;
            for (int m = 0; m < men.Count; m++)
            {
                if (!may(m)) continue;
                double d = Far(to, men[m]) + (last != null && last(m) ? 1e6 : 0);
                if (d < least) { least = d; best = m; }
            }
            return best;
        }

        /// <summary>Another floor counts double: the way there leads over stairs.</summary>
        private static double Far(ShapedPlace p, double[] at)
        {
            double dx = p.X - at[0], dy = p.Y - at[1], dz = 2 * (p.Z - at[2]);
            return dx * dx + dy * dy + dz * dz;
        }
    }
}
