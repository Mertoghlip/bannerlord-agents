using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace BannerlordAgents.Common
{
    // The files of a battlefield (unit recorder-ground, contract ontology/contracts/recorder-ground.md): its heights, the ground men can walk on and its trees,
    // read from the map's own folder without the game. Shared by the module (net472, on its helper) and the battle room, so it knows no game types and keeps to
    // C# 7.3. The formats are the game's own and written down nowhere: each is known by its four letters, everything read is held against the file's size, and
    // nobody should trust a map before MapFiles.Agrees has compared some of its heights with the game's.

    /// <summary>One field as its files show it, inside a rectangle.</summary>
    public sealed class FieldMap
    {
        /// <summary>The walking ground's grid: point (ix, iy) lies at X0 + ix * Step, Y0 + iy * Step.</summary>
        public double X0, Y0, Step;
        public int Nx, Ny;
        /// <summary>
        /// Nx * Ny, row by row (y outer): 0 nobody can stand there or get there, 1 on the ground, 2 on a wall, 3 on both. Null when it couldn't be read. Ground that no way leads to
        /// from the open field or the yard counts as 0: the floor of a house without a door, a walled-off corner.
        /// </summary>
        public byte[] Walk;
        /// <summary>Square metres of walking ground that were left out because no way leads there.</summary>
        public double Shut;
        /// <summary>x, y of each tree the map lists, inside the rectangle; empty when it lists none.</summary>
        public List<double[]> Trees = new List<double[]>();
        /// <summary>The map lists its trees one by one (at least one of them, wherever it stands).</summary>
        public bool TreesListed;
        public double WoodStep;
        public int WoodNx, WoodNy;
        /// <summary>How thickly painted trees stand, 0 to 255, on a grid from X0, Y0; null when the map paints none.</summary>
        public byte[] Wood;
        /// <summary>Why something could not be read, naming each file; null when all was.</summary>
        public string Fault;

        internal MapHeights Heights;

        /// <summary>The ground's height from the height file, anywhere on the map; null off the map or when it can't be read.</summary>
        public double? HeightAt(double x, double y) => Heights?.At(x, y);

        internal MapFaces Faces;

        /// <summary>The heights at which men can stand here and which they can get to, the lowest first, floors less than a metre apart as one; empty when there is none.</summary>
        public List<double> StandAt(double x, double y) => Faces?.At(x, y) ?? new List<double>();
    }

    public static class MapFiles
    {
        /// <summary>More than this above the ground, a place men can stand on is on a wall (metres).</summary>
        public const double WallAbove = 2.0;
        /// <summary>How far apart the points are at which painted woods are kept (metres).</summary>
        public const double WoodEvery = 4.0;
        /// <summary>The check: within how many metres of the game's height, for how many of a hundred points, and how many must be comparable at least.</summary>
        private const double Within = 0.5;
        private const int OfHundred = 90, AtLeast = 5;
        private const long MostPoints = 100000000;

        /// <summary>
        /// sceneFolder: the folder that holds terrain.bin, navmesh.bin, flora.bin, scene.xscene. siege: tells the two levels apart; without it Walk holds only
        /// 0 and 1. Never throws: what can't be read is left empty and named in Fault. A castle's files hold every stage of its walls; here the highest is read.
        /// </summary>
        public static FieldMap Read(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, bool siege)
            => Read(sceneFolder, minX, minY, maxX, maxY, step, siege, null, null);

        /// <summary>
        /// The same, told what only the game knows: levels, the map's levels in force there ("level_2 siege", the game's Mission.SceneLevels), so that the walls
        /// are those of this castle; and closed, the groups of ground that are shut in this battle (under a breach's rubble, over a wall that stands).
        /// </summary>
        public static FieldMap Read(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, bool siege, string levels, ICollection<int> closed)
            => Read(sceneFolder, minX, minY, maxX, maxY, step, siege, levels, closed, null);

        /// <summary>And joined: the groups of ground that the game itself joins to the ground beside them, over the rubble of a breach; in the files they lie apart.</summary>
        public static FieldMap Read(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, bool siege, string levels, ICollection<int> closed, ICollection<int> joined)
            => Read(sceneFolder, minX, minY, maxX, maxY, step, siege, levels, closed, joined, false);

        private static FieldMap Read(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, bool siege, string levels, ICollection<int> closed, ICollection<int> joined, bool walking)
        {
            var map = new FieldMap { X0 = minX, Y0 = minY, Step = step };
            var faults = new List<string>();
            try
            {
                if (!(step > 0) || double.IsInfinity(step) || !(minX <= maxX) || !(minY <= maxY) || double.IsInfinity(maxX - minX) || double.IsInfinity(maxY - minY))
                    faults.Add("the rectangle or its step makes no sense, nothing was read");
                else if (((maxX - minX) / step + 2) * ((maxY - minY) / step + 2) > MostPoints)
                    faults.Add("the rectangle holds too many points, nothing was read");
                else ReadAll(map, sceneFolder ?? "", maxX, maxY, siege, levels, closed, joined, walking, faults);
            }
            catch (Exception e) { faults.Add(Why(e)); }
            if (faults.Count > 0) map.Fault = string.Join("; ", faults);
            return map;
        }

        /// <summary>
        /// Only where somebody can walk (Walk, and the floors of StandAt), of a field in the open: no heights, woods or trees, so that a map that has been read already can be measured in finer
        /// steps without reading all of it again. levels, closed, joined: as above.
        /// </summary>
        public static FieldMap ReadWalking(string sceneFolder, double minX, double minY, double maxX, double maxY, double step, string levels, ICollection<int> closed, ICollection<int> joined)
            => Read(sceneFolder, minX, minY, maxX, maxY, step, false, levels, closed, joined, true);

        /// <summary>
        /// True when at least 90 of 100 asked points (x, y, the game's height) lie within 0.5 m of the game's own height, and at least five could be compared. A
        /// point whose height the file can't give counts against the map; one for which the game has no height (NaN) isn't asked.
        /// </summary>
        public static bool Agrees(FieldMap map, IEnumerable<double[]> points)
        {
            if (map == null || points == null) return false;
            int asked = 0, compared = 0, near = 0;
            foreach (double[] p in points)
            {
                if (p == null || p.Length < 3 || double.IsNaN(p[2])) continue;
                asked++;
                double? h = map.HeightAt(p[0], p[1]);
                if (h == null) continue;
                compared++;
                if (Math.Abs(h.Value - p[2]) <= Within + 1e-9) near++;
            }
            return compared >= AtLeast && near * 100L >= asked * (long)OfHundred;
        }

        // ---------------------------------------------------------------- the four files, each failing alone

        private static void ReadAll(FieldMap map, string folder, double maxX, double maxY, bool siege, string levels, ICollection<int> closed, ICollection<int> joined, bool walking, List<string> faults)
        {
            map.Nx = Points(maxX - map.X0, map.Step);
            map.Ny = Points(maxY - map.Y0, map.Step);
            MapScene scene = null;
            Try("scene.xscene", faults, () => scene = MapScene.Read(Path.Combine(folder, "scene.xscene")));
            if (!walking) Try("flora.bin", faults, () => ReadTrees(map, Path.Combine(folder, "flora.bin"), maxX, maxY));
            if (!walking) Try("terrain.bin", faults, () =>
            {
                string path = Path.Combine(folder, "terrain.bin");
                if (scene == null)
                {
                    if (!File.Exists(path)) throw new FileNotFoundException();
                    throw new InvalidDataException("can't be read without the lowest and highest height from scene.xscene");
                }
                byte[] file = MapBytes.All(path);
                var heights = new MapHeights(file, scene);
                heights.Need(map.X0, map.Y0, maxX, maxY);
                map.Heights = heights;
                ReadWood(map, file, scene, maxX, maxY);
            });
            Try("navmesh.bin", faults, () => ReadWalk(map, Path.Combine(folder, "navmesh.bin"), siege, scene?.InForce(levels, siege) ?? 0, closed, joined));
        }

        private static int Points(double length, double step) => (int)Math.Ceiling(length / step) + 1;

        private static void Try(string file, List<string> faults, Action read)
        {
            try { read(); }
            catch (Exception e) { faults.Add(file + ": " + Why(e)); }
        }

        private static string Why(Exception e)
            => e is FileNotFoundException || e is DirectoryNotFoundException ? "not there" : e is IndexOutOfRangeException || e is ArgumentException || e is OverflowException ? "broken off or not in the form I know" : e.Message;

        // ---------------------------------------------------------------- trees

        /// <summary>
        /// Every plant placed one by one (FLR2): its name's length and name, a number, a 4 by 4 matrix whose last row is its place, and four numbers more. Read a
        /// piece at a time: a generated field lists 400,000 plants in 42 MB, most of them grass.
        /// </summary>
        private static void ReadTrees(FieldMap map, string path, double maxX, double maxY)
        {
            var trees = new List<double[]>();
            bool listed = false;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan))
            {
                var r = new Pieces(f);
                if (r.Mark() != "FLR2") throw new InvalidDataException("not in the form I know (FLR2)");
                r.Int();
                int count = r.Int();
                if (count < 0) throw new InvalidDataException("broken");
                var known = new Dictionary<ulong, bool>();   // is this name a tree's, by the name's bytes
                for (int i = 0; i < count; i++)
                {
                    int n = r.Int();
                    if (n < 0 || n > 4096) throw new InvalidDataException("broken at plant " + i);
                    int at = r.Take(n + 4 + 16 * 4 + 4 * 4);
                    ulong hash = 14695981039346656037UL;
                    for (int k = 0; k < n; k++) hash = (hash ^ r.Buffer[at + k]) * 1099511628211UL;
                    if (!known.TryGetValue(hash, out bool tree)) known[hash] = tree = IsTree(Encoding.ASCII.GetString(r.Buffer, at, n));
                    if (!tree) continue;
                    listed = true;
                    double x = BitConverter.ToSingle(r.Buffer, at + n + 4 + 12 * 4), y = BitConverter.ToSingle(r.Buffer, at + n + 4 + 13 * 4);
                    if (x >= map.X0 && x <= maxX && y >= map.Y0 && y <= maxY) trees.Add(new[] { x, y });
                }
            }
            map.Trees = trees;
            map.TreesListed = listed;
        }

        private static readonly HashSet<string> TreeWords = new HashSet<string> { "tree", "trees", "pine", "spruce" };
        // what is left of trees, or grows beneath them: nobody hides behind it
        private static readonly HashSet<string> NoTreeWords = new HashSet<string> { "root", "roots", "log", "logs", "branch", "branches", "cutted", "broken", "ruinous", "stump", "sprout", "seed", "seeds", "mushroom" };

        /// <summary>Whether a plant of this name is a tree, by the words of the game's names ("tree_high_b", "flora_tree_pines_02", "tree_high__mix_pine_sprout").</summary>
        internal static bool IsTree(string name)
        {
            bool tree = false;
            foreach (string part in (name ?? "").ToLowerInvariant().Split('_', ' ', '-', '.'))
            {
                string word = part.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                if (NoTreeWords.Contains(word)) return false;
                if (TreeWords.Contains(word)) tree = true;
            }
            return tree;
        }

        // ---------------------------------------------------------------- painted woods

        /// <summary>The layers of the ground's paint that carry trees, added up where several lie on one spot.</summary>
        private static void ReadWood(FieldMap map, byte[] file, MapScene scene, double maxX, double maxY)
        {
            var layers = new List<int>();
            for (int i = 0; i < scene.Layers.Count && i < MapTerrain.LayersMost; i++) if (scene.Layers[i]) layers.Add(i);
            if (layers.Count == 0) return;
            var weights = new MapWeights(file, scene, layers);
            map.WoodStep = Math.Max(WoodEvery, map.Step);
            map.WoodNx = Points(maxX - map.X0, map.WoodStep);
            map.WoodNy = Points(maxY - map.Y0, map.WoodStep);
            var wood = new byte[map.WoodNx * map.WoodNy];
            for (int iy = 0, k = 0; iy < map.WoodNy; iy++)
                for (int ix = 0; ix < map.WoodNx; ix++, k++)
                    wood[k] = (byte)Math.Min(255, Math.Round(weights.At(map.X0 + ix * map.WoodStep, map.Y0 + iy * map.WoodStep) ?? 0));
            map.Wood = wood;
        }

        // ---------------------------------------------------------------- the walking ground

        /// <summary>
        /// The walking map (RNM1, packed as one block; NMG7 to NMG9): corners (three numbers each), edges, and faces of three or four corners, with their edges, five
        /// numbers (the third its group, the fifth the map's levels it belongs to, a bit each) and in the later two a byte more. In force: the bits of the levels
        /// that hold in this battle; a face counts when it belongs to all of them, and when men can get to it (MapReach).
        /// </summary>
        private static void ReadWalk(FieldMap map, string path, bool siege, uint inForce, ICollection<int> closed, ICollection<int> joined)
        {
            byte[] file = MapBytes.All(path);
            if (MapBytes.Mark(file, 0) != "RNM1") throw new InvalidDataException("not in the form I know (RNM1)");
            byte[] d = MapBytes.Block(file, 8);
            string form = MapBytes.Mark(d, 0);
            int edge, tail;
            switch (form)
            {
                case "NMG9": edge = 24; tail = 21; break;
                case "NMG8": edge = 20; tail = 21; break;
                case "NMG7": edge = 20; tail = 20; break;
                default: throw new InvalidDataException("not in the form I know (NMG7 to NMG9)");
            }
            if (siege && map.Heights == null) throw new InvalidDataException("on the ground and on a wall can't be told apart without the heights");
            int corners = MapBytes.Count(d, 4, 12), o = 8;
            var v = new float[corners * 3];
            Buffer.BlockCopy(d, o, v, 0, corners * 12);
            o += corners * 12;
            o += 4 + MapBytes.Count(d, o, edge) * edge;
            int faces = MapBytes.Count(d, o, 4 + 3 * 8 + tail);
            o += 4;
            var walk = new byte[map.Nx * map.Ny];
            long looks = 50L * walk.Length + 10000000;   // whole ground needs a few looks a point; a broken file's faces lie all over the map and would take minutes
            var on = new List<int[]>();
            var of = new List<int>();
            for (int i = 0; i < faces; i++)
            {
                int n = BitConverter.ToInt32(d, o);
                if (n != 3 && n != 4) throw new InvalidDataException("broken at face " + i);
                var c = new int[n];
                for (int k = 0; k < n; k++)
                {
                    c[k] = BitConverter.ToInt32(d, o + 4 + 4 * k);
                    if (c[k] < 0 || c[k] >= corners) throw new InvalidDataException("broken at face " + i);
                }
                o += 4 + 8 * n;
                int group = BitConverter.ToInt32(d, o + 8);
                uint belongs = BitConverter.ToUInt32(d, o + 16);
                o += tail;
                if ((belongs & inForce) != inForce || closed != null && closed.Contains(group)) continue;
                on.Add(c);
                of.Add(group);
            }
            bool[] reached = MapReach.Of(v, on, of, joined, out map.Shut);
            var stand = new List<int[]>();
            for (int i = 0; i < on.Count; i++)
            {
                if (!reached[i]) continue;
                int[] c = on[i];
                stand.Add(c);
                Stand(map, walk, siege, v, 3 * c[0], 3 * c[1], 3 * c[2], ref looks);
                if (c.Length == 4) Stand(map, walk, siege, v, 3 * c[0], 3 * c[2], 3 * c[3], ref looks);
            }
            map.Faces = new MapFaces(v, stand);
            map.Walk = walk;
        }

        /// <summary>Marks the grid's points inside one three-cornered piece of walking ground, its border included.</summary>
        private static void Stand(FieldMap map, byte[] walk, bool siege, float[] v, int a, int b, int c, ref long looks)
        {
            double ax = v[a], ay = v[a + 1], az = v[a + 2], bx = v[b], by = v[b + 1], bz = v[b + 2], cx = v[c], cy = v[c + 1], cz = v[c + 2];
            double area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            if (!(Math.Abs(area) > 1e-9)) return;   // seen from above it is a line
            int x0 = First(Math.Min(ax, Math.Min(bx, cx)), map.X0, map.Step), x1 = Last(Math.Max(ax, Math.Max(bx, cx)), map.X0, map.Step, map.Nx);
            int y0 = First(Math.Min(ay, Math.Min(by, cy)), map.Y0, map.Step), y1 = Last(Math.Max(ay, Math.Max(by, cy)), map.Y0, map.Step, map.Ny);
            if (x1 < x0 || y1 < y0) return;
            if ((looks -= (x1 - x0 + 1L) * (y1 - y0 + 1L)) < 0) throw new InvalidDataException("broken, its faces lie all over each other");
            for (int iy = y0; iy <= y1; iy++)
            {
                double y = map.Y0 + iy * map.Step;
                for (int ix = x0; ix <= x1; ix++)
                {
                    double x = map.X0 + ix * map.Step;
                    double p = ((bx - x) * (cy - y) - (by - y) * (cx - x)) / area, q = ((cx - x) * (ay - y) - (cy - y) * (ax - x)) / area, r = 1 - p - q;
                    if (p < -1e-9 || q < -1e-9 || r < -1e-9) continue;
                    byte on = 1;
                    if (siege)
                    {
                        double? ground = map.HeightAt(x, y);
                        if (ground != null && p * az + q * bz + r * cz - ground.Value > WallAbove) on = 2;
                    }
                    walk[iy * map.Nx + ix] |= on;
                }
            }
        }

        private static int First(double low, double from, double step) => (int)Math.Max(0, Math.Min(int.MaxValue, Math.Ceiling((low - from) / step - 1e-9)));
        private static int Last(double high, double from, double step, int n) => (int)Math.Max(-1, Math.Min(n - 1, Math.Floor((high - from) / step + 1e-9)));

        /// <summary>A file read a piece at a time; what Take gives lies in Buffer until the next call.</summary>
        private sealed class Pieces
        {
            private readonly Stream _file;
            private int _at, _end;
            internal byte[] Buffer = new byte[1 << 18];

            internal Pieces(Stream file) { _file = file; }

            internal int Take(int bytes)
            {
                if (_end - _at < bytes)
                {
                    System.Buffer.BlockCopy(Buffer, _at, Buffer, 0, _end - _at);
                    _end -= _at;
                    _at = 0;
                    while (_end < bytes)
                    {
                        int got = _file.Read(Buffer, _end, Buffer.Length - _end);
                        if (got <= 0) throw new InvalidDataException("broken off");
                        _end += got;
                    }
                }
                int at = _at;
                _at += bytes;
                return at;
            }

            internal int Int() => BitConverter.ToInt32(Buffer, Take(4));
            internal string Mark() => MapBytes.Mark(Buffer, Take(4));
        }
    }

    /// <summary>
    /// Which walking ground men can get to. The map's makers let it run on under houses nobody can enter and behind walls without a gate; there it hangs together with nothing. So the
    /// ground is taken in pieces that share an edge, and only the largest counts, which holds the open field and the yard, and any other that is large as well: a few maps fall into
    /// two halves (Moria).
    /// </summary>
    internal static class MapReach
    {
        /// <summary>From this share of the largest piece on, another one is a field of its own. What nobody gets to is far smaller: 521 of 200,000 square metres at most on the towns I looked at.</summary>
        internal const double LargeToo = 0.1;

        /// <summary>
        /// For each face whether men can get to it. v: corners, x, y, z. joined: groups the game joins to the ground beside them. shut: the square metres left out.
        /// </summary>
        internal static bool[] Of(float[] v, List<int[]> faces, List<int> groups, ICollection<int> joined, out double shut)
        {
            int n = faces.Count;
            shut = 0;
            var good = new bool[n];
            if (n == 0) return good;
            int[] head = Pieces(v, faces, null);
            var area = new double[n];
            for (int i = 0; i < n; i++) area[head[i]] += Area(v, faces[i]);
            int most = 0;
            for (int i = 1; i < n; i++) if (area[i] > area[most]) most = i;
            var counts = new HashSet<int>();
            for (int i = 0; i < n; i++) if (area[i] > 0 && area[i] >= LargeToo * area[most]) counts.Add(i);   // a piece's whole area stands at its head
            if (joined != null) for (int i = 0; i < n; i++) if (joined.Contains(groups[i])) counts.Add(head[i]);
            for (int i = 0; i < n; i++) { good[i] = counts.Contains(head[i]); if (!good[i]) shut += Area(v, faces[i]); }
            return good;
        }

        /// <summary>For each face the number of the piece it belongs to: what hangs together by common sides. of: only these faces count, all others get -1; null: all.</summary>
        internal static int[] Pieces(float[] v, List<int[]> faces, Func<int, bool> of)
        {
            int n = faces.Count;
            // corners at one place are one corner, else ground drawn in two goes would fall apart at the seam
            var corner = new Dictionary<long, int>();
            var weld = new int[v.Length / 3];
            for (int i = 0; i < weld.Length; i++) weld[i] = -1;
            int Weld(int c)
            {
                if (weld[c] >= 0) return weld[c];
                long key = (((long)Math.Round(v[3 * c] * 50) & 0x1FFFFF) << 42 | ((long)Math.Round(v[3 * c + 1] * 50) & 0x1FFFFF) << 21 | (long)Math.Round(v[3 * c + 2] * 50) & 0x1FFFFF) * Mix;
                if (!corner.TryGetValue(key, out int w)) corner[key] = w = corner.Count;
                return weld[c] = w;
            }
            var head = new int[n];
            for (int i = 0; i < n; i++) head[i] = of == null || of(i) ? i : -1;
            int Head(int i) { while (head[i] != i) i = head[i] = head[head[i]]; return i; }
            var side = new Dictionary<long, int>();
            for (int i = 0; i < n; i++)
            {
                if (head[i] < 0) continue;
                for (int k = 0; k < faces[i].Length; k++)
                {
                    int a = Weld(faces[i][k]), b = Weld(faces[i][(k + 1) % faces[i].Length]);
                    if (a == b) continue;
                    long key = (a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a) * Mix;
                    if (side.TryGetValue(key, out int other)) head[Head(i)] = Head(other); else side[key] = i;
                }
            }
            for (int i = 0; i < n; i++) if (head[i] >= 0) head[i] = Head(i);
            return head;
        }

        /// <summary>Spreads a key's bits, one to one: net472 hashes a long by folding it once, and pairs of near numbers would all fall together.</summary>
        private const long Mix = unchecked((long)0x9E3779B97F4A7C15UL);

        internal static double Area(float[] v, int[] f)
        {
            double sum = 0;
            for (int k = 0; k < f.Length; k++) { int a = 3 * f[k], b = 3 * f[(k + 1) % f.Length]; sum += (double)v[a] * v[b + 1] - (double)v[b] * v[a + 1]; }
            return Math.Abs(sum) / 2;
        }
    }

    /// <summary>The walking ground piece by piece, to be asked at any point: an arch, a bridge or a wall walk has two heights at one place.</summary>
    internal sealed class MapFaces
    {
        private const double Square = 8;
        private readonly float[] _v;
        private readonly List<int[]> _faces;
        private Dictionary<long, List<int>> _at;

        internal MapFaces(float[] v, List<int[]> faces) { _v = v; _faces = faces; }

        /// <summary>Which faces lie in which square; made when somebody first asks, because the recorder never does.</summary>
        private Dictionary<long, List<int>> Squares()
        {
            Dictionary<long, List<int>> had = System.Threading.Volatile.Read(ref _at);
            if (had != null) return had;
            var at = new Dictionary<long, List<int>>();
            float[] v = _v;
            List<int[]> faces = _faces;
            for (int i = 0; i < faces.Count; i++)
            {
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (int c in faces[i]) { x0 = Math.Min(x0, v[3 * c]); x1 = Math.Max(x1, v[3 * c]); y0 = Math.Min(y0, v[3 * c + 1]); y1 = Math.Max(y1, v[3 * c + 1]); }
                if (!((x1 - x0) * (double)(y1 - y0) < 4000000)) continue;   // broken: no face is two kilometres wide
                for (int y = Of(y0); y <= Of(y1); y++)
                    for (int x = Of(x0); x <= Of(x1); x++)
                    {
                        long key = Key(x, y);
                        if (!at.TryGetValue(key, out List<int> l)) at[key] = l = new List<int>(4);
                        l.Add(i);
                    }
            }
            System.Threading.Volatile.Write(ref _at, at);
            return at;
        }

        private static int Of(double v) => (int)Math.Floor(v / Square);
        private static long Key(int x, int y) => (long)y * 1000003 + x;

        internal List<double> At(double x, double y)
        {
            var z = new List<double>(2);
            if (!Squares().TryGetValue(Key(Of(x), Of(y)), out List<int> l)) return z;
            foreach (int i in l)
            {
                int[] f = _faces[i];
                if (On(f[0], f[1], f[2], x, y, out double h) || f.Length == 4 && On(f[0], f[2], f[3], x, y, out h)) z.Add(h);
            }
            if (z.Count < 2) return z;
            z.Sort();
            for (int i = z.Count - 1; i > 0; i--) if (z[i] - z[i - 1] < 1) z.RemoveAt(i);
            return z;
        }

        private bool On(int a, int b, int c, double x, double y, out double z)
        {
            double ax = _v[3 * a], ay = _v[3 * a + 1], bx = _v[3 * b], by = _v[3 * b + 1], cx = _v[3 * c], cy = _v[3 * c + 1], area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            z = 0;
            if (!(Math.Abs(area) > 1e-9)) return false;
            double p = ((bx - x) * (cy - y) - (by - y) * (cx - x)) / area, q = ((cx - x) * (ay - y) - (cy - y) * (ax - x)) / area, r = 1 - p - q;
            if (p < -1e-6 || q < -1e-6 || r < -1e-6) return false;
            z = p * _v[3 * a + 2] + q * _v[3 * b + 2] + r * _v[3 * c + 2];
            return true;
        }
    }

    /// <summary>
    /// The walking ground as text and back: each run of equal points as the value's letter (a = 0, b = 1, c = 2, d = 3, up to p = 15) and its length, "a120b45".
    /// </summary>
    public static class Runs
    {
        private const int Most = 15;

        public static string Pack(byte[] values)
        {
            if (values == null || values.Length == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < values.Length;)
            {
                byte v = values[i];
                if (v > Most) throw new ArgumentOutOfRangeException(nameof(values), v + " at " + i + ": only 0 to " + Most + " have a letter");
                int from = i;
                while (i < values.Length && values[i] == v) i++;
                sb.Append((char)('a' + v)).Append((i - from).ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static byte[] Unpack(string text)
        {
            if (string.IsNullOrEmpty(text)) return new byte[0];
            var values = new List<byte>();
            for (int i = 0; i < text.Length;)
            {
                int v = text[i] - 'a', n = 0, from = ++i;
                if (v < 0 || v > Most) throw new FormatException("no letter from a to p at " + (i - 1));
                for (; i < text.Length && text[i] >= '0' && text[i] <= '9'; i++)
                    if ((n = n * 10 + (text[i] - '0')) > 200000000) throw new FormatException("a run too long at " + from);
                if (n == 0) throw new FormatException("a letter without its length at " + from);
                for (int k = 0; k < n; k++) values.Add((byte)v);
            }
            return values.ToArray();
        }
    }

    /// <summary>What scene.xscene says of the map: its levels, the ground's squares and heights, and which of its paints carry trees.</summary>
    internal sealed class MapScene
    {
        internal int NodesX, NodesY;
        internal double NodeSize, MinHeight, MaxHeight;
        /// <summary>Each paint of the ground in its order: whether trees grow on it in any season.</summary>
        internal readonly List<bool> Layers = new List<bool>();
        /// <summary>A paint with fewer trees than this (the map's own measure; the usual wood has 10 to 50) is grass with a tree here and there, over whole fields.</summary>
        private const double FewestTrees = 2.0;
        private readonly Dictionary<string, uint> _levels = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);

        internal static MapScene Read(string path)
        {
            var s = new MapScene();
            bool terrain = false;
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreWhitespace = true, IgnoreProcessingInstructions = true };
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
            using (XmlReader x = XmlReader.Create(f, settings))
            {
                x.MoveToContent();
                int top = x.Depth;
                if (x.IsEmptyElement || !x.Read()) throw new InvalidDataException("empty");
                // a reader that has met an error stands still from then on, and says neither that nor that the file has ended
                while (x.ReadState == ReadState.Interactive && x.Depth > top)
                {
                    if (x.NodeType != XmlNodeType.Element) { x.Read(); continue; }
                    if (x.Name == "levels") s.ReadLevels(x);
                    else if (x.Name == "terrain") { s.ReadTerrain(x); terrain = true; }
                    else x.Skip();   // the map's things, most of the file
                }
                if (x.ReadState != ReadState.Interactive) throw new InvalidDataException("broken off");
            }
            if (!terrain) throw new InvalidDataException("no terrain in it");
            if (s.NodesX <= 0 || s.NodesY <= 0 || !(s.NodeSize > 0) || (long)s.NodesX * s.NodesY > 65536) throw new InvalidDataException("the terrain's size makes no sense");
            return s;
        }

        private void ReadLevels(XmlReader x)
        {
            using (XmlReader r = x.ReadSubtree())
                while (r.Read())
                    if (r.NodeType == XmlNodeType.Element && r.Name == "level" && r.GetAttribute("name") != null && uint.TryParse(r.GetAttribute("mask"), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint mask))
                        _levels[r.GetAttribute("name")] = mask;
            x.Read();
        }

        private void ReadTerrain(XmlReader x)
        {
            NodesX = (int)Number(x, "node_dimension_x");
            NodesY = (int)Number(x, "node_dimension_y");
            NodeSize = Number(x, "node_size");
            MinHeight = Number(x, "min_height");
            MaxHeight = Number(x, "max_height");
            using (XmlReader r = x.ReadSubtree())
            {
                bool season = false;
                double trees = 0;
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element) continue;
                    if (r.Name == "nodes") break;   // the squares one by one, after the paints
                    if (r.Name == "layer" && r.GetAttribute("name") != null) { Layers.Add(false); season = false; }
                    else if (r.Name == "summer" || r.Name == "fall" || r.Name == "winter" || r.Name == "spring") { season = r.GetAttribute("is_enabled") != "false"; trees = 0; }
                    else if (r.Name == "mesh" && season && Layers.Count > 0 && MapFiles.IsTree(r.GetAttribute("name")))
                    {
                        trees += double.TryParse(r.GetAttribute("density"), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : FewestTrees;
                        if (trees >= FewestTrees) Layers[Layers.Count - 1] = true;
                    }
                }
            }
            x.Read();
        }

        private static double Number(XmlReader x, string name)
        {
            if (!double.TryParse(x.GetAttribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) throw new InvalidDataException("the terrain has no " + name);
            return v;
        }

        /// <summary>
        /// The bits of the levels in force: those named, as far as this map has them. With none named, in a siege, the siege's own and that of the walls' highest
        /// stage, so that one castle is read and not three laid over each other.
        /// </summary>
        internal uint InForce(string levels, bool siege)
        {
            uint bits = 0;
            if (!string.IsNullOrWhiteSpace(levels))
            {
                foreach (string name in levels.Split(' ', ',', ';')) if (_levels.TryGetValue(name, out uint b)) bits |= b;
                return bits;
            }
            if (!siege || !_levels.TryGetValue("siege", out bits)) return 0;
            for (int n = 9; n > 0; n--) if (_levels.TryGetValue("level_" + n, out uint b)) return bits | b;
            return bits;
        }
    }

    /// <summary>The parts of terrain.bin (ZGR6): five, each with its mark, where it begins and how long it is; every square of the map has its own piece in each.</summary>
    internal abstract class MapTerrain
    {
        /// <summary>The paints a square can hold.</summary>
        internal const int LayersMost = 16;

        protected readonly byte[] Data;
        protected readonly int[] Starts;
        private readonly int _nx, _ny;
        private readonly double _size;

        protected MapTerrain(byte[] file, MapScene scene, string part)
        {
            if (MapBytes.Mark(file, 0) != "ZGR6") throw new InvalidDataException("not in the form I know (ZGR6)");
            _nx = scene.NodesX; _ny = scene.NodesY; _size = scene.NodeSize;
            int at = -1;
            for (int k = 0; k < 5; k++) if (MapBytes.Mark(file, 12 + 20 * k) == part) at = checked((int)BitConverter.ToUInt32(file, 12 + 20 * k + 8));
            if (at < 0) throw new InvalidDataException("no part " + part + " in it");
            Starts = new int[_nx * _ny];
            for (int i = 0; i < Starts.Length; i++) Starts[i] = checked((int)BitConverter.ToUInt32(file, checked(at + 4 * i)));
            Data = MapBytes.Block(file, at + 4 * Starts.Length);
        }

        /// <summary>The square's points, row by row, and how many along a side; null when it holds nothing.</summary>
        protected abstract ushort[] Square(int node, out int side);

        internal void Need(double minX, double minY, double maxX, double maxY)
        {
            for (int y = Math.Max(0, Node(minY, _ny)); y <= Node(maxY, _ny); y++)
                for (int x = Math.Max(0, Node(minX, _nx)); x <= Node(maxX, _nx); x++) Square(y * _nx + x, out _);
        }

        private int Node(double v, int n) => (int)Math.Min(n - 1, Math.Max(-1, Math.Floor(v / _size)));

        /// <summary>The value at a place, between the four points round it; null off the map.</summary>
        protected double? Raw(double x, double y)
        {
            if (!(x >= 0 && y >= 0 && x <= _nx * _size && y <= _ny * _size)) return null;
            int ix = Node(x, _nx), iy = Node(y, _ny);
            ushort[] p = Square(iy * _nx + ix, out int w);
            if (p == null) return 0;
            double u = (x - ix * _size) / _size * (w - 1), v = (y - iy * _size) / _size * (w - 1);
            int a = Math.Min((int)u, w - 2), b = Math.Min((int)v, w - 2), k = b * w + a;
            double fu = u - a, fv = v - b;
            return (p[k] * (1 - fu) + p[k + 1] * fu) * (1 - fv) + (p[k + w] * (1 - fu) + p[k + w + 1] * fu) * fv;
        }
    }

    /// <summary>The heights: each square a grey picture of 16 bits a point, between the map's lowest and highest. A square is unpacked when it is first asked for.</summary>
    internal sealed class MapHeights : MapTerrain
    {
        private readonly ushort[][] _squares;
        private readonly double _low, _span;

        internal MapHeights(byte[] file, MapScene scene) : base(file, scene, "HGHT")
        {
            _squares = new ushort[Starts.Length][];
            _low = scene.MinHeight;
            _span = scene.MaxHeight - scene.MinHeight;
        }

        protected override ushort[] Square(int node, out int side)
        {
            ushort[] p = _squares[node];
            if (p == null) _squares[node] = p = MapPicture.Read(Data, Starts[node] + 4, 16);   // after the picture's length
            side = (int)Math.Round(Math.Sqrt(p.Length));
            return p;
        }

        internal double? At(double x, double y)
        {
            try
            {
                double? v = Raw(x, y);
                return v == null ? null : _low + v / 65535.0 * _span;
            }
            catch (Exception) { return null; }   // a square outside the rectangle that was read, and broken
        }
    }

    /// <summary>The trees' paints: in each square, for each of its 16 places for a paint, a number that says whether it is there, then its length and a grey picture of 8 bits.</summary>
    internal sealed class MapWeights : MapTerrain
    {
        private readonly ushort[][] _squares;
        private readonly bool[] _had;
        private readonly List<int> _layers;

        internal MapWeights(byte[] file, MapScene scene, List<int> layers) : base(file, scene, "WGHT")
        {
            _layers = layers;
            _squares = new ushort[Starts.Length][];
            _had = new bool[Starts.Length];
        }

        protected override ushort[] Square(int node, out int side)
        {
            if (!_had[node])
            {
                ushort[] sum = null;
                int at = Starts[node];
                for (int k = 0; k < LayersMost; k++)
                {
                    bool there = BitConverter.ToUInt32(Data, at) != 0;
                    at += 4;
                    if (!there) continue;
                    int length = checked((int)BitConverter.ToUInt32(Data, at));
                    at += 4;
                    if (_layers.Contains(k))
                    {
                        ushort[] one = MapPicture.Read(Data, at, 8);
                        if (sum == null) sum = one;
                        else if (sum.Length != one.Length) throw new InvalidDataException("paints of two sizes on one square");
                        else for (int i = 0; i < sum.Length; i++) sum[i] = (ushort)Math.Min(255, sum[i] + one[i]);
                    }
                    at = checked(at + length);
                }
                _squares[node] = sum;
                _had[node] = true;
            }
            side = _squares[node] == null ? 0 : (int)Math.Round(Math.Sqrt(_squares[node].Length));
            return _squares[node];
        }

        internal double? At(double x, double y) => Raw(x, y);
    }

    /// <summary>A square grey picture (PNG, not interlaced) of 8 or 16 bits a point.</summary>
    internal static class MapPicture
    {
        internal static ushort[] Read(byte[] d, int at, int bits)
        {
            if (Big(d, at) != 0x89504E47 || Big(d, at + 4) != 0x0D0A1A0A) throw new InvalidDataException("no picture where one should be");
            int side = 0, q = at + 8;
            using (var packed = new MemoryStream())
            {
                for (bool end = false; !end;)
                {
                    int length = checked((int)Big(d, q));
                    string mark = MapBytes.Mark(d, q + 4);
                    if (mark == "IHDR")
                    {
                        side = checked((int)Big(d, q + 8));
                        if (Big(d, q + 12) != side || side < 2 || side > 4097 || d[q + 16] != bits || d[q + 17] != 0 || d[q + 20] != 0) throw new InvalidDataException("a picture not in the form I know");
                    }
                    else if (mark == "IDAT") packed.Write(d, q + 8, length);
                    else if (mark == "IEND") end = true;
                    q = checked(q + 12 + length);
                }
                if (side == 0) throw new InvalidDataException("a picture without its size");
                packed.Position = 2;   // after the two bytes that name the packing
                using (var open = new DeflateStream(packed, CompressionMode.Decompress)) return Points(open, side, bits / 8);
            }
        }

        /// <summary>Each row begins with how it was laid down: as it is, or as the difference to the point before, above, both, or the nearest of three.</summary>
        private static ushort[] Points(Stream s, int side, int size)
        {
            var values = new ushort[side * side];
            byte[] row = new byte[side * size], above = new byte[side * size];
            for (int y = 0; y < side; y++)
            {
                int how = s.ReadByte();
                for (int got = 0; got < row.Length;)
                {
                    int n = s.Read(row, got, row.Length - got);
                    if (n <= 0) throw new InvalidDataException("a picture broken off");
                    got += n;
                }
                for (int i = 0; i < row.Length; i++)
                {
                    int left = i >= size ? row[i - size] : 0, up = above[i], corner = i >= size ? above[i - size] : 0, add;
                    switch (how)
                    {
                        case 0: add = 0; break;
                        case 1: add = left; break;
                        case 2: add = up; break;
                        case 3: add = (left + up) / 2; break;
                        case 4:
                            int p = left + up - corner, a = Math.Abs(p - left), b = Math.Abs(p - up), c = Math.Abs(p - corner);
                            add = a <= b && a <= c ? left : b <= c ? up : corner;
                            break;
                        default: throw new InvalidDataException("a picture not in the form I know");
                    }
                    row[i] = (byte)(row[i] + add);
                }
                for (int x = 0; x < side; x++) values[y * side + x] = size == 1 ? row[x] : (ushort)(row[2 * x] << 8 | row[2 * x + 1]);
                byte[] t = above; above = row; row = t;
            }
            return values;
        }

        private static uint Big(byte[] d, int at) => (uint)(d[at] << 24 | d[at + 1] << 16 | d[at + 2] << 8 | d[at + 3]);
    }

    /// <summary>What the map's binary files have in common.</summary>
    internal static class MapBytes
    {
        internal static string Mark(byte[] d, int at) => d.Length < at + 4 ? "" : new string(new[] { (char)d[at], (char)d[at + 1], (char)d[at + 2], (char)d[at + 3] });

        /// <summary>A file whole, also while the game has it open.</summary>
        internal static byte[] All(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan))
            {
                var d = new byte[checked((int)f.Length)];
                for (int at = 0; at < d.Length;)
                {
                    int n = f.Read(d, at, d.Length - at);
                    if (n <= 0) throw new InvalidDataException("broken off");
                    at += n;
                }
                return d;
            }
        }

        /// <summary>A number of things, each at least this many bytes long, that must fit into what is left.</summary>
        internal static int Count(byte[] d, int at, int each)
        {
            int n = BitConverter.ToInt32(d, at);
            if (n < 0 || (long)n * each > d.Length - at - 4) throw new InvalidDataException("broken");
            return n;
        }

        /// <summary>A block with its head of 40 bytes: how it is packed (3: LZ4, else as it is), its length unpacked, and its length here, head included.</summary>
        internal static byte[] Block(byte[] d, int at)
        {
            const int head = 0x28;
            int how = BitConverter.ToInt32(d, at);
            long whole = BitConverter.ToInt64(d, at + 8), here = BitConverter.ToInt64(d, at + 16);
            if (here < head || here > d.Length - at || whole < 0 || whole > 255L * here) throw new InvalidDataException("broken off");
            if (how == 3) return Unpack(d, at + head, (int)here - head, (int)whole);
            var raw = new byte[(int)here - head];
            Buffer.BlockCopy(d, at + head, raw, 0, raw.Length);
            return raw;
        }

        /// <summary>One LZ4 block: runs of bytes as they are, each followed by a stretch to copy from what is already there.</summary>
        internal static byte[] Unpack(byte[] src, int at, int length, int whole)
        {
            var to = new byte[whole];
            int end = checked(at + length), o = 0;
            while (at < end)
            {
                int token = src[at++], n = token >> 4;
                if (n == 15) n += More(src, ref at, end);
                if (n > end - at || n > whole - o) throw new InvalidDataException("packed data broken");
                Buffer.BlockCopy(src, at, to, o, n);
                at += n;
                o += n;
                if (at >= end) break;   // the last run has no copy
                int back = src[at] | src[at + 1] << 8;
                at += 2;
                n = (token & 15) + 4;
                if (n == 19) n += More(src, ref at, end);
                if (back == 0 || back > o || n > whole - o) throw new InvalidDataException("packed data broken");
                if (back >= n) Buffer.BlockCopy(to, o - back, to, o, n);
                else for (int k = 0; k < n; k++) to[o + k] = to[o + k - back];   // it copies what it has just written
                o += n;
            }
            if (o != whole) throw new InvalidDataException("packed data broken off");
            return to;
        }

        private static int More(byte[] src, ref int at, int end)
        {
            int n = 0, b;
            do
            {
                if (at >= end) throw new InvalidDataException("packed data broken off");
                n = checked(n + (b = src[at++]));
            }
            while (b == 255);
            return n;
        }
    }
}
