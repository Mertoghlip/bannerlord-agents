using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>A man of a formation, as far as stones and arrows go.</summary>
    internal sealed class SupplyMan
    {
        public double X, Y, Z;
        /// <summary>He has a bow or a crossbow.</summary>
        public bool Bow;
        /// <summary>What he has left for it.</summary>
        public int Arrows;
        /// <summary>At a machine, on his way to one, running away, or my own character.</summary>
        public bool Busy;
        /// <summary>An enemy stands within 15 m of him.</summary>
        public bool Enemy;
        /// <summary>His own place, by his formation's order, lies farther from the stone pile than from where men are sent there: he is only passing by, or on his way off (battle-shaped.stones-passing).</summary>
        public bool Leaves;
    }

    internal sealed class SupplyBarrel
    {
        public double X, Y, Z;
        /// <summary>Places at it that nobody is at or on his way to.</summary>
        public int Free;
        /// <summary>An enemy stands within 15 m of it.</summary>
        public bool Enemy;
    }

    /// <summary>
    /// Who sets out for a stone pile or an arrow barrel (contract battle-shaped, section 8). Only the choice: what happens in the battle is BattleSupplies' part.
    /// </summary>
    internal static class ShapedSupply
    {
        /// <summary>
        /// How near to a pile the nearest man of a formation must stand (battle-shaped.stones-near), how long the way on foot to a barrel may be (battle-shaped.barrels-near), and within what
        /// distance no enemy may stand (battle-shaped.barrels-enemy), in metres.
        /// </summary>
        internal const double StonesNear = 25, BarrelsNear = 40, EnemyNear = 15;
        /// <summary>Of so many men with a bow or crossbow one may be away at the same time, and always at least one (battle-shaped.barrels-few).</summary>
        internal const int Few = 10;

        internal sealed class Pair { public int Man, Barrel; public double Straight, Way; }

        /// <summary>Who could set out for which barrel, the nearest as the crow flies first. men: all of the formation.</summary>
        internal static List<Pair> Pairs(IList<SupplyMan> men, IList<SupplyBarrel> barrels)
        {
            var pairs = new List<Pair>();
            for (int m = 0; m < men.Count; m++)
            {
                SupplyMan a = men[m];
                if (!a.Bow || a.Arrows > 0 || a.Busy || a.Enemy) continue;
                for (int b = 0; b < barrels.Count; b++)
                {
                    if (barrels[b].Free <= 0 || barrels[b].Enemy) continue;
                    double d = Far(a, barrels[b].X, barrels[b].Y, barrels[b].Z);
                    if (d <= BarrelsNear) pairs.Add(new Pair { Man = m, Barrel = b, Straight = d });
                }
            }
            pairs.Sort((p, q) => p.Straight != q.Straight ? p.Straight.CompareTo(q.Straight) : p.Man != q.Man ? p.Man.CompareTo(q.Man) : p.Barrel.CompareTo(q.Barrel));
            return pairs;
        }

        /// <summary>
        /// Who sets out now: pairs of a man's and a barrel's number, the nearest first. men: all of the formation, those away at a barrel too, as Busy: one in ten is reckoned from all with a
        /// bow or crossbow. away: how many of this formation are at a barrel or on their way already. way: metres on foot from man to barrel, NaN when there is none.
        /// pairs: what Pairs gave for these men and barrels, when the choice is made in several goes. enough: asked after each way; true ends this go, and what it gives then counts for nothing.
        /// </summary>
        internal static List<int[]> Barrels(IList<SupplyMan> men, IList<SupplyBarrel> barrels, int away, Func<int, int, double> way, List<Pair> pairs = null, Func<bool> enough = null)
        {
            var go = new List<int[]>();
            int bows = 0;
            foreach (SupplyMan m in men) if (m.Bow) bows++;
            int most = Math.Max(1, bows / Few) - away;
            if (most <= 0) return go;
            if (pairs == null) pairs = Pairs(men, barrels);
            var gone = new bool[men.Count];
            var free = new int[barrels.Count];
            for (int b = 0; b < free.Length; b++) free[b] = barrels[b].Free;
            // no way on foot is shorter than the straight one. So the ways are asked for in that order, and no more of them than the choice needs: each question costs the game's time
            var known = new List<Pair>();
            int next = 0;
            while (go.Count < most)
            {
                Pair best = null;
                foreach (Pair p in known) if (!gone[p.Man] && free[p.Barrel] > 0 && (best == null || Before(p, best))) best = p;
                for (; next < pairs.Count && (best == null || pairs[next].Straight <= best.Way); next++)
                {
                    Pair p = pairs[next];
                    if (gone[p.Man] || free[p.Barrel] <= 0) continue;
                    p.Way = way(p.Man, p.Barrel);
                    if (enough != null && enough()) return go;
                    if (!(p.Way >= 0 && p.Way <= BarrelsNear)) continue;   // written so that NaN is no way either
                    known.Add(p);
                    if (best == null || Before(p, best)) best = p;
                }
                if (best == null) break;
                go.Add(new[] { best.Man, best.Barrel });
                gone[best.Man] = true;
                free[best.Barrel]--;
            }
            return go;
        }

        private static bool Before(Pair p, Pair q) { return p.Way != q.Way ? p.Way < q.Way : p.Man != q.Man ? p.Man < q.Man : p.Barrel < q.Barrel; }

        /// <summary>The number of the formation that sends men to a pile with so many places, -1 for none. formations: for each that stands at its place, its men who aren't busy.</summary>
        internal static int Stones(IList<IList<SupplyMan>> formations, double x, double y, double z, int places)
        {
            int best = -1;
            double least = StonesNear;
            for (int f = 0; places > 0 && f < formations.Count; f++)
            {
                if (formations[f] == null) continue;
                int men = 0;
                double near = double.MaxValue;
                foreach (SupplyMan m in formations[f])
                {
                    if (m.Busy) continue;
                    men++;
                    if (!m.Leaves) near = Math.Min(near, Far(m, x, y, z));
                }
                if (men < places || !(near <= least) || best >= 0 && near == least) continue;
                best = f;
                least = near;
            }
            return best;
        }

        private static double Far(SupplyMan m, double x, double y, double z) { return Far(m.X, m.Y, m.Z, x, y, z); }
        private static double Far(double ax, double ay, double az, double bx, double by, double bz) { return Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by) + (az - bz) * (az - bz)); }

        // ---------------------------------------------------------------- beside a barrel

        /// <summary>
        /// How far from a barrel's middle a man stands who fills up at it (m), in the order in which they are tried. The place the map gives him lies in the middle, where the barrel itself
        /// stands and the walking ground is mostly cut out. A man takes 0.37 m to each side, so a metre leaves room for him and the barrel.
        /// </summary>
        private static readonly double[] Beside = { 1.0, 0.8, 1.2 };
        private const int Ways = 16;
        /// <summary>At this height over the ground nothing solid may stand between him and the barrel (m): over the barrel, and under a man's eyes.</summary>
        private const double Over = 1.3;
        /// <summary>He asks the way to so many spots at most, and the next one lies so far from those before (m): beside one that he can't get to the others are mostly shut off too.</summary>
        private const int Most = 3;
        private const double Apart = 1.2;
        /// <summary>He uses the barrel from so near to its middle (m), which is how far the game lets a man reach for a quiver on the ground, and from so near to his spot, where another may stand.</summary>
        private const double Reach = 1.5, Close = 1, Step = 1.2;

        /// <summary>The spots beside a barrel from which a man can reach into it, x, y and z each: ground to stand on, at its height, with nothing solid between. None: nobody is sent there.</summary>
        internal static List<double[]> Spots(double x, double y, double z, IShapedGround ground)
        {
            var spots = new List<double[]>();
            for (int w = 0; w < Ways; w++)
            {
                double dx = Math.Cos(w * 2 * Math.PI / Ways), dy = Math.Sin(w * 2 * Math.PI / Ways);
                foreach (double d in Beside)
                {
                    double px = x + d * dx, py = y + d * dy;
                    if (!ground.Stand(px, py, z, out double h) || !ground.Free(px, py, h + Over, x, y, z + Over)) continue;
                    spots.Add(new[] { px, py, h });
                    break;
                }
            }
            return spots;
        }

        /// <summary>The numbers of the spots a man asks the way to, one after the other until there is one: the nearest to him first.</summary>
        internal static List<int> Asks(IList<double[]> spots, double x, double y, double z)
        {
            var order = new List<int>();
            for (int i = 0; i < spots.Count; i++) order.Add(i);
            var far = new double[spots.Count];
            for (int i = 0; i < far.Length; i++) far[i] = Far(spots[i][0], spots[i][1], spots[i][2], x, y, z);
            order.Sort((a, b) => far[a] != far[b] ? far[a].CompareTo(far[b]) : a.CompareTo(b));
            var asks = new List<int>();
            foreach (int i in order)
            {
                if (asks.Count == Most) break;
                if (asks.TrueForAll(a => Far(spots[a][0], spots[a][1], spots[a][2], spots[i][0], spots[i][1], spots[i][2]) >= Apart)) asks.Add(i);
            }
            return asks;
        }

        /// <summary>He is there: near enough to his spot, and to the barrel's middle, to reach into it.</summary>
        internal static bool There(double x, double y, double z, double[] spot, double bx, double by)
        {
            return Far(x, y, 0, spot[0], spot[1], 0) <= Close && Math.Abs(z - spot[2]) <= Step && Far(x, y, 0, bx, by, 0) <= Reach;
        }
    }

    /// <summary>Where the enemy stands at one moment, for the question whether one of them is near a point. In squares, so that a question looks only at those around it.</summary>
    internal sealed class SupplyFoes
    {
        private readonly double _near;
        private readonly Dictionary<long, List<double[]>> _squares = new Dictionary<long, List<double[]>>();

        internal SupplyFoes(double near) { _near = near; }

        internal void Add(double x, double y, double z)
        {
            long key = Key(x, y);
            if (!_squares.TryGetValue(key, out List<double[]> l)) _squares[key] = l = new List<double[]>();
            l.Add(new[] { x, y, z });
        }

        internal bool Near(double x, double y, double z)
        {
            if (_squares.Count == 0) return false;
            for (int u = -1; u <= 1; u++)
                for (int v = -1; v <= 1; v++)
                    if (_squares.TryGetValue(Key(x + u * _near, y + v * _near), out List<double[]> l))
                        foreach (double[] f in l)
                            if ((f[0] - x) * (f[0] - x) + (f[1] - y) * (f[1] - y) + (f[2] - z) * (f[2] - z) <= _near * _near) return true;
            return false;
        }

        private long Key(double x, double y) { return ((long)Math.Floor(x / _near) << 32) ^ (uint)(int)Math.Floor(y / _near); }
    }
}
