using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BannerlordAgents;
using BannerlordAgents.Common;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// Ways that end on closed ground (Dec 28): a lord sent into water, or to any ground his party may not walk, is told "no way" at once, without a search through the whole map,
        /// and nothing else changes: Ways.Between gives for any two points the very points, in the same order, that the copy of the game's way-finder gives, or none. Held against
        /// that copy put together here from its parts, against a plain flood over the open pieces of ground, and against the answers of the day before the change (a mark of them all).
        /// </summary>
        private static void WaysClosedGroundTests(string root) => new ClosedGround(Path.Combine(root, "ways-closed")).Run();

        private sealed class ClosedGround
        {
            // the marks of all answers on the made-up maps and on the game's own, taken with the module of Dec 28 before the change
            private const string MadeUpMark = "4a5ede3d146e9a8", GameMark = "35156cae8cc17409", GameMesh = "1fe269ccda0b1c9b";
            private readonly string _dir;
            private Counted _counted;

            public ClosedGround(string dir) { _dir = dir; }

            /// <summary>Counts how often the ground of a piece is asked for: every step into one asks it, so this is the length of a search, whatever the computer does besides.</summary>
            private sealed class Counted : IEqualityComparer<int>
            {
                public long Asked;
                public bool Equals(int a, int b) => a == b;
                public int GetHashCode(int x) { Asked++; return x; }
            }

            public void Run()
            {
                try
                {
                    if (WayPool.Threads == 0) WayPool.Ensure(3);   // so that ways are worked out ahead here too
                    MadeUp();
                    Steps();
                    TheGames();
                }
                catch (Exception e) { Check(false, "contract, ways into closed ground: ended early: " + e); }
                finally { Ways.Load(null); }
            }

            // ---------- maps ----------

            /// <summary>
            /// A map of w x h pieces, ten units each, its corners a little moved. closed: the pieces of the ground (5) a land party may not walk. With r, some pieces are closed in another way
            /// (their flags or their kind of ground), some lie on an island, cost more, may be entered from one side only, are of the other region, or must always be searched from.
            /// </summary>
            private static NavMesh Map(int w, int h, Func<int, int, bool> closed, Random r = null)
            {
                int n = w * h;
                int V(int x, int y) => y * (w + 1) + x;
                int F(int x, int y) => y * w + x;
                var m = new NavMesh
                {
                    Crc = "made-up", FN = new byte[n], FEdge = new int[n * 4], FNbr = new int[n * 4], FCost = new float[n], FD8 = new float[n], FE4 = new float[n], FIsland = new int[n], FGroup = new int[n],
                    FAbility = new int[n], FSpecialEdge = new int[n], FOneWay = new byte[n], FFlags = new byte[n], FLinkStart = new int[n + 1], FLinks = new int[0], RadiusOn = true, AbilityMask = 1,
                    GroupRegion = new byte[8], PartyExcluded = new[] { 5 }, PartyCostTo0 = r == null ? 0 : r.Next(3) * 4, PartyCostTo1 = r == null ? 0 : r.Next(3) * 4,
                    VX = new float[(w + 1) * (h + 1)], VY = new float[(w + 1) * (h + 1)], VFlags = new byte[(w + 1) * (h + 1)]
                };
                m.GroupRegion[2] = 1;
                for (int y = 0; y <= h; y++)
                    for (int x = 0; x <= w; x++)
                    {
                        m.VX[V(x, y)] = x * 10 + (r == null ? 0 : (float)(r.NextDouble() * 3 - 1.5));
                        m.VY[V(x, y)] = y * 10 + (r == null ? 0 : (float)(r.NextDouble() * 3 - 1.5));
                        m.VFlags[V(x, y)] = (byte)(x == 0 || y == 0 || x == w || y == h ? 0x80 : 0);
                    }
                var ea = new List<int>();
                var eb = new List<int>();
                var edges = new Dictionary<long, int>();
                int E(int a, int b)
                {
                    long key = Math.Min(a, b) * 1000000L + Math.Max(a, b);
                    if (edges.TryGetValue(key, out int k)) return k;
                    edges[key] = ea.Count;
                    ea.Add(a);
                    eb.Add(b);
                    return ea.Count - 1;
                }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int f = F(x, y);
                        m.FN[f] = 4;
                        int[] e = { E(V(x, y), V(x + 1, y)), E(V(x + 1, y), V(x + 1, y + 1)), E(V(x + 1, y + 1), V(x, y + 1)), E(V(x, y + 1), V(x, y)) };
                        int[] nb = { y > 0 ? F(x, y - 1) : -1, x < w - 1 ? F(x + 1, y) : -1, y < h - 1 ? F(x, y + 1) : -1, x > 0 ? F(x - 1, y) : -1 };
                        for (int k = 0; k < 4; k++) { m.FEdge[f * 4 + k] = e[k]; m.FNbr[f * 4 + k] = nb[k]; }
                        m.FAbility[f] = 1;
                        m.FFlags[f] = 1;
                        m.FSpecialEdge[f] = -1;
                        m.FGroup[f] = closed(x, y) ? 5 : 1;
                        if (r == null) continue;
                        int odd = r.Next(60);
                        if (odd == 0) m.FAbility[f] = 2;
                        else if (odd == 1) m.FFlags[f] = 0;
                        else if (odd == 2) m.FFlags[f] = 3;
                        else if (odd == 3 || odd == 4) m.FFlags[f] |= 8;
                        else if (odd == 5 || odd == 6) m.FCost[f] = r.Next(1, 9);
                        else if (odd == 7) m.FOneWay[f] = (byte)r.Next(1, 3);
                        else if (odd < 12 && m.FGroup[f] == 1) m.FGroup[f] = 2;
                    }
                if (r != null && r.Next(3) == 0) for (int y = 0; y < h; y++) for (int x = w - 2; x < w; x++) m.FIsland[F(x, y)] = 1;
                m.EA = ea.ToArray();
                m.EB = eb.ToArray();
                m.EKind = new byte[ea.Count];
                for (int f = 0; f < n; f++) for (int k = 0; k < 4; k++) m.EKind[m.FEdge[f * 4 + k]] = (byte)(m.FNbr[f * 4 + k] >= 0 ? 2 : 1);
                return m;
            }

            /// <summary>The map saved with a proof beside it and loaded by the door for ways, as at a campaign's start.</summary>
            private bool Door(NavMesh m)
            {
                Directory.CreateDirectory(_dir);
                m.Save(Path.Combine(_dir, "navmesh.bin"));
                return Door();
            }

            private bool Door()
            {
                File.WriteAllText(Path.Combine(_dir, "navcopy-proof.json"), "{\"copy_version\":" + NavCopy.Version + ",\"rate\":1.0}");
                Ways.Load(_dir);
                if (!Ways.Proven || Ways.Mesh == null) { Check(false, "contract, ways into closed ground: the made-up map is taken by the door for ways (" + Ways.Status + ")"); return false; }
                _counted = new Counted();
                Ways.PartyQuery.Excluded = new HashSet<int>(Ways.PartyQuery.Excluded, _counted);
                return true;
            }

            // ---------- what a way must be ----------

            /// <summary>The game's way put together from the copy's parts: the pieces of the two points, the straight line, the search, the way pulled taut.</summary>
            private static List<float[]> Copied(NavMesh m, NavQuery q, float sx, float sy, float ex, float ey)
            {
                int s = m.FaceAt(sx, sy), t = m.FaceAt(ex, ey);
                if (s < 0 || t < 0 || m.FIsland[s] != m.FIsland[t]) return null;
                var straight = new List<float[]> { new[] { ex, ey } };
                if (s == t) return straight;
                if ((m.FFlags[s] & 12) == 0 && NavCopy.LineClear(m, q, s, t, sx, sy, ex - sx, ey - sy)) return straight;
                List<int> through = NavCopy.Search(m, s, t, sx, sy, ex, ey, q);
                return through == null ? null : NavCopy.Pull(m, through, sx, sy, ex, ey, q);
            }

            /// <summary>Can the end's piece of ground be come to at all? A plain flood from the start's piece over those that may be entered.</summary>
            private static bool Floods(NavMesh m, NavQuery q, int s, int t)
            {
                var seen = new HashSet<int> { s };
                var next = new Queue<int>(seen);
                while (next.Count > 0)
                {
                    int f = next.Dequeue();
                    if (f == t) return true;
                    int not = OnlyBy(m, f);
                    for (int i = 0; i < m.FN[f]; i++)
                    {
                        int to = m.FNbr[f * 4 + i], edge = m.FEdge[f * 4 + i];
                        if (i == not || to < 0 || seen.Contains(to) || !NavCopy.Open(m, q, to)) continue;
                        if (m.FOneWay[to] != 0) { int by = OnlyBy(m, to); if (by < 0 || m.FEdge[to * 4 + by] != edge) continue; }
                        seen.Add(to);
                        next.Enqueue(to);
                    }
                }
                return false;
            }

            private static int OnlyBy(NavMesh m, int f)
            {
                if (m.FOneWay[f] == 0) return -1;
                int[] inner = Enumerable.Range(0, m.FN[f]).Where(i => m.EKind[m.FEdge[f * 4 + i]] == 2).ToArray();
                int at = m.FOneWay[f] == 1 ? 1 : 0;
                return at < inner.Length ? inner[at] : -1;
            }

            private static string Say(List<float[]> way) => way == null ? "none" : string.Join(" ", way.Select(p => p[0].ToString("R", Text.Inv) + "," + p[1].ToString("R", Text.Inv)));

            /// <summary>The door's answer without its first point, which is the start; "?" when it isn't, or when the door says it is only a straight line.</summary>
            private static string Asked(float sx, float sy, float ex, float ey)
            {
                List<float[]> way = Ways.Between(sx, sy, ex, ey, out bool real);
                if (!real) return "? not by the way-finder";
                if (way == null) return "none";
                return way.Count < 2 || way[0][0] != sx || way[0][1] != sy ? "? it doesn't begin at the start" : Say(way.Skip(1).ToList());
            }

            private static ulong Mark(ulong h, string s) { unchecked { foreach (char c in s) h = (h ^ c) * 1099511628211UL; return (h ^ 10) * 1099511628211UL; } }

            // ---------- the checks ----------

            private void MadeUp()
            {
                var odd = new List<string>();
                var flood = new List<string>();
                ulong mark = 14695981039346656037UL;
                int pairs = 0, endClosed = 0, sameClosed = 0, startClosed = 0, startWay = 0, outside = 0, border = 0, ways = 0, none = 0;
                long ahead = 0;
                for (int seed = 1; seed <= 60; seed++)
                {
                    var r = new Random(seed);
                    int w = 4 + r.Next(9), h = 4 + r.Next(9);
                    // a lake or two, a river with a ford, and single closed pieces
                    int lx = r.Next(w), ly = r.Next(h), size = 1 + r.Next(4), river = r.Next(3) == 0 ? r.Next(w) : -1, ford = r.Next(h);
                    var single = new HashSet<int>(Enumerable.Range(0, r.Next(10)).Select(i => r.Next(w * h)));
                    if (!Door(Map(w, h, (x, y) => (x - lx) * (x - lx) + (y - ly) * (y - ly) < size * size || x == river && y != ford || single.Contains(y * w + x), seed % 4 == 0 ? null : r))) return;
                    NavMesh m = Ways.Mesh;
                    NavQuery q = NavQuery.Party(m);
                    int[] shut = Enumerable.Range(0, m.Faces).Where(f => !NavCopy.Open(m, q, f)).ToArray();
                    void Point(int kind, out float x, out float y)
                    {
                        int f = kind == 1 && shut.Length > 0 ? shut[r.Next(shut.Length)] : r.Next(m.Faces);
                        x = m.CenterX(f) + (float)(r.NextDouble() * 6 - 3);
                        y = m.CenterY(f) + (float)(r.NextDouble() * 6 - 3);
                        if (kind == 2) { x = r.Next(2) == 0 ? -30 + r.Next(25) : w * 10 + 5 + r.Next(30); }
                        if (kind == 3) { int v = r.Next(m.VX.Length); x = m.VX[v]; y = m.VY[v]; }   // on a corner of the ground
                    }
                    for (int i = 0; i < 300; i++)
                    {
                        Point(r.Next(6) == 0 ? 1 : r.Next(25) == 0 ? 2 : r.Next(12) == 0 ? 3 : 0, out float sx, out float sy);
                        Point(r.Next(3) == 0 ? 1 : r.Next(20) == 0 ? 2 : r.Next(12) == 0 ? 3 : 0, out float ex, out float ey);
                        int near = r.Next(10);
                        if (near == 0) { ex = sx + (float)(r.NextDouble() * 4 - 2); ey = sy + (float)(r.NextDouble() * 4 - 2); }        // on the same piece, or just over its border
                        if (near == 1 && shut.Length > 0)
                        {
                            // over a closed piece's border by less than a hair: the copy, like the game, still calls that a clear straight line
                            int f = shut[r.Next(shut.Length)], e = m.FEdge[f * 4 + r.Next(4)];
                            float a = (float)r.NextDouble(), px = m.VX[m.EA[e]] * a + m.VX[m.EB[e]] * (1 - a), py = m.VY[m.EA[e]] * a + m.VY[m.EB[e]] * (1 - a), to = (float)(r.NextDouble() * 0.0025);
                            float cx = m.CenterX(f) - px, cy = m.CenterY(f) - py, len = (float)Math.Sqrt(cx * cx + cy * cy);
                            sx = px - cx / len * to; sy = py - cy / len * to;
                            ex = px + cx / len * 0.0002f; ey = py + cy / len * 0.0002f;
                        }
                        if (near == 2) { ex = sx; ey = sy; }
                        pairs++;
                        int s = m.FaceAt(sx, sy), t = m.FaceAt(ex, ey);
                        string should = Say(Copied(m, q, sx, sy, ex, ey)), first = Asked(sx, sy, ex, ey), again = Asked(sx, sy, ex, ey), path = Say(NavCopy.Path(m, sx, sy, ex, ey, NavQuery.Party(m)));
                        mark = Mark(mark, should);
                        bool shutEnd = t >= 0 && !NavCopy.Open(m, q, t), shutStart = s >= 0 && !NavCopy.Open(m, q, s);
                        if (s < 0 || t < 0) outside++;
                        if (shutEnd) { endClosed++; if (s == t) sameClosed++; else if (should != "none") border++; }
                        if (shutStart && s != t) { startClosed++; if (should != "none") startWay++; }
                        if (should == "none") none++; else ways++;
                        if (first != should || again != should || path != should)
                            odd.Add("map " + seed + ", (" + sx.ToString("R", Text.Inv) + ", " + sy.ToString("R", Text.Inv) + ") to (" + ex.ToString("R", Text.Inv) + ", " + ey.ToString("R", Text.Inv) + "), start " + (shutStart ? "closed" : "open") + ", end "
                                    + (shutEnd ? "closed" : "open") + (s == t ? ", one piece" : "") + ": " + first + (again != first ? ", then " + again : "") + (path != should ? ", Path " + path : "") + " instead of " + should);
                        // and without the copy: no way where the flood doesn't come, except along a straight line
                        if (s >= 0 && t >= 0 && m.FIsland[s] == m.FIsland[t])
                        {
                            bool there = s == t || Floods(m, q, s, t), one = first.Split(' ').Length == 1 && first != "none";
                            if (there != (first != "none") && !(one && !there)) flood.Add("map " + seed + ", piece " + s + " to " + t + ": " + first + ", though the flood " + (there ? "comes there" : "doesn't"));
                        }
                    }
                    // the same ways worked out ahead, side by side, are the same
                    if (seed % 6 == 0)
                    {
                        Ways.ForgetWays();
                        var ends = new List<float[]>();
                        for (int i = 0; i < 60; i++) { Point(r.Next(5) == 0 ? 1 : 0, out float sx, out float sy); Point(r.Next(2), out float ex, out float ey); if (i % 3 == 0) { Point(1, out sx, out sy); ex = sx + 0.5f; ey = sy - 0.5f; } ends.Add(new[] { sx, sy, ex, ey }); }
                        long done = Ways.Prefetched;
                        Ways.Prefetch(ends);
                        ahead += Ways.Prefetched - done;
                        foreach (float[] e in ends) { string should = Say(Copied(m, q, e[0], e[1], e[2], e[3])), first = Asked(e[0], e[1], e[2], e[3]); if (first != should) odd.Add("map " + seed + ", worked out ahead: " + first + " instead of " + should); }
                    }
                }
                Check(endClosed > 1000 && sameClosed > 50 && border > 50 && startWay > 200 && outside > 200 && ways > 1000 && none > 1000 && ahead > 200,
                      "contract, ways into closed ground: the made-up pairs hold every kind (" + pairs + ": " + endClosed + " end on closed ground, " + sameClosed + " of them on the start's own piece and " + border + " more with a way all the same, " + startClosed
                      + " start on it, " + startWay + " of them with a way, " + outside + " outside the map; " + ways + " ways, " + none + " none; " + ahead + " worked out ahead)");
                Check(odd.Count == 0, "contract, ways into closed ground: on 60 made-up maps every way is the copy's own, the same points in the same order, or none, asked once or twice or worked out ahead"
                                      + (odd.Count == 0 ? "" : ". " + odd.Count + " not, the first: " + string.Join("; then: ", odd.Take(3))));
                Check(flood.Count == 0, "contract, ways into closed ground: there is a way just where a flood over the open pieces comes, or a straight line" + (flood.Count == 0 ? "" : ". " + flood.Count + " not, the first: " + string.Join("; then: ", flood.Take(3))));
                Check(mark.ToString("x") == MadeUpMark, "contract, ways into closed ground: the copy itself still gives the answers it gave on Dec 28 before the change (mark " + mark.ToString("x") + ")");
            }

            private void Steps()
            {
                // open ground of 120 x 120 pieces with a lake on its far side, a closed piece in its middle and a wall of closed ones with one gap; the search is not told of any of it
                const int side = 120;
                if (!Door(Map(side, side, (x, y) => x >= 100 && y >= 90 || x == 60 && y == 60 || x == 40 && y != 118))) return;
                long Cost(float sx, float sy, float ex, float ey, out string way)
                {
                    Ways.ForgetWays();
                    Asked(5, 5, 6, 6);   // whatever is worked out once for the map
                    long before = _counted.Asked;
                    way = Asked(sx, sy, ex, ey);
                    return _counted.Asked - before;
                }
                long round = Cost(305, 45, 505, 45, out string gap);
                long lake = Cost(705, 45, 1105, 1005, out string a), middle = Cost(705, 45, 605, 605, out string b), shore = Cost(305, 45, 1005, 905, out string c), many = 0;
                for (int i = 0; i < 20; i++) many = Math.Max(many, Cost(15 + i * 11, 25 + i * 50, 1005 + i * 9, 1195 - i * 14, out _));
                Check(gap != "none" && round > side * side / 4, "contract, ways into closed ground: the counting counts: the long way round a wall through its one gap takes " + round + " steps on a map of " + side * side + " pieces");
                Check(a == "none" && b == "none" && c == "none" && lake < 1500 && middle < 1500 && shore < 1500 && many < 1500,
                      "contract, ways into closed ground: a way into a lake or onto a single closed piece costs far less than a search through everything (" + lake + ", " + middle + " and " + shore + " steps, " + many + " at most in 20 more)");
            }

            /// <summary>The game's own map, where the module has copied it on this computer: read from there, never written to.</summary>
            private void TheGames()
            {
                string maps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BannerlordAgents", "map");
                string file = Directory.Exists(maps) ? Directory.GetDirectories(maps).Select(d => Path.Combine(d, "navmesh.bin")).FirstOrDefault(File.Exists) : null;
                if (file == null) { Console.WriteLine("  passed over: the game's map hasn't been copied on this computer"); return; }
                Directory.CreateDirectory(_dir);
                File.Copy(file, Path.Combine(_dir, "navmesh.bin"), true);
                ulong mesh = 14695981039346656037UL;
                unchecked { foreach (byte x in File.ReadAllBytes(Path.Combine(_dir, "navmesh.bin"))) mesh = (mesh ^ x) * 1099511628211UL; }
                if (!Door()) return;
                NavMesh m = Ways.Mesh;
                NavQuery q = NavQuery.Party(m);
                int[] shut = Enumerable.Range(0, m.Faces).Where(f => !NavCopy.Open(m, q, f)).ToArray(), open = Enumerable.Range(0, m.Faces).Where(f => NavCopy.Open(m, q, f)).ToArray();
                var r = new Random(20261228);
                var odd = new List<string>();
                ulong mark = 14695981039346656037UL;
                int closedEnds = 0, found = 0;
                var intoShut = new List<long>();
                long most = 0;
                for (int i = 0; i < 700; i++)
                {
                    int s = i % 9 == 0 ? shut[r.Next(shut.Length)] : open[r.Next(open.Length)], t = i % 3 == 0 ? shut[r.Next(shut.Length)] : open[r.Next(open.Length)];
                    if (i % 50 == 0) t = s;
                    float sx = m.CenterX(s), sy = m.CenterY(s), ex = m.CenterX(t), ey = m.CenterY(t);
                    if (i % 40 == 7) ex = -500;
                    string should = Say(Copied(m, q, sx, sy, ex, ey));
                    long before = _counted.Asked;
                    string way = Asked(sx, sy, ex, ey);
                    long steps = _counted.Asked - before;
                    mark = Mark(mark, should);
                    if (way != should) odd.Add("piece " + s + " to " + t + ": " + way + " instead of " + should);
                    if (should != "none") { found++; most = Math.Max(most, steps); }
                    int at = m.FaceAt(ex, ey);
                    if (at >= 0 && !NavCopy.Open(m, q, at) && should == "none") { closedEnds++; intoShut.Add(steps); }
                }
                intoShut.Sort();
                Check(odd.Count == 0 && closedEnds > 100 && found > 200, "contract, ways into closed ground: on the game's own map " + 700 + " ways, " + closedEnds + " of them into closed ground, are the copy's own (" + found + " found)"
                                                                         + (odd.Count == 0 ? "" : ". " + odd.Count + " not, the first: " + string.Join("; then: ", odd.Take(3))));
                Check(intoShut.Count > 0 && intoShut[intoShut.Count - 1] < 3000 && most > 3000, "contract, ways into closed ground: there too none into closed ground is searched for through the whole map (at most " + intoShut.LastOrDefault() + " steps, half of them under "
                                                                         + (intoShut.Count > 0 ? intoShut[intoShut.Count / 2] : 0) + "; the longest way found took " + most + "; the map has " + m.Faces + " pieces)");
                if (mesh.ToString("x") == GameMesh) Check(mark.ToString("x") == GameMark, "contract, ways into closed ground: and the copy itself still gives the answers it gave there on Dec 28 before the change (mark " + mark.ToString("x") + ")");
                else Console.WriteLine("  passed over: the marks were taken on another map (this one is " + mesh.ToString("x") + ", its mark " + mark.ToString("x") + ")");
            }
        }
    }
}
