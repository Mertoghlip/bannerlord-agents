using System;
using System.Collections.Generic;
using BannerlordAgents.Common;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The castle's shooting stations: every place on a wall, on a tower's floors, in a covered walk or above a gate where a man can stand and has a free line out.
    /// Nothing is known of a map beforehand. Its walking ground says where men can stand and how it hangs together (Read, beside the game); sight lines through the
    /// scene say who sees out (Work, a little in each frame). Two kinds of station are told apart: over the field, and over the castle's own yard.
    /// </summary>
    internal sealed class ShapedCastle
    {
        /// <summary>The field is asked for in this many directions and at these distances: each pair is one bit of what a man sees.</summary>
        internal const int Ways = 24, Bands = 4;
        /// <summary>He looks so many directions to each side of straight ahead: 75 degrees.</summary>
        internal const int Wide = 5;
        internal static readonly double[] Reach = { 15, 30, 50, 80 };
        internal static readonly double[] Dx = new double[Ways], Dy = new double[Ways];
        /// <summary>A man's eye and the breast he aims at, above the ground; and how high a man stands in another's way.</summary>
        internal const double Eye = 1.6, Breast = 1.2, Tall = 1.75;
        /// <summary>Stations lie this far apart at least, and no farther than this from the ground's edge: behind the first two men nobody sees past them (metres).</summary>
        private const double Mesh = 0.8, Rim = 1.3;
        private const double Brim = Rim + 0.4;         // the first cell that isn't there any more: its own edge lies up to 40 cm before that
        /// <summary>A man at a slit stands no farther than this from the floor's edge (metres).</summary>
        private const double AtSlit = 1.7;
        /// <summary>Whoever sees out in few directions, and only over more of his own floor than this, stands farther back in a room: the opening belongs to the man right behind it (metres).</summary>
        private const double Back = 2.5;
        /// <summary>So close to each other two men stand at two slits (metres).</summary>
        private const double Narrowest = 0.7;
        /// <summary>Whoever sees out in no more directions than this may stand at a slit.</summary>
        private const int Few = 3;
        /// <summary>A floor is one that lies this much above ground beside it (metres).</summary>
        private const double Above = 2.5;
        /// <summary>What lies this much above the bare ground is built; bare ground is a floor only as near as this to the edge of a steep drop, as wide as a walk behind a palisade (metres).</summary>
        private const double Built = 0.5, Brink = 3;
        /// <summary>A piece of yard smaller than this is none to wait in (square metres).</summary>
        private const double Court = 4;
        /// <summary>No floor is smaller than this (square metres).</summary>
        private const double Ledge = 3;
        /// <summary>No floor is larger than this, all the walls that hang together with it included (square metres).</summary>
        private const double Bastion = 30000;
        /// <summary>Ground that rises more than this within 1.6 m is as steep as a stair (metres); and what lies this much above another floor lies over it.</summary>
        private const float Steep = 0.7f;
        /// <summary>So many cells of 0.4 m on from a stair its first and last steps still belong to it, as long as there is lower and higher ground beside them, by more than this (metres).</summary>
        private const int Onward = 5;
        private const float Rise = 0.1f;
        private const double Over = 2;
        /// <summary>Two floors no more than so many cells of 0.4 m apart, at heights that differ by less than this, are one walk: a threshold, a step, a tower's door (metres).</summary>
        private const int Threshold = 7;
        private const double Even = 1;
        /// <summary>Within this of a gate the view of its ground is asked for, and so far before it that ground reaches (metres).</summary>
        internal const double GateNear = 40, GateAhead = 15;
        /// <summary>Open ground smaller than this is a scrap between walls (square metres); so far before a gate the attackers' ground is looked for, and on so many of the steps of a metre it must lie.</summary>
        private const double Scrap = 100;
        private const int GateOut = 30, GateSteps = 5;
        private const float Coarse = 4;                // the field's heights are kept in squares of this size
        private const int Margin = (int)(CastleGround.Out / Coarse);      // and so many squares beyond the cells to each side
        private const byte None = 255;

        static ShapedCastle()
        {
            for (int k = 0; k < Ways; k++) { Dx[k] = Math.Cos(k * 2 * Math.PI / Ways); Dy[k] = Math.Sin(k * 2 * Math.PI / Ways); }
        }

        /// <summary>A set of what is seen: a bit for each direction and distance.</summary>
        internal struct Sight
        {
            internal ulong A, B;
            internal int Count { get { return Ones(A) + Ones(B); } }
            internal void Set(int bit) { if (bit < 64) A |= 1UL << bit; else B |= 1UL << (bit - 64); }
            internal bool Has(int bit) { return bit < 64 ? (A >> bit & 1) != 0 : (B >> (bit - 64) & 1) != 0; }
            internal Sight Without(Sight o) { return new Sight { A = A & ~o.A, B = B & ~o.B }; }
            internal Sight Both(Sight o) { return new Sight { A = A & o.A, B = B & o.B }; }

            private static int Ones(ulong v)
            {
                v -= v >> 1 & 0x5555555555555555UL;
                v = (v & 0x3333333333333333UL) + (v >> 2 & 0x3333333333333333UL);
                return (int)(((v + (v >> 4)) & 0x0F0F0F0F0F0F0F0FUL) * 0x0101010101010101UL >> 56);
            }
        }

        /// <summary>What a place sees of the ground in and before one gate.</summary>
        internal sealed class GateGround
        {
            internal double[] Gate;                    // which one, as Gates has it
            internal double[][] Seen;                  // of the points asked there those he sees
            internal double Share;                     // 0 to 1: how many of them that is
        }

        /// <summary>A place from which one can shoot.</summary>
        internal sealed class Station
        {
            internal int Number, Cell, Floor;
            internal bool Inside;                      // he looks down into the yard, not out to the field
            internal double X, Y, Z, Fx, Fy;
            internal int Out;                          // the direction straight over the wall
            internal double Low;                       // the field's height before him, for the slope of his look
            internal Sight Sees;
            internal int Field;                        // how many bits have field at all, seen or not
            internal GateGround[] Ahead;               // for each gate whose ground he sees something of, what he sees; null: none
            internal double Gate;                      // 0 to 1: how much he sees of the ground in and before a gateway, of the one he sees most of
            internal bool Slit;                        // the opening before him is too narrow for two men
            internal double[] Slot;                    // where that opening is, x and y; null: it isn't one
        }

        private readonly CastleCells _c;
        private readonly double _x0, _y0;
        private bool[] _field, _stair, _up, _built;
        private bool[] _steps;                         // what stays free as a stair: with its first and last steps, which part no floors, and the ground so close under it that nobody stands upright there
        private float[] _climb;                        // how much the ground rises about each cell, 0.8 m to each side
        private readonly byte[][] _side = new byte[2][];        // for floors: the direction in which the ground falls away, 0 towards the field, 1 towards the yard
        private readonly float[][] _fall = new float[2][];      // and how far off that edge is (metres)
        private readonly List<bool> _scrap = new List<bool> { true };   // for each floor: too small to be one, a ladder's middle or a ledge
        private int[] _floor, _part;                   // floors that hang together without stairs or slopes as steep; ground that hangs together on foot
        private int[] _down;                           // for each cell the cell of the yard one comes to first on foot
        private readonly float[][] _far = new float[2][];       // the lowest ground of the field, of the yard, in each coarse square; NaN: none
        private int _fx, _fy;
        private List<int[]> _offered;                  // for each man's room the cells he could stand on, the best guess first
        private int _next;
        private readonly Dictionary<int[], double[]> _marked = new Dictionary<int[], double[]>();      // for a man's room the place in it that the map marks for an archer
        private readonly Dictionary<long, List<int[]>> _inside = new Dictionary<long, List<int[]>>();   // the same over the yard, by squares of 2 m
        private List<Station> _stations = new List<Station>();
        private readonly Dictionary<long, List<Station>> _at = new Dictionary<long, List<Station>>();

        /// <summary>The sight lines over the field are through.</summary>
        internal bool Ready { get; private set; }
        internal int Lines { get; private set; }       // how many sight lines it has asked for
        internal int Offered { get { return _offered.Count; } }
        internal IReadOnlyList<Station> Stations { get { return _stations; } }
        internal IReadOnlyList<double[]> Gates { get { return _c.Gates; } }

        private ShapedCastle(CastleCells cells)
        {
            _c = cells;
            _x0 = cells.X0;
            _y0 = cells.Y0;
        }

        /// <summary>
        /// Reads the castle from the map's files; it takes seconds and belongs beside the game. closed: the groups of ground that are shut in this battle. Null, with
        /// the fault, when the files can't be read or hold no walls.
        /// </summary>
        internal static ShapedCastle Read(string folder, string levels, ICollection<int> closed, out string fault)
        {
            CastleCells cells = CastleCells.Read(folder, levels, closed, 60, out fault);
            if (cells == null) return null;
            var castle = new ShapedCastle(cells);
            castle.Lay();
            if (castle._offered.Count == 0) { fault = "no walls or floors above the ground"; return null; }
            return castle;
        }

        private double X(int i) { return _x0 + (_c.Cell[i] % _c.Nx + 0.5) * CastleCells.Size; }
        private double Y(int i) { return _y0 + (_c.Cell[i] / _c.Nx + 0.5) * CastleCells.Size; }

        // ---------------------------------------------------------------- what the walking ground tells

        private void Lay()
        {
            Field();
            Parts();
            Heights();
            Floors();
            Down();
            Sides();
            Net();
            Yards();
            Offer();
        }

        /// <summary>
        /// The field is the open ground the attackers come from: what lies before a gate, and where their ladders, towers and ram stand. The largest open ground may be a plain
        /// behind the town, where nobody storms. Only where a map tells neither, the largest counts, and what is at least a quarter as large. Scraps between the walls are none.
        /// </summary>
        private void Field()
        {
            int n = _c.N;
            _field = new bool[n];
            var part = new int[n];
            var size = new List<int> { 0 };
            var stack = new Stack<int>();
            for (int i = 0; i < n; i++)
            {
                if (part[i] != 0 || _c.Digit[i] == 1) continue;
                int id = size.Count, count = 0;
                part[i] = id;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int k = stack.Pop();
                    count++;
                    for (int d = 0; d < 8; d++)
                    {
                        int j = _c.Link[8 * k + d];
                        if (j >= 0 && part[j] == 0 && _c.Digit[j] != 1) { part[j] = id; stack.Push(j); }
                    }
                }
                size.Add(count);
            }
            int most = 0;
            foreach (int s in size) most = Math.Max(most, s);
            var theirs = new HashSet<int>();
            foreach (double[] g in _c.Gates)
            {
                var steps = new Dictionary<int, int>();
                for (int t = 3; t <= GateOut; t++)
                {
                    int j = Near(g[0] + g[3] * t, g[1] + g[4] * t, g[2], 3 + t * 0.2), id = j < 0 ? 0 : part[j];
                    if (id == 0) continue;
                    steps.TryGetValue(id, out int had);
                    steps[id] = had + 1;
                    if (had + 1 >= GateSteps && Large(size[id])) theirs.Add(id);
                }
            }
            foreach (double[] g in _c.Gear)
                for (int u = -1; u <= 1; u++)
                    for (int v = -1; v <= 1; v++)
                    {
                        int j = Near(g[0] + u, g[1] + v, g[2], 4), id = j < 0 ? 0 : part[j];
                        if (id != 0 && Large(size[id])) theirs.Add(id);
                    }
            for (int i = 0; i < n; i++) _field[i] = part[i] > 0 && (theirs.Count > 0 ? theirs.Contains(part[i]) : size[part[i]] * 4L >= most);
        }

        private static bool Large(int cells) { return cells * CastleCells.Size * CastleCells.Size >= Scrap; }

        /// <summary>Ground that hangs together on foot without crossing the field: whoever stands on one part can't get to another.</summary>
        private void Parts()
        {
            _part = new int[_c.N];
            var stack = new Stack<int>();
            int id = 0;
            for (int i = 0; i < _c.N; i++)
            {
                if (_part[i] != 0 || _field[i]) continue;
                _part[i] = ++id;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int k = stack.Pop();
                    for (int d = 0; d < 8; d++) Join(_c.Link[8 * k + d], id, stack);
                    if (_c.Bridge.TryGetValue(k, out List<int> over)) foreach (int j in over) Join(j, id, stack);
                }
            }
        }

        private void Join(int j, int id, Stack<int> stack)
        {
            if (j < 0 || _part[j] != 0 || _field[j]) return;
            _part[j] = id;
            stack.Push(j);
        }

        private int Square(double x, double y)
        {
            int a = (int)Math.Floor((x - _x0) / Coarse) + Margin, b = (int)Math.Floor((y - _y0) / Coarse) + Margin;
            return a < 0 || b < 0 || a >= _fx || b >= _fy ? -1 : b * _fx + a;
        }

        /// <summary>What is a floor above the ground, what is a stair, and how high the ground to shoot at lies in each coarse square.</summary>
        private void Heights()
        {
            int n = _c.N, gx = (int)(_c.Nx * CastleCells.Size) + 2, gy = (int)(_c.Ny * CastleCells.Size) + 2;
            var low = new float[gx * gy];
            for (int i = 0; i < low.Length; i++) low[i] = float.MaxValue;
            int Metre(double x, double y) { return Math.Max(0, Math.Min(gy - 1, (int)(y - _y0))) * gx + Math.Max(0, Math.Min(gx - 1, (int)(x - _x0))); }
            var outside = (float[])low.Clone();        // the same of the field alone
            var theirs = new HashSet<int>();           // the pieces of ground the field belongs to, for what lies beyond the cells
            foreach (int[] f in _c.Outside) if (_field[f[0]]) theirs.Add(f[1]);
            for (int i = 0; i < n; i++) { int m = Metre(X(i), Y(i)); if (_c.Z[i] < low[m]) low[m] = _c.Z[i]; if (_field[i] && _c.Z[i] < outside[m]) outside[m] = _c.Z[i]; }
            foreach (double[] p in _c.Beyond)
            {
                if (p[0] < _x0 || p[1] < _y0 || p[0] >= _x0 + gx || p[1] >= _y0 + gy) continue;
                int m = Metre(p[0], p[1]);
                low[m] = Math.Min(low[m], (float)p[2]);
                if (theirs.Contains((int)p[3])) outside[m] = Math.Min(outside[m], (float)p[2]);
            }
            // the bare ground's height is known for the middle of each metre; between them it is reckoned, or every steep slope would seem built
            var bare = new float[low.Length];
            for (int i = 0; i < bare.Length; i++) bare[i] = float.MaxValue;
            for (int i = 0; i < n; i++) bare[Metre(X(i), Y(i))] = _c.Bare[i];
            float Ground(int i)
            {
                double x = X(i) - 0.5, y = Y(i) - 0.5, s = x - _x0 - Math.Floor(x - _x0), t = y - _y0 - Math.Floor(y - _y0);
                float a = bare[Metre(x, y)], b = bare[Metre(x + 1, y)], c = bare[Metre(x, y + 1)], d = bare[Metre(x + 1, y + 1)];
                return Math.Max(Math.Max(a, b), Math.Max(c, d)) > float.MaxValue / 2 ? _c.Bare[i] : (float)((a * (1 - s) + b * s) * (1 - t) + (c * (1 - s) + d * s) * t);
            }
            _built = new bool[n];
            _up = new bool[n];
            _stair = new bool[n];
            _climb = new float[n];
            for (int i = 0; i < n; i++)
            {
                float lo = _c.Z[i], hi = _c.Z[i];
                for (int d = 0; d < 8; d++)
                {
                    int j = _c.Link[8 * i + d];
                    if (j < 0) continue;
                    if (_c.Link[8 * j + d] >= 0) j = _c.Link[8 * j + d];      // two cells on: 0.8 m, a stair's step and more
                    lo = Math.Min(lo, _c.Z[j]);
                    hi = Math.Max(hi, _c.Z[j]);
                }
                _built[i] = _c.Bare[i] > float.MaxValue / 2 || Math.Abs(_c.Z[i] - Ground(i)) > Built;
                _climb[i] = hi - lo;
                _stair[i] = _built[i] && _climb[i] > Steep;
                if (_field[i]) continue;
                double x = X(i), y = Y(i);
                for (int r = 0; r < 4 && !_up[i]; r++)
                    for (int k = 0; k < Ways && !_up[i]; k += 2)
                        _up[i] = low[Metre(x + Dx[k] * (r * 2.5), y + Dy[k] * (r * 2.5))] < _c.Z[i] - Above;
                if (_up[i] && !_built[i]) _up[i] = AtDrop(i, (a, b) => low[Metre(a, b)], (a, b) => outside[Metre(a, b)]);
            }
            Platforms();
            Steps();
            _fx = (int)(_c.Nx * CastleCells.Size / Coarse) + 2 + 2 * Margin;
            _fy = (int)(_c.Ny * CastleCells.Size / Coarse) + 2 + 2 * Margin;
            for (int side = 0; side < 2; side++)
            {
                _far[side] = new float[_fx * _fy];
                for (int i = 0; i < _far[side].Length; i++) _far[side][i] = float.NaN;
            }
            for (int i = 0; i < n; i++)
            {
                if (!_field[i] && (_up[i] || _stair[i])) continue;
                float[] far = _far[_field[i] ? 0 : 1];
                int s = Square(X(i), Y(i));
                if (float.IsNaN(far[s]) || _c.Z[i] < far[s]) far[s] = _c.Z[i];
            }
            // the cells end some way out from the gates and wall pieces, the field doesn't: a wall far from them has as much of it before it as any other
            foreach (double[] p in _c.Beyond)
            {
                int s = theirs.Contains((int)p[3]) ? Square(p[0], p[1]) : -1;
                if (s >= 0 && (float.IsNaN(_far[0][s]) || p[2] < _far[0][s])) _far[0][s] = (float)p[2];
            }
        }

        /// <summary>
        /// A stair's lowest steps lie so close over the bare ground that they don't count as built, and its first and last ones are hardly as steep, with the level ground so near. They belong to it all the
        /// same, and who stands there stands in the way up (battle-shaped.left-out).
        /// </summary>
        private void Steps()
        {
            _steps = (bool[])_stair.Clone();
            var now = new List<int>();
            for (int i = 0; i < _stair.Length; i++) if (_stair[i]) now.Add(i);
            bool Between(int i)
            {
                bool lower = false, higher = false;
                for (int d = 0; d < 8; d++)
                {
                    int j = _c.Link[8 * i + d];
                    if (j < 0) continue;
                    if (_c.Link[8 * j + d] >= 0) j = _c.Link[8 * j + d];
                    lower |= _c.Z[j] < _c.Z[i] - Rise;
                    higher |= _c.Z[j] > _c.Z[i] + Rise;
                }
                return lower && higher;
            }
            for (int n = 0; n < Onward; n++)
            {
                var next = new List<int>();
                foreach (int i in now)
                    for (int d = 0; d < 8; d++)
                    {
                        int j = _c.Link[8 * i + d];
                        if (j < 0 || _steps[j] || !Between(j)) continue;
                        _steps[j] = true;
                        next.Add(j);
                    }
                now = next;
            }
            for (int i = 0; i + 1 < _c.N; i++) if (_steps[i + 1] && _c.Cell[i] == _c.Cell[i + 1] && _c.Z[i + 1] - _c.Z[i] < 2) _steps[i] = true;
        }

        /// <summary>
        /// Bare ground right at a steep drop, a hill fort's edge with its palisade: within a walk's width it ends, and beyond the end the field lies far enough below, or other ground that falls
        /// away as steeply as a wall. Down a slope or round a rock on it one can go on: that is a hillside, and no wall.
        /// </summary>
        private bool AtDrop(int i, Func<double, double, float> low, Func<double, double, float> outside)
        {
            if (_c.Clear[i] > Brink) return false;
            for (int k = 0; k < Ways; k++)
            {
                double end = -1, z = _c.Z[i];
                for (double t = 0.4; t <= 7.6; t += 0.4)
                {
                    double x = X(i) + Dx[k] * t, y = Y(i) + Dy[k] * t;
                    int j = Near(x, y, z, end < 0 ? 0.6 : 1.2);
                    if (end < 0 && j >= 0 && t <= Brink) { z = _c.Z[j]; continue; }
                    if (j >= 0 && !_field[j]) break;   // it goes on: no edge, or a gap no wider than a rock. The field close below, though, lies beyond a palisade
                    if (end < 0) end = t;
                    if (outside(x, y) < _c.Z[i] - Above || low(x, y) < _c.Z[i] - Math.Max(Above, t - end)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The middle of a wide bastion lies farther than that from any low ground and is a floor all the same: built ground that hangs together without stairs, no larger
        /// than a bastion, and a quarter of it a floor, is one throughout. Without this men who wait below would be sent there. A raised yard is bare ground, and none.
        /// </summary>
        private void Platforms()
        {
            var done = new bool[_c.N];
            var part = new List<int>();
            for (int i = 0; i < _c.N; i++)
            {
                if (done[i] || !_up[i] || !_built[i] || _stair[i] || _field[i]) continue;
                part.Clear();
                part.Add(i);
                done[i] = true;
                int up = 0;
                for (int n = 0; n < part.Count; n++)
                {
                    int k = part[n];
                    if (_up[k]) up++;
                    for (int d = 0; d < 8; d++) { int j = _c.Link[8 * k + d]; if (j >= 0 && !done[j] && _built[j] && !_stair[j] && !_field[j]) { done[j] = true; part.Add(j); } }
                }
                if (part.Count * CastleCells.Size * CastleCells.Size > Bastion || up * 4 < part.Count) continue;
                foreach (int k in part) _up[k] = true;
            }
        }

        /// <summary>
        /// Numbers the floors, so that two walks have two numbers also at one height, when only stairs or the yard join them. A slope as steep as a stair parts them too, built or bare
        /// ground. A walk that goes on at nearly the same height within a few steps, through a tower or over a threshold, is one. A ramp too gentle for a stair can lead up over the floor it
        /// began on: that floor is parted where it climbs most, for no floor lies over itself.
        /// </summary>
        private void Floors()
        {
            int n = _c.N;
            int[] whole = Flood(i => _up[i] && !_stair[i], out List<int> sizes), part, same;
            List<int> level;
            var limit = new float[n];
            for (int i = 0; i < n; i++) limit[i] = Steep;
            for (int round = 0; ; round++)
            {
                part = Flood(i => _up[i] && _climb[i] <= limit[i], out level);
                same = Together(part, level, limit, i => !Small(sizes[whole[i]]));
                HashSet<int> twice = Twice(part, same);
                if (twice.Count == 0 || round == 6) break;
                for (int i = 0; i < n; i++) if (part[i] != 0 && twice.Contains(One(same, part[i]))) limit[i] *= 0.7f;
            }
            // the slopes between them, and what is too small to be a floor, go with the floor nearest on foot
            _floor = new int[n];
            var number = new Dictionary<int, int>();
            var now = new Queue<int>();
            int Number(int key, int i)
            {
                if (!number.TryGetValue(key, out int id)) { number[key] = id = _scrap.Count; _scrap.Add(Small(sizes[whole[i]])); }
                return id;
            }
            for (int i = 0; i < n; i++)
            {
                if (whole[i] == 0 || part[i] == 0 || Small(level[One(same, part[i])])) continue;
                _floor[i] = Number(One(same, part[i]), i);
                now.Enqueue(i);
            }
            while (now.Count > 0)
            {
                int k = now.Dequeue();
                for (int d = 0; d < 8; d++) { int j = _c.Link[8 * k + d]; if (j >= 0 && whole[j] != 0 && _floor[j] == 0 && !Lies(j, _floor[k])) { _floor[j] = _floor[k]; now.Enqueue(j); } }
            }
            for (int i = 0; i < n; i++) if (whole[i] != 0 && _floor[i] == 0) _floor[i] = Number(-whole[i], i);
        }

        private static int One(int[] same, int k) { while (same[k] != k) k = same[k] = same[same[k]]; return k; }

        /// <summary>From every level cell a few steps out: where two of them meet at nearly one height, their parts are one. The gentler the ground they were parted at, the nearer the heights must be.</summary>
        private int[] Together(int[] part, List<int> level, float[] limit, Func<int, bool> counts)
        {
            var same = new int[level.Count];
            for (int k = 0; k < same.Length; k++) same[k] = k;
            int[] from = new int[_c.N], steps = new int[_c.N];
            var now = new Queue<int>();
            for (int i = 0; i < from.Length; i++) { from[i] = part[i] != 0 && counts(i) ? i : -1; if (from[i] >= 0) now.Enqueue(i); }
            while (now.Count > 0)
            {
                int k = now.Dequeue();
                for (int d = 0; d < 8; d++)
                {
                    int j = _c.Link[8 * k + d];
                    if (j < 0 || _field[j]) continue;
                    if (from[j] < 0) { if (2 * steps[k] >= Threshold) continue; from[j] = from[k]; steps[j] = steps[k] + 1; now.Enqueue(j); continue; }
                    int a = One(same, part[from[k]]), b = One(same, part[from[j]]);
                    double even = Even * Math.Min(limit[from[k]], limit[from[j]]) / Steep;
                    if (a == b || steps[k] + steps[j] >= Threshold || Math.Abs(_c.Z[from[k]] - _c.Z[from[j]]) >= even) continue;
                    same[b] = a;
                    level[a] += level[b];
                }
            }
            return same;
        }

        /// <summary>The floors that lie over themselves.</summary>
        private HashSet<int> Twice(int[] part, int[] same)
        {
            var twice = new HashSet<int>();
            for (int c = 0; c + 1 < _c.First.Length; c++)
                for (int a = _c.First[c]; a < _c.First[c + 1]; a++)
                    for (int b = a + 1; b < _c.First[c + 1]; b++)
                        if (part[a] != 0 && part[b] != 0 && Math.Abs(_c.Z[a] - _c.Z[b]) > Over && One(same, part[a]) == One(same, part[b])) twice.Add(One(same, part[a]));
            return twice;
        }

        /// <summary>This floor lies over or under the cell already.</summary>
        private bool Lies(int i, int floor)
        {
            for (int j = _c.First[_c.Cell[i]]; j < _c.First[_c.Cell[i] + 1]; j++) if (_floor[j] == floor && Math.Abs(_c.Z[j] - _c.Z[i]) > Over) return true;
            return false;
        }

        private static bool Small(int cells) { return cells * CastleCells.Size * CastleCells.Size < Ledge; }

        /// <summary>Numbers what hangs together on foot of the cells asked for, from 1 on, and counts how many each has; 0: not asked for.</summary>
        private int[] Flood(Func<int, bool> of, out List<int> sizes)
        {
            var id = new int[_c.N];
            sizes = new List<int> { 0 };
            var stack = new Stack<int>();
            for (int i = 0; i < id.Length; i++)
            {
                if (id[i] != 0 || !of(i)) continue;
                int own = id[i] = sizes.Count, count = 0;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int k = stack.Pop();
                    count++;
                    for (int d = 0; d < 8; d++) { int j = _c.Link[8 * k + d]; if (j >= 0 && id[j] == 0 && of(j)) { id[j] = own; stack.Push(j); } }
                }
                sizes.Add(count);
            }
            return id;
        }

        private int _yard;                             // the ground that hangs together with the castle's yard; 0: there is no yard, and nothing is known of ways to it
        private readonly HashSet<int> _reached = new HashSet<int>();        // the pieces of ground to which men of the garrison get on foot

        /// <summary>
        /// From the castle's yard on foot over all that hangs together with it, over a breach's rubble too: each cell learns where one comes down from it. The yard is the open ground inside; where
        /// it falls apart, the piece to which most of the map's gates and archers' places belong, and of equals the largest: a court that is cut off can be wider than the one the garrison stands in.
        /// Ground outside that isn't the field is none either.
        /// </summary>
        private void Down()
        {
            _down = new int[_c.N];
            var size = new Dictionary<int, long>();
            for (int i = 0; i < _c.N; i++)
            {
                _down[i] = -1;
                if (Yard(i)) { size.TryGetValue(_part[i], out long had); size[_part[i]] = had + 1; }
            }
            // each gate and each archer's place counts for more than any ground, but only where a company finds room
            void Belongs(double x, double y, double z)
            {
                int i = Near(x, y, z, 1.2);
                if (i >= 0 && size.TryGetValue(_part[i], out long had) && had * CastleCells.Size * CastleCells.Size >= 100) size[_part[i]] = had + _c.N;
            }
            foreach (double[] k in _c.Marks) Belongs(k[0], k[1], k[2]);
            foreach (double[] g in _c.Gates) for (int s = -6; s <= 6; s += 12) Belongs(g[0] + s * g[3], g[1] + s * g[4], g[2]);
            long most = 0;
            foreach (KeyValuePair<int, long> p in size) if (p.Value > most) { most = p.Value; _yard = p.Key; }
            // several courts, and neither a gate nor an archer's place says which: then it is only the largest, and nobody is refused a place for it
            int courts = 0;
            foreach (long n in size.Values) if (n * CastleCells.Size * CastleCells.Size >= 100) courts++;
            _sure = most >= _c.N || courts <= 1;
            Home();
            var now = new Queue<int>();
            for (int i = 0; i < _c.N; i++) if (_part[i] == _yard && Yard(i)) { _down[i] = i; now.Enqueue(i); }
            // over rubble, or from under a stair to its foot, only where nothing else leads: one comes down before the foot, not beside it
            var last = new Queue<int>();
            while (now.Count > 0 || last.Count > 0)
            {
                if (now.Count == 0) { int from = last.Dequeue(); foreach (int j in _c.Bridge[from]) Lead(from, j, now); continue; }
                int k = now.Dequeue();
                for (int d = 0; d < 8; d++) Lead(k, _c.Link[8 * k + d], now);
                if (_c.Bridge.ContainsKey(k)) last.Enqueue(k);
            }
        }

        private bool _sure;                            // the yard is known, and not only guessed by its size

        private bool Yard(int i) { return _c.Digit[i] == 1 && !_field[i] && !_up[i] && !_stair[i] && _c.Clear[i] > 1.5f; }

        private void Lead(int from, int to, Queue<int> now)
        {
            if (to < 0 || _down[to] >= 0 || _field[to]) return;
            _down[to] = _down[from];
            now.Enqueue(to);
        }

        /// <summary>
        /// Where men of the garrison get to: what hangs together with the yard here, or by the inside ground's own faces, which go on beyond the ground looked at; and every wall on which the map marks
        /// a place for an archer. Some walls come down only to ground the map counts as outside, and the garrison stands on them all the same.
        /// </summary>
        private void Home()
        {
            _reached.Add(_yard);
            var home = new HashSet<int>();
            foreach (int[] f in _c.Inside) if (_part[f[0]] == _yard) home.Add(f[1]);
            foreach (int[] f in _c.Inside) if (home.Contains(f[1])) _reached.Add(_part[f[0]]);
            foreach (double[] k in _c.Marks) { int i = Near(k[0], k[1], k[2], 1.2); if (i >= 0 && _floor[i] != 0) _reached.Add(_part[i]); }
            for (int i = 0; i < _c.N; i++) if (_field[i]) for (int d = 0; d < 8; d++) { int j = _c.Link[8 * i + d]; if (j >= 0 && !_field[j]) _outside.Add(_part[j]); }
        }

        private readonly HashSet<int> _outside = new HashSet<int>();        // the pieces of ground one steps onto from the field: an outwork with a stair of its own outside

        private bool Reached(int i) { return _yard == 0 || _reached.Contains(_part[i]); }

        /// <summary>For each floor cell near an edge the direction in which the ground falls away and the field, or the yard, lies beyond.</summary>
        private void Sides()
        {
            for (int side = 0; side < 2; side++)
            {
                _side[side] = new byte[_c.N];
                _fall[side] = new float[_c.N];
            }
            var falls = new double[Ways];
            int at = 0, kind = 0;
            Func<int, bool> counts = k => Beyond(at, k, kind, falls[k]), real = k => Beyond(at, k, kind, falls[k]) && !Opening(at, k, falls[k]);
            for (int i = 0; i < _c.N; i++)
            {
                _side[0][i] = _side[1][i] = None;
                _fall[0][i] = _fall[1][i] = 99;
                if (_floor[i] == 0 || _c.Clear[i] > 6) continue;
                for (int k = 0; k < Ways; k++) falls[k] = Falls(i, k);
                for (int side = 0; side < 2; side++)
                {
                    at = i;
                    kind = side;
                    // an opening in the floor for a stair is no edge of it (battle-shaped.stair-opening): most cells have none nearest, and only the others are gone through once more
                    if (!Nearest(falls, counts, out int way, out double least) || Opening(i, way, least) && !Nearest(falls, real, out way, out least)) continue;
                    _side[side][i] = (byte)way;
                    _fall[side][i] = (float)least;
                }
            }
        }

        /// <summary>The nearest edge among these directions, and straight over it. falls: how far off the ground ends in each; counts: that kind of ground lies beyond it. False: there is none.</summary>
        private static bool Nearest(double[] falls, Func<int, bool> counts, out int way, out double least)
        {
            // right at an edge the ground falls away equally soon in many directions: straight over it is the middle of them, not the first that was asked
            double sx = 0, sy = 0, most = double.MinValue;
            least = 99;
            way = -1;
            for (int k = 0; k < Ways; k++)
            {
                if (falls[k] < 0 || falls[k] > least + 0.01 || !counts(k)) continue;
                if (falls[k] < least - 0.01) { least = falls[k]; sx = sy = 0; }
                sx += Dx[k];
                sy += Dy[k];
            }
            if (least >= 99) return false;
            if (sx * sx + sy * sy < 0.25)              // it falls away alike to two opposite sides, on a wall no wider than a man: the middle of one of them
                for (int k = 0; k < Ways; k++) if (falls[k] >= 0 && falls[k] <= least + 0.01 && counts(k)) { sx = Dx[k]; sy = Dy[k]; Middle(falls, least, k, ref sx, ref sy); break; }
            for (int k = 0; k < Ways; k++)
            {
                double lean = Dx[k] * sx + Dy[k] * sy;
                if (falls[k] < 0 || lean <= most + 1e-9 || !counts(k)) continue;
                most = lean;
                way = k;
            }
            return true;
        }

        /// <summary>The middle of the directions beside this one in which the ground falls away as soon.</summary>
        private static void Middle(double[] falls, double least, int k, ref double sx, ref double sy)
        {
            foreach (int turn in new[] { 1, Ways - 1 })
                for (int n = (k + turn) % Ways, had = 1; had < Ways / 2 && falls[n] >= 0 && falls[n] <= least + 0.01; n = (n + turn) % Ways, had++) { sx += Dx[n]; sy += Dy[n]; }
        }

        /// <summary>How far in this direction the ground ends and nothing on its height follows within 3 m behind that; -1: it goes on for 7 m.</summary>
        private double Falls(int i, int k)
        {
            double x = X(i), y = Y(i), lost = -1;
            for (double t = 0.4; t <= 7.01; t += 0.4)
            {
                if (Near(x + Dx[k] * t, y + Dy[k] * t, _c.Z[i], 1.2 + 0.2 * t) >= 0) { lost = -1; continue; }
                if (lost < 0) lost = t;
                else if (t - lost > 3) break;
            }
            return lost;
        }

        /// <summary>Beyond that edge the field lies, or the yard, at least 2.5 m below.</summary>
        private bool Beyond(int i, int k, int side, double fall)
        {
            int have = 0, need = side == 0 ? 3 : 2;
            double x = X(i), y = Y(i), most = side == 0 ? 38 : 16;
            for (double t = fall + 2; t <= most + fall && have < need; t += side == 0 ? 4 : 2)
            {
                int s = Square(x + Dx[k] * t, y + Dy[k] * t);
                if (s >= 0 && _far[side][s] < _c.Z[i] - (side == 0 ? 1.5 : Above)) have++;
            }
            return have >= need;
        }

        /// <summary>The cell at this place whose floor lies nearest this height; -1: none within dz.</summary>
        internal int Near(double x, double y, double z, double dz)
        {
            int ix = (int)((x - _x0) / CastleCells.Size), iy = (int)((y - _y0) / CastleCells.Size);
            if (x < _x0 || y < _y0 || ix >= _c.Nx || iy >= _c.Ny) return -1;
            int c = iy * _c.Nx + ix, best = -1;
            for (int j = _c.First[c]; j < _c.First[c + 1]; j++)
            {
                double d = Math.Abs(_c.Z[j] - z);
                if (d <= dz) { dz = d; best = j; }
            }
            return best;
        }

        private int[] _knot;                           // for each cell its knot in a coarse net over the castle's ground
        private readonly List<double[]> _knots = new List<double[]>();
        private readonly List<Dictionary<int, float>> _threads = new List<Dictionary<int, float>>();

        /// <summary>A net of knots, one for what hangs together in each square of 2 m: walking distances over it cost a hundredth of those over the cells.</summary>
        private void Net()
        {
            _knot = new int[_c.N];
            for (int i = 0; i < _knot.Length; i++) _knot[i] = -1;
            var stack = new Stack<int>();
            for (int i = 0; i < _c.N; i++)
            {
                if (_knot[i] >= 0 || _field[i]) continue;
                int id = _knots.Count, a = (int)((X(i) - _x0) / 2), b = (int)((Y(i) - _y0) / 2), count = 0;
                double x = 0, y = 0, z = 0;
                _knot[i] = id;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int k = stack.Pop();
                    count++; x += X(k); y += Y(k); z += _c.Z[k];
                    for (int d = 0; d < 8; d++)
                    {
                        int j = _c.Link[8 * k + d];
                        if (j < 0 || _knot[j] >= 0 || _field[j] || (int)((X(j) - _x0) / 2) != a || (int)((Y(j) - _y0) / 2) != b) continue;
                        _knot[j] = id;
                        stack.Push(j);
                    }
                }
                _knots.Add(new[] { x / count, y / count, z / count });
                _threads.Add(new Dictionary<int, float>());
            }
            for (int i = 0; i < _c.N; i++)
            {
                if (_knot[i] < 0) continue;
                for (int d = 0; d < 8; d++) { int j = _c.Link[8 * i + d]; if (j >= 0) Tie(_knot[i], _knot[j]); }
                if (_c.Bridge.TryGetValue(i, out List<int> over)) foreach (int j in over) Tie(_knot[i], _knot[j]);
            }
        }

        private void Tie(int a, int b)
        {
            if (b < 0 || a == b || _threads[a].ContainsKey(b)) return;
            double[] p = _knots[a], q = _knots[b];
            _threads[a][b] = _threads[b][a] = (float)Math.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) + (p[2] - q[2]) * (p[2] - q[2]));
        }

        internal int Knot(int cell) { return _knot[cell]; }

        /// <summary>Metres on foot from a cell to each knot of the net, no farther than most.</summary>
        internal Dictionary<int, float> Metres(int cell, double most) { return Metres(new[] { cell }, most); }

        /// <summary>The same from the nearest of several cells.</summary>
        internal Dictionary<int, float> Metres(IEnumerable<int> cells, double most)
        {
            var d = new Dictionary<int, float>();
            var heap = new ShapedHeap();
            foreach (int cell in cells)
            {
                if (cell < 0 || _knot[cell] < 0 || d.ContainsKey(_knot[cell])) continue;
                d[_knot[cell]] = 0;
                heap.Push(_knot[cell], 0);
            }
            while (heap.Pop(out int k, out double less))
            {
                if (-less > d[k] + 1e-4) continue;
                foreach (KeyValuePair<int, float> t in _threads[k])
                {
                    float to = d[k] + t.Value;
                    if (to > most || d.TryGetValue(t.Key, out float had) && had <= to) continue;
                    d[t.Key] = to;
                    heap.Push(t.Key, -to);
                }
            }
            return d;
        }

        /// <summary>
        /// The floor really ends beside this cell: over the field, over the yard, or before a wall. A place to shoot from lies no farther from there than 1.3 m, and an opening for a stair in the middle of a
        /// tower's top doesn't make one (battle-shaped.stair-opening), however well one sees out from there over the men at the parapet. An opening above a gate does.
        /// </summary>
        private bool AtBrim(int i)
        {
            if (_fall[0][i] <= Brim || _fall[1][i] <= Brim) return true;
            for (int k = 0; k < Ways; k++) if (Ends(i, k)) return true;
            return false;
        }

        /// <summary>The floor really ends this way, close before him.</summary>
        private bool Ends(int i, int k)
        {
            for (double t = 0.4; t <= Brim; t += 0.4)
            {
                double x = X(i) + Dx[k] * t, y = Y(i) + Dy[k] * t;
                if (Near(x, y, _c.Z[i], 1.2) < 0) return !Opening(i, k, t) || OverGate(x, y, _c.Z[i]);
            }
            return false;
        }

        /// <summary>Looking down here from this height one sees the open ground right before or behind a gate.</summary>
        private bool OverGate(double x, double y, double z)
        {
            int under = Lower(x, y, z);
            if (under < 0 || _floor[under] != 0 || _stair[under]) return false;
            foreach (double[] g in _c.Gates) if ((g[0] - x) * (g[0] - x) + (g[1] - y) * (g[1] - y) < 8 * 8 && Math.Abs(g[2] - _c.Z[under]) < 3) return true;
            return false;
        }

        /// <summary>
        /// The cells near an edge, by squares of the mesh and by floors: each square can hold one man, and one of its cells looks out best. Only on floors one gets to on foot from the inside, and not on a
        /// stair's last steps, which hang together with the walk above.
        /// </summary>
        private void Offer()
        {
            long Of(int i) { return ((long)((X(i) - _x0) / Mesh) << 40) | ((long)((Y(i) - _y0) / Mesh) << 20) | (long)_floor[i]; }
            var squares = new Dictionary<long, List<int>>();
            for (int i = 0; i < _c.N; i++)
            {
                if (_floor[i] == 0 || _steps[i] || _scrap[_floor[i]] || !Reached(i) || _c.Clear[i] < 0.3f || _c.Clear[i] > Rim || _side[0][i] == None && _side[1][i] == None || !AtBrim(i)) continue;
                long key = Of(i);
                if (!squares.TryGetValue(key, out List<int> l)) squares[key] = l = new List<int>();
                l.Add(i);
            }
            _offered = new List<int[]>();
            var rooms = new Dictionary<long, int[]>();
            foreach (List<int> l in squares.Values)
            {
                // nearest the edge first, with room for a man before him
                l.Sort((a, b) => { int d = Math.Abs(_c.Clear[a] - 0.45f).CompareTo(Math.Abs(_c.Clear[b] - 0.45f)); return d != 0 ? d : a.CompareTo(b); });
                int[] outer = l.FindAll(i => _side[0][i] != None).ToArray(), inner = l.FindAll(i => _side[1][i] != None).ToArray();
                if (outer.Length > 0) { _offered.Add(outer); rooms[Of(outer[0])] = outer; }
                if (inner.Length == 0) continue;
                // wanted from a line up to 2 m off
                for (int u = -1; u <= 1; u++)
                    for (int v = -1; v <= 1; v++)
                    {
                        long key = Key(X(inner[0]) + 2 * u, Y(inner[0]) + 2 * v);
                        if (!_inside.TryGetValue(key, out List<int[]> beside)) _inside[key] = beside = new List<int[]>();
                        beside.Add(inner);
                    }
            }
            // what the map marks for an archer, at its own exact point: a hand's breadth beside it one can miss a slit, and at the rim of an opening in the floor nothing else shows that one sees out
            foreach (double[] k in _c.Marks)
            {
                int i = Near(k[0], k[1], k[2], 1.2);
                if (i < 0 || _floor[i] == 0 || _scrap[_floor[i]] || !Reached(i)) continue;
                if (!rooms.TryGetValue(Of(i), out int[] room) || _marked.ContainsKey(room)) _offered.Add(room = new[] { i });
                _marked[room] = k;
            }
            _offered.Sort((a, b) => a[0].CompareTo(b[0]));
        }

        // ---------------------------------------------------------------- sight lines

        private readonly Queue<int[]> _wanted = new Queue<int[]>();
        private readonly HashSet<int[]> _asked = new HashSet<int[]>(), _looked = new HashSet<int[]>();

        /// <summary>
        /// A line is being drawn here. The stations over the yard are asked for only beside such lines: a castle has more edges inside than walls, and nobody ever
        /// stands on most of them. True when all beside this line are looked through; for no line at all, when nobody waits for any.
        /// </summary>
        internal bool Want(IList<double[]> line)
        {
            if (line.Count == 0) return _wanted.Count == 0;
            bool all = true;
            foreach (int[] i in Yard(line))
            {
                if (_looked.Contains(i)) continue;
                all = false;
                if (_asked.Add(i)) _wanted.Enqueue(i);
            }
            return all;
        }

        /// <summary>The cells beside a line from which one might look into the yard, those for one man together.</summary>
        private IEnumerable<int[]> Yard(IList<double[]> line)
        {
            for (int n = 0; n < line.Count; n++)
            {
                double[] a = line[n], b = line[Math.Min(n + 1, line.Count - 1)];
                double length = Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));
                for (double t = 0; t <= length + 0.01; t += 1)
                {
                    double x = a[0] + (length > 0 ? (b[0] - a[0]) * t / length : 0), y = a[1] + (length > 0 ? (b[1] - a[1]) * t / length : 0), z = 2 * t < length ? a[2] : b[2];
                    if (_inside.TryGetValue(Key(x, y), out List<int[]> l)) foreach (int[] i in l) yield return i;
                    // along the middle of a wide walk the yard's edge lies farther off, and one's look can decide for it
                    if (_floor == null || !Edge(x, y, z, true, out double fx, out double fy, out double metres) || metres < 1.5 || Edge(x, y, z, false, out double _, out double _, out double far) && metres > far + 1) continue;
                    if (_inside.TryGetValue(Key(x + fx * (metres - 0.5), y + fy * (metres - 0.5)), out l)) foreach (int[] i in l) yield return i;
                }
            }
        }

        /// <summary>
        /// The same, and looked for at once: whoever plans a line has the places over the yard beside it, also when nobody has asked for them before. Only those beside this line: what is wanted for others
        /// keeps its turn, for each is looked at once in a battle, and by somebody who gets a true answer.
        /// </summary>
        internal void Yard(IList<double[]> line, IShapedGround ground)
        {
            List<int[]> now = null;
            foreach (int[] i in Yard(line)) if (!_looked.Contains(i)) (now = now ?? new List<int[]>()).Add(i);
            if (now == null) return;
            _stations = new List<Station>(_stations);          // whoever goes through them now goes on through those he had: the new ones come after them, and no number changes
            foreach (int[] i in now) if (_looked.Add(i)) Look(i, 1, ground);
        }

        /// <summary>
        /// Asks for sight lines while time() says so; true when nothing is left to ask. What is wanted beside a line I draw comes before the rest.
        /// </summary>
        internal bool Work(IShapedGround ground, Func<bool> time)
        {
            while (_wanted.Count > 0)
            {
                if (!time()) return false;
                int[] i = _wanted.Dequeue();
                if (_looked.Add(i)) Look(i, 1, ground);
            }
            while (_next < _offered.Count)
            {
                if (!time()) return false;
                Look(_offered[_next++], 0, ground);
            }
            return Ready = true;
        }

        /// <summary>Of the cells in one man's room the one with a free line straight ahead: a gap in the teeth is hardly wider than two men.</summary>
        private void Look(int[] cells, int side, IShapedGround ground)
        {
            if (side == 0 && _marked.TryGetValue(cells, out double[] mark) && ground.Stand(mark[0], mark[1], mark[2], out double at)
                && Look(Near(mark[0], mark[1], mark[2], 1.2), mark[0], mark[1], at, side, ShapedToward.Direction(mark[3], mark[4]), true, ground)) return;
            if (_side[side][cells[0]] == None) return;
            int first = -1;
            double z = 0;
            foreach (int i in cells)
            {
                if (!ground.Stand(X(i), Y(i), _c.Z[i], out double on)) continue;
                if (first < 0) { first = i; z = on; }
                if (cells.Length == 1) break;
                if (!Straight(X(i), Y(i), on, _side[side][i], side, ground)) continue;
                // at a slit he may have another one beside him, in the same room
                if (Look(i, X(i), Y(i), on, side, _side[side][i], false, ground) && side == 0 && _stations[_stations.Count - 1].Slit) BetweenCells(cells, first, new List<double[]> { new[] { X(i), Y(i) } }, ground);
                return;
            }
            // nothing straight ahead of any cell's middle: a slit is narrower than a cell and can lie between two of them, however the wall stands on the map (battle-shaped.slit)
            if (side == 0 && first >= 0 && cells.Length > 1 && BetweenCells(cells, first, new List<double[]>(), ground)) return;
            // or one sees out aslant. The first cell, and when that sees nothing one more, farther along the wall
            if (first < 0 || Look(first, X(first), Y(first), z, side, _side[side][first], false, ground) || cells.Length == 1) return;
            foreach (int i in cells)
            {
                int k = _side[side][first];
                if (Math.Abs((X(i) - X(first)) * Dy[k] - (Y(i) - Y(first)) * Dx[k]) < 0.3 || !ground.Stand(X(i), Y(i), _c.Z[i], out double on)) continue;
                Look(i, X(i), Y(i), on, side, _side[side][i], false, ground);
                return;
            }
        }

        /// <summary>From here a man sees straight ahead, as far as there is ground at all.</summary>
        private bool Straight(double x, double y, double z, int k, int side, IShapedGround ground)
        {
            for (int b = Bands - 1; b >= 0; b--)
            {
                int s = Square(x + Dx[k] * Reach[b], y + Dy[k] * Reach[b]);
                if (s >= 0 && !float.IsNaN(_far[side][s])) return Sees(x, y, z + Eye, k, b, _far[side], ground);
            }
            return false;
        }

        /// <summary>
        /// The same room once more, along each wall about it in steps of a third of a cell (13 cm): behind a slit of 30 cm in a thick wall a man sees out only within a few centimetres of the slit's own
        /// middle, and in a narrow room or a corner it can lie in another wall than the nearest, or two of them in one. Up to a side wall the steps go on over the cells
        /// nobody's room has. found: where this room has a station already. True: it has one at least.
        /// </summary>
        private bool BetweenCells(int[] cells, int first, List<double[]> found, IShapedGround ground)
        {
            foreach (int k in Walls(first))
            {
                double ax = -Dy[k], ay = Dx[k];        // along the wall
                double Along(double x, double y) { return (x - X(first)) * ax + (y - Y(first)) * ay; }
                var tried = new List<double>();
                // straight ahead of a cell's own middle it has been asked already where this is the wall he belongs to
                foreach (int i in cells) if (_side[0][i] == k) tried.Add(Along(X(i), Y(i)));
                foreach (int i in cells)
                    foreach (int n in new[] { 0, 1, -1, 2, -2, 3, -3, 4, -4 })
                    {
                        double x = X(i) + ax * n * CastleCells.Size / 3, y = Y(i) + ay * n * CastleCells.Size / 3, t = Along(x, y);
                        if (tried.Exists(had => Math.Abs(had - t) < 0.1) || found.Exists(p => (p[0] - x) * (p[0] - x) + (p[1] - y) * (p[1] - y) < Narrowest * Narrowest)) continue;
                        int at = Near(x, y, _c.Z[i], 0.6);
                        bool nobodys = at >= 0 && _c.Clear[at] < 0.3f;
                        if (Math.Abs(n) > 2 && !nobodys) continue;
                        tried.Add(t);
                        if (at < 0 || _floor[at] != _floor[i] || _side[0][at] == None || !ground.Stand(x, y, _c.Z[at], out double z) || !Straight(x, y, z, k, 0, ground)) continue;
                        if (Look(at, x, y, z, 0, k, false, ground)) found.Add(new[] { x, y });
                    }
            }
            return found.Count > 0;
        }

        /// <summary>The way straight over the wall he belongs to, and those on which his floor ends within a man's room, sooner than on the ways beside them, with the field beyond.</summary>
        private List<int> Walls(int i)
        {
            var walls = new List<int> { _side[0][i] };
            var ends = new double[Ways];
            for (int k = 0; k < Ways; k++) for (ends[k] = 0.05; ends[k] <= AtSlit && Near(X(i) + Dx[k] * ends[k], Y(i) + Dy[k] * ends[k], _c.Z[i], 0.6) >= 0;) ends[k] += 0.05;
            for (int k = 0; k < Ways; k++)
            {
                if (ends[k] > AtSlit || ends[(k + Ways - 1) % Ways] <= ends[k] + 0.01) continue;
                int same = 0;                          // as many ways beside it end as soon: the middle of them is meant
                while (same < Ways / 4 && Math.Abs(ends[(k + same + 1) % Ways] - ends[k]) <= 0.01) same++;
                int way = (k + same / 2) % Ways;
                if (ends[(k + same + 1) % Ways] > ends[k] && !walls.Contains(way) && Beyond(i, way, 0, ends[way])) walls.Add(way);
            }
            return walls;
        }

        /// <summary>Asks what a man sees there who looks this way. True: it is a station. marked: the map marks it for an archer.</summary>
        private bool Look(int i, double x, double y, double z, int side, int ahead, bool marked, IShapedGround ground)
        {
            float[] ends = _far[side];
            var s = new Station { Cell = i, Floor = _floor[i], X = x, Y = y, Z = z, Out = ahead, Inside = side == 1 };
            double eye = z + Eye, sum = 0, fx = 0, fy = 0, below = side == 0 ? z + 6 : z - Above;
            int with = 0;
            var there = new Sight();
            for (int n = -Wide; n <= Wide; n++)
                for (int b = 0; b < Bands; b++)
                {
                    int k = (ahead + n + Ways) % Ways;
                    int q = Square(x + Dx[k] * Reach[b], y + Dy[k] * Reach[b]);
                    if (q < 0 || !(ends[q] <= below)) continue;
                    there.Set(k * Bands + b);
                    sum += ends[q];
                    with++;
                }
            if (with < 2) return false;
            s.Field = with;
            s.Low = sum / with;
            // is the place open at all: every other direction, to the farthest ground. A man behind a tooth is told from one in a gap by that alone. When all are shut one
            // short line straight ahead tells a parapet from a hill that hides the field
            var far = new int[2 * Wide + 1];               // the farthest distance free in each direction; -1: none
            bool any = false;
            for (int turn = 0; turn < 2; turn++)
            {
                for (int n = -Wide; n <= Wide; n++)
                {
                    if ((n + Wide) % 2 != turn) continue;
                    int k = (ahead + n + Ways) % Ways, b = Farthest(there, k, Bands - 1);
                    far[n + Wide] = b >= 0 && Sees(x, y, eye, k, b, ends, ground) ? b : -1;
                    any |= far[n + Wide] >= 0;
                }
                if (any || turn > 0) continue;
                Lines++;
                if (ground.Free(x, y, eye, x + Dx[ahead] * 2.6, y + Dy[ahead] * 2.6, eye + (s.Low + Breast - eye) / Reach[Bands - 1] * 2.6)) continue;
                if (!marked || GateView(s, ground) <= 0) return false;      // a marked place at an opening in the floor has a wall before it, and the gate below
            }
            for (int n = -Wide; n <= Wide; n++)
            {
                // the nearer the ground, the steeper the look, until the parapet hides it: when the nearest is free, so is what lies between
                int k = (ahead + n + Ways) % Ways, b = far[n + Wide], near = 0;
                if (b < 0) { b = Farthest(there, k, Farthest(there, k, Bands - 1) - 1); if (b < 0 || !Sees(x, y, eye, k, b, ends, ground)) continue; }
                while (!there.Has(k * Bands + near)) near++;
                bool all = near == b || Sees(x, y, eye, k, near, ends, ground);
                for (int c = b; c >= near; c--)
                {
                    if (!there.Has(k * Bands + c)) continue;
                    if (c < b && !all && (c == near || !Sees(x, y, eye, k, c, ends, ground))) break;
                    s.Sees.Set(k * Bands + c);
                }
            }
            if (side == 0) s.Gate = GateView(s, ground);
            if (s.Gate <= 0) Seams(s, ends, ground);
            if (s.Sees.Count == 0 && s.Gate <= 0) return false;
            for (int k = 0; k < Ways; k++) for (int b = 0; b < Bands; b++) if (s.Sees.Has(k * Bands + b)) { fx += Dx[k]; fy += Dy[k]; }     // where he looks: what is left to see, seams not counted
            double l = Math.Sqrt(fx * fx + fy * fy);
            if (l > 0.3) { s.Fx = fx / l; s.Fy = fy / l; }
            else { s.Fx = Dx[ahead]; s.Fy = Dy[ahead]; }
            // his own wall can be close beside him, and the opening he looks through in another one, at the far end of the room
            double wall = side == 0 && s.Gate <= 0 && Open(s) <= Few ? OwnFloor(i, x, y, s.Fx, s.Fy) : 0;
            if (!marked && wall > Back) return false;
            if (s.Gate <= 0 && Narrow(s, ends, ground))
            {
                // a slit gives a view only to the man right at it
                if (!marked && _fall[side][i] > AtSlit) return false;
                s.Slit = true;
                double off = (_c.Clear[i] + 0.2) / Math.Max(0.4, s.Fx * Dx[ahead] + s.Fy * Dy[ahead]);
                if (side == 0) off = wall + 0.2;       // his nearest edge can be another wall's
                s.Slot = new[] { x + s.Fx * off, y + s.Fy * off };
            }
            else if (s.Sees.Count < 2 && s.Gate <= 0) return false;       // a single far line past a tooth is no place; through a slit it is one
            s.Number = _stations.Count;
            _stations.Add(s);
            long key = Key(x, y);
            if (!_at.TryGetValue(key, out List<Station> beside)) _at[key] = beside = new List<Station>();
            beside.Add(s);
            return true;
        }

        /// <summary>So far his own floor goes on this way, seen from above (metres, 8 at most): there the wall stands through which he looks. A hole wider than two steps ends it as well.</summary>
        private double OwnFloor(int i, double x, double y, double fx, double fy)
        {
            double last = 0, z = _c.Z[i];
            for (double t = 0.2; t <= 8 && t - last < 1; t += 0.2)
            {
                int j = Near(x + fx * t, y + fy * t, z, 0.6);
                if (j < 0 || _floor[j] != _floor[i]) continue;
                last = t;
                z = _c.Z[j];
            }
            return last;
        }

        /// <summary>In how many directions he sees out.</summary>
        private static int Open(Station s) { int n = 0; for (int k = 0; k < Ways; k++) if (Farthest(s.Sees, k, Bands - 1) >= 0) n++; return n; }

        /// <summary>One line as from this man's eye to the farthest ground he sees in a direction, moved sideways: is it free as well.</summary>
        private bool Shifted(Station s, int k, double aside, float[] ends, IShapedGround ground)
        {
            int b = Farthest(s.Sees, k, Bands - 1);
            double tx = s.X + Dx[k] * Reach[b], ty = s.Y + Dy[k] * Reach[b], ax = -Dy[k] * aside, ay = Dx[k] * aside;
            Lines++;
            return ground.Free(s.X + ax, s.Y + ay, s.Z + Eye, tx + ax, ty + ay, ends[Square(tx, ty)] + Breast);
        }

        /// <summary>Where two pieces of a wall meet, a line as thin as a hair slips through. Whoever sees little is asked again 6 cm to each side; what is shut there is no opening.</summary>
        private void Seams(Station s, float[] ends, IShapedGround ground)
        {
            if (Open(s) > Few) return;
            var gone = new Sight();
            for (int k = 0; k < Ways; k++)
                if (Farthest(s.Sees, k, Bands - 1) >= 0 && !Shifted(s, k, 0.06, ends, ground) && !Shifted(s, k, -0.06, ends, ground))
                    for (int b = 0; b < Bands; b++) if (s.Sees.Has(k * Bands + b)) gone.Set(k * Bands + b);
            s.Sees = s.Sees.Without(gone);
        }

        /// <summary>
        /// He looks through a slit: he sees out in few directions, and beside the best of them, half a man's width to the right and to the left, the wall is shut. In a gap
        /// between two teeth at least one side stays free.
        /// </summary>
        private bool Narrow(Station s, float[] ends, IShapedGround ground)
        {
            if (Open(s) > Few) return false;
            // two directions can lie equally near to where he looks: it is a slit when it is one for each of them, whichever way the wall is turned
            double most = -2;
            for (int k = 0; k < Ways; k++) if (Farthest(s.Sees, k, Bands - 1) >= 0) most = Math.Max(most, Dx[k] * s.Fx + Dy[k] * s.Fy);
            for (int k = 0; k < Ways; k++)
                if (Farthest(s.Sees, k, Bands - 1) >= 0 && Dx[k] * s.Fx + Dy[k] * s.Fy > most - 0.01 && (Shifted(s, k, 0.35, ends, ground) || Shifted(s, k, -0.35, ends, ground))) return false;
            return most > -2;
        }

        /// <summary>The farthest distance at which there is ground this way, no farther than from; -1: none.</summary>
        private static int Farthest(Sight there, int k, int from)
        {
            while (from >= 0 && !there.Has(k * Bands + from)) from--;
            return from;
        }

        private bool Sees(double x, double y, double eye, int k, int b, float[] ends, IShapedGround ground)
        {
            double tx = x + Dx[k] * Reach[b], ty = y + Dy[k] * Reach[b];
            Lines++;
            return ground.Free(x, y, eye, tx, ty, ends[Square(tx, ty)] + Breast);
        }

        /// <summary>How much he sees of a gateway and the ground before it: 0, or an eighth for each of eight points. Kept for every gate he sees, for an order means the one it is given at.</summary>
        private double GateView(Station s, IShapedGround ground)
        {
            double best = 0;
            var ahead = new List<GateGround>();
            foreach (double[] g in _c.Gates)
            {
                double dx = g[0] - s.X, dy = g[1] - s.Y;
                if (dx * dx + dy * dy > GateNear * GateNear || g[2] > s.Z - 1.5) continue;
                var seen = new List<double[]>();
                foreach (double[] p in Before(g))
                {
                    Lines++;
                    if (ground.Free(s.X, s.Y, s.Z + Eye, p[0], p[1], p[2] + Breast)) seen.Add(p);
                }
                if (seen.Count == 0) continue;
                double share = seen.Count / (double)Before(g).Length;
                ahead.Add(new GateGround { Gate = g, Seen = seen.ToArray(), Share = share });
                best = Math.Max(best, share);
            }
            s.Ahead = ahead.Count == 0 ? null : ahead.ToArray();
            return best;
        }

        private readonly Dictionary<double[], double[][]> _before = new Dictionary<double[], double[][]>();

        /// <summary>
        /// Eight points from the gateway 15 m out to the field, by turns to the left and to the right of its middle, as far aside as the gateway is wide: through an opening in the floor above one
        /// sees only a piece of the passage, and whoever storms fills its width.
        /// </summary>
        private double[][] Before(double[] g)
        {
            if (_before.TryGetValue(g, out double[][] p)) return p;
            // the way the map turns it, out to the field; a gate the map has turned round is taken the other way
            double dx = g[3], dy = g[4];
            int ahead = 0, back = 0;
            for (double t = 4; t <= 40; t += 4)
            {
                int j = Near(g[0] + dx * t, g[1] + dy * t, g[2], 3 + t * 0.2), k = Near(g[0] - dx * t, g[1] - dy * t, g[2], 3 + t * 0.2);
                if (j >= 0 && _field[j]) ahead++;
                if (k >= 0 && _field[k]) back++;
            }
            if (ahead == 0 && back > 0) { dx = -dx; dy = -dy; }
            double left = Aside(g, dx, dy, -dy, dx), right = Aside(g, dx, dy, dy, -dx);
            p = new double[8][];
            for (int n = 0; n < p.Length; n++)
            {
                double t = n * GateAhead / (p.Length - 1), off = 0.6 * (n % 2 == 0 ? left : -right), x = g[0] + dx * t - dy * off, y = g[1] + dy * t + dx * off;
                int j = Near(x, y, g[2], 4);
                p[n] = new[] { x, y, j >= 0 ? _c.Z[j] : g[2] };
            }
            return _before[g] = p;
        }

        /// <summary>So many metres to this side of a gateway's middle one can walk, a step before the gate; 4 at most.</summary>
        private double Aside(double[] g, double dx, double dy, double nx, double ny)
        {
            double far = 0.4;
            for (double t = 0.4; t <= 4 && Near(g[0] + dx + nx * t, g[1] + dy + ny * t, g[2], 1.2) >= 0; t += 0.4) far = t;
            return far;
        }

        private long Key(double x, double y) { return ((long)Math.Floor((x - _x0) / 2) << 32) ^ (uint)(int)Math.Floor((y - _y0) / 2); }

        // ---------------------------------------------------------------- what the orders ask

        /// <summary>The stations within r of a place and near its height, over the field or over the yard.</summary>
        internal void Around(double x, double y, double z, double r, double dz, bool inside, ICollection<Station> into)
        {
            int n = (int)Math.Ceiling(r / 2);
            for (int u = -n; u <= n; u++)
                for (int v = -n; v <= n; v++)
                {
                    if (!_at.TryGetValue(Key(x + 2 * u, y + 2 * v), out List<Station> l)) continue;
                    foreach (Station s in l) if (s.Inside == inside && Math.Abs(s.Z - z) <= dz && (s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y) <= r * r) into.Add(s);
                }
        }

        /// <summary>How far the edge this station looks over lies to this side: 1: straight that way, 0: square to it, -1: on the other side.</summary>
        internal double Outward(Station s, double x, double y) { return Dx[s.Out] * x + Dy[s.Out] * y; }

        /// <summary>
        /// It lies at the edge it looks over, no farther from it than a station may lie: 1.3 m, and one step of a cell more for the ground's own edge. A place the map marks lies where the map has it, and an
        /// opening above a gate has no such edge.
        /// </summary>
        internal bool AtEdge(Station s)
        {
            int side = s.Inside ? 1 : 0;
            if (s.Gate > 0 || _side[side][s.Cell] == None) return true;
            double[] meant = Edge(s.Cell, side);       // over a small yard he may look out as well, but that is no edge over the field
            if (meant != null && meant[1] <= Math.Max(AtSlit, Brim)) return true;
            if (Ends(s.Cell, s.Out)) return true;      // a parapet with a bank close outside, hardly lower than the walk: over it the ground seems to go on, but one doesn't step across
            foreach (double[] k in _c.Marks) if (Near(k[0], k[1], k[2], 1.2) == s.Cell) return true;
            return false;
        }

        /// <summary>A stair or a ramp of the castle lies here: it stays free. Its sides too: there the cell can already be the wall's beside it, at another height, and the men stand on the stair all the same.</summary>
        internal bool Stair(double x, double y, double z)
        {
            int i = Near(x, y, z, 0.5);
            for (int k = 0; i < 0 && k < Ways; k += 3) { int j = Near(x + Dx[k] * Strip, y + Dy[k] * Strip, z, 0.5); if (j >= 0 && _steps[j]) return true; }
            if (i < 0) i = Foot(x, y, z);
            return i >= 0 && _steps[i];
        }

        internal int Floor(double x, double y, double z) { int i = Foot(x, y, z); return i < 0 ? 0 : _floor[i]; }

        private const double Strip = 0.3;              // so near beside its cells the castle's ground can still go on (metres)

        /// <summary>
        /// The cell a man stands on. Where the ground ends before the middle of a cell there is none, and the game lets him stand on that strip all the same: then it is the one next to him.
        /// </summary>
        private int Foot(double x, double y, double z)
        {
            int i = Near(x, y, z, 1.2);
            for (int n = 0; i < 0 && n < 8; n++)
            {
                int k = (n * Ways / 4 + (n < 4 ? 0 : Ways / 8)) % Ways;      // straight beside first, then aslant
                i = Near(x + Dx[k] * Strip, y + Dy[k] * Strip, z, 1.2);
            }
            return i;
        }

        /// <summary>
        /// One can stand here as far as the castle itself knows, and on which height: nobody asks the battle's ground for it. On the strip beside its cells only where it knows no other ground: at the foot
        /// of a wall a stair beside it would count as going on into the wall.
        /// </summary>
        internal bool Known(double x, double y, double near, out double z)
        {
            int i = Cell(x, y, near);
            z = i < 0 ? near : _c.Z[i];
            return i >= 0;
        }

        private int Cell(double x, double y, double near)
        {
            int i = Near(x, y, near, 1.2);
            return i < 0 && Near(x, y, near, 1000) < 0 ? Foot(x, y, near) : i;
        }

        /// <summary>
        /// On a wall or a floor: the way to its edge over the field (inside false) or over the yard, and how far off that is. False when there is none within 7 m.
        /// </summary>
        internal bool Edge(double x, double y, double z, bool inside, out double fx, out double fy, out double metres)
        {
            fx = fy = 0;
            metres = 99;
            int i = Foot(x, y, z);
            double[] meant = i < 0 ? null : Edge(i, inside ? 1 : 0);
            if (meant == null) return false;
            fx = Dx[(int)meant[0]];
            fy = Dy[(int)meant[0]];
            metres = Metres(i, (int)meant[0], meant[1], x, y);
            return true;
        }

        /// <summary>
        /// From this very point to the edge, over which the ground of cell i ends in direction k. Not from the middle of his cell, and not to the middle of one: there the ground is known to end only
        /// within 40 cm, but the last cell knows how far it is from its own edge.
        /// </summary>
        private double Metres(int i, int k, double fall, double x, double y)
        {
            double last = fall - 0.4;
            int j = Near(X(i) + Dx[k] * last, Y(i) + Dy[k] * last, _c.Z[i], 1.2 + 0.2 * last);
            return j < 0 ? fall - (x - X(i)) * Dx[k] - (y - Y(i)) * Dy[k] : (X(j) - x) * Dx[k] + (Y(j) - y) * Dy[k] + Math.Min(0.4, _c.Clear[j]);
        }

        private readonly Dictionary<int, double[]>[] _meant = { new Dictionary<int, double[]>(), new Dictionary<int, double[]>() };      // for cells once asked about, towards the field and towards the yard: which way that edge lies, and how far off; null: there is none

        /// <summary>
        /// Which edge of a wall or a tower is the one over the field, or over the yard. Across a small yard the edge over the yard isn't the one over the field, if there is one with the field right beyond it on
        /// the other side; on the same side it is only a ledge under the wall that makes the difference. Looked for only where a line runs, and once.
        /// </summary>
        private double[] Edge(int i, int side)
        {
            if (_side[side][i] == None) return null;
            if (_meant[side].TryGetValue(i, out double[] found)) return found;
            int k = _side[side][i];
            double fall = _fall[side][i];
            found = new[] { k, fall };
            if (side == 0 && Beyond(i, k, 1, fall))
            {
                var falls = new double[Ways];
                for (int n = 0; n < Ways; n++) falls[n] = Falls(i, n);
                if (Nearest(falls, n => Beyond(i, n, 0, falls[n]) && !Beyond(i, n, 1, falls[n]) && !Opening(i, n, falls[n]), out int way, out double least) && Dx[k] * Dx[way] + Dy[k] * Dy[way] < 0) found = new[] { way, least };
            }
            _meant[side][i] = found;
            return found;
        }

        /// <summary>
        /// The floor ends here only at an opening for a stair, or at a wall in the middle of it: within 6 m it goes on behind that, or the stair comes up to it there. With the field or the yard in between it is an
        /// edge, however narrow the yard; but one can look down a stair to the open ground as well, and then what counts is that the floor goes on all round (Well).
        /// </summary>
        private bool Opening(int i, int k, double fall)
        {
            bool open = false;
            for (double t = fall; t <= fall + 6; t += 0.4)
            {
                double x = X(i) + Dx[k] * t, y = Y(i) + Dy[k] * t;
                int j = Near(x, y, _c.Z[i], 1.2);
                if (j >= 0 && (_floor[j] == _floor[i] || _stair[j])) return !open || Well(X(i) + Dx[k] * (fall + t) / 2, Y(i) + Dy[k] * (fall + t) / 2, _c.Z[i], _floor[i]);
                int under = open ? -1 : Lower(x, y, _c.Z[i]);
                open |= under >= 0 && _floor[under] == 0 && !_stair[under];
            }
            return false;
        }

        /// <summary>From the middle of a gap this floor lies on every side, or the stair that comes up to it, no more than 3.6 m off: no court of a building is as small as that.</summary>
        private bool Well(double x, double y, double z, int floor)
        {
            for (int k = 0; k < Ways; k += 2)
            {
                bool goes = false;
                for (double t = 0.4; t <= 3.61 && !goes; t += 0.4) { int j = Near(x + Dx[k] * t, y + Dy[k] * t, z, 1.2); goes = j >= 0 && (_floor[j] == floor || _stair[j]); }
                if (!goes) return false;
            }
            return true;
        }

        /// <summary>The first ground one sees, looking down here from this height; -1: none.</summary>
        private int Lower(double x, double y, double z)
        {
            int ix = (int)((x - _x0) / CastleCells.Size), iy = (int)((y - _y0) / CastleCells.Size), best = -1;
            if (x < _x0 || y < _y0 || ix >= _c.Nx || iy >= _c.Ny) return -1;
            int c = iy * _c.Nx + ix;
            for (int j = _c.First[c]; j < _c.First[c + 1]; j++) if (_c.Z[j] < z - 1.2 && (best < 0 || _c.Z[j] > _c.Z[best])) best = j;
            return best;
        }

        /// <summary>
        /// How far off the edge over the field, or over the yard, lies in this one direction; 99: there is none within 7 m. An edge over the yard is none over the field that lies behind the yard, and an
        /// opening in the floor is none.
        /// </summary>
        internal double Off(double x, double y, double z, double dx, double dy, bool inside)
        {
            int i = Foot(x, y, z), k = ((int)Math.Round(Math.Atan2(dy, dx) * Ways / (2 * Math.PI)) + Ways) % Ways;
            if (i < 0) return 99;
            double fall = Falls(i, k);
            if (fall < 0 || !Beyond(i, k, inside ? 1 : 0, fall) || !inside && Beyond(i, k, 1, fall) || Opening(i, k, fall)) return 99;
            return Metres(i, k, fall, x, y);
        }

        /// <summary>The other floors that lie over or under this place and can be reached from it on foot: those of the tower or the covered walk one stands in.</summary>
        internal void Storeys(double x, double y, double z, ICollection<int> into)
        {
            int i = Near(x, y, z, 1.2);
            if (i < 0) return;
            for (int j = _c.First[_c.Cell[i]]; j < _c.First[_c.Cell[i] + 1]; j++)
                if (j != i && _floor[j] != 0 && _floor[j] != _floor[i] && _part[j] == _part[i] && !into.Contains(_floor[j])) into.Add(_floor[j]);
        }

        /// <summary>
        /// The cursor lay on a roof: the highest ground under it here, no more than 6 m down. -1: none. A covered walk and a tower's closed floor are meant that way, since
        /// from above nobody can point at them.
        /// </summary>
        internal int Under(double x, double y, double z)
        {
            int ix = (int)((x - _x0) / CastleCells.Size), iy = (int)((y - _y0) / CastleCells.Size), best = -1;
            if (x < _x0 || y < _y0 || ix >= _c.Nx || iy >= _c.Ny) return -1;
            int c = iy * _c.Nx + ix;
            for (int j = _c.First[c]; j < _c.First[c + 1]; j++)
            {
                if (_c.Z[j] > z || _c.Z[j] <= z - 6 || _field[j]) continue;
                // of two floors the upper one, but none nobody gets onto while there is another
                bool gets = Reached(j), had = best >= 0 && Reached(best);
                if (best < 0 || gets && !had || gets == had && _c.Z[j] > _c.Z[best]) best = j;
            }
            return best;
        }

        /// <summary>Pointed at a roof nobody can get onto, the floor under it is meant, up to 6 m down (battle-shaped.roof): its height. Else, or where there is none one gets to, the height itself.</summary>
        internal double UnderRoof(double x, double y, double z)
        {
            int i = Foot(x, y, z);
            if (i < 0 || _field[i] || Reached(i)) return z;
            i = Under(X(i), Y(i), _c.Z[i]);
            return i >= 0 && Reached(i) ? _c.Z[i] : z;
        }

        /// <summary>Why a line or a scatter on a floor without a way to it gives nobody a place.</summary>
        internal const string NoWay = "nobody gets there on foot";

        /// <summary>A wall, a tower or a roof to which nobody gets on foot, neither from the yard nor from the field nor to a place the map marks: nobody gets a place there (battle-shaped.roof). Without a known yard nothing is known of ways, and it is none.</summary>
        internal bool Unreached(int cell) { return cell >= 0 && _floor[cell] != 0 && !_field[cell] && _sure && !Reached(cell) && !_outside.Contains(_part[cell]); }
        internal bool Unreached(double x, double y, double z) { return Unreached(Foot(x, y, z)); }

        /// <summary>
        /// What the point of a scatter means: the floor right there or under it; from the yard the nearest wall walk or tower's floor within 6 m, straight, that is reached on foot from there;
        /// else the ground itself, and where there is none what lies beside it. -1: nothing.
        /// </summary>
        internal int Meant(double x, double y, double z)
        {
            z = UnderRoof(x, y, z);
            int i = Near(x, y, z, 1.2);
            if (i < 0) i = Under(x, y, z);
            if (i < 0 || _field[i]) return Start(x, y, z);
            if (_floor[i] != 0) return i;
            const double within = 6;
            double least = within * within + 1e-6;
            int best = i;
            for (double u = -within; u <= within; u += CastleCells.Size)
                for (double v = -within; v <= within; v += CastleCells.Size)
                {
                    int ix = (int)((x + u - _x0) / CastleCells.Size), iy = (int)((y + v - _y0) / CastleCells.Size);
                    if (x + u < _x0 || y + v < _y0 || ix >= _c.Nx || iy >= _c.Ny) continue;
                    for (int j = _c.First[iy * _c.Nx + ix]; j < _c.First[iy * _c.Nx + ix + 1]; j++)
                    {
                        if (_floor[j] == 0 || _scrap[_floor[j]] || _part[j] != _part[i]) continue;
                        double d = (X(j) - x) * (X(j) - x) + (Y(j) - y) * (Y(j) - y) + (_c.Z[j] - z) * (_c.Z[j] - z);
                        if (d < least) { least = d; best = j; }
                    }
                }
            return best;
        }

        /// <summary>From where the metres on foot of an order count that means this floor: when it was given on a stair, from there, up and down alike; else from the floor.</summary>
        internal int Given(double x, double y, double z, int meant)
        {
            int i = Near(x, y, z, 1.2);
            return i >= 0 && _stair[i] && _part[i] == _part[meant] ? i : meant;
        }

        /// <summary>The castle's ground nearest a place, within 6 m of it; -1: none.</summary>
        internal int Start(double x, double y, double z)
        {
            for (double r = 0; r <= 6; r += 0.4)
            {
                int best = -1;
                double least = 2.01;
                for (int k = 0; k < (r == 0 ? 1 : Ways); k++)
                {
                    int j = Near(x + Dx[k] * r, y + Dy[k] * r, z, 2);
                    if (j < 0 || _field[j] || _c.Clear[j] < 0.25f || Math.Abs(_c.Z[j] - z) >= least) continue;
                    least = Math.Abs(_c.Z[j] - z);
                    best = j;
                }
                if (best >= 0) return best;
            }
            return -1;
        }

        internal bool IsFloor(int cell) { return cell >= 0 && _floor[cell] != 0; }
        internal double[] Place(int cell) { return new[] { X(cell), Y(cell), (double)_c.Z[cell] }; }
        internal int Part(int cell) { return cell < 0 ? 0 : _part[cell]; }

        /// <summary>Walking distances over the castle's own ground from one place, no farther than most.</summary>
        internal ShapedWays From(double x, double y, double z, double most) { return new ShapedWays(_c, _field, Start(x, y, z), most); }

        /// <summary>Where one comes down to the yard from here; null: nowhere.</summary>
        internal double[] Below(double x, double y, double z)
        {
            int i = Start(x, y, z);
            return i < 0 || _down[i] < 0 ? null : Place(_down[i]);
        }

        private readonly List<Dictionary<int, int>> _yards = new List<Dictionary<int, int>>();      // each piece of open yard, wide enough to stand in ranks: the knots it lies in, and a cell of it in each

        private void Yards()
        {
            int[] of = Flood(Yard, out List<int> sizes);
            var by = new Dictionary<int, Dictionary<int, int>>();
            for (int i = 0; i < _c.N; i++)
            {
                if (of[i] == 0 || sizes[of[i]] * CastleCells.Size * CastleCells.Size < Court || _knot[i] < 0) continue;
                if (!by.TryGetValue(of[i], out Dictionary<int, int> knots)) { by[of[i]] = knots = new Dictionary<int, int>(); _yards.Add(knots); }
                if (!knots.ContainsKey(_knot[i])) knots[_knot[i]] = i;
            }
        }

        /// <summary>This place is among those to which these metres on foot lead (Metres).</summary>
        internal bool Within(Dictionary<int, float> metres, double x, double y, double z) { int i = Foot(x, y, z); return i >= 0 && metres.ContainsKey(_knot[i]); }

        /// <summary>The open ground the attackers come from: through an open gate one gets there from the yard.</summary>
        internal bool OnField(double x, double y, double z) { int i = Foot(x, y, z); return i >= 0 && _field[i]; }

        /// <summary>The pieces of yard one gets to on foot from one of these cells within these metres, each where one comes to it first, the nearest first (battle-shaped.wait-reach).</summary>
        internal List<double[]> Yards(List<int> from, Dictionary<int, float> metres)
        {
            var l = new List<KeyValuePair<float, int>>();
            var parts = new HashSet<int>();
            foreach (int i in from) if (i >= 0) parts.Add(_part[i]);
            if (parts.Count > 0)
            {
                foreach (Dictionary<int, int> yard in _yards)
                {
                    int best = -1;
                    float least = float.MaxValue;
                    foreach (KeyValuePair<int, int> k in yard) if (parts.Contains(_part[k.Value]) && metres.TryGetValue(k.Key, out float d) && d < least) { least = d; best = k.Value; }
                    if (best >= 0) l.Add(new KeyValuePair<float, int>(least, best));
                }
            }
            l.Sort((a, b) => { int d = a.Key.CompareTo(b.Key); return d != 0 ? d : a.Value.CompareTo(b.Value); });
            return l.ConvertAll(k => Place(k.Value));
        }

        /// <summary>
        /// Room for men who wait: a block of ranks on open ground of the yard, its front to the foot of the way up and 3 m off, so that the way itself stays free. The
        /// nearest place where all of them fit; the front rank first. Where no block takes them all, in a lane for instance, one block after the other, as long as there is room within 40 m: nobody
        /// is sent back onto the walk while the yard has a spot for him. free: nobody else stands there. That costs far more than all the rest, so each spot is asked for once, and only for
        /// the block that is best by the map. near: only where these metres on foot lead; straight on lies another terrace, and the way there can be long.
        /// </summary>
        internal List<double[]> Room(double[] foot, int men, double apart, Func<double[], bool> free, Dictionary<int, float> near = null)
        {
            var best = new List<double[]>();
            if (foot == null || men <= 0) return best;
            double step = Math.Max(1.0, apart);
            int part = Part(Near(foot[0], foot[1], foot[2], 1)), first = (int)Math.Ceiling(3 / step), asks = 3 * men + 100, whole = (int)(40 / step);
            for (int half = Math.Min(whole, 2 * Broad(men) + first); ; half = whole)
            {
                // the ground about the foot, spot by spot: 0 nobody can wait there, 1 by the map one can, 2 asked and free
                int across = 2 * half + 1;
                var spot = new byte[across * across];
                var at = new double[spot.Length][];
                for (int v = 0; v < across; v++)
                    for (int u = 0; u < across; u++)
                    {
                        double dx = (u - half) * step, dy = (v - half) * step;
                        int j = Near(foot[0] + dx, foot[1] + dy, foot[2], 1 + Math.Sqrt(dx * dx + dy * dy) * 0.15);
                        if (j < 0 || _field[j] || _up[j] || _steps[j] || _c.Clear[j] < 0.6f || _part[j] != part || near != null && !near.ContainsKey(_knot[j])) continue;
                        spot[v * across + u] = 1;
                        at[v * across + u] = new[] { foot[0] + dx, foot[1] + dy, (double)_c.Z[j] };
                    }
                var l = new List<double[]>();
                while (l.Count < men && asks > 0)
                {
                    // a rank more than needed makes up for places that are taken by something
                    int left = men - l.Count, wide = Math.Min(half, Broad(left)), deep = Math.Min(half - first + 1, (left + wide - 1) / wide + 1);
                    if (!Block(spot, half, wide, deep, first, left, out int side, out int off, out int shift)) break;
                    var now = new List<int>();
                    bool lost = false;                 // a spot of it turned out to be taken: another block may be better now
                    for (int row = 0; row < deep && now.Count < left; row++)
                        for (int n = 0; n < wide && now.Count < left; n++)
                        {
                            int i = Spot(half, side, off + row, shift + (n % 2 == 0 ? n / 2 : -(n + 1) / 2));
                            if (spot[i] == 1) { if (asks-- <= 0) break; spot[i] = (byte)(free(at[i]) ? 2 : 0); lost |= spot[i] == 0; }
                            if (spot[i] == 2) now.Add(i);
                        }
                    if (now.Count < left && lost && asks > 0) continue;
                    foreach (int i in now) { l.Add(at[i]); spot[i] = 0; }
                    if (half < whole && l.Count < men) break;      // not all of them fit here: farther off there may be room for all together
                }
                if (l.Count > best.Count) best = l;
                if (best.Count >= men || asks <= 0 || half >= whole) return best;
            }
        }

        /// <summary>So many men abreast in a block twice as wide as deep.</summary>
        private static int Broad(int men) { return Math.Max(2, (int)Math.Ceiling(Math.Sqrt(2.0 * men))); }

        /// <summary>The spot so many steps off to one of the four sides of the foot, and so many aside; -1: beyond the ground looked at.</summary>
        private static int Spot(int half, int side, int off, int aside)
        {
            int u = side == 0 ? off : side == 1 ? -off : aside, v = side == 2 ? off : side == 3 ? -off : aside;
            return Math.Abs(u) > half || Math.Abs(v) > half ? -1 : (v + half) * (2 * half + 1) + u + half;
        }

        /// <summary>The block nearest the foot that has room for all; else the one with the most. False: there is no room at all.</summary>
        private static bool Block(byte[] spot, int half, int wide, int deep, int first, int men, out int side, out int off, out int shift)
        {
            int across = 2 * half + 1, most = 0;
            double least = double.MaxValue;
            side = off = shift = 0;
            var sum = new int[(across + 1) * (across + 1)];                 // how many spots lie below and to the left of each
            for (int v = 0; v < across; v++)
                for (int u = 0; u < across; u++)
                    sum[(v + 1) * (across + 1) + u + 1] = (spot[v * across + u] > 0 ? 1 : 0) + sum[v * (across + 1) + u + 1] + sum[(v + 1) * (across + 1) + u] - sum[v * (across + 1) + u];
            for (int s = 0; s < 4; s++)
                for (int o = first; o + deep - 1 <= half; o++)
                    for (int a = -wide; a <= wide; a++)
                    {
                        int from = Spot(half, s, o, a - wide / 2), to = Spot(half, s, o + deep - 1, a + (wide - 1) / 2);
                        if (from < 0 || to < 0) continue;
                        int u0 = Math.Min(from % across, to % across), u1 = Math.Max(from % across, to % across) + 1, v0 = Math.Min(from / across, to / across), v1 = Math.Max(from / across, to / across) + 1;
                        int have = Math.Min(men, sum[v1 * (across + 1) + u1] - sum[v0 * (across + 1) + u1] - sum[v1 * (across + 1) + u0] + sum[v0 * (across + 1) + u0]);
                        double way = o + 0.5 * Math.Abs(a);
                        if (have < most || have == most && way >= least || have == 0) continue;
                        most = have; least = way; side = s; off = o; shift = a;
                    }
            return most > 0;
        }

        /// <summary>The way from one place to another along the front edge of the walls: what an agent means with two names. Null: there is none on foot. All at once: in a battle rather Between.</summary>
        internal List<double[]> Walk(double[] from, double[] to)
        {
            Route r = Between(from, to);
            r.Work(() => true);
            return r.Way;
        }

        /// <summary>The same to be worked out a little in each picture: call Work until it says true, then ask for the way.</summary>
        internal Route Between(double[] from, double[] to) { return new Route(this, Start(from[0], from[1], from[2]), Start(to[0], to[1], to[2])); }

        /// <summary>
        /// The shortest way on foot between two cells. First from knot to knot over the coarse net, then cell by cell, but only close beside that way: along the walls of a town these are some thousand
        /// cells, and not all of them. What lies towards the goal is looked at first, and at the goal it stops. It changes nothing in the castle, so several can go on side by side.
        /// </summary>
        internal sealed class Route
        {
            private const int Steps = 32;              // so many cells or knots before it asks for the time again: far less than a tenth of a millisecond
            private const double Most = 400;           // a longer way is none (metres)

            private struct Got { internal double Metres; internal int Back; internal bool Done; }

            private readonly ShapedCastle _castle;
            private readonly int _from, _to;
            private ShapedHeap _heap = new ShapedHeap();
            private Dictionary<int, Got> _reach = new Dictionary<int, Got>();
            private bool[] _beside;                    // the knots on the coarse way and next to it; null while that is still looked for
            private bool _all;

            /// <summary>It is worked out.</summary>
            internal bool Ready { get; private set; }
            /// <summary>x, y, z of its points, about 1 m from one to the next, along the walls' front edge. Null: there is no way on foot, or it isn't worked out yet.</summary>
            internal List<double[]> Way { get; private set; }
            /// <summary>How long it is, and how many knots and cells it has looked at.</summary>
            internal double Metres { get; private set; }
            internal int Looked { get; private set; }

            internal Route(ShapedCastle castle, int from, int to)
            {
                _castle = castle;
                _from = from;
                _to = to;
                if (from < 0 || to < 0 || castle._part[from] != castle._part[to]) Ready = true;
                else Begin(castle._knot[from]);
            }

            /// <summary>Goes on while time() says so, at least a few steps each time. True: it is worked out.</summary>
            internal bool Work(Func<bool> time)
            {
                while (!Ready)
                {
                    for (int n = 0; n < Steps && !Ready; n++) Next();
                    if (!Ready && !time()) return false;
                }
                return true;
            }

            private void Begin(int at)
            {
                _heap = new ShapedHeap();
                _reach = new Dictionary<int, Got> { { at, new Got { Back = -1 } } };
                _heap.Push(at, 0);
            }

            private void Next()
            {
                if (!_heap.Pop(out int k, out double _))
                {
                    if (_beside == null || _all) { Ready = true; return; }
                    _all = true;                       // the coarse way deceived: once more with all the ground
                    for (int i = 0; i < _beside.Length; i++) _beside[i] = true;
                    Begin(_from);
                    return;
                }
                Got at = _reach[k];
                if (at.Done) return;
                at.Done = true;
                _reach[k] = at;
                Looked++;
                if (_beside == null)
                {
                    if (k == _castle._knot[_to]) { Narrow(k); return; }
                    foreach (KeyValuePair<int, float> t in _castle._threads[k]) Offer(k, at.Metres + t.Value, t.Key);
                    return;
                }
                if (k == _to) { Finish(at.Metres); return; }
                for (int d = 0; d < 8; d++) Cell(k, at.Metres, _castle._c.Link[8 * k + d]);
                if (_castle._c.Bridge.TryGetValue(k, out List<int> over)) foreach (int j in over) Cell(k, at.Metres, j);
            }

            private void Cell(int from, double metres, int to)
            {
                if (to < 0 || _castle._knot[to] < 0 || !_beside[_castle._knot[to]]) return;
                metres += Off(from, to);
                if (metres <= Most) Offer(from, metres, to);
            }

            private void Offer(int from, double metres, int to)
            {
                if (_reach.TryGetValue(to, out Got had) && had.Metres <= metres) return;
                _reach[to] = new Got { Metres = metres, Back = from };
                _heap.Push(to, -metres - (_beside == null ? Off(_castle._knots[to], _castle._knots[_castle._knot[_to]]) : Off(to, _to)));
            }

            private double Off(int a, int b)
            {
                double dx = _castle.X(a) - _castle.X(b), dy = _castle.Y(a) - _castle.Y(b), dz = _castle._c.Z[a] - _castle._c.Z[b];
                return Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }

            private static double Off(double[] a, double[] b) { return Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2])); }

            /// <summary>The coarse way is found: from here on only its knots count, and those next to them.</summary>
            private void Narrow(int k)
            {
                _beside = new bool[_castle._knots.Count];
                for (; k >= 0; k = _reach[k].Back)
                {
                    _beside[k] = true;
                    foreach (int n in _castle._threads[k].Keys) _beside[n] = true;
                }
                Begin(_from);
            }

            /// <summary>
            /// Beside a stair's head a piece of the walk itself counts as stair and has no front edge. There the way goes on along the edge, and doesn't step back to the stair: where this piece is no longer than 8
            /// cells, with an edge before and behind it at one height, the number of the first cell behind it; else n.
            /// </summary>
            private int Past(List<int> cells, int n)
            {
                byte[] side = _castle._side[0];
                int on = n;
                while (on < cells.Count && on - n <= 8 && side[cells[on]] == None) on++;
                return on > n && on - n <= 8 && n > 0 && on < cells.Count && Math.Abs(_castle._c.Z[cells[n - 1]] - _castle._c.Z[cells[on]]) < 0.5 ? on : n;
            }

            private void Finish(double metres)
            {
                var cells = new List<int>();
                for (int k = _to; k >= 0; k = _reach[k].Back) cells.Add(k);
                cells.Reverse();
                Way = new List<double[]>();
                for (int n = 0; n < cells.Count; n++)
                {
                    int on = Past(cells, n);
                    if (on > n) { n = on - 1; continue; }
                    Add(Way, _castle.Forward(cells[n]), 1.0);
                }
                Metres = metres;
                Ready = true;
            }
        }

        private static void Add(List<double[]> l, double[] p, double step)
        {
            if (l.Count > 0) { double[] q = l[l.Count - 1]; if ((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) < step * step) return; }
            l.Add(p);
        }

        /// <summary>From a cell on a wall to its front edge.</summary>
        private double[] Forward(int i)
        {
            int k = _side[0][i], at = i;
            if (k == None) return Place(i);
            for (double t = 0.4; t <= 4; t += 0.4)
            {
                int j = Near(X(i) + Dx[k] * t, Y(i) + Dy[k] * t, _c.Z[at], 0.6);
                if (j < 0 || _c.Clear[j] < 0.35f || _floor[j] != _floor[i]) break;
                at = j;
            }
            return Place(at);
        }

        /// <summary>The outer edge of the floor at this place, from one end to the other or once round it, at most 150 m. Null: no floor, or none that looks out.</summary>
        internal List<double[]> Outer(double x, double y, double z)
        {
            Outline o = OutlineAt(x, y, z);
            o.Work(() => true);
            return o.Way;
        }

        /// <summary>The same, begun: it is looked for with Work.</summary>
        internal Outline OutlineAt(double x, double y, double z) { return new Outline(this, Start(x, y, z)); }

        /// <summary>
        /// The outer edge of one floor. A wall hangs together with much ground, and all of it within 80 m on foot is looked at: so it is looked for as a way is (Route), a little in each picture of the
        /// battle, and gone on with in the next (battle-shaped.way-in-steps).
        /// </summary>
        internal sealed class Outline
        {
            private const int Steps = 32;              // so many cells before it asks for the time again
            private readonly IEnumerator<int> _on;

            /// <summary>It is worked out.</summary>
            internal bool Ready { get; private set; }
            /// <summary>x, y, z of its points. Null: no floor, or none that looks out, or it isn't worked out yet.</summary>
            internal List<double[]> Way { get; set; }
            /// <summary>How many cells it has looked at.</summary>
            internal int Looked { get; private set; }

            internal Outline(ShapedCastle castle, int here) { _on = castle.Follow(this, here).GetEnumerator(); }

            /// <summary>Goes on while time() says so, at least a few steps each time. True: it is worked out.</summary>
            internal bool Work(Func<bool> time)
            {
                while (!Ready)
                {
                    for (int n = 0; n < Steps && !Ready; n++) if (_on.MoveNext()) Looked++; else Ready = true;
                    if (!Ready && !time()) return false;
                }
                return true;
            }
        }

        /// <summary>Finds an outline cell by cell; after each it can wait.</summary>
        private IEnumerable<int> Follow(Outline of, int here)
        {
            if (!IsFloor(here)) yield break;
            var rim = new HashSet<int>();
            var near = new ShapedWays(_c, here);
            foreach (int i in near.Flood(_field, 80)) yield return i;
            int had = 0;
            foreach (KeyValuePair<int, float> w in near.All)
            {
                if (_floor[w.Key] == _floor[here] && _side[0][w.Key] != None && _fall[0][w.Key] < 1.7f && _c.Clear[w.Key] >= 0.35f && _c.Clear[w.Key] < 0.95f) rim.Add(w.Key);
                if (++had % 8 == 0) yield return w.Key;
            }
            if (rim.Count < 3) yield break;
            of.Way = Ring(rim);
            if (of.Way != null) yield break;
            // the longest of all shortest ways along the rim is its length; a second one beside it means that it goes round
            int first = -1;
            float least = float.MaxValue;
            foreach (int i in rim) { double d = near.To(i); if (d < least) { least = (float)d; first = i; } }
            Dictionary<int, int> back = new Dictionary<int, int>(), round = new Dictionary<int, int>();
            int a = first;
            foreach (int k in Farthest(rim, first, back)) yield return a = k;
            back.Clear();
            int b = a;
            foreach (int k in Farthest(rim, a, back)) yield return b = k;
            List<int> one = Trace(back, b), two = null;
            var along = new double[one.Count];
            for (int n = 1; n < along.Length; n++) along[n] = along[n - 1] + Math.Sqrt((X(one[n]) - X(one[n - 1])) * (X(one[n]) - X(one[n - 1])) + (Y(one[n]) - Y(one[n - 1])) * (Y(one[n]) - Y(one[n - 1])));
            double whole = along[along.Length - 1], ends = Math.Min(3.6, whole / 4);
            if (whole > 1.5)
            {
                // the first way is shut but for its two ends, a tower's no less than a long wall's: is there another one round
                var shut = new List<int>();
                for (int n = 0; n < one.Count; n++) if (along[n] >= ends && along[n] <= whole - ends) shut.Add(one[n]);
                var wide = new HashSet<int> { a, b };
                foreach (int i in rim)
                {
                    bool close = false;
                    foreach (int j in shut) if ((X(i) - X(j)) * (X(i) - X(j)) + (Y(i) - Y(j)) * (Y(i) - Y(j)) < 1.5) { close = true; break; }
                    if (!close) wide.Add(i);
                    yield return i;
                }
                foreach (int k in Farthest(wide, a, round)) yield return k;
                if (shut.Count > 0 && round.ContainsKey(b)) two = Trace(round, b);
            }
            var l = new List<double[]>();
            for (int n = one.Count - 1; n >= 0; n--) Add(l, Place(one[n]), 1.0);
            if (two != null) for (int n = 0; n < two.Count; n++) Add(l, Place(two[n]), 1.0);
            of.Way = l;
        }

        /// <summary>
        /// The edge of a small tower, no more than 10 m across: once round its middle, direction by direction, and back to where it began. Null: it is larger, or its edge doesn't go all the way round.
        /// </summary>
        private List<double[]> Ring(HashSet<int> rim)
        {
            double cx = 0, cy = 0, far = 0;
            foreach (int i in rim) { cx += X(i) / rim.Count; cy += Y(i) / rim.Count; }
            double Off(int i) { return Math.Sqrt((X(i) - cx) * (X(i) - cx) + (Y(i) - cy) * (Y(i) - cy)); }
            foreach (int i in rim) far = Math.Max(far, Off(i));
            if (far > 5) return null;
            var at = new int[Math.Max(8, (int)(2 * Math.PI * far))];      // about a metre of the edge each: of the cells there the outermost
            for (int k = 0; k < at.Length; k++) at[k] = -1;
            foreach (int i in rim)
            {
                int k = (int)((Math.Atan2(Y(i) - cy, X(i) - cx) / (2 * Math.PI) + 1) % 1 * at.Length) % at.Length;
                if (at[k] < 0 || Off(i) > Off(at[k]) + 1e-6) at[k] = i;
            }
            var l = new List<double[]>();
            foreach (int i in at) if (i >= 0) l.Add(Place(i));
            l.Add(l[0]);
            for (int n = 1; n < l.Count; n++) if ((l[n][0] - l[n - 1][0]) * (l[n][0] - l[n - 1][0]) + (l[n][1] - l[n - 1][1]) * (l[n][1] - l[n - 1][1]) > 1.9 * 1.9) return null;
            return l;
        }

        /// <summary>The cells of a set, the nearest to one of them first, stepping no more than 1.3 m from one to the next: the last is the farthest. back: from which one gets to each.</summary>
        private IEnumerable<int> Farthest(HashSet<int> set, int from, Dictionary<int, int> back)
        {
            var squares = new Dictionary<long, List<int>>();
            foreach (int i in set) { long key = Key(X(i), Y(i)); if (!squares.TryGetValue(key, out List<int> l)) squares[key] = l = new List<int>(); l.Add(i); }
            back[from] = -1;
            var now = new Queue<int>();
            now.Enqueue(from);
            while (now.Count > 0)
            {
                int k = now.Dequeue();
                for (int u = -1; u <= 1; u++)
                    for (int v = -1; v <= 1; v++)
                    {
                        if (!squares.TryGetValue(Key(X(k) + 2 * u, Y(k) + 2 * v), out List<int> l)) continue;
                        foreach (int j in l)
                        {
                            if (back.ContainsKey(j) || Math.Abs(_c.Z[j] - _c.Z[k]) > 0.9f || (X(j) - X(k)) * (X(j) - X(k)) + (Y(j) - Y(k)) * (Y(j) - Y(k)) > 1.7) continue;
                            back[j] = k;
                            now.Enqueue(j);
                        }
                    }
                yield return k;
            }
        }

        private static List<int> Trace(Dictionary<int, int> back, int to)
        {
            var l = new List<int>();
            for (int i = to; i >= 0 && l.Count < 5000; i = back[i]) l.Add(i);
            return l;
        }

        /// <summary>
        /// What one of ours at x, y, z takes from this man's view: he stands in the way of every line that passes less than 0.45 m beside his middle, between his feet
        /// and his head.
        /// </summary>
        internal static Sight Hides(Station s, double x, double y, double z)
        {
            const double wide = 0.45;
            var h = new Sight();
            double rx = x - s.X, ry = y - s.Y, eye = s.Z + Eye;
            for (int k = 0; k < Ways; k++)
            {
                int bits = (int)((k < 16 ? s.Sees.A >> (k * Bands) : s.Sees.B >> ((k - 16) * Bands)) & 15);
                if (bits == 0) continue;
                double along = rx * Dx[k] + ry * Dy[k];
                if (along < 0.35 || Math.Abs(rx * Dy[k] - ry * Dx[k]) > wide) continue;
                for (int b = 0; b < Bands; b++)
                {
                    if ((bits >> b & 1) == 0) continue;
                    double line = eye + (s.Low + Breast - eye) / Reach[b] * along;
                    if (line > z && line < z + Tall) h.Set(k * Bands + b);
                }
            }
            return h;
        }
    }

    /// <summary>Numbers with a weight, the heaviest first.</summary>
    internal sealed class ShapedHeap
    {
        private int[] _what = new int[64];
        private double[] _weight = new double[64];
        internal int Count { get; private set; }
        internal double Top { get { return _weight[0]; } }

        internal void Push(int what, double weight)
        {
            if (Count == _what.Length) { Array.Resize(ref _what, 2 * Count); Array.Resize(ref _weight, 2 * Count); }
            int i = Count++;
            while (i > 0 && _weight[(i - 1) / 2] < weight) { _what[i] = _what[(i - 1) / 2]; _weight[i] = _weight[(i - 1) / 2]; i = (i - 1) / 2; }
            _what[i] = what;
            _weight[i] = weight;
        }

        internal bool Pop(out int what, out double weight)
        {
            what = -1;
            weight = 0;
            if (Count == 0) return false;
            what = _what[0];
            weight = _weight[0];
            int last = _what[--Count], i = 0;
            double heavy = _weight[Count];
            while (2 * i + 1 < Count)
            {
                int c = 2 * i + 1;
                if (c + 1 < Count && _weight[c + 1] > _weight[c]) c++;
                if (_weight[c] <= heavy) break;
                _what[i] = _what[c];
                _weight[i] = _weight[c];
                i = c;
            }
            _what[i] = last;
            _weight[i] = heavy;
            return true;
        }
    }

    /// <summary>Walking distances over a castle's ground from one cell.</summary>
    internal sealed class ShapedWays
    {
        private readonly Dictionary<int, float> _metres = new Dictionary<int, float>();
        private readonly CastleCells _c;
        internal readonly int Start;

        internal ShapedWays(CastleCells c, bool[] shut, int start, double most) : this(c, start) { foreach (int _ in Flood(shut, most)) { } }

        /// <summary>Nothing is known yet: Flood finds it.</summary>
        internal ShapedWays(CastleCells c, int start) { _c = c; Start = start; }

        /// <summary>Cell by cell what can be reached so far, never over what is shut. After each it can wait.</summary>
        internal IEnumerable<int> Flood(bool[] shut, double most)
        {
            if (Start < 0) yield break;
            // turns of 0.4 m: what lies nearer comes first, near enough for a walk
            var turns = new List<int>[(int)(most / 0.4) + 3];
            turns[0] = new List<int> { Start };
            _metres[Start] = 0;
            for (int t = 0; t < turns.Length; t++)
            {
                List<int> now = turns[t];
                if (now == null) continue;
                for (int n = 0; n < now.Count; n++)
                {
                    int i = now[n];
                    float d = _metres[i];
                    if ((int)(d / 0.4f) != t) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        int j = _c.Link[8 * i + k];
                        if (j < 0 || shut[j]) continue;
                        float to = d + Step(i, j, k);
                        if (to > most || _metres.TryGetValue(j, out float had) && had <= to) continue;
                        _metres[j] = to;
                        int turn = (int)(to / 0.4f);
                        if (turns[turn] == null) turns[turn] = new List<int>();
                        turns[turn].Add(j);
                    }
                    yield return i;
                }
            }
        }

        private float Step(int i, int j, int k) { float dz = _c.Z[j] - _c.Z[i]; return (float)Math.Sqrt((k % 4 < 2 ? 0.16f : 0.32f) + dz * dz); }

        /// <summary>Metres on foot; NaN when it can't be reached so far.</summary>
        internal double To(int cell) { return _metres.TryGetValue(cell, out float d) ? d : double.NaN; }
        internal IEnumerable<KeyValuePair<int, float>> All { get { return _metres; } }

        /// <summary>The cells of the way from the start to this one; null: there is none.</summary>
        internal List<int> Back(int to)
        {
            if (!_metres.ContainsKey(to)) return null;
            var l = new List<int> { to };
            while (to != Start && l.Count < 5000)
            {
                int best = -1;
                float least = float.MaxValue;
                for (int k = 0; k < 8; k++)
                {
                    int j = _c.Link[8 * to + k];
                    if (j < 0 || !_metres.TryGetValue(j, out float d)) continue;
                    float whole = d + Step(to, j, k);
                    if (d < _metres[to] && whole < least) { least = whole; best = j; }
                }
                if (best < 0) return null;
                l.Add(to = best);
            }
            l.Reverse();
            return l;
        }
    }
}
