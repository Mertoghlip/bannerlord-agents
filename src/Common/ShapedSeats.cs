using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// On walls each man has a place of his own, not his file and rank: when one falls, one other man comes to the place that is free, one who waits may come up to where that one stood, and nobody
    /// else moves. Where the line runs on over open ground, or over a wall nobody can shoot from, a gap there is closed from behind as in any line. Neighbouring numbers in the
    /// game's files can lie a hundred metres apart on a castle's walls.
    /// </summary>
    internal static class ShapedSeats
    {
        /// <summary>At most so many men change places in one look, so that a wall never empties at once.</summary>
        private const int Most = 6;

        /// <summary>
        /// has: for each man the number of the place he has, -1 for none. Gives the same with what has changed: free shooting places go to the nearest man who can shoot and has none, whoever
        /// has nothing left to shoot gives his to one who has, newcomers get what is free, a gap in a rank before which nobody shoots is closed from the rank behind it, and who waits comes up behind the shooters. Archers stand one row deep there: farther back only when
        /// nothing else is left. Every step fills a place that was worse filled before, so given its own result again and again it comes to rest.
        /// </summary>
        internal static int[] Keep(IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots, IList<int> has)
        {
            var now = new int[men.Count];
            var who = new int[places.Count];
            ShapedOrder.Spot[] spots = ShapedOrder.Spots(places);
            for (int p = 0; p < who.Length; p++) who[p] = -1;
            for (int m = 0; m < now.Length; m++)
            {
                now[m] = has[m];
                if (now[m] < 0 || now[m] >= places.Count || who[now[m]] >= 0) { now[m] = -1; continue; }
                who[now[m]] = m;
            }
            int moved = 0;
            // the shooting places first, the one that adds most view before the others. Whoever has no place at all leaves none: he may come at any time
            var free = new List<int>();
            for (int p = 0; p < places.Count; p++) if (Shooting(places[p]) && who[p] < 0) free.Add(p);
            free.Sort((a, b) => places[a].View != places[b].View ? places[b].View.CompareTo(places[a].View) : a.CompareTo(b));
            foreach (int p in free)
            {
                int m = Nearest(places[p], men, null, i => shoots[i] && (now[i] < 0 || moved < Most && !Shooting(places[now[i]])), i => Stairs(places, now[i], p));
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
                int m = Nearest(places[p], men, null, i => shoots[i] && (now[i] < 0 || !Shooting(places[now[i]])), i => Stairs(places, now[i], p));
                if (m < 0) break;
                int from = now[m];
                now[m] = p; who[p] = m;
                now[had] = from;
                if (from >= 0) who[from] = had;
                moved++;
            }
            // whoever has no place yet: behind the shooters or in a rank, before waiting below. What suits him least only when nothing else is left
            var shields = new HashSet<int>();          // the floors on which men with nothing to shoot stand in a rank behind the front
            void Seat()
            {
                if (Array.IndexOf(now, -1) < 0) return;
                shields.Clear();
                for (int m = 0; m < now.Length; m++) if (!shoots[m] && now[m] >= 0 && spots[now[m]] == ShapedOrder.Spot.Rank && places[now[m]].Row > 0) shields.Add(places[now[m]].Floor);
                for (int turn = 0; turn < 2; turn++)
                    for (int m = 0; m < now.Length; m++)
                    {
                        if (now[m] >= 0 || shoots[m] != (turn == 0)) continue;
                        int best = -1, worst = 0;
                        double least = double.MaxValue;
                        for (int p = 0; p < places.Count; p++)
                        {
                            // the front of a rank belongs to the shields behind it: one of them steps up, and the archer goes behind
                            if (who[p] >= 0 || shoots[m] && spots[p] == ShapedOrder.Spot.Rank && places[p].Row == 0 && shields.Contains(places[p].Floor)) continue;
                            int last = spots[p] == (shoots[m] ? ShapedOrder.Spot.Deep : ShapedOrder.Spot.Shooting) ? 2 : places[p].Waits ? 1 : 0;
                            double d = ShapedOrder.Far(places[p], men[m]);
                            if (best >= 0 && (last > worst || last == worst && d >= least)) continue;
                            least = d;
                            worst = last;
                            best = p;
                        }
                        if (best < 0) continue;
                        now[m] = best;
                        who[best] = m;
                    }
            }
            Seat();
            // a gap in a rank is closed from behind on its own floor, whether its man fell or stepped up; the place the next one leaves is filled in the same way in the next look. Into the
            // front comes a man with a shield, though an archer stands nearer
            var gaps = new List<int>();
            for (int p = 0; p < places.Count; p++) if (who[p] < 0 && spots[p] == ShapedOrder.Spot.Rank) gaps.Add(p);
            gaps.Sort((a, b) => places[a].Row != places[b].Row ? places[a].Row.CompareTo(places[b].Row) : a.CompareTo(b));
            int before = moved;
            Dictionary<int, int> back = Last();
            var ranks = new List<int>();               // only these can step up: with many gaps it would take too long to ask all men for each
            if (gaps.Count > 0) for (int m = 0; m < now.Length; m++) if (now[m] >= 0 && spots[now[m]] == ShapedOrder.Spot.Rank && places[now[m]].Row > 0) ranks.Add(m);
            foreach (int p in gaps)
            {
                if (moved >= Most) break;
                ShapedPlace gap = places[p];
                if (!back.TryGetValue(gap.Floor, out int deepest) || deepest <= gap.Row) continue;
                int m = Nearest(gap, men, ranks, i => now[i] >= 0 && spots[now[i]] == ShapedOrder.Spot.Rank && places[now[i]].Floor == gap.Floor && places[now[i]].Row > gap.Row, i => gap.Row == 0 && shoots[i]);
                if (m < 0) continue;
                who[now[m]] = -1;
                now[m] = p;
                who[p] = m;
                moved++;
            }
            if (moved > before) Seat();                // whoever found nothing but the front goes where that man stood
            back = Last();
            var waits = new List<int>();
            for (int m = 0; m < now.Length; m++) if (now[m] >= 0 && places[now[m]].Waits) waits.Add(m);
            // and who waits comes up into the rows behind the shooters, into the farther ones only men with nothing to shoot, and into the ranks nobody stands behind
            for (int p = 0; p < places.Count && moved < Most && waits.Count > 0; p++)
            {
                if (who[p] >= 0 || places[p].Waits || Shooting(places[p]) || spots[p] == ShapedOrder.Spot.Rank && back.TryGetValue(places[p].Floor, out int last) && places[p].Row < last) continue;
                int m = Nearest(places[p], men, waits, i => now[i] >= 0 && places[now[i]].Waits && !(shoots[i] && spots[p] == ShapedOrder.Spot.Deep), null);
                if (m < 0) continue;
                who[now[m]] = -1;
                now[m] = p;
                who[p] = m;
                moved++;
            }
            return now;

            // for each floor the last rank in which somebody stands
            Dictionary<int, int> Last()
            {
                var last = new Dictionary<int, int>();
                for (int p = 0; p < places.Count; p++) if (who[p] >= 0 && spots[p] == ShapedOrder.Spot.Rank && !(last.TryGetValue(places[p].Floor, out int row) && row >= places[p].Row)) last[places[p].Floor] = places[p].Row;
                return last;
            }
        }

        /// <summary>The same while the ground of some places is gone: nobody is sent to them, and whoever has one gets another. gone: their numbers.</summary>
        internal static int[] KeepOn(ICollection<int> gone, IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots, IList<int> has)
        {
            if (gone.Count == 0) return Keep(places, men, shoots, has);
            var left = new List<ShapedPlace>();
            var number = new List<int>();              // of each place that is left its own number
            int[] to = new int[places.Count], had = new int[has.Count];
            for (int p = 0; p < to.Length; p++)
            {
                to[p] = -1;
                if (gone.Contains(p)) continue;
                to[p] = left.Count;
                left.Add(places[p]);
                number.Add(p);
            }
            for (int m = 0; m < had.Length; m++) had[m] = has[m] < 0 || has[m] >= to.Length ? -1 : to[has[m]];
            int[] now = Keep(left, men, shoots, had);
            for (int m = 0; m < now.Length; m++) if (now[m] >= 0) now[m] = number[now[m]];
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

        /// <summary>
        /// He stands behind the shooters on one walk, and the place lies on another: the way there leads over the stairs at the walls' ends. Whoever waits below comes before him. The floor's
        /// number tells two walks apart, also at one height; and the height does where one number goes for several floors of a tower.
        /// </summary>
        private static bool Stairs(IList<ShapedPlace> places, int from, int to)
        {
            if (from < 0 || places[from].Waits) return false;
            ShapedPlace a = places[from], b = places[to];
            return a.Floor != b.Floor || Math.Abs(a.Z - b.Z) > ShapedOrder.Apart;
        }

        /// <summary>The nearest man who may come. of: the numbers of those who are asked at all; null: everybody.</summary>
        private static int Nearest(ShapedPlace to, IList<double[]> men, List<int> of, Func<int, bool> may, Func<int, bool> last)
        {
            int best = -1;
            bool late = false;
            double least = double.MaxValue;
            for (int n = 0; n < (of == null ? men.Count : of.Count); n++)
            {
                int m = of == null ? n : of[n];
                if (!may(m)) continue;
                bool after = last != null && last(m);
                double d = ShapedOrder.Far(to, men[m]);
                if (best >= 0 && (after && !late || after == late && d >= least)) continue;
                least = d;
                late = after;
                best = m;
            }
            return best;
        }
    }
}
