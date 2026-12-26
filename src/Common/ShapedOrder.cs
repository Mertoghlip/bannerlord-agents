using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Who takes which place. Men with something to shoot come to the front row before others. In the open the men's ways together are as short as can be, and then no
    /// two of them cross. On walls, stairs and floors men can't pass each other: whoever comes from outside goes in by one end or one stair, the nearest to that
    /// way in takes the farthest place, and whoever stands along the line already keeps his order in it.
    /// </summary>
    internal static class ShapedOrder
    {
        /// <summary>As near as this to a place of the row a man stands along the line already (metres).</summary>
        private const double Along = 3;

        /// <summary>For each man the number of his place, -1 for none. men: x, y, z of each.</summary>
        internal static int[] Who(IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots)
        {
            var place = new int[men.Count];
            var left = new List<int>();
            for (int i = 0; i < men.Count; i++) { place[i] = -1; left.Add(i); }
            // the shooting places are a row of their own, before all others: a line can run over open ground and a wall
            var rows = new SortedDictionary<int, List<int>>();
            for (int i = 0; i < places.Count; i++) { int row = places[i].Station >= 0 || places[i].View > 0 ? -1 : places[i].Row; if (!rows.TryGetValue(row, out List<int> l)) rows[row] = l = new List<int>(); l.Add(i); }
            var near = new int[men.Count];
            var away = new double[men.Count];
            foreach (List<int> row in rows.Values)
            {
                if (left.Count == 0) break;
                Nearest(places, row, men, left, near, away);
                left.Sort((a, b) => shoots[a] != shoots[b] ? (shoots[a] ? -1 : 1) : away[a] != away[b] ? away[a].CompareTo(away[b]) : a.CompareTo(b));
                List<int> come = left.GetRange(0, Math.Min(row.Count, left.Count));
                left.RemoveRange(0, come.Count);
                Pair(places, men, row, come, near, away, place);
            }
            return place;
        }

        /// <summary>For each man the row's place nearest to him, floors counted twice, and how far off it is. A long row is looked at coarsely first.</summary>
        private static void Nearest(IList<ShapedPlace> places, List<int> row, IList<double[]> men, List<int> who, int[] near, double[] away)
        {
            int step = Math.Max(1, row.Count / 40);
            foreach (int m in who)
            {
                double[] at = men[m];
                double least = double.MaxValue;
                int best = 0;
                for (int n = 0; n < row.Count; n += step) { double d = Far(places[row[n]], at); if (d < least) { least = d; best = n; } }
                if (step > 1) for (int n = Math.Max(0, best - step + 1); n < Math.Min(row.Count, best + step); n++) { double d = Far(places[row[n]], at); if (d < least) { least = d; best = n; } }
                near[m] = row[best];
                away[m] = Math.Sqrt(least);
            }
        }

        private static double Far(ShapedPlace p, double[] at)
        {
            double dx = p.X - at[0], dy = p.Y - at[1], dz = 2 * (p.Z - at[2]);
            return dx * dx + dy * dy + dz * dz;
        }

        private static bool Open(IList<ShapedPlace> places, List<int> row)
        {
            int floors = 0;
            foreach (int p in row) if (places[p].Floor != 0) floors++;
            return floors * 2 < row.Count;
        }

        /// <summary>
        /// In the open: the men by where their nearest place lies along the line, those of one place by how far to its right they stand, and so into the row from left
        /// to right.
        /// </summary>
        private static void Beside(IList<ShapedPlace> places, IList<double[]> men, List<int> come, List<int> at, int[] near, int[] place)
        {
            var right = new Dictionary<int, double>();
            foreach (int m in come) { ShapedPlace p = places[near[m]]; right[m] = (men[m][0] - p.X) * p.Fy - (men[m][1] - p.Y) * p.Fx; }
            come.Sort((a, b) =>
            {
                int d = places[near[a]].Along.CompareTo(places[near[b]].Along);
                if (d == 0) d = right[a].CompareTo(right[b]);
                return d != 0 ? d : a.CompareTo(b);
            });
            for (int i = 0; i < come.Count; i++) place[come[i]] = at[i];
            // two men change places whenever their two ways together get shorter; ways that cross always do
            for (int turn = 0; turn < 12; turn++)
            {
                int changed = 0;
                for (int i = 0; i < come.Count; i++)
                    for (int k = i + 1; k < come.Count; k++)
                    {
                        int a = come[i], b = come[k];
                        double now = Way(men[a], places[place[a]]) + Way(men[b], places[place[b]]), other = Way(men[a], places[place[b]]) + Way(men[b], places[place[a]]);
                        if (other >= now - 0.01) continue;
                        int p = place[a];
                        place[a] = place[b];
                        place[b] = p;
                        changed++;
                    }
                if (changed == 0) break;
            }
        }

        private static double Way(double[] m, ShapedPlace p) { return Math.Sqrt((m[0] - p.X) * (m[0] - p.X) + (m[1] - p.Y) * (m[1] - p.Y)); }

        private static void Pair(IList<ShapedPlace> places, IList<double[]> men, List<int> row, List<int> come, int[] near, double[] away, int[] place)
        {
            Comparison<int> along = (a, b) => places[a].Along != places[b].Along ? places[a].Along.CompareTo(places[b].Along) : a.CompareTo(b);
            var at = new List<int>(row);
            if (at.Count > come.Count)                 // more places than men: the best views, else the middle ones
            {
                at.Sort((a, b) => places[b].View != places[a].View ? places[b].View.CompareTo(places[a].View) : a.CompareTo(b));
                if (places[at[0]].View > 0) at = at.GetRange(0, come.Count);
                else { at.Sort(along); at = at.GetRange((at.Count - come.Count) / 2, come.Count); }
            }
            at.Sort(along);
            if (Open(places, at)) { Beside(places, men, come, at, near, place); return; }
            var inside = new List<int>();
            var outside = new List<int>();
            foreach (int m in come) (away[m] < Along ? inside : outside).Add(m);
            inside.Sort((a, b) => along(near[a], near[b]));
            // those from outside enter where most of them are nearest
            double door = 0;
            if (outside.Count > 0)
            {
                var votes = new List<double>();
                foreach (int m in outside) votes.Add(places[near[m]].Along);
                votes.Sort();
                door = votes[votes.Count / 2];
            }
            int before = 0;
            while (before < inside.Count && (outside.Count == 0 || places[near[inside[before]]].Along < door)) before++;
            for (int i = 0; i < inside.Count; i++) place[inside[i]] = at[i < before ? i : at.Count - inside.Count + i];
            List<int> open = at.GetRange(before, outside.Count);
            open.Sort((a, b) => Math.Abs(places[b].Along - door).CompareTo(Math.Abs(places[a].Along - door)));
            outside.Sort((a, b) => away[a] != away[b] ? away[a].CompareTo(away[b]) : a.CompareTo(b));
            for (int i = 0; i < outside.Count; i++) place[outside[i]] = open[i];
        }
    }
}
