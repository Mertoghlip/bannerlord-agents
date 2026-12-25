using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>
    /// What is known of a battle's ground, from the map's own files (FieldMap) and, where they say nothing, from the game's own survey when the wake carries one
    /// (ground.survey: the fields x0 to water of a recording's ground line). What neither knows is not known, and is said so.
    /// </summary>
    internal sealed class Ground
    {
        /// <summary>From how many trees a hectare on ground counts as wood (battle-picture.wood-from), and the cells they are counted on.</summary>
        internal const double WoodFrom = 100, WoodCell = 12;
        /// <summary>Water deeper than this is crossed only where something carries the men: there the way over it is a bridge.</summary>
        private const double Wading = 1.5;

        private readonly double _x0, _y0, _x1, _y1;
        private readonly Grid _height, _wood, _water, _blocked, _wall, _bridge;

        public bool HeightKnown => _height != null;
        public bool WoodKnown { get; }
        public bool WaterKnown { get; }
        public bool WalkKnown => _blocked != null;
        public bool WallKnown => _wall != null;

        /// <summary>A grid of numbers over the map, read between its points.</summary>
        private sealed class Grid
        {
            public double X0, Y0, Step;
            public int Nx, Ny;
            public float[] V;

            public double At(double x, double y)
            {
                double gx = (x - X0) / Step, gy = (y - Y0) / Step;
                if (gx < 0) gx = 0; else if (gx > Nx - 1) gx = Nx - 1;
                if (gy < 0) gy = 0; else if (gy > Ny - 1) gy = Ny - 1;
                int ix = Math.Min((int)gx, Nx - 2), iy = Math.Min((int)gy, Ny - 2);
                if (ix < 0) ix = 0;
                if (iy < 0) iy = 0;
                double fx = gx - ix, fy = gy - iy;
                int i = iy * Nx + ix, r = Nx > 1 ? 1 : 0, u = Ny > 1 ? Nx : 0;
                return (V[i] * (1 - fx) + V[i + r] * fx) * (1 - fy) + (V[i + u] * (1 - fx) + V[i + u + r] * fx) * fy;
            }

            /// <summary>Each point as the mean of itself and its neighbours, the nearer counting more.</summary>
            public Grid Smooth()
            {
                var o = new float[V.Length];
                for (int y = 0; y < Ny; y++)
                    for (int x = 0; x < Nx; x++)
                    {
                        float sum = 0, w = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx < 0 || yy < 0 || xx >= Nx || yy >= Ny) continue;
                                float k = (2 - Math.Abs(dx)) * (2 - Math.Abs(dy));
                                sum += k * V[yy * Nx + xx];
                                w += k;
                            }
                        o[y * Nx + x] = sum / w;
                    }
                return new Grid { X0 = X0, Y0 = Y0, Step = Step, Nx = Nx, Ny = Ny, V = o };
            }
        }

        public Ground(JObject ground, FieldMap map, double minX, double minY, double maxX, double maxY)
        {
            _x0 = minX; _y0 = minY; _x1 = Math.Max(maxX, minX + 1); _y1 = Math.Max(maxY, minY + 1);
            JObject s = ground?["survey"] as JObject;
            Grid survey(string field) => Survey(s, field);

            // heights: from the map's height file, else from the survey
            if (map != null) _height = Heights(map);
            _height ??= survey("heights");

            // where men can walk
            Grid depth = survey("water"), above = survey("surface"), walk = Walk(s);
            if (map?.Walk != null && map.Nx > 1 && map.Ny > 1 && map.Walk.Length >= map.Nx * map.Ny)
            {
                _blocked = Of(map, v => v == 0 ? 1 : 0);
                if (map.Walk.Any(v => v >= 2)) _wall = Of(map, v => v >= 2 ? 1 : 0);
            }
            else if (walk != null) _blocked = new Grid { X0 = walk.X0, Y0 = walk.Y0, Step = walk.Step, Nx = walk.Nx, Ny = walk.Ny, V = walk.V.Select(v => 1 - v).ToArray() }.Smooth();

            // water: only the game itself knows it; a survey without the field found none
            WaterKnown = walk != null;
            _water = depth;
            if (depth != null && walk != null)
            {
                var b = new float[depth.V.Length];
                for (int i = 0; i < b.Length; i++) b[i] = depth.V[i] > Wading && walk.V[i] > 0.5f && (above == null || above.V[i] > 0.2f) ? 1 : 0;
                if (b.Any(v => v > 0)) _bridge = new Grid { X0 = depth.X0, Y0 = depth.Y0, Step = depth.Step, Nx = depth.Nx, Ny = depth.Ny, V = b };
            }

            // woods
            if (map != null && (map.TreesListed || map.Wood != null))
            {
                WoodKnown = true;
                _wood = Woods(map);
            }
        }

        /// <summary>The height in metres; NaN where it isn't known.</summary>
        public double Height(double x, double y) => _height == null ? double.NaN : _height.At(x, y);
        /// <summary>Trees a hectare round this point.</summary>
        public double Trees(double x, double y) => _wood == null ? 0 : _wood.At(x, y);
        public bool InWood(double x, double y) => Trees(x, y) >= WoodFrom;
        /// <summary>The water's depth in metres.</summary>
        public double Water(double x, double y) => _water == null ? 0 : _water.At(x, y);
        public bool Blocked(double x, double y) => _blocked != null && _blocked.At(x, y) > 0.55;
        public bool Wall(double x, double y) => _wall != null && _wall.At(x, y) > 0.5;
        public bool Bridge(double x, double y) => _bridge != null && _bridge.At(x, y) > 0.4;

        private Grid Heights(FieldMap map)
        {
            int known = 0;
            foreach (double[] f in new[] { new[] { 0.5, 0.5 }, new[] { 0.3, 0.3 }, new[] { 0.7, 0.3 }, new[] { 0.3, 0.7 }, new[] { 0.7, 0.7 } })
                if (map.HeightAt(_x0 + f[0] * (_x1 - _x0), _y0 + f[1] * (_y1 - _y0)).HasValue) known++;
            if (known == 0) return null;
            double step = Math.Max(3, Math.Max(_x1 - _x0, _y1 - _y0) / 260);
            var g = new Grid { X0 = _x0, Y0 = _y0, Step = step, Nx = (int)Math.Ceiling((_x1 - _x0) / step) + 1, Ny = (int)Math.Ceiling((_y1 - _y0) / step) + 1 };
            g.V = new float[g.Nx * g.Ny];
            float last = 0;
            for (int y = 0; y < g.Ny; y++)
                for (int x = 0; x < g.Nx; x++)
                {
                    double? h = map.HeightAt(Math.Min(_x1, _x0 + x * step), Math.Min(_y1, _y0 + y * step));
                    last = g.V[y * g.Nx + x] = h.HasValue ? (float)h.Value : y > 0 ? g.V[(y - 1) * g.Nx + x] : last;
                }
            return g;
        }

        private static Grid Of(FieldMap m, Func<byte, float> pick)
        {
            var g = new Grid { X0 = m.X0, Y0 = m.Y0, Step = m.Step, Nx = m.Nx, Ny = m.Ny, V = new float[m.Nx * m.Ny] };
            for (int i = 0; i < g.V.Length; i++) g.V[i] = pick(m.Walk[i]);
            return g.Smooth();
        }

        /// <summary>
        /// Trees a hectare on cells of about 12 m: the listed trees counted, the painted woods by their thickness, of which half (128) counts as the density from which on ground is
        /// wood (their true number isn't known).
        /// </summary>
        private Grid Woods(FieldMap map)
        {
            var g = new Grid { X0 = _x0 - WoodCell / 2, Y0 = _y0 - WoodCell / 2, Step = WoodCell, Nx = (int)Math.Ceiling((_x1 - _x0) / WoodCell) + 2, Ny = (int)Math.Ceiling((_y1 - _y0) / WoodCell) + 2 };
            g.V = new float[g.Nx * g.Ny];
            const double each = 10000 / (WoodCell * WoodCell);
            foreach (double[] t in map.Trees ?? new List<double[]>())
            {
                int x = (int)Math.Round((t[0] - g.X0) / WoodCell), y = (int)Math.Round((t[1] - g.Y0) / WoodCell);
                if (x >= 0 && y >= 0 && x < g.Nx && y < g.Ny) g.V[y * g.Nx + x] += (float)each;
            }
            if (map.Wood != null && map.WoodStep > 0 && map.WoodNx > 0 && map.WoodNy > 0 && map.Wood.Length >= map.WoodNx * map.WoodNy)
            {
                var sum = new double[g.V.Length];
                var n = new int[g.V.Length];
                for (int iy = 0; iy < map.WoodNy; iy++)
                    for (int ix = 0; ix < map.WoodNx; ix++)
                    {
                        int x = (int)Math.Round((map.X0 + ix * map.WoodStep - g.X0) / WoodCell), y = (int)Math.Round((map.Y0 + iy * map.WoodStep - g.Y0) / WoodCell);
                        if (x < 0 || y < 0 || x >= g.Nx || y >= g.Ny) continue;
                        sum[y * g.Nx + x] += map.Wood[iy * map.WoodNx + ix];
                        n[y * g.Nx + x]++;
                    }
                for (int i = 0; i < g.V.Length; i++)
                {
                    if (n[i] == 0)
                    {
                        // a grid coarser than the cells: the nearest of its points
                        int ix = (int)Math.Round((g.X0 + i % g.Nx * WoodCell - map.X0) / map.WoodStep), iy = (int)Math.Round((g.Y0 + i / g.Nx * WoodCell - map.Y0) / map.WoodStep);
                        if (ix < 0 || iy < 0 || ix >= map.WoodNx || iy >= map.WoodNy) continue;
                        sum[i] = map.Wood[iy * map.WoodNx + ix];
                        n[i] = 1;
                    }
                    g.V[i] += (float)(sum[i] / n[i] / 128 * WoodFrom);
                }
            }
            return g.Smooth();
        }

        private static Grid Survey(JObject s, string field)
        {
            if (s?[field] is not JArray a) return null;
            Grid g = Laid(s);
            if (g == null || a.Count != g.Nx * g.Ny) return null;
            g.V = a.Select(v => (float)Js.Num(v)).ToArray();
            return g;
        }

        private static Grid Walk(JObject s)
        {
            string w = Js.Str(s?["walk"]);
            Grid g = s == null ? null : Laid(s);
            if (g == null || w == null || w.Length != g.Nx * g.Ny) return null;
            g.V = w.Select(c => c == '0' ? 0f : 1f).ToArray();
            return g;
        }

        private static Grid Laid(JObject s)
        {
            double x0 = Js.Num(s["x0"]), y0 = Js.Num(s["y0"]), step = Js.Num(s["step"]), nx = Js.Num(s["nx"]), ny = Js.Num(s["ny"]);
            return double.IsFinite(x0) && double.IsFinite(y0) && step > 0 && nx > 1 && ny > 1 ? new Grid { X0 = x0, Y0 = y0, Step = step, Nx = (int)nx, Ny = (int)ny } : null;
        }
    }

    /// <summary>One piece of ground of a kind (a wood, a water ...), in the army's own metres.</summary>
    internal sealed class Patch
    {
        public double Area, Ahead0, Ahead1, Beside0, Beside1;
        /// <summary>The spot in it farthest from its rim: where its name is written.</summary>
        public double[] Heart;
        public double HeartRoom;
    }

    /// <summary>The ground laid out in the army's own directions, for finding the pieces of each kind and the tops.</summary>
    internal sealed class GroundPieces
    {
        public readonly double A0, B0, Cell;
        public readonly int Na, Nb;
        private readonly bool[] _in;
        private readonly Ground _g;
        private readonly Frame _f;

        public GroundPieces(Ground g, Frame f, List<double[]> edge, double a0, double b0, double a1, double b1)
        {
            _g = g; _f = f;
            Cell = Math.Max(4, Math.Max(a1 - a0, b1 - b0) / 220);
            A0 = a0; B0 = b0;
            Na = (int)Math.Ceiling((a1 - a0) / Cell); Nb = (int)Math.Ceiling((b1 - b0) / Cell);
            _in = new bool[Na * Nb];
            for (int i = 0; i < _in.Length; i++) { double[] p = Middle(i); _in[i] = Inside(edge, p[0], p[1]); }
        }

        public double[] Middle(int i) => new[] { A0 + (i / Nb + 0.5) * Cell, B0 + (i % Nb + 0.5) * Cell };

        /// <summary>Is this point inside the outline? With no outline everything is.</summary>
        public static bool Inside(List<double[]> outline, double a, double b)
        {
            if (outline == null || outline.Count < 3) return true;
            bool into = false;
            for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
                if (outline[i][1] > b != outline[j][1] > b && a < (outline[j][0] - outline[i][0]) * (b - outline[i][1]) / (outline[j][1] - outline[i][1]) + outline[i][0]) into = !into;
            return into;
        }

        /// <summary>The pieces of ground for which this holds, the largest first, down to the least area in square metres.</summary>
        public List<Patch> Of(Func<Ground, double, double, bool> holds, double least)
        {
            var on = new bool[_in.Length];
            for (int i = 0; i < on.Length; i++)
            {
                if (!_in[i]) continue;
                double[] p = Middle(i), m = _f.ToMap(p[0], p[1]);
                on[i] = holds(_g, m[0], m[1]);
            }
            var room = new int[on.Length];   // steps to the nearest point outside, by layers
            var queue = new Queue<int>();
            for (int i = 0; i < on.Length; i++) { room[i] = on[i] ? int.MaxValue : 0; if (!on[i]) queue.Enqueue(i); else if (Rim(i)) { room[i] = 1; queue.Enqueue(i); } }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                foreach (int j in Next(i)) if (room[j] > room[i] + 1) { room[j] = room[i] + 1; queue.Enqueue(j); }
            }
            var seen = new bool[on.Length];
            var list = new List<Patch>();
            for (int s = 0; s < on.Length; s++)
            {
                if (!on[s] || seen[s]) continue;
                var p = new Patch { Ahead0 = double.MaxValue, Ahead1 = double.MinValue, Beside0 = double.MaxValue, Beside1 = double.MinValue };
                int best = s, n = 0;
                seen[s] = true;
                queue.Enqueue(s);
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue();
                    n++;
                    double[] m = Middle(i);
                    p.Ahead0 = Math.Min(p.Ahead0, m[0] - Cell / 2); p.Ahead1 = Math.Max(p.Ahead1, m[0] + Cell / 2);
                    p.Beside0 = Math.Min(p.Beside0, m[1] - Cell / 2); p.Beside1 = Math.Max(p.Beside1, m[1] + Cell / 2);
                    if (room[i] > room[best]) best = i;
                    foreach (int j in Next(i)) if (on[j] && !seen[j]) { seen[j] = true; queue.Enqueue(j); }
                }
                p.Area = n * Cell * Cell;
                p.Heart = Middle(best);
                p.HeartRoom = room[best] * Cell;
                if (p.Area >= least) list.Add(p);
            }
            return list.OrderByDescending(p => p.Area).ToList();
        }

        /// <summary>The tops: points higher than everything within 50 m round them and at least 4 m above the ground's mean there, the highest first.</summary>
        public List<double[]> Tops(int most)
        {
            var tops = new List<double[]>();
            if (!_g.HeightKnown) return tops;
            var h = new double[_in.Length];
            for (int i = 0; i < h.Length; i++) { double[] p = Middle(i), m = _f.ToMap(p[0], p[1]); h[i] = _in[i] ? _g.Height(m[0], m[1]) : double.NaN; }
            int r = Math.Max(2, (int)Math.Round(50 / Cell));
            for (int i = 0; i < h.Length; i++)
            {
                if (double.IsNaN(h[i])) continue;
                int a = i / Nb, b = i % Nb, n = 0;
                double sum = 0;
                bool top = true;
                for (int da = -r; da <= r && top; da++)
                    for (int db = -r; db <= r; db++)
                    {
                        if (da * da + db * db > r * r || (da == 0 && db == 0)) continue;
                        int aa = a + da, bb = b + db;
                        if (aa < 0 || bb < 0 || aa >= Na || bb >= Nb) continue;
                        double v = h[aa * Nb + bb];
                        if (double.IsNaN(v)) continue;
                        if (v > h[i] || (v == h[i] && aa * Nb + bb < i)) { top = false; break; }
                        sum += v; n++;
                    }
                if (!top || n < 8 || h[i] - sum / n < 4) continue;
                double[] p = Middle(i);
                tops.Add(new[] { p[0], p[1], h[i] });
            }
            return tops.OrderByDescending(t => t[2]).Take(most).ToList();
        }

        private bool Rim(int i) { int a = i / Nb, b = i % Nb; return a == 0 || b == 0 || a == Na - 1 || b == Nb - 1; }

        private IEnumerable<int> Next(int i)
        {
            int a = i / Nb, b = i % Nb;
            if (a > 0) yield return i - Nb;
            if (a < Na - 1) yield return i + Nb;
            if (b > 0) yield return i - 1;
            if (b < Nb - 1) yield return i + 1;
        }
    }
}
