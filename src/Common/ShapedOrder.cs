using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// Who takes which place. On walls men with something to shoot come to the shooting places before others; on the ground they stand behind the shields. In the open the men's ways
    /// together are as short as can be, and then no two of them cross. On walls and floors men can't pass each other: whoever comes first goes farthest, on each side of the way up and
    /// round a court, and whoever stands on the walk already keeps his order in it.
    /// </summary>
    internal static class ShapedOrder
    {
        /// <summary>Whoever stands so much higher or lower than a place stands on another floor (metres): his whole way there counts double, for it leads over stairs.</summary>
        internal const double Apart = 1.5;
        /// <summary>As near as this to a place a man stands on the walk already; and two places as near as Link on one floor are neighbours on it (metres).</summary>
        private const double There = 3, Link = 6;
        /// <summary>In a row of no more men than this each is held against each when their ways are made short.</summary>
        private const int Short = 160;
        /// <summary>So far the ways on foot over the castle's ground are followed (metres).</summary>
        private const double OnFoot = 250;

        /// <summary>What a place is: a shooting place, the row close behind the shooters, the rows behind that one, a place in a rank before which nobody shoots, a place to wait at.</summary>
        internal enum Spot { Shooting, Close, Deep, Rank, Wait }

        /// <summary>
        /// On open ground all stand in ranks. On a wall it goes by the front, the nearest place of the first row on the same floor: where that is a shooting place, the rows behind it wait for it;
        /// where nobody can shoot, the men stand in ranks like on the ground.
        /// </summary>
        internal static Spot[] Spots(IList<ShapedPlace> places)
        {
            var fronts = new Dictionary<int, List<ShapedPlace>>();
            var kinds = new Dictionary<int, int>();        // for each floor whether its front has shooting places (1), others (2), or both (3)
            foreach (ShapedPlace p in places)
            {
                if (p.Row != 0 || p.Waits || p.Floor == 0) continue;
                if (!fronts.TryGetValue(p.Floor, out List<ShapedPlace> l)) { fronts[p.Floor] = l = new List<ShapedPlace>(); kinds[p.Floor] = 0; }
                l.Add(p);
                kinds[p.Floor] |= p.Station >= 0 ? 1 : 2;
            }
            var s = new Spot[places.Count];
            for (int i = 0; i < s.Length; i++)
            {
                ShapedPlace p = places[i];
                if (p.Station >= 0) { s[i] = Spot.Shooting; continue; }
                if (p.Waits) { s[i] = Spot.Wait; continue; }
                bool rank = p.Floor == 0 || p.Row == 0 || !kinds.TryGetValue(p.Floor, out int kind) || kind == 2;
                if (!rank && kinds[p.Floor] == 3)
                {
                    double least = double.MaxValue;
                    foreach (ShapedPlace q in fronts[p.Floor])
                    {
                        double d = (p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y) + (p.Z - q.Z) * (p.Z - q.Z);
                        if (d < least) { least = d; rank = q.Station < 0; }
                    }
                }
                s[i] = rank ? Spot.Rank : p.Row > 1 ? Spot.Deep : Spot.Close;
            }
            return s;
        }

        /// <summary>For each man the number of his place, -1 for none. men: x, y, z of each. castle: its ways on foot say where the men come up; without it that is told from where they stand.</summary>
        internal static int[] Who(IList<ShapedPlace> places, IList<double[]> men, IList<bool> shoots, ShapedCastle castle = null)
        {
            Spot[] spots = Spots(places);
            bool walls = Array.IndexOf(spots, Spot.Shooting) >= 0;
            List<int> archers = new List<int>(), foot = new List<int>();
            for (int i = 0; i < men.Count; i++) (shoots[i] ? archers : foot).Add(i);
            // the shooting places before all others, then row by row, those on open ground, on a wall and behind shooters each by themselves, and last where one waits
            var rows = new SortedDictionary<int, List<int>>();
            for (int i = 0; i < places.Count; i++)
            {
                int row = spots[i] == Spot.Shooting ? -1 : 3 * places[i].Row + (spots[i] == Spot.Wait ? 1000000 : spots[i] != Spot.Rank ? 2 : places[i].Floor != 0 ? 1 : 0);
                if (!rows.TryGetValue(row, out List<int> l)) rows[row] = l = new List<int>();
                l.Add(i);
            }
            var share = new Sharing(places, men, castle);
            foreach (List<int> row in rows.Values)
                switch (spots[row[0]])
                {
                    case Spot.Shooting: share.Fill(row, true, archers, null); break;
                    case Spot.Close: share.Fill(row, true, archers, foot); break;
                    case Spot.Deep: share.Fill(row, true, foot, null); break;
                    case Spot.Rank: share.Fill(row, false, foot, archers); break;
                    default: share.Fill(row, false, walls ? archers : foot, walls ? foot : archers); break;
                }
            // only when nothing else is left: archers deeper than one row, and at a shooting place men with nothing to shoot
            foreach (List<int> row in rows.Values)
                if (spots[row[0]] == Spot.Deep) share.Fill(row, true, archers, null);
                else if (spots[row[0]] == Spot.Shooting) share.Fill(row, true, foot, null);
            return share.Place;
        }

        /// <summary>How far, squared. For whoever stands on another floor the whole way counts double.</summary>
        internal static double Far(ShapedPlace p, double[] at) { return Far(p.X, p.Y, p.Z, at); }

        private static double Far(double x, double y, double z, double[] at)
        {
            double dx = x - at[0], dy = y - at[1], dz = z - at[2], d = dx * dx + dy * dy + dz * dz;
            return Math.Abs(dz) > Apart ? 4 * d : d;
        }

        private static double[] Of(ShapedPlace p) { return new[] { p.X, p.Y, p.Z }; }

        private static double Way(double[] m, ShapedPlace p) { return Math.Sqrt((m[0] - p.X) * (m[0] - p.X) + (m[1] - p.Y) * (m[1] - p.Y)); }

        /// <summary>One sharing out, row after row.</summary>
        private sealed class Sharing
        {
            internal readonly int[] Place;
            private readonly IList<ShapedPlace> _places;
            private readonly IList<double[]> _men;
            private readonly bool[] _taken;
            private readonly int[] _near;              // for each man the row's place nearest to him, and how far off it is
            private readonly double[] _away;

            internal Sharing(IList<ShapedPlace> places, IList<double[]> men, ShapedCastle castle)
            {
                _places = places;
                _men = men;
                _castle = castle;
                _taken = new bool[places.Count];
                Place = new int[men.Count];
                for (int m = 0; m < Place.Length; m++) Place[m] = -1;
                _near = new int[men.Count];
                _away = new double[men.Count];
            }

            /// <summary>The nearest men of the first kind get what is free of a row, and those of the second kind what they leave.</summary>
            internal void Fill(List<int> row, bool wall, List<int> first, List<int> second)
            {
                List<int> at = row.FindAll(p => !_taken[p]);
                if (at.Count == 0 || first.Count + (second == null ? 0 : second.Count) == 0) return;
                at.Sort(Right);
                if (!wall) { int floors = 0; foreach (int p in at) if (_places[p].Floor != 0) floors++; wall = floors * 2 >= at.Count; }
                if (wall) { Squares(at); Castle(); }
                var come = new List<int>();
                Take(at, wall, first, come);
                if (second != null) Take(at, wall, second, come);
                List<int> all = at;
                if (wall) Enter(at, come);
                if (at.Count > come.Count)             // more places than men: the best views, else the middle ones
                {
                    at = new List<int>(at);
                    at.Sort((a, b) => _places[b].View != _places[a].View ? _places[b].View.CompareTo(_places[a].View) : a.CompareTo(b));
                    if (_places[at[0]].View > 0) at = at.GetRange(0, come.Count);
                    else { at.Sort(Right); at = at.GetRange((at.Count - come.Count) / 2, come.Count); }
                    at.Sort(Right);
                    if (!wall) Nearest(at, wall, come);
                }
                if (wall) Farthest(all, new HashSet<int>(at), come); else Beside(come, at);
                foreach (int m in come) _taken[Place[m]] = true;
            }

            private int Right(int a, int b) { return _places[a].Along != _places[b].Along ? _places[a].Along.CompareTo(_places[b].Along) : a.CompareTo(b); }

            private void Take(List<int> at, bool wall, List<int> who, List<int> come)
            {
                if (come.Count == at.Count || who.Count == 0) return;
                Nearest(at, wall, who);
                who.Sort((a, b) => _away[a] != _away[b] ? _away[a].CompareTo(_away[b]) : a.CompareTo(b));
                int n = Math.Min(at.Count - come.Count, who.Count);
                come.AddRange(who.GetRange(0, n));
                who.RemoveRange(0, n);
            }

            /// <summary>For each man the place nearest to him and how far off it is. A long row is looked at coarsely first. Where the castle knows his way on foot, that counts.</summary>
            private void Nearest(List<int> at, bool wall, List<int> who)
            {
                foreach (int m in who)
                {
                    _near[m] = Nearest(at, wall, _men[m]);
                    double way = Math.Sqrt(Far(_places[_near[m]], _men[m]));
                    // the ways on foot are known from one square of 2 m to the next: of those in one square the nearer one comes first
                    _away[m] = wall && _way != null && !double.IsNaN(_way[m]) ? _way[m] + 0.01 * way : way;
                }
            }

            private int Nearest(List<int> at, bool wall, double[] to)
            {
                int beside = wall ? Close(to, to[0], to[1]) : -1;
                if (beside >= 0) return beside;
                int step = Math.Max(1, at.Count / 40), best = 0;
                double least = double.MaxValue;
                for (int n = 0; n < at.Count; n += step) { double d = Far(_places[at[n]], to); if (d < least) { least = d; best = n; } }
                int from = Math.Max(0, best - step + 1), end = Math.Min(at.Count, best + step);
                if (step > 1) for (int n = from; n < end; n++) { double d = Far(_places[at[n]], to); if (d < least) { least = d; best = n; } }
                return at[best];
            }

            // ---------------------------------------------------------------- in the open

            /// <summary>
            /// In the open: the men by where their nearest place lies along the line, those of one place by how far to its right they stand, and so into the row from left
            /// to right.
            /// </summary>
            private void Beside(List<int> come, List<int> at)
            {
                var right = new Dictionary<int, double>();
                foreach (int m in come) { ShapedPlace p = _places[_near[m]]; right[m] = (_men[m][0] - p.X) * p.Fy - (_men[m][1] - p.Y) * p.Fx; }
                come.Sort((a, b) =>
                {
                    int d = _places[_near[a]].Along.CompareTo(_places[_near[b]].Along);
                    if (d == 0) d = right[a].CompareTo(right[b]);
                    return d != 0 ? d : a.CompareTo(b);
                });
                // two men change places whenever their two ways together get shorter; ways that cross always do. In a short row each is held against each. In a long one that would take too long:
                // there first men far apart, for a crowd at one side of a ring or an arc begins wrong by half a row, and then neighbours
                int n = come.Count, beside = n <= Short ? n : 40;
                double[] x = new double[n], y = new double[n], px = new double[n], py = new double[n], way = new double[n];
                for (int i = 0; i < n; i++)
                {
                    x[i] = _men[come[i]][0]; y[i] = _men[come[i]][1]; px[i] = _places[at[i]].X; py[i] = _places[at[i]].Y;
                    way[i] = Math.Sqrt((x[i] - px[i]) * (x[i] - px[i]) + (y[i] - py[i]) * (y[i] - py[i]));
                }
                bool ring = n > 2 && (px[0] - px[n - 1]) * (px[0] - px[n - 1]) + (py[0] - py[n - 1]) * (py[0] - py[n - 1]) < Link * Link;      // its ends meet: the last is the first one's neighbour
                bool Change(int i, int k)
                {
                    double a = Math.Sqrt((x[i] - px[k]) * (x[i] - px[k]) + (y[i] - py[k]) * (y[i] - py[k])), b = Math.Sqrt((x[k] - px[i]) * (x[k] - px[i]) + (y[k] - py[i]) * (y[k] - py[i]));
                    if (a + b >= way[i] + way[k] - 1e-4) return false;
                    double t = x[i]; x[i] = x[k]; x[k] = t;
                    t = y[i]; y[i] = y[k]; y[k] = t;
                    int m = come[i]; come[i] = come[k]; come[k] = m;
                    way[i] = b; way[k] = a;
                    return true;
                }
                for (int round = 0; round < 3; round++)
                {
                    bool any = false;
                    for (int far = n / 2; far > beside; far = far * 4 / 5)
                        for (int i = 0; i < (ring ? n : n - far); i++) any |= Change(i, (i + far) % n);
                    var moved = new bool[n];
                    for (int i = 0; i < n; i++) moved[i] = true;
                    for (int turn = 0; turn < 12; turn++)
                    {
                        var next = new bool[n];        // only who has another place since the last turn, and his neighbours, need another look
                        bool some = false;
                        for (int i = 0; i < n; i++)
                            for (int s = 1; s <= beside && s < n; s++)
                            {
                                int k = i + s;
                                if (k >= n) { if (!ring) break; k -= n; }
                                if (!moved[i] && !moved[k] || !Change(i, k)) continue;
                                moved[i] = moved[k] = next[i] = next[k] = some = true;
                            }
                        moved = next;
                        any |= some;
                        if (!some) break;
                    }
                    if (!any || n <= beside) break;
                }
                for (int i = 0; i < n; i++) Place[come[i]] = at[i];
            }

            // ---------------------------------------------------------------- on walls

            private Dictionary<long, List<int>> _squares;

            private static long Key(double x, double y) { return ((long)Math.Floor(x / Link) << 32) ^ (uint)(int)Math.Floor(y / Link); }

            private void Squares(List<int> at)
            {
                _squares = new Dictionary<long, List<int>>();
                foreach (int p in at)
                {
                    long key = Key(_places[p].X, _places[p].Y);
                    if (!_squares.TryGetValue(key, out List<int> l)) _squares[key] = l = new List<int>();
                    l.Add(p);
                }
            }

            /// <summary>The nearest of the row's places in the squares about here; -1: none lies there.</summary>
            private int Close(double[] to, double x, double y)
            {
                int best = -1;
                double least = double.MaxValue;
                for (int u = -1; u <= 1; u++)
                    for (int v = -1; v <= 1; v++)
                    {
                        if (!_squares.TryGetValue(Key(x + u * Link, y + v * Link), out List<int> l)) continue;
                        foreach (int p in l) { double d = Far(_places[p], to); if (d < least) { least = d; best = p; } }
                    }
                return best;
            }

            /// <summary>He stands on the walk already, or comes along it: on its height, but for a walk's own gentle slope. Whoever stands lower or higher is on a stair or in the yard.</summary>
            private bool OnWalk(int m)
            {
                ShapedPlace p = _places[_near[m]];
                return Math.Abs(p.Z - _men[m][2]) <= Math.Min(Apart, 0.3 + 0.1 * Way(_men[m], p));
            }

            private double[] _metres, _cost;           // for each place how far it is on foot from the way in
            private int[] _back;                       // and the place before it on that way; Root: none, one comes to it from outside
            private int Root { get { return _places.Count; } }

            /// <summary>
            /// The places hang together like branches from the way in. From the farthest inwards: the men who stand on a branch take its farthest places in their order; whoever is too many
            /// there comes back in; and what stays free is filled from outside, the farthest place by the first who comes. So nobody ever has to pass a man who stands already.
            /// at: all places of the row. Those nobody takes still tell how the walk goes on, round a corner for instance. filled: the ones that get a man.
            /// </summary>
            private void Farthest(List<int> at, HashSet<int> filled, List<int> come)
            {
                _metres = new double[Root + 1];
                _cost = new double[Root + 1];
                _back = new int[Root + 1];
                foreach (int p in at) _cost[p] = double.MaxValue;
                var heap = new ShapedHeap();
                List<int> doors = Doors(at);
                bool known = doors.Count > 0;
                foreach (int p in doors) { _cost[p] = _metres[p]; _back[p] = Root; heap.Push(p, -_cost[p]); }
                if (!known)                            // the way in lies between two places as a rule: from there it goes on to both sides
                {
                    int first = Nearest(at, true, _door);
                    foreach (int p in at) if (p == first || _places[p].Floor == _places[first].Floor && Math.Abs(_places[p].Z - _door[2]) <= Apart && Way(_door, _places[p]) <= Link) Step(Root, p, heap);
                    // a place right at the stair's top: whoever stands there has the others farther on behind it, and goes on past them
                    if (Way(_door, _places[first]) < 0.5) foreach (int p in at) if (_cost[p] < double.MaxValue && _metres[p] > _metres[first]) _back[p] = first;
                }
                Spread(at, heap);
                Corners(at, known);
                var next = new List<int>[Root + 1];
                foreach (int p in at) if (_back[p] != Root) (next[_back[p]] ?? (next[_back[p]] = new List<int>())).Add(p);
                var who = new ShapedHeap[Root + 1];
                foreach (int m in come)
                {
                    int by = _near[m];
                    double way = Math.Sqrt(Far(_places[by], _men[m]));
                    // the way to him from where the most come from leads over that place: he comes along the walk, too. Whoever only trails far behind the others in the yard doesn't
                    bool walks = OnWalk(m) && !OnStair(m, known), there = known ? walks && way <= There || _toMan[m] > _metres[by] + Math.Max(There, _way[m] - There) : walks;
                    if (there) way = way <= There ? On(m, known, next, ref by) : _metres[by] + way;
                    else { by = Root; way = known ? _away[m] : Math.Sqrt(Far(_top[0], _top[1], _top[2], _men[m])); }
                    if (who[by] == null) who[by] = new ShapedHeap();
                    who[by].Push(m, way);
                }
                at.Sort((a, b) => _metres[a] != _metres[b] ? _metres[b].CompareTo(_metres[a]) : a.CompareTo(b));
                at.Add(Root);
                var open = new ShapedHeap[Root + 1];
                foreach (int p in at)
                {
                    if (filled.Contains(p)) { if (open[p] == null) open[p] = new ShapedHeap(); open[p].Push(p, _metres[p]); }
                    // of too many men those who stand farthest out stay, of too many places the farthest are filled, and the farthest by whoever is here first
                    int n = who[p] == null || open[p] == null ? 0 : Math.Min(who[p].Count, open[p].Count);
                    int[] last = new int[n], far = new int[n];
                    double[] off = new double[n];
                    for (int i = 0; i < n; i++) { who[p].Pop(out last[i], out double on); off[i] = -Math.Abs(on - _metres[p]); open[p].Pop(out far[i], out double _); }
                    Array.Sort(off, last);
                    for (int i = 0; i < n; i++) Place[last[i]] = far[n - 1 - i];
                    if (p == Root) break;
                    if (known && _back[p] == Root && who[p] != null)       // whoever goes back out by this way in: among those who come up, his metres to it count
                    {
                        var home = new ShapedHeap();
                        while (who[p].Pop(out int m, out double on)) home.Push(m, Math.Abs(on - _metres[p]));
                        who[p] = home;
                    }
                    Pour(open, p, _back[p]);
                    Pour(who, p, _back[p]);
                }
                at.RemoveAt(at.Count - 1);
            }

            /// <summary>
            /// How far from the way in he stands on the walk, and by which place: the next one farther on, or the last. Several men can stand about one place, and only by where each of them
            /// stands along the walk they keep their order. Of two side by side the one at the place itself counts as farther on, so that he keeps it.
            /// </summary>
            private double On(int m, bool known, List<int>[] next, ref int by)
            {
                double[] man = _men[m], here = Of(_places[by]);
                double least = 0.01, metres = _metres[by], aside = 0.001 * Way(man, _places[by]);
                int on = -1;
                if (next[by] != null) foreach (int q in next[by]) { double past = Past(man, here, Of(_places[q])); if (past > least) { least = past; on = q; } }
                if (on >= 0) { by = on; return metres + least - aside; }
                double[] before = _back[by] != Root ? Of(_places[_back[by]]) : known ? null : _door;
                double way = before == null ? 0 : Way(before, _places[by]);
                return way < 0.01 ? metres + Way(man, _places[by]) : metres + Past(man, before, here) - way - aside;
            }

            /// <summary>So many metres he is past the first point on the way to the second, with a minus before it.</summary>
            private static double Past(double[] man, double[] from, double[] to)
            {
                double dx = to[0] - from[0], dy = to[1] - from[1], l = Math.Sqrt(dx * dx + dy * dy);
                return l < 0.01 ? 0 : ((man[0] - from[0]) * dx + (man[1] - from[1]) * dy) / l;
            }

            /// <summary>
            /// Slantwise over a corner the way is shorter than past the place right at it. The walk leads past that one all the same: the places round the corner lie behind it, for whoever stands
            /// there too. A place is only ever put behind one that lies nearer to the way in, so the branches stay branches.
            /// </summary>
            private void Corners(List<int> at, bool known)
            {
                var near = new List<int>(at);
                near.Sort((a, b) => _metres[a] != _metres[b] ? _metres[a].CompareTo(_metres[b]) : a.CompareTo(b));
                var before = new HashSet<int>();
                double[] more = new double[Root + 1];      // by how much the way to each place has grown
                foreach (int q in near)
                {
                    int p = _back[q];
                    double was = _metres[q];
                    double[] from = p != Root ? Of(_places[p]) : known ? null : _door;
                    if (from != null)
                    {
                        double whole = Way(from, _places[q]), least = whole;
                        foreach (int c in Neighbours(q))
                        {
                            if (c == p || !before.Contains(c)) continue;
                            double to = Way(from, _places[c]), rest = Way(Of(_places[c]), _places[q]);
                            if (to >= whole || rest >= least || to + rest > 1.5 * whole || Across(_places[c], _places[q])) continue;
                            least = rest;
                            _back[q] = c;
                        }
                    }
                    _metres[q] = _back[q] == p ? was + more[p] : _metres[_back[q]] + Math.Sqrt(Far(_places[q], Of(_places[_back[q]])));
                    more[q] = _metres[q] - was;
                    before.Add(q);
                }
            }

            private static void Pour(ShapedHeap[] heaps, int from, int to)
            {
                ShapedHeap a = heaps[from], b = heaps[to];
                if (a == null || a.Count == 0) return;
                if (b == null) { heaps[to] = a; return; }
                if (a.Count > b.Count) { heaps[to] = a; a = b; b = heaps[to]; }
                while (a.Pop(out int what, out double weight)) b.Push(what, weight);
            }

            /// <summary>From the ways in along the walks to every place, from neighbour to neighbour: a long step costs more than two short ones, so the way leads past everybody who stands on it.</summary>
            private void Spread(List<int> at, ShapedHeap heap)
            {
                var done = new HashSet<int>();
                while (true)
                {
                    while (heap.Pop(out int p, out double _))
                        if (done.Add(p)) foreach (int q in Neighbours(p)) if (!done.Contains(q)) Step(p, q, heap);
                    if (done.Count == at.Count) return;
                    // a gap in the walk, or another floor: over it where the whole way is shortest, so that places far apart round a court are reached from both sides
                    int from = -1, to = -1;
                    double least = double.MaxValue;
                    foreach (int q in at)
                    {
                        if (done.Contains(q)) continue;
                        double[] there = Of(_places[q]);
                        foreach (int p in done)
                        {
                            double cost = _cost[p] + Cost(p, q, Math.Sqrt(Far(_places[p], there)));
                            if (cost < least) { least = cost; from = p; to = q; }
                        }
                    }
                    Step(from, to, heap);
                }
            }

            private double Cost(int p, int q, double way) { return way * Math.Sqrt(way) * (p != Root && Across(_places[p], _places[q]) ? 4 : 1); }

            /// <summary>
            /// Both men look along the line between them: the one place lies before the other, over the court or on the other edge of the wall, and the walk doesn't lead there. Round a corner only one of the
            /// two looks that way.
            /// </summary>
            private static bool Across(ShapedPlace a, ShapedPlace b)
            {
                double dx = b.X - a.X, dy = b.Y - a.Y;
                return Math.Min(Math.Abs(dx * a.Fx + dy * a.Fy), Math.Abs(dx * b.Fx + dy * b.Fy)) > 0.75 * Math.Sqrt(dx * dx + dy * dy);
            }

            private void Step(int p, int q, ShapedHeap heap)
            {
                double way = Math.Max(0.01, Math.Sqrt(Far(_places[q], p == Root ? _door : Of(_places[p])))), cost = _cost[p] + Cost(p, q, way);
                if (cost >= _cost[q]) return;
                _cost[q] = cost;
                _metres[q] = _metres[p] + way;
                _back[q] = p;
                heap.Push(q, -cost);
            }

            /// <summary>The places close by on the same floor; what lies close but is far off on foot is none.</summary>
            private IEnumerable<int> Neighbours(int p)
            {
                ShapedPlace a = _places[p];
                for (int u = -1; u <= 1; u++)
                    for (int v = -1; v <= 1; v++)
                    {
                        if (!_squares.TryGetValue(Key(a.X + u * Link, a.Y + v * Link), out List<int> l)) continue;
                        foreach (int q in l)
                        {
                            ShapedPlace b = _places[q];
                            double way = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
                            if (q == p || a.Floor != b.Floor || way > Link || Math.Abs(a.Z - b.Z) > Apart || _toPlace != null && Math.Abs(_toPlace[p] - _toPlace[q]) > 1.5 * way + 4) continue;
                            yield return q;
                        }
                    }
            }

            // ---------------------------------------------------------------- where they come up

            private readonly ShapedCastle _castle;
            private bool _asked;
            private double[] _way;                     // for each man the metres on foot to the nearest place on the walls; NaN: no way. Null: nothing is known of ways
            private double[] _toMan, _toPlace;         // on foot to each man and to each place from the middle one of those who come from outside

            /// <summary>Asked once, before the first row on a wall.</summary>
            private void Castle()
            {
                if (_asked || _castle == null) return;
                _asked = true;
                int[] man = new int[_men.Count], place = new int[_places.Count];
                for (int m = 0; m < man.Length; m++) man[m] = _castle.Start(_men[m][0], _men[m][1], _men[m][2]);
                for (int p = 0; p < place.Length; p++) place[p] = _places[p].Floor == 0 ? -1 : _castle.Near(_places[p].X, _places[p].Y, _places[p].Z, 1.2);
                double[] way = Metres(_castle.Metres(place, OnFoot), man);
                var come = new List<int>();
                for (int m = 0; m < man.Length; m++) if (way[m] > There) come.Add(m);
                if (come.Count == 0) for (int m = 0; m < man.Length; m++) if (!double.IsNaN(way[m])) come.Add(m);
                if (come.Count == 0) return;
                come.Sort((a, b) => way[a] != way[b] ? way[a].CompareTo(way[b]) : a.CompareTo(b));
                Dictionary<int, float> from = _castle.Metres(man[come[come.Count / 2]], OnFoot);
                _way = way;
                _toMan = Metres(from, man);
                _toPlace = Metres(from, place);
            }

            private double[] Metres(Dictionary<int, float> metres, int[] cells)
            {
                var d = new double[cells.Length];
                for (int i = 0; i < d.Length; i++) d[i] = cells[i] >= 0 && metres.TryGetValue(_castle.Knot(cells[i]), out float far) ? far : double.NaN;
                return d;
            }

            /// <summary>By the castle's ways on foot: the places to which one comes past no other of the row, each with its metres. There can be several stairs. Empty: not known.</summary>
            private List<int> Doors(List<int> at)
            {
                var doors = new List<int>();
                if (_toPlace == null) return doors;
                foreach (int p in at)
                {
                    bool first = !double.IsNaN(_toPlace[p]);
                    if (first) foreach (int q in Neighbours(p)) if (_toPlace[q] < _toPlace[p] || _toPlace[q] == _toPlace[p] && q < p) { first = false; break; }
                    if (!first) continue;
                    _metres[p] = _toPlace[p];
                    doors.Add(p);
                }
                return doors;
            }

            private double[] _top, _door;              // without the castle's ways: the point at which the men come up, and the point of the walk they come to there
            private double _slope;                     // how steeply the file of men comes up to it; 0: not known

            /// <summary>
            /// On the last steps of a stair, though hardly lower than the walk: his way goes up to the stair's top first, and not from where he stands along the wall. Of two on a stair that runs along the wall
            /// the one behind would else count as farther on, and the first would be passed (battle-shaped.first-goes-farthest).
            /// </summary>
            private bool OnStair(int m, bool known)
            {
                double[] man = _men[m];
                if (known)
                {
                    if (!_castle.Stair(man[0], man[1], man[2])) return false;
                    int door = _near[m];
                    while (_back[door] != Root) door = _back[door];
                    return _toMan[m] <= _metres[door] + 1;       // seen from where the most come from he stands before the way in; steps on the walk itself lie behind it
                }
                return _slope > 0 && Deep(m) > 0.5 * _slope * Math.Sqrt((man[0] - _top[0]) * (man[0] - _top[0]) + (man[1] - _top[1]) * (man[1] - _top[1]));
            }

            /// <summary>
            /// Without the castle: men on the walk's own height come along it, to the place most of them are nearest to. A file on a stair points to the stair's top. Of men in the yard the middle
            /// counts, or the walk's end when that lies above them.
            /// </summary>
            private void Enter(List<int> at, List<int> come)
            {
                _slope = 0;
                var below = come.FindAll(m => !OnWalk(m));
                if (below.Count == 0)
                {
                    var many = new Dictionary<int, int>();
                    int most = _near[come[0]];
                    foreach (int m in come) { many.TryGetValue(_near[m], out int n); many[_near[m]] = n + 1; if (n + 1 > many[most]) most = _near[m]; }
                    _top = _door = Of(_places[most]);
                    return;
                }
                int top = -1, next = -1;
                foreach (int m in come) if (Deep(m) > 0.3 && (top < 0 || Deep(m) < Deep(top))) top = m;
                double least = 3.5, x = 0, y = 0;
                foreach (int m in come)
                {
                    double far = Math.Sqrt((_men[m][0] - _men[top][0]) * (_men[m][0] - _men[top][0]) + (_men[m][1] - _men[top][1]) * (_men[m][1] - _men[top][1]));
                    if (Deep(m) < Deep(top) + 0.8 || far >= least || Deep(m) - Deep(top) < 0.35 * far) continue;
                    least = far;
                    next = m;
                }
                if (next >= 0)
                {
                    double up = Deep(top) / (Deep(next) - Deep(top));
                    _top = new[] { _men[top][0] + (_men[top][0] - _men[next][0]) * up, _men[top][1] + (_men[top][1] - _men[next][1]) * up, _places[_near[top]].Z };
                    _door = OnTo(at, _top);
                    _slope = (Deep(next) - Deep(top)) / Math.Max(0.1, least);
                    return;
                }
                var ends = new HashSet<int>();
                foreach (int m in below)
                {
                    x += _men[m][0] / below.Count;
                    y += _men[m][1] / below.Count;
                    if (End(at, _near[m])) ends.Add(_near[m]);
                }
                _top = OnTo(at, new[] { x, y, _places[_near[below[0]]].Z });
                foreach (int end in ends) if (ends.Count == 1) _top = Of(_places[end]);
                _door = _top;
            }

            /// <summary>The point of the walk nearest to this one: a place, or a point between it and one that lies beside it along the walk.</summary>
            private double[] OnTo(List<int> at, double[] to)
            {
                ShapedPlace a = _places[Nearest(at, true, to)];
                double[] best = Of(a);
                double least = Way(to, a);
                foreach (int q in at)
                {
                    ShapedPlace b = _places[q];
                    double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
                    if (!Along(a, b, l)) continue;
                    double t = Math.Max(0, Math.Min(1, ((to[0] - a.X) * dx + (to[1] - a.Y) * dy) / (l * l)));
                    double[] on = { a.X + dx * t, a.Y + dy * t, a.Z + (b.Z - a.Z) * t };
                    double way = Math.Sqrt((to[0] - on[0]) * (to[0] - on[0]) + (to[1] - on[1]) * (to[1] - on[1]));
                    if (way >= least - 1e-9) continue;
                    least = way;
                    best = on;
                }
                return best;
            }

            /// <summary>How far below or above the walk he stands.</summary>
            private double Deep(int m) { return Math.Abs(_places[_near[m]].Z - _men[m][2]); }

            /// <summary>The walk goes on from the one place to the other, which lies so many metres off.</summary>
            private static bool Along(ShapedPlace a, ShapedPlace b, double way) { return way >= 0.01 && way <= 2 * Link && a.Floor == b.Floor && Math.Abs(a.Z - b.Z) <= Apart && !Across(a, b); }

            /// <summary>All places to which the walk goes on from this one lie to one side: here it ends.</summary>
            private bool End(List<int> at, int p)
            {
                double x = 0, y = 0;
                int n = 0;
                foreach (int q in at)
                {
                    double way = Way(Of(_places[q]), _places[p]);
                    if (!Along(_places[p], _places[q], way)) continue;
                    x += (_places[q].X - _places[p].X) / way;
                    y += (_places[q].Y - _places[p].Y) / way;
                    n++;
                }
                return n > 0 && Math.Sqrt(x * x + y * y) > 0.9 * n;
            }
        }
    }
}
