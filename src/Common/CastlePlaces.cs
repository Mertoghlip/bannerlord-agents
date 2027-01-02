using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Xml;

namespace BannerlordAgents.Common
{
    // Finds the places of a castle or town that men can be sent to by name (ontology: battle-siege.names-places, .passage, .wall-stretch, .place-facts):
    // gates, breaches, ways up, narrow passages and stretches of the wall walk, from the map's own files and without the game. Like BattleMapFiles.cs, whose
    // reader it uses, it is shared by the module (net472, on its helper) and the battle room, knows no game types and keeps to C# 7.3.
    //
    // How: the ground is cut into cells of 0.4 m, one for each storey, and each cell learns how far the nearest edge is. Areas grow from their widest spots
    // outwards; where two of them meet is a narrow place. It is kept when there is no other way, or only a long one. Ground with a drop on both sides is wall walk.
    //
    // What it can't know: the walls themselves aren't in these files, only the ground. A gate's or breach's opening can be a metre or two wider than the ground
    // drawn in it (battle-siege.drawn-ground), so it is told at least as wide as the narrowest that men were seen to go through (Opening). What can be seen from a place isn't told here either: that is asked of the loaded
    // field (BattleSpots.cs), because houses, battlements and shut gates cut about half of the lines these files allow.

    /// <summary>One place men can be sent to by name.</summary>
    public sealed class CastlePlace
    {
        /// <summary>Unique and plain: the game's own name where it has one ("outer gate", "left wall"), else "stairs 2 on the left", "wall stretch 3 in the middle".</summary>
        public string Name;
        /// <summary>gate, breach, stairs, passage, wall walk narrows, wall stretch.</summary>
        public string Kind;
        /// <summary>Where the middle of a front rank stands to hold or plug it; a stretch's middle.</summary>
        public double X, Y, Z;
        /// <summary>A unit vector on the map: out of the passage, towards the side from which an enemy of the castle comes; for a stretch, outwards.</summary>
        public double[] Facing;
        /// <summary>The walking ground across the narrowest line, metres; for a stretch its length.</summary>
        public double Width;
        /// <summary>A gate or a breach: how wide men get through it in a press, metres, at least; 0 for every other place. Orders go by Width, for only there do ranks find ground.</summary>
        public double Opening;
        /// <summary>Room behind the front, metres (30 at most); for a stretch how wide the walk is.</summary>
        public double Deep;
        /// <summary>Half a line: between what and what, how high, the way round.</summary>
        public string Says;
        /// <summary>The files that close it in a shield wall, and the most men who can stand that narrow there; 0 for a stretch, or when none can.</summary>
        public int PlugFiles, PlugMen;
        /// <summary>The men one rank in line holds on a stretch; 0 otherwise.</summary>
        public int Line;
        /// <summary>The men who have ground on a stretch in line, in all the ranks it has room for; 0 otherwise.</summary>
        public int Room;
        /// <summary>left, middle, right (as the stormers see them), or far. The gate can lie on any of the three.</summary>
        public string Side;
        /// <summary>The two ends of the narrowest line, or of the stretch: x, y, x, y.</summary>
        public double[] Ends;
    }

    public static class CastlePlaces
    {
        /// <summary>
        /// sceneFolder: the map's folder. levels: the levels in force ("level_2 siege"). closed: the groups of ground shut in this battle; they also tell which wall
        /// is breached, and null means that all stand. known and knownSides: the gates and wall pieces the game itself names, with x, y, z and their side (left,
        /// middle, right): a place there takes that name. At most `most` places, those near the fighting first. Never throws; stops after `seconds` of work with what
        /// it has (the time the disk takes to hand over the files doesn't count). fault: why nothing, or not everything, was found; null when all went well.
        /// </summary>
        public static List<CastlePlace> Find(string sceneFolder, string levels, ICollection<int> closed, IList<KeyValuePair<string, double[]>> known, IList<string> knownSides, int most, double seconds, out string fault)
        {
            var faults = new List<string>();
            var found = new List<CastlePlace>();
            fault = null;
            try
            {
                var c = new CastleGround(sceneFolder ?? "", levels, closed, known, knownSides, seconds);
                try { c.Look(); }
                catch (TimeoutException) { faults.Add("stopped after " + seconds.ToString("0.#", CultureInfo.InvariantCulture) + " s, some places are missing"); }
                catch (Exception e) { faults.Add(Why(e)); }
                faults.AddRange(c.Faults);
                found = c.Told(Math.Max(0, most));
                if (found.Count == 0 && faults.Count == 0) faults.Add("no gate, breach, wall walk or narrow place was found on this map");
            }
            catch (Exception e) { faults.Add(Why(e)); }
            if (faults.Count > 0) fault = string.Join("; ", faults);
            return found;
        }

        internal static string Why(Exception e)
            => e is FileNotFoundException f ? Path.GetFileName(f.FileName ?? "a file") + " is not there" : e is DirectoryNotFoundException ? "the map's folder is not there" : e is InvalidDataException || e is IOException || e is XmlException ? e.Message : "the map's files are broken off or not in the form I know (" + e.GetType().Name + ")";
    }

    /// <summary>A castle's walking ground as cells of 0.4 m, one for each storey.</summary>
    internal sealed class CastleCells
    {
        internal const float Size = 0.4f;
        internal int N, Nx, Ny;
        internal float X0, Y0;
        internal int[] Cell, First, Link;                // each storey's cell; each cell's first storey; its neighbours in eight directions, -1 where there is none
        internal float[] Z, Clear, Bare;                 // height; metres to the nearest edge; the bare ground's height below it
        internal byte[] Digit;                           // the last digit of its group: 1 is inside
        internal Dictionary<int, List<int>> Bridge;      // ways over a breach's rubble, and from a stair's foot to the ground that goes on under it
        internal readonly List<double[]> Gates = new List<double[]>();   // x, y, z, and which way it faces: out to the field
        internal readonly List<double[]> Gear = new List<double[]>();    // where the attackers' ladders, towers and ram stand
        internal readonly List<int[]> Inside = new List<int[]>();        // for the faces of the inside ground a cell in the middle, and the number of what hangs together by the faces' own sides
        internal readonly List<int[]> Outside = new List<int[]>();       // the same for the ground that isn't inside
        internal readonly List<double[]> Beyond = new List<double[]>();  // of ground that isn't inside and lies farther out than the cells: x, y, z of a point every 2 m, and the number of its piece
        internal readonly List<double[]> Marks = new List<double[]>();   // x, y, z of the places the map marks for a single archer of the garrison, and which way he looks there

        internal static CastleCells Read(string folder, string levels, ICollection<int> closed, double seconds, out string fault)
        {
            fault = null;
            try { return new CastleGround(folder, levels, closed, null, null, seconds).Ground(); }
            catch (Exception e) { fault = CastlePlaces.Why(e); return null; }
        }
    }

    /// <summary>One castle's ground while its places are looked for.</summary>
    internal sealed class CastleGround
    {
        private const float Cell = 0.4f;
        /// <summary>One file and one rank of a shield wall, and one file in line (metres; the game's own, from a man's 0.38 m to each side).</summary>
        private const double Man = 0.76, InLine = 1.52;
        /// <summary>How far from the gates and walls I look at all, and how far a narrow place may lie from them to be of use (metres).</summary>
        private const double Around = 130, Near = 90, NearWall = 120;
        /// <summary>For the shooting stations I also look this far round each place the map marks for an archer: on a wide castle some lie on walls far from every gate and wall section (metres).</summary>
        private const double AroundMark = 60;
        /// <summary>The widest place still called narrow, the shortest way round that makes it worth holding, and how far I look for one (metres).</summary>
        private const double Widest = 8, WayRound = 30, FarRound = 160;
        /// <summary>A man's middle further than this from the next man's leaves room for an enemy to slip through.</summary>
        private const double Gap = 0.6;
        private const float Most = 8f;           // distances to the edge are not followed further: more is open ground
        private const int MostCells = 1500000;

        private readonly string _folder, _levels;
        private readonly HashSet<int> _closed;
        private readonly double _seconds;
        private readonly Stopwatch _clock = new Stopwatch();
        internal readonly List<string> Faults = new List<string>();

        private sealed class Mark { internal string Name, Side; internal double X, Y, Z; internal bool Taken; }
        private readonly List<Mark> _known = new List<Mark>();

        /// <summary>A narrow place on its way to being told.</summary>
        private sealed class Spot
        {
            internal string Kind, Name, Side;
            internal int At;                                // the cell its narrowest line was found from
            internal double W, X, Y, Z, Dx, Dy;             // across, its middle, and the direction through it
            internal double[] Ends;
            internal readonly int[] Out = { -1, -1 };       // a cell on either side, the first the way the direction points
            internal double Round = -1, Slope;              // the way round, -1 when there is none
            internal Room[] Rooms;                          // null until it was judged
            internal int Foe;                               // on which side the enemy comes
            internal double Main;                           // metres to the nearest gate or breach
            internal double Px, Py, Pz, Deep;               // where the front rank stands
            internal int Files, Men;
        }

        private sealed class Room { internal double Inside, Wall, Z, Width, Area; internal string Word; internal List<int> Cells; }

        private sealed class Stretch
        {
            internal readonly List<int> Points = new List<int>();
            internal string Name, Side;
            internal double Ax, Ay, Bx, By, X, Y, Z, Length, Across, Ox, Oy, Main, Below;
            internal int Line;
        }

        private readonly List<Spot> _spots = new List<Spot>();
        private readonly List<Stretch> _stretches = new List<Stretch>();
        private readonly List<double[]> _mains = new List<double[]>();   // gates and wall pieces: x, y

        internal CastleGround(string folder, string levels, ICollection<int> closed, IList<KeyValuePair<string, double[]>> known, IList<string> sides, double seconds)
        {
            _folder = folder;
            _levels = levels;
            _closed = closed == null ? new HashSet<int>() : new HashSet<int>(closed);
            _seconds = seconds > 0 ? seconds : double.MaxValue;
            for (int i = 0; known != null && i < known.Count; i++)
            {
                double[] p = known[i].Value;
                if (p == null || p.Length < 2 || string.IsNullOrWhiteSpace(known[i].Key)) continue;
                _known.Add(new Mark { Name = known[i].Key.Trim(), X = p[0], Y = p[1], Z = p.Length > 2 ? p[2] : double.NaN, Side = sides != null && i < sides.Count ? sides[i] : null });
            }
        }

        private void Time() { if (_clock.Elapsed.TotalSeconds > _seconds) throw new TimeoutException(); }

        internal void Look() { Look(true); }

        /// <summary>The walking ground alone, for the shooting stations: what follows it here looks for narrow places and stretches of wall.</summary>
        internal CastleCells Ground()
        {
            Look(false);
            var c = new CastleCells { N = _n, Nx = _nx, Ny = _ny, X0 = _x0, Y0 = _y0, Cell = _cell, First = _first, Link = _link, Z = _z, Clear = _clear, Bridge = _bridge, Digit = new byte[_n], Bare = new float[_n] };
            for (int i = 0; i < _n; i++) { c.Digit[i] = (byte)Digit(_group[i]); c.Bare[i] = _ground[Metre(X(i), Y(i))]; }
            foreach (Thing g in _gates) c.Gates.Add(new[] { g.X, g.Y, g.Z, -Math.Sin(g.Yaw), Math.Cos(g.Yaw) });
            c.Gear.AddRange(_gear);
            c.Marks.AddRange(_marks);
            // the cells end some way out from the gates and walls; by its faces the inside ground goes on, and can lead round to a wall that seems cut off here
            Middles(MapReach.Pieces(_v, _faces, i => Digit(_faceGroup[i]) == 1), c.Inside);
            // a wall far from every gate looks out on ground beyond the cells: its height is enough
            int[] piece = MapReach.Pieces(_v, _faces, i => Digit(_faceGroup[i]) != 1);
            Middles(piece, c.Outside);
            for (int i = 0; i < piece.Length; i++)
            {
                if (piece[i] < 0 || _faceNear[i]) continue;
                int[] f = _faces[i];
                Points(f[0], f[1], f[2], piece[i], c.Beyond);
                if (f.Length == 4) Points(f[0], f[2], f[3], piece[i], c.Beyond);
            }
            return c;
        }

        /// <summary>How far beyond the cells ground still counts: as far as anybody shoots.</summary>
        internal const double Out = 84;

        /// <summary>A point of this triangle every 2 m, as far as they lie no farther than that beyond the cells.</summary>
        private void Points(int a, int b, int c, int piece, List<double[]> into)
        {
            double ax = _v[3 * a], ay = _v[3 * a + 1], az = _v[3 * a + 2], bx = _v[3 * b], by = _v[3 * b + 1], bz = _v[3 * b + 2], cx = _v[3 * c], cy = _v[3 * c + 1], cz = _v[3 * c + 2];
            double x0 = _x0 - Out, y0 = _y0 - Out, x1 = _x0 + _nx * Cell + Out, y1 = _y0 + _ny * Cell + Out;
            if (Math.Max(ax, Math.Max(bx, cx)) < x0 || Math.Max(ay, Math.Max(by, cy)) < y0 || Math.Min(ax, Math.Min(bx, cx)) > x1 || Math.Min(ay, Math.Min(by, cy)) > y1) return;
            int n = Math.Max(1, (int)Math.Ceiling(Math.Max(Far(ax, ay, bx, by), Math.Max(Far(bx, by, cx, cy), Far(cx, cy, ax, ay))) / 2));
            for (int i = 0; i <= n; i++)
                for (int k = 0; k <= n - i; k++)
                {
                    double p = i / (double)n, q = k / (double)n, r = 1 - p - q, x = p * ax + q * bx + r * cx, y = p * ay + q * by + r * cy;
                    if (x >= x0 && y >= y0 && x <= x1 && y <= y1) into.Add(new[] { x, y, p * az + q * bz + r * cz, piece });
                }
        }

        /// <summary>For each face that belongs to a piece the cell in its middle and the piece's number.</summary>
        private void Middles(int[] piece, List<int[]> into)
        {
            for (int i = 0; i < piece.Length; i++)
            {
                if (piece[i] < 0 || !_faceNear[i]) continue;
                double x = 0, y = 0, z = 0;
                foreach (int k in _faces[i]) { x += _v[3 * k] / (double)_faces[i].Length; y += _v[3 * k + 1] / (double)_faces[i].Length; z += _v[3 * k + 2] / (double)_faces[i].Length; }
                int at = (int)((y - _y0) / Cell) * _nx + (int)((x - _x0) / Cell);
                for (int j = _first[at]; j < _first[at + 1]; j++) if (Math.Abs(_z[j] - z) < 1) { into.Add(new[] { j, piece[i] }); break; }
            }
        }

        private void Look(bool places)
        {
            // the files first, and only then the clock: a map opened for the first time can take the disk and the virus guard seconds, and that is no work of mine
            byte[] things = MapBytes.All(Path.Combine(_folder, "scene.xscene")), ground = MapBytes.All(Path.Combine(_folder, "navmesh.bin")), heights = null;
            try { heights = MapBytes.All(Path.Combine(_folder, "terrain.bin")); }
            catch (Exception e) { Faults.Add(CastlePlaces.Why(e)); }
            _clock.Start();
            MapScene scene = MapScene.Read(Path.Combine(_folder, "scene.xscene"));
            ReadThings(things);
            Walls();
            Time();
            ReadFaces(ground, scene.InForce(_levels, true), places ? new List<double[]>() : _marks);
            Time();
            Cells();
            // only for the shooting stations: the search for narrow places has always gone without
            List<int[]> under = places ? new List<int[]>() : Feet();
            Time();
            Edges();
            Links();
            Clear();
            Join();
            foreach (int[] g in under) if (Array.IndexOf(_link, g[1], 8 * g[0], 8) < 0) { Bridge(g[0], g[1]); Bridge(g[1], g[0]); }
            Time();
            Heights(heights, scene);
            Time();
            if (!places) return;
            FromField();
            Gates();
            Breaches();
            Time();
            Walk();
            Time();
            Narrow();
            Judge();
        }

        // ---------------------------------------------------------------- the gates and wall sections in scene.xscene

        private sealed class Thing
        {
            internal string Name = "", Prefab = "";
            internal double X, Y, Z, Yaw, Sx = 1, Sy = 1;
            internal List<string> Levels = new List<string>(), Tags = new List<string>();
            internal Dictionary<string, string> Gate, Wall;
            internal bool Gear;                              // the attackers' ladder, tower or ram, or the place where it is set up
            internal List<Thing> In = new List<Thing>();
        }

        private sealed class Section
        {
            internal string Side;
            internal double X, Y;
            internal bool Breached;
            internal HashSet<int> Over = new HashSet<int>();
            internal int[] Out = new int[2], Inside = new int[2];   // over the rubble and proper ground, outside and inside
        }

        private readonly List<Thing> _gates = new List<Thing>();
        private readonly List<double[]> _gear = new List<double[]>();
        private readonly List<double[]> _marks = new List<double[]>();
        private readonly List<Section> _sections = new List<Section>();
        private readonly Dictionary<int, int> _becomes = new Dictionary<int, int>();   // the group a breach's ground gets when the game joins it to the ground beside it

        private void ReadThings(byte[] file)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreWhitespace = true, IgnoreProcessingInstructions = true };
            var top = new List<Thing>();
            using (XmlReader x = XmlReader.Create(new MemoryStream(file), settings))
            {
                x.MoveToContent();
                int depth = x.Depth;
                x.Read();
                while (x.ReadState == ReadState.Interactive && x.Depth > depth)
                {
                    if (x.NodeType == XmlNodeType.Element && x.Name == "entities") { ReadList(x, top, 0); break; }
                    if (x.NodeType == XmlNodeType.Element) x.Skip(); else x.Read();
                }
            }
            var level = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string l in (_levels ?? "").Split(' ', ',', ';')) if (l == "siege" || l.StartsWith("level_", StringComparison.OrdinalIgnoreCase)) level.Add(l);
            if (level.Count == 0)       // nobody told: the siege's own and the walls' highest stage, as the reader of the ground takes them
            {
                int stage = 0;
                Highest(top, ref stage);
                if (stage > 0) { level.Add("siege"); level.Add("level_" + stage); }
            }
            foreach (Thing t in top) Keep(t, 0, 0, 0, 0, 1, 1, null, level);
        }

        private static void Highest(List<Thing> things, ref int stage)
        {
            foreach (Thing t in things)
            {
                foreach (string l in t.Levels) if (l.StartsWith("level_", StringComparison.OrdinalIgnoreCase) && int.TryParse(l.Substring(6), out int n) && n < 10) stage = Math.Max(stage, n);
                Highest(t.In, ref stage);
            }
        }

        /// <summary>The things under the element the reader stands on; it is left behind that element's end.</summary>
        private static void ReadList(XmlReader x, List<Thing> into, int deep)
        {
            if (deep > 60) throw new InvalidDataException("the map's things lie in each other without end");
            int depth = x.Depth;
            if (x.IsEmptyElement) { x.Read(); return; }
            x.Read();
            while (x.ReadState == ReadState.Interactive && x.Depth > depth)
            {
                if (x.NodeType != XmlNodeType.Element) { x.Read(); continue; }
                if (x.Name != "game_entity") { x.Skip(); continue; }
                var t = new Thing { Name = x.GetAttribute("name") ?? "", Prefab = x.GetAttribute("prefab") ?? x.GetAttribute("old_prefab_name") ?? "" };
                into.Add(t);
                int own = x.Depth;
                if (x.IsEmptyElement) { x.Read(); continue; }
                x.Read();
                while (x.ReadState == ReadState.Interactive && x.Depth > own)
                {
                    if (x.NodeType != XmlNodeType.Element) { x.Read(); continue; }
                    switch (x.Name)
                    {
                        case "transform":
                            double[] p = Three(x.GetAttribute("position"), 0), r = Three(x.GetAttribute("rotation_euler"), 0), s = Three(x.GetAttribute("scale"), 1);
                            t.X = p[0]; t.Y = p[1]; t.Z = p[2]; t.Yaw = r[2]; t.Sx = s[0]; t.Sy = s[1];
                            x.Skip();
                            break;
                        case "tags": Names(x, "tag", t.Tags); break;
                        case "levels": Names(x, "level", t.Levels); break;
                        case "scripts": Scripts(x, t); break;
                        case "children": ReadList(x, t.In, deep + 1); break;
                        default: x.Skip(); break;
                    }
                }
                if (x.ReadState == ReadState.Interactive) x.Read();
            }
            if (x.ReadState == ReadState.Interactive) x.Read();
        }

        private static void Names(XmlReader x, string element, List<string> into)
        {
            using (XmlReader r = x.ReadSubtree()) while (r.Read()) if (r.NodeType == XmlNodeType.Element && r.Name == element && r.GetAttribute("name") != null) into.Add(r.GetAttribute("name"));
            x.Read();
        }

        private static void Scripts(XmlReader x, Thing t)
        {
            using (XmlReader r = x.ReadSubtree())
            {
                Dictionary<string, string> into = null;
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element) continue;
                    if (r.Name == "script")
                    {
                        string name = r.GetAttribute("name") ?? "";
                        t.Gear |= name.StartsWith("SiegeLadder", StringComparison.Ordinal) || name.StartsWith("SiegeTower", StringComparison.Ordinal) || name.StartsWith("BatteringRam", StringComparison.Ordinal);
                        into = name == "CastleGate" ? t.Gate = new Dictionary<string, string>() : name == "WallSegment" ? t.Wall = new Dictionary<string, string>() : null;
                    }
                    else if (r.Name == "variable" && into != null && r.GetAttribute("name") != null) into[r.GetAttribute("name")] = r.GetAttribute("value") ?? "";
                }
            }
            x.Read();
        }

        private static double[] Three(string text, double otherwise)
        {
            var v = new[] { otherwise, otherwise, otherwise };
            if (text == null) return v;
            string[] parts = text.Split(',');
            for (int i = 0; i < 3 && i < parts.Length; i++) if (double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) v[i] = d;
            return v;
        }

        /// <summary>Puts a thing at its place on the map (only turns about the upright are followed) and keeps it when it is a gate or a wall section of these levels.</summary>
        private void Keep(Thing t, double px, double py, double pz, double yaw, double sx, double sy, List<string> levels, HashSet<string> inForce)
        {
            double c = Math.Cos(yaw), s = Math.Sin(yaw), lx = t.X * sx, ly = t.Y * sy;
            double x = px + c * lx - s * ly, y = py + s * lx + c * ly, z = pz + t.Z, turn = yaw + t.Yaw;
            List<string> own = t.Levels.Count > 0 ? t.Levels : levels;
            foreach (Thing i in t.In) Keep(i, x, y, z, turn, sx * t.Sx, sy * t.Sy, own, inForce);
            t.X = x; t.Y = y; t.Z = z; t.Yaw = turn;
            if (own != null && inForce.Count > 0) foreach (string l in inForce) if (!own.Contains(l)) return;
            if (t.Gate != null || t.Prefab.IndexOf("castle_gate_", StringComparison.OrdinalIgnoreCase) >= 0) _gates.Add(t);
            if (t.Gear) _gear.Add(new[] { x, y, z });
            if (t.Prefab == "strategic_archer_point") _marks.Add(new[] { x, y, z, -Math.Sin(turn), Math.Cos(turn) });
            if (t.Wall == null) return;
            string side = t.Wall.TryGetValue("SideTag", out string tag) && tag.Length > 0 ? tag : t.Tags.Contains("wall_segment_left") ? "left" : t.Tags.Contains("wall_segment_right") ? "right" : null;
            if (side == null) return;
            var w = new Section { Side = side, X = x, Y = y };
            int id(string name) => t.Wall.TryGetValue(name, out string v) && int.TryParse(v, out int n) && n > 0 ? n : 0;
            foreach (string over in new[] { "_overDebrisOutsideNavmeshID", "_overDebrisInsideNavmeshID", "_overDebrisGenericNavmeshID" }) if (id(over) > 0) w.Over.Add(id(over));
            w.Out[0] = id("_overDebrisOutsideNavmeshID"); w.Out[1] = id("_properGroundOutsideNavmeshID");
            w.Inside[0] = id("_overDebrisInsideNavmeshID"); w.Inside[1] = id("_properGroundInsideNavmeshID");
            // shut on it when it is breached: the solid wall's own ground. Some maps use one number for the ground under and over the rubble, so that alone says nothing
            int solid = id("_onSolidWallGenericNavmeshID");
            bool breached = solid > 0 && _closed.Contains(solid);
            foreach (string under in new[] { "_underDebrisOutsideNavmeshID", "_underDebrisInsideNavmeshID", "_underDebrisGenericNavmeshID" }) if (id(under) > 0 && !w.Over.Contains(id(under)) && _closed.Contains(id(under))) breached = true;
            w.Breached = breached;
            _sections.Add(w);
            _mains.Add(new[] { x, y });
        }

        /// <summary>What the state of the walls does to the ground: over a breach it is open and belongs to the field and the yard, over a whole wall's rubble it is shut.</summary>
        private void Walls()
        {
            foreach (Section w in _sections) if (!w.Breached) _closed.UnionWith(w.Over);
            foreach (Section w in _sections)
            {
                if (!w.Breached) continue;
                _closed.ExceptWith(w.Over);
                foreach (int g in w.Out) if (g > 0) _becomes[g] = 0;
                foreach (int g in w.Inside) if (g > 0 && !_becomes.ContainsKey(g)) _becomes[g] = 1;
            }
            foreach (Thing g in _gates) _mains.Add(new[] { g.X, g.Y });
            foreach (Mark k in _known) _mains.Add(new[] { k.X, k.Y });
        }

        // ---------------------------------------------------------------- the walking ground

        private float[] _v;                      // corners: x, y, z
        private readonly List<int[]> _faces = new List<int[]>();
        private readonly List<int> _faceGroup = new List<int>();
        private readonly List<bool> _faceNear = new List<bool>();

        private void ReadFaces(byte[] file, uint inForce, List<double[]> marks)
        {
            if (MapBytes.Mark(file, 0) != "RNM1") throw new InvalidDataException("not in the form I know (RNM1)");
            byte[] d = MapBytes.Block(file, 8);
            string form = MapBytes.Mark(d, 0);
            int edge = form == "NMG9" ? 24 : 20, tail = form == "NMG7" ? 20 : 21;
            if (form != "NMG9" && form != "NMG8" && form != "NMG7") throw new InvalidDataException("not in the form I know (NMG7 to NMG9)");
            int corners = MapBytes.Count(d, 4, 12), o = 8;
            _v = new float[corners * 3];
            Buffer.BlockCopy(d, o, _v, 0, corners * 12);
            o += corners * 12;
            o += 4 + MapBytes.Count(d, o, edge) * edge;
            int faces = MapBytes.Count(d, o, 4 + 3 * 8 + tail);
            o += 4;
            for (int i = 0; i < faces; i++)
            {
                int n = BitConverter.ToInt32(d, o);
                if (n != 3 && n != 4) throw new InvalidDataException("broken at face " + i);
                int group = BitConverter.ToInt32(d, o + 4 + 8 * n + 8);
                uint belongs = BitConverter.ToUInt32(d, o + 4 + 8 * n + 16);
                if ((belongs & inForce) == inForce && !_closed.Contains(group))
                {
                    var c = new int[n];
                    double x = 0, y = 0;
                    for (int k = 0; k < n; k++)
                    {
                        c[k] = BitConverter.ToInt32(d, o + 4 + 4 * k);
                        if (c[k] < 0 || c[k] >= corners) throw new InvalidDataException("broken at face " + i);
                        x += _v[3 * c[k]] / n;
                        y += _v[3 * c[k] + 1] / n;
                    }
                    bool near = _mains.Count == 0;
                    foreach (double[] m in _mains) if (Math.Abs(m[0] - x) < Around && Math.Abs(m[1] - y) < Around && Far(m[0], m[1], x, y) < Around) { near = true; break; }
                    if (!near) foreach (double[] m in marks) if (Math.Abs(m[0] - x) < AroundMark && Math.Abs(m[1] - y) < AroundMark && Far(m[0], m[1], x, y) < AroundMark) { near = true; break; }
                    _faces.Add(c);
                    _faceGroup.Add(group);
                    _faceNear.Add(near);
                }
                o += 4 + 8 * n + tail;
            }
            // ground that no way leads to is none; over an open breach the file draws it apart, and Join joins it
            var over = new HashSet<int>();
            foreach (Section w in _sections) if (w.Breached) over.UnionWith(w.Over);
            bool[] reached = MapReach.Of(_v, _faces, _faceGroup, over, out double _);
            int kept = 0;
            for (int i = 0; i < _faces.Count; i++) if (reached[i]) { _faces[kept] = _faces[i]; _faceGroup[kept] = _faceGroup[i]; _faceNear[kept++] = _faceNear[i]; }
            _faces.RemoveRange(kept, _faces.Count - kept); _faceGroup.RemoveRange(kept, _faceGroup.Count - kept); _faceNear.RemoveRange(kept, _faceNear.Count - kept);
            if (!_faceNear.Contains(true)) throw new InvalidDataException("no walking ground near the gates and walls");
        }

        private int _n, _nx, _ny;
        private float _x0, _y0;
        private int[] _first, _cell, _group;     // each cell's first storey; each storey's cell and group
        private float[] _z, _clear;              // height, and metres to the nearest edge
        private float[] _top;                    // the height of the highest ground less than a metre over it that counts as the same storey, and that ground's group
        private int[] _topGroup;
        private Dictionary<int, List<int>> _faceAt;

        private float X(int i) => _x0 + (_cell[i] % _nx + 0.5f) * Cell;
        private float Y(int i) => _y0 + (_cell[i] / _nx + 0.5f) * Cell;
        /// <summary>The game's own mark: a group whose number ends in 1 is inside the castle.</summary>
        private bool Inside(int i) => Digit(_group[i]) == 1;
        private int Digit(int group) => (_becomes.TryGetValue(group, out int g) ? g : group) % 10;
        private static double Far(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

        /// <summary>The ground as cells, one for each storey (floors less than a metre apart are one).</summary>
        private void Cells()
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < _faces.Count; i++)
                if (_faceNear[i]) foreach (int c in _faces[i]) { x0 = Math.Min(x0, _v[3 * c]); x1 = Math.Max(x1, _v[3 * c]); y0 = Math.Min(y0, _v[3 * c + 1]); y1 = Math.Max(y1, _v[3 * c + 1]); }
            _x0 = (float)Math.Floor(x0) - 2; _y0 = (float)Math.Floor(y0) - 2;
            if (!((x1 - x0) * (y1 - y0) < 4000000)) throw new InvalidDataException("the ground is too large");
            _nx = (int)((x1 - _x0) / Cell) + 4; _ny = (int)((y1 - _y0) / Cell) + 4;
            var cell = new List<int>(1 << 19);
            var z = new List<float>(1 << 19);
            var group = new List<int>(1 << 19);
            _faceAt = new Dictionary<int, List<int>>();
            for (int i = 0; i < _faces.Count; i++)
            {
                if (!_faceNear[i]) continue;
                int[] f = _faces[i];
                float fx0 = float.MaxValue, fy0 = float.MaxValue, fx1 = float.MinValue, fy1 = float.MinValue;
                foreach (int c in f) { fx0 = Math.Min(fx0, _v[3 * c]); fx1 = Math.Max(fx1, _v[3 * c]); fy0 = Math.Min(fy0, _v[3 * c + 1]); fy1 = Math.Max(fy1, _v[3 * c + 1]); }
                for (int b = (int)(fy0 / 4); b <= (int)(fy1 / 4); b++)
                    for (int a = (int)(fx0 / 4); a <= (int)(fx1 / 4); a++)
                    {
                        int k = b * 100000 + a;
                        if (!_faceAt.TryGetValue(k, out List<int> l)) _faceAt[k] = l = new List<int>();
                        l.Add(i);
                    }
                int from = cell.Count;
                Fill(f[0], f[1], f[2], _faceGroup[i], cell, z, group, from);
                if (f.Length == 4) Fill(f[0], f[2], f[3], _faceGroup[i], cell, z, group, from);
                if (cell.Count > 2 * MostCells) throw new InvalidDataException("the ground is too large");
            }
            int cells = _nx * _ny, all = cell.Count;
            var start = new int[cells + 1];
            for (int i = 0; i < all; i++) start[cell[i] + 1]++;
            for (int i = 0; i < cells; i++) start[i + 1] += start[i];
            var at = new int[cells];
            var order = new int[all];
            for (int i = 0; i < all; i++) { int c = cell[i]; order[start[c] + at[c]++] = i; }
            _first = new int[cells + 1];
            _cell = new int[all]; _group = new int[all]; _z = new float[all]; _top = new float[all]; _topGroup = new int[all];
            for (int c = 0; c < cells; c++)
            {
                _first[c] = _n;
                int a = start[c], b = start[c + 1];
                for (int i = a + 1; i < b; i++) for (int k = i; k > a && z[order[k]] < z[order[k - 1]]; k--) { int t = order[k]; order[k] = order[k - 1]; order[k - 1] = t; }
                for (int i = a; i < b; i++)
                {
                    if (i > a && z[order[i]] - z[order[i - 1]] < 1f) { _top[_n - 1] = z[order[i]]; _topGroup[_n - 1] = group[order[i]]; continue; }
                    _cell[_n] = c; _z[_n] = _top[_n] = z[order[i]]; _group[_n] = _topGroup[_n] = group[order[i]];
                    _n++;
                }
            }
            _first[cells] = _n;
            if (_n == 0) throw new InvalidDataException("no walking ground near the gates and walls");
        }

        /// <summary>
        /// Where the ground goes on under a stair, the stair's first metre and that ground are one storey, at the ground's height, and the next step lies a metre up: nothing would join them, and nobody
        /// would get up or down there. So from such a step down to the foot the stair's own height counts. The ground under it stays joined to the foot, as on the map: pairs of cells, the foot first.
        /// </summary>
        private List<int[]> Feet()
        {
            var under = new List<int[]>();
            var now = new Queue<int>();
            var raised = new HashSet<int>();
            for (int i = 0; i < _n; i++)
            {
                if (_top[i] - _z[i] < 0.1f) continue;
                for (int k = 0; k < 8; k++)
                {
                    int first = Storeys(i, k, out int end);
                    float most = Steepest(k);
                    for (int j = first; j < end; j++)
                    {
                        if (_z[j] - _z[i] < most || Math.Abs(_z[j] - _top[i]) >= most) continue;
                        now.Enqueue(i);
                        if (j > first && Math.Abs(_z[j - 1] - _z[i]) < most) under.Add(new[] { i, j - 1 });
                    }
                }
            }
            while (now.Count > 0)
            {
                int i = now.Dequeue();
                if (!raised.Add(i)) continue;
                _z[i] = _top[i];
                _group[i] = _topGroup[i];
                for (int k = 0; k < 8; k++)
                    for (int j = Storeys(i, k, out int end); j < end; j++)
                        if (_top[j] - _z[j] >= 0.1f && Math.Abs(_top[j] - _z[i]) < Steepest(k) && !raised.Contains(j)) now.Enqueue(j);
            }
            return under;
        }

        /// <summary>The storeys of the cell next to this one: from the first to before end.</summary>
        private int Storeys(int i, int k, out int end)
        {
            int x = _cell[i] % _nx + StepX[k], y = _cell[i] / _nx + StepY[k], c = y * _nx + x;
            bool none = x < 0 || y < 0 || x >= _nx || y >= _ny;
            end = none ? 0 : _first[c + 1];
            return none ? 0 : _first[c];
        }

        private void Fill(int a, int b, int c, int group, List<int> cell, List<float> z, List<int> groups, int from)
        {
            double ax = _v[3 * a], ay = _v[3 * a + 1], az = _v[3 * a + 2], bx = _v[3 * b], by = _v[3 * b + 1], bz = _v[3 * b + 2], cx = _v[3 * c], cy = _v[3 * c + 1], cz = _v[3 * c + 2];
            double area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            if (!(Math.Abs(area) > 1e-9)) return;
            int x0 = Math.Max(0, (int)Math.Ceiling((Math.Min(ax, Math.Min(bx, cx)) - _x0) / Cell - 0.5)), x1 = Math.Min(_nx - 1, (int)Math.Floor((Math.Max(ax, Math.Max(bx, cx)) - _x0) / Cell - 0.5));
            int y0 = Math.Max(0, (int)Math.Ceiling((Math.Min(ay, Math.Min(by, cy)) - _y0) / Cell - 0.5)), y1 = Math.Min(_ny - 1, (int)Math.Floor((Math.Max(ay, Math.Max(by, cy)) - _y0) / Cell - 0.5));
            for (int iy = y0; iy <= y1; iy++)
            {
                double y = _y0 + (iy + 0.5) * Cell;
                for (int ix = x0; ix <= x1; ix++)
                {
                    double x = _x0 + (ix + 0.5) * Cell;
                    double p = ((bx - x) * (cy - y) - (by - y) * (cx - x)) / area, q = ((cx - x) * (ay - y) - (cy - y) * (ax - x)) / area, r = 1 - p - q;
                    if (p < -1e-9 || q < -1e-9 || r < -1e-9) continue;
                    cell.Add(iy * _nx + ix); z.Add((float)(p * az + q * bz + r * cz)); groups.Add(group);
                }
            }
        }

        private readonly List<float> _edge = new List<float>();          // points along the edges of the ground: x, y, z
        private Dictionary<int, List<int>> _edgeAt;                      // by squares of 4 m
        private readonly List<float> _side = new List<float>();          // the same edges as lines, from x, y, z to x, y, z
        private readonly Dictionary<int, List<int>> _sideAt = new Dictionary<int, List<int>>();

        /// <summary>Spreads a key's bits, one to one: net472 hashes a long by folding it once, and pairs of near numbers would all fall together (4 s instead of 0.1).</summary>
        private const long Mix = unchecked((long)0x9E3779B97F4A7C15UL);

        /// <summary>The edges of the ground: sides that only one open face has. Corners at one place are one corner.</summary>
        private void Edges()
        {
            var corner = new Dictionary<long, int>();
            var of = new Dictionary<int, int>();
            int Weld(int c)
            {
                if (of.TryGetValue(c, out int w)) return w;
                long key = ((long)Math.Round(_v[3 * c] * 50) & 0x1FFFFF) << 42 | ((long)Math.Round(_v[3 * c + 1] * 50) & 0x1FFFFF) << 21 | (long)Math.Round(_v[3 * c + 2] * 50) & 0x1FFFFF;
                key *= Mix;
                if (!corner.TryGetValue(key, out w)) corner[key] = w = corner.Count;
                return of[c] = w;
            }
            var used = new Dictionary<long, int>();
            long Key(int a, int b) { int u = Weld(a), w = Weld(b); return (u < w ? (long)u << 32 | (uint)w : (long)w << 32 | (uint)u) * Mix; }
            foreach (int[] f in _faces)
                for (int k = 0; k < f.Length; k++) { long key = Key(f[k], f[(k + 1) % f.Length]); used.TryGetValue(key, out int n); used[key] = n + 1; }
            _edgeAt = new Dictionary<int, List<int>>();
            for (int i = 0; i < _faces.Count; i++)
            {
                if (!_faceNear[i]) continue;
                int[] f = _faces[i];
                for (int k = 0; k < f.Length; k++)
                {
                    int a = f[k], b = f[(k + 1) % f.Length];
                    if (used[Key(a, b)] != 1) continue;
                    double ax = _v[3 * a], ay = _v[3 * a + 1], az = _v[3 * a + 2], dx = _v[3 * b] - ax, dy = _v[3 * b + 1] - ay, dz = _v[3 * b + 2] - az;
                    for (int sy = (int)(Math.Min(ay, ay + dy) / 4); sy <= (int)(Math.Max(ay, ay + dy) / 4); sy++)
                        for (int sx = (int)(Math.Min(ax, ax + dx) / 4); sx <= (int)(Math.Max(ax, ax + dx) / 4); sx++)
                        {
                            if (!_sideAt.TryGetValue(sy * 100000 + sx, out List<int> own)) _sideAt[sy * 100000 + sx] = own = new List<int>();
                            own.Add(_side.Count / 6);
                        }
                    foreach (double v in new[] { ax, ay, az, ax + dx, ay + dy, az + dz }) _side.Add((float)v);
                    int parts = Math.Max(1, (int)(Math.Sqrt(dx * dx + dy * dy + dz * dz) / 0.15));
                    for (int j = 0; j <= parts; j++)
                    {
                        double t = (double)j / parts, x = ax + dx * t, y = ay + dy * t;
                        int key = (int)(y / 4) * 100000 + (int)(x / 4);
                        if (!_edgeAt.TryGetValue(key, out List<int> l)) _edgeAt[key] = l = new List<int>();
                        l.Add(_edge.Count / 3);
                        _edge.Add((float)x); _edge.Add((float)y); _edge.Add((float)(az + dz * t));
                    }
                }
            }
        }

        private static readonly int[] StepX = { 1, 0, 1, 1, -1, 0, -1, -1 }, StepY = { 0, 1, 1, -1, 0, -1, -1, 1 };
        private int[] _link;                     // for each cell its neighbour in eight directions, -1 where there is none
        private readonly Dictionary<int, List<int>> _bridge = new Dictionary<int, List<int>>();

        /// <summary>So much higher or lower the next cell may lie, straight on and aslant: steeper than stairs is a wall.</summary>
        private static float Steepest(int k) => StepX[k] == 0 || StepY[k] == 0 ? 0.55f : 0.75f;

        private void Links()
        {
            _link = new int[8 * _n];
            for (int i = 0; i < _link.Length; i++) _link[i] = -1;
            for (int i = 0; i < _n; i++)
            {
                int ix = _cell[i] % _nx, iy = _cell[i] / _nx;
                for (int k = 0; k < 4; k++)
                {
                    int x = ix + StepX[k], y = iy + StepY[k];
                    if (x < 0 || y < 0 || x >= _nx || y >= _ny) continue;
                    int c = y * _nx + x, best = -1;
                    float most = Steepest(k);
                    for (int j = _first[c]; j < _first[c + 1]; j++) { float h = Math.Abs(_z[j] - _z[i]); if (h < most) { most = h; best = j; } }
                    if (best < 0) continue;
                    _link[8 * i + k] = best;
                    _link[8 * best + k + 4] = i;
                }
            }
        }

        /// <summary>How far each cell lies from the nearest edge: each hands the edge point it found on to its neighbours, the nearest first.</summary>
        private void Clear()
        {
            _clear = new float[_n];
            var edge = new int[_n];
            for (int i = 0; i < _n; i++) { _clear[i] = Most; edge[i] = -1; }
            var turn = new List<int>[(int)(Most / 0.05f) + 2];
            for (int i = 0; i < turn.Length; i++) turn[i] = new List<int>();
            void Offer(int i, int e)
            {
                float dx = X(i) - _edge[3 * e], dy = Y(i) - _edge[3 * e + 1], dz = (_z[i] - _edge[3 * e + 2]) * 0.6f, d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (d >= _clear[i]) return;
                _clear[i] = d; edge[i] = e;
                turn[(int)(d / 0.05f)].Add(i);
            }
            for (int e = 0; e < _edge.Count / 3; e++)
            {
                int ix = (int)((_edge[3 * e] - _x0) / Cell), iy = (int)((_edge[3 * e + 1] - _y0) / Cell);
                for (int y = Math.Max(0, iy - 1); y <= Math.Min(_ny - 1, iy + 1); y++)
                    for (int x = Math.Max(0, ix - 1); x <= Math.Min(_nx - 1, ix + 1); x++)
                        for (int j = _first[y * _nx + x]; j < _first[y * _nx + x + 1]; j++) if (Math.Abs(_z[j] - _edge[3 * e + 2]) < 1.6f) Offer(j, e);
            }
            for (int t = 0; t < turn.Length; t++)
                for (int q = 0; q < turn[t].Count; q++)
                {
                    int i = turn[t][q];
                    if ((int)(_clear[i] / 0.05f) != t) continue;
                    for (int k = 0; k < 8; k++) { int j = _link[8 * i + k]; if (j >= 0) Offer(j, edge[i]); }
                }
            // two cells that both touch an edge can lie on either side of a thin wall; but a slit in it, however narrow, lets men through
            for (int i = 0; i < _n; i++)
            {
                if (_clear[i] > 0.6f) continue;
                for (int k = 0; k < 8; k++) { int j = _link[8 * i + k]; if (j >= 0 && _clear[j] <= 0.6f && Between(i, j)) _link[8 * i + k] = -1; }
            }
        }

        /// <summary>Whether an edge of the ground runs between two neighbouring cells.</summary>
        private bool Between(int i, int j)
        {
            double ax = X(i), ay = Y(i), bx = X(j), by = Y(j), z = (_z[i] + _z[j]) / 2;
            for (int sy = (int)(Math.Min(ay, by) / 4); sy <= (int)(Math.Max(ay, by) / 4); sy++)
                for (int sx = (int)(Math.Min(ax, bx) / 4); sx <= (int)(Math.Max(ax, bx) / 4); sx++)
                {
                    if (!_sideAt.TryGetValue(sy * 100000 + sx, out List<int> l)) continue;
                    foreach (int e in l)
                    {
                        double cx = _side[6 * e], cy = _side[6 * e + 1], dx = _side[6 * e + 3], dy = _side[6 * e + 4];
                        double one = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax), two = (bx - ax) * (dy - ay) - (by - ay) * (dx - ax);
                        if (one > 0 == two > 0) continue;
                        double three = (dx - cx) * (ay - cy) - (dy - cy) * (ax - cx), four = (dx - cx) * (by - cy) - (dy - cy) * (bx - cx);
                        if (three > 0 == four > 0) continue;
                        double t = one / (one - two), h = _side[6 * e + 2] + (_side[6 * e + 5] - _side[6 * e + 2]) * t;
                        if (Math.Abs(h - z) < 1.2) return true;
                    }
                }
            return false;
        }

        /// <summary>Over a breach the ground is an island in the file; the game joins it to the field and the yard, and so do I.</summary>
        private void Join()
        {
            foreach (Section w in _sections)
            {
                if (!w.Breached) continue;
                List<int> over = Over(w);
                if (over.Count == 0) continue;
                var isle = new HashSet<int>(over);
                bool joined = false;
                foreach (int i in over) for (int k = 0; k < 8; k++) if (_link[8 * i + k] >= 0 && !isle.Contains(_link[8 * i + k])) joined = true;
                if (joined) continue;
                Axis(over, out double cx, out double cy, out double ux, out double uy);
                double low = double.MaxValue, high = double.MinValue;
                foreach (int i in over) { double t = (X(i) - cx) * ux + (Y(i) - cy) * uy; low = Math.Min(low, t); high = Math.Max(high, t); }
                foreach (int i in over)
                {
                    double t = (X(i) - cx) * ux + (Y(i) - cy) * uy;
                    if (t > low + 0.6 && t < high - 0.6) continue;
                    int to = -1; double best = 7;
                    foreach (int j in Within(X(i), Y(i), _z[i], 7, 6))
                    {
                        if (isle.Contains(j) || _clear[j] <= 0.3f || ((X(j) - cx) * ux + (Y(j) - cy) * uy - (low + high) / 2) * (t - (low + high) / 2) < 0) continue;
                        double dz = (_z[j] - _z[i]) / 2, d = Math.Sqrt(Math.Pow(Far(X(i), Y(i), X(j), Y(j)), 2) + dz * dz);
                        if (d < best) { best = d; to = j; }
                    }
                    if (to >= 0) { Bridge(i, to); Bridge(to, i); }
                }
            }
        }

        private void Bridge(int a, int b) { if (!_bridge.TryGetValue(a, out List<int> l)) _bridge[a] = l = new List<int>(); l.Add(b); }

        /// <summary>The cells over a section's rubble.</summary>
        private List<int> Over(Section w)
        {
            var l = new List<int>();
            for (int i = 0; i < _n; i++) if (w.Over.Contains(_group[i])) l.Add(i);
            return l;
        }

        private void Axis(List<int> l, out double cx, out double cy, out double ux, out double uy)
        {
            cx = cy = 0;
            foreach (int i in l) { cx += X(i) / l.Count; cy += Y(i) / l.Count; }
            double xx = 0, xy = 0, yy = 0;
            foreach (int i in l) { double a = X(i) - cx, b = Y(i) - cy; xx += a * a; xy += a * b; yy += b * b; }
            double t = 0.5 * Math.Atan2(2 * xy, xx - yy);
            ux = Math.Cos(t); uy = Math.Sin(t);
        }

        private List<int> Within(double x, double y, double z, double r, double dz)
        {
            var l = new List<int>();
            int x0 = Math.Max(0, (int)((x - r - _x0) / Cell)), x1 = Math.Min(_nx - 1, (int)((x + r - _x0) / Cell)), y0 = Math.Max(0, (int)((y - r - _y0) / Cell)), y1 = Math.Min(_ny - 1, (int)((y + r - _y0) / Cell));
            for (int iy = y0; iy <= y1; iy++)
                for (int ix = x0; ix <= x1; ix++)
                {
                    int c = iy * _nx + ix;
                    if (_first[c] == _first[c + 1]) continue;
                    double ax = _x0 + (ix + 0.5) * Cell - x, ay = _y0 + (iy + 0.5) * Cell - y;
                    if (ax * ax + ay * ay > r * r) continue;
                    for (int i = _first[c]; i < _first[c + 1]; i++) if (Math.Abs(_z[i] - z) < dz) l.Add(i);
                }
            return l;
        }

        // ---------------------------------------------------------------- heights, and what is wall walk

        private int _gx, _gy;                    // the coarse grid: cells of one metre
        private float[] _ground, _low;           // the bare ground's height, and the lowest ground men walk on there, else the bare ground
        private bool[] _wall, _rim;              // wall walk; and built ground that falls away on one side

        private int Metre(double x, double y) => Math.Max(0, Math.Min(_gy - 1, (int)(y - _y0))) * _gx + Math.Max(0, Math.Min(_gx - 1, (int)(x - _x0)));

        private void Heights(byte[] file, MapScene scene)
        {
            _gx = (int)(_nx * Cell) + 2; _gy = (int)(_ny * Cell) + 2;
            _ground = new float[_gx * _gy];
            MapHeights heights = null;
            try
            {
                if (file != null) heights = new MapHeights(file, scene);
                heights?.Need(_x0, _y0, _x0 + _gx, _y0 + _gy);
            }
            catch (Exception e) { heights = null; Faults.Add("terrain.bin: " + CastlePlaces.Why(e)); }
            if (heights == null) Faults.Add("without the heights, what is a wall is a guess");
            for (int y = 0, k = 0; y < _gy; y++) for (int x = 0; x < _gx; x++, k++) _ground[k] = (float)(heights?.At(_x0 + x + 0.5, _y0 + y + 0.5) ?? float.MaxValue);
            _low = (float[])_ground.Clone();
            var walked = new bool[_low.Length];
            for (int i = 0; i < _n; i++) { int m = Metre(X(i), Y(i)); if (!walked[m] || _z[i] < _low[m]) _low[m] = _z[i]; walked[m] = true; }
            _wall = new bool[_n]; _rim = new bool[_n];
            var far = new[] { 2.0, 3.5, 5.0, 7.0 };
            for (int i = 0; i < _n; i++)
            {
                if (!Inside(i) || _clear[i] >= 6) continue;
                float bare = _ground[Metre(X(i), Y(i))];
                if (bare < float.MaxValue && _z[i] - bare < 0.6) continue;      // a cliff's edge, not something built; a wall along a ridge can stand on less than a metre
                for (int k = 0; k < 4 && !_wall[i]; k++)
                {
                    double n = k < 2 ? 1 : 0.7071;
                    bool one = false, other = false;
                    foreach (double r in far)
                    {
                        one |= _low[Metre(X(i) + StepX[k] * n * r, Y(i) + StepY[k] * n * r)] < _z[i] - 3;
                        other |= _low[Metre(X(i) - StepX[k] * n * r, Y(i) - StepY[k] * n * r)] < _z[i] - 3;
                    }
                    _wall[i] = one && other;     // it falls away on both sides; on a terrace it does on one
                    _rim[i] |= one || other;
                }
            }
        }

        // ---------------------------------------------------------------- ways

        /// <summary>Walking distances from some cells, as far as asked. One set is kept; the next call begins a new one.</summary>
        private sealed class Ways
        {
            internal readonly float[] Metres;
            private readonly int[] _stamp;
            private int _now;
            internal readonly List<int> Reached = new List<int>();
            private readonly List<List<int>> _turn = new List<List<int>>();
            private int _at, _waiting;
            private const float Wide = 0.25f;

            internal Ways(int n) { Metres = new float[n]; _stamp = new int[n]; }
            internal bool Has(int i) => _stamp[i] == _now;
            internal bool Empty => _waiting == 0;
            internal double Front => _at * (double)Wide;

            internal void Begin() { _now++; Reached.Clear(); foreach (List<int> l in _turn) l.Clear(); _at = 0; _waiting = 0; }

            internal void Offer(int i, float m)
            {
                if (_stamp[i] == _now) { if (m >= Metres[i] - 1e-4f) return; }
                else { _stamp[i] = _now; Reached.Add(i); }
                Metres[i] = m;
                int t = Math.Max(_at, (int)(m / Wide));
                while (_turn.Count <= t) _turn.Add(new List<int>());
                _turn[t].Add(i);
                _waiting++;
            }

            /// <summary>The next ring of cells, nearest first; each may offer its neighbours meanwhile.</summary>
            internal void Ring(Action<int, float> each)
            {
                if (_at >= _turn.Count) { _waiting = 0; return; }
                List<int> l = _turn[_at];
                for (int q = 0; q < l.Count; q++) { _waiting--; if ((int)(Metres[l[q]] / Wide) == _at) each(l[q], Metres[l[q]]); }
                l.Clear();
                _at++;
            }
        }

        private Ways _one, _two;
        private int[] _shut;                     // cells nobody may pass while a place is judged
        private int _shutNow;

        private void Pass(Ways w, double most)
        {
            w.Ring((i, m) =>
            {
                if (m > most) return;
                for (int k = 0; k < 8; k++)
                {
                    int j = _link[8 * i + k];
                    if (j < 0 || _shut[j] == _shutNow) continue;
                    float dz = _z[j] - _z[i], flat = k == 0 || k == 1 || k == 4 || k == 5 ? Cell * Cell : 2 * Cell * Cell;
                    w.Offer(j, m + (float)Math.Sqrt(flat + dz * dz));
                }
                if (_bridge.Count > 0 && _bridge.TryGetValue(i, out List<int> over)) foreach (int j in over) if (_shut[j] != _shutNow) w.Offer(j, m + (float)Far(X(i), Y(i), X(j), Y(j)));
            });
        }

        private void Spread(Ways w, int from, double most) { w.Begin(); w.Offer(from, 0); while (!w.Empty && w.Front <= most) Pass(w, most); }

        /// <summary>The way from one cell to another past what is shut, up to FarRound; -1 when there is none. From both ends at once: a dead end is soon known.</summary>
        private double Way(int a, int b)
        {
            _one.Begin(); _two.Begin(); _one.Offer(a, 0); _two.Offer(b, 0);
            double best = double.MaxValue;
            int one = 0, two = 0;
            while (_one.Front + _two.Front <= Math.Min(best, FarRound) && !_one.Empty && !_two.Empty)
            {
                Pass(_one, FarRound); Pass(_two, FarRound);
                for (; one < _one.Reached.Count; one++) { int i = _one.Reached[one]; if (_two.Has(i)) best = Math.Min(best, _one.Metres[i] + _two.Metres[i]); }
                for (; two < _two.Reached.Count; two++) { int i = _two.Reached[two]; if (_one.Has(i)) best = Math.Min(best, _one.Metres[i] + _two.Metres[i]); }
            }
            return best <= FarRound ? best : -1;
        }

        private float[] _field;                  // metres to walk from the open field, gates open

        private void FromField()
        {
            _one = new Ways(_n); _two = new Ways(_n);
            _shut = new int[_n]; _shutNow = 1;
            _field = new float[_n];
            for (int i = 0; i < _n; i++) _field[i] = float.MaxValue;
            var seen = new bool[_n];
            var part = new List<int>();
            _two.Begin();
            for (int s = 0; s < _n; s++)
            {
                if (seen[s] || Inside(s)) continue;
                part.Clear(); part.Add(s); seen[s] = true;
                for (int q = 0; q < part.Count; q++) for (int k = 0; k < 8; k++) { int j = _link[8 * part[q] + k]; if (j >= 0 && !seen[j] && !Inside(j)) { seen[j] = true; part.Add(j); } }
                if (part.Count * Cell * Cell >= 500) foreach (int i in part) _two.Offer(i, 0);
            }
            while (!_two.Empty) Pass(_two, 1000);
            foreach (int i in _two.Reached) _field[i] = _two.Metres[i];
        }

        // ---------------------------------------------------------------- narrow places

        /// <summary>The narrowest line across the ground through a point: how wide, its middle, the direction through it and its two ends.</summary>
        private Spot Across(double x, double y, double z, double reach)
        {
            const int turns = 72;
            var far = new double[turns];
            for (int k = 0; k < turns; k++) far[k] = 99;
            int seen = 0;
            for (int b = (int)((y - reach) / 4); b <= (int)((y + reach) / 4); b++)
                for (int a = (int)((x - reach) / 4); a <= (int)((x + reach) / 4); a++)
                {
                    if (!_edgeAt.TryGetValue(b * 100000 + a, out List<int> l)) continue;
                    foreach (int e in l)
                    {
                        double dx = _edge[3 * e] - x, dy = _edge[3 * e + 1] - y, d = Math.Sqrt(dx * dx + dy * dy);
                        if (d > reach || Math.Abs(_edge[3 * e + 2] - z) >= 1.6) continue;
                        seen++;
                        int k = (int)((Math.Atan2(dy, dx) + Math.PI) / (2 * Math.PI) * turns) % turns;
                        if (d < far[k]) far[k] = d;
                    }
                }
            if (seen < 4) return null;
            int best = 0; double w = double.MaxValue;
            for (int k = 0; k < turns / 2; k++) if (far[k] + far[k + turns / 2] < w) { w = far[k] + far[k + turns / 2]; best = k; }
            if (w > 2 * reach) return null;          // open ground
            double turn = -Math.PI + (best + 0.5) * 2 * Math.PI / turns, ux = Math.Cos(turn), uy = Math.Sin(turn), off = (far[best] - far[best + turns / 2]) / 2, mx = x + ux * off, my = y + uy * off;
            return new Spot { W = w, X = mx, Y = my, Z = z, Dx = -uy, Dy = ux, Ends = new[] { mx + ux * w / 2, my + uy * w / 2, mx - ux * w / 2, my - uy * w / 2 } };
        }

        private Spot Across(int i, double reach) { Spot s = Across(X(i), Y(i), _z[i], reach); if (s != null) s.At = i; return s; }

        private void Gates()
        {
            foreach (Thing g in _gates)
            {
                double fx = -Math.Sin(g.Yaw), fy = Math.Cos(g.Yaw);
                Spot best = null;
                List<int> round = Within(g.X, g.Y, g.Z, 4, 2.5);
                for (int step = -5; step <= 5; step++)       // along the passage from 2 m before the leaf to 2 m behind it
                {
                    int widest = -1;
                    foreach (int i in round)
                    {
                        double dx = X(i) - g.X, dy = Y(i) - g.Y;
                        if (Math.Abs(dx * fx + dy * fy - 0.4 * step) < 0.25 && Math.Abs(dx * fy - dy * fx) < 1.5 && _clear[i] > 0.4f && (widest < 0 || _clear[i] > _clear[widest])) widest = i;
                    }
                    Spot s = widest < 0 ? null : Across(widest, 9);
                    if (s != null && Math.Abs(s.Dx * fx + s.Dy * fy) > 0.7 && (best == null || s.W < best.W)) best = s;
                }
                if (best == null) continue;
                foreach (Spot o in _spots) if (Far(o.X, o.Y, best.X, best.Y) < 2) { best = null; break; }      // two leaves in one passage
                if (best == null) continue;
                best.Kind = "gate";
                best.Side = GateSide;
                best.Name = g.Tags.Contains("inner_gate") ? "inner gate" : g.Tags.Contains("outer_gate") ? "outer gate" : g.Prefab.Contains("gate_inner") ? "inner gate" : g.Prefab.Contains("gate_outer") ? "outer gate" : "gate";
                _spots.Add(best);
            }
        }

        private void Breaches()
        {
            foreach (Section w in _sections)
            {
                if (!w.Breached) continue;
                List<int> over = Over(w);
                if (over.Count == 0) { Faults.Add("the breach on the " + w.Side + " has no ground in the file"); continue; }
                Axis(over, out double cx, out double cy, out _, out _);
                int at = -1; double near = double.MaxValue;
                foreach (int i in over)
                {
                    bool ridge = true;
                    for (int k = 0; k < 8; k++) if (_link[8 * i + k] >= 0 && _clear[_link[8 * i + k]] > _clear[i] + 0.03f) ridge = false;
                    double d = Far(X(i), Y(i), cx, cy) + (ridge ? 0 : 100);
                    if (d < near) { near = d; at = i; }
                }
                Spot s = Across(at, 12);
                if (s == null) continue;
                s.Kind = "breach"; s.Name = w.Side + " breach"; s.Side = w.Side;
                _spots.Add(s);
            }
        }

        /// <summary>
        /// Areas grow from their widest spots outwards; a cell where two of them meet lies on a narrow line between them. Niches, and necks nearly as wide
        /// as what lies behind them, are swallowed.
        /// </summary>
        private void Narrow()
        {
            var order = new long[_n];
            for (int i = 0; i < _n; i++) order[i] = (long)((Most - _clear[i]) * 100000) << 32 | (uint)i;
            Array.Sort(order);
            var area = new int[_n];
            for (int i = 0; i < _n; i++) area[i] = -1;
            var into = new List<int>(); var widest = new List<float>(); var size = new List<int>();
            int Find(int a) { while (into[a] != a) { into[a] = into[into[a]]; a = into[a]; } return a; }
            var meets = new List<int>();
            var by = new List<int>();
            foreach (long o in order)
            {
                int i = (int)(uint)o; float c = _clear[i];
                if (c < 0.38f) break;
                by.Clear();
                for (int k = 0; k < 8; k++) { int j = _link[8 * i + k]; if (j >= 0 && area[j] >= 0) { int a = Find(area[j]); if (!by.Contains(a)) by.Add(a); } }
                if (_bridge.TryGetValue(i, out List<int> over)) foreach (int j in over) if (area[j] >= 0) { int a = Find(area[j]); if (!by.Contains(a)) by.Add(a); }
                if (by.Count == 0) { area[i] = into.Count; into.Add(into.Count); widest.Add(c); size.Add(1); continue; }
                int main = by[0];
                foreach (int a in by) if (widest[a] > widest[main] || widest[a] == widest[main] && size[a] > size[main]) main = a;
                area[i] = main; size[main]++;
                foreach (int a in by)
                {
                    int p = Find(area[i]), q = Find(a);
                    if (p == q) continue;
                    int less = widest[q] <= widest[p] ? q : p;
                    if (c > 0.72f * widest[less] || size[less] * Cell * Cell < 4 || 2 * c > 14) { if (widest[q] > widest[p]) { int t = p; p = q; q = t; } into[q] = p; size[p] += size[q]; }
                    else meets.Add(i);
                }
            }
            // the cells where two areas meet lie in lines from edge to edge; the first found of each line is its middle, and there the line is measured
            int mains = _spots.Count;
            var line = new int[_n];
            var narrow = new List<Spot>();
            int lines = 0;
            foreach (int i in meets)
            {
                for (int y = _cell[i] / _nx - 2; y <= _cell[i] / _nx + 2 && line[i] == 0; y++)
                    for (int x = _cell[i] % _nx - 2; x <= _cell[i] % _nx + 2 && line[i] == 0; x++)
                        if (x >= 0 && y >= 0 && x < _nx && y < _ny)
                            for (int j = _first[y * _nx + x]; j < _first[y * _nx + x + 1]; j++) if (line[j] > 0 && Math.Abs(_z[j] - _z[i]) < 1.5f) line[i] = line[j];
                if (line[i] > 0) continue;
                line[i] = ++lines;
                if (MainAway(X(i), Y(i), mains) > Near) continue;
                Spot s = Across(i, 16);
                if (s != null && s.W <= Widest) narrow.Add(s);
            }
            narrow.Sort((a, b) => a.W != b.W ? a.W.CompareTo(b.W) : a.At.CompareTo(b.At));
            _spots.AddRange(narrow);
        }

        /// <summary>Metres to the nearest gate or breach; with none of them, to what the game names or the file holds.</summary>
        private double MainAway(double x, double y, int mains)
        {
            double d = double.MaxValue;
            for (int i = 0; i < mains && i < _spots.Count; i++) d = Math.Min(d, Far(x, y, _spots[i].X, _spots[i].Y));
            if (mains == 0) foreach (double[] m in _mains) d = Math.Min(d, Far(x, y, m[0], m[1]));
            return d == double.MaxValue ? 0 : d;
        }

        /// <summary>What lies on either side of each narrow place, whether there is a way round, and whether it is worth telling.</summary>
        private void Judge()
        {
            int mains = 0;
            while (mains < _spots.Count && _spots[mains].Kind != null) mains++;
            foreach (Spot s in _spots)
            {
                Time();
                bool beside = false;        // of several beside each other the narrowest stays, if it is worth telling itself
                if (s.Kind == null) foreach (Spot o in _spots) if (o.Rooms != null && Far(s.X, s.Y, o.X, o.Y) < 6 && Math.Abs(s.Z - o.Z) < 2) { beside = true; break; }
                if (beside) continue;
                s.Main = MainAway(s.X, s.Y, mains);
                // the passage and its two sides are what one reaches from its middle: beside a stair along a wall runs the wall walk, near on the map and yet elsewhere
                _shutNow++;
                double reach = s.Kind == "breach" ? 9 : 5;
                Spread(_one, s.At, reach);
                double[] best = { double.MaxValue, double.MaxValue };
                var across = new List<int>();
                foreach (int i in _one.Reached)
                {
                    double dx = X(i) - s.X, dy = Y(i) - s.Y, on = dx * s.Dx + dy * s.Dy, off = Math.Abs(dx * s.Dy - dy * s.Dx), m = _one.Metres[i];
                    if (Math.Abs(on) < 0.65) { if (m <= s.W / 2 + 1.6) across.Add(i); continue; }
                    if (_clear[i] <= 0.3f || m > reach) continue;
                    int side = on > 0 ? 0 : 1;
                    double d = Math.Abs(m - 3) + off / 2;
                    if (d < best[side]) { best[side] = d; s.Out[side] = i; }
                }
                foreach (int i in across) _shut[i] = _shutNow;
                if (s.Out[0] < 0 || s.Out[1] < 0) continue;
                s.Round = Way(s.Out[0], s.Out[1]);
                if (s.Kind == null && s.Round >= 0 && s.Round < WayRound) continue;     // one walks round it: a pillar, a cart
                var rooms = new Room[2];
                for (int side = 0; side < 2; side++) rooms[side] = Beyond(s.Out[side], s.Kind != null);
                double u = Math.Max(1, Far(X(s.Out[0]), Y(s.Out[0]), X(s.Out[1]), Y(s.Out[1])));
                s.Slope = Math.Abs(_z[s.Out[0]] - _z[s.Out[1]]) / u;
                if (s.Kind == null)
                {
                    if (Math.Min(rooms[0].Area, rooms[1].Area) < 40) continue;      // a niche or a tower's stub: nobody has to go there
                    if (rooms[0].Word == "the field" && rooms[1].Word == "the field" && (s.Round >= 0 || s.Main > 60 || Math.Min(rooms[0].Area, rooms[1].Area) < 60)) continue;   // out there only the road to a gate counts
                    s.Kind = s.Slope > 0.3 || Math.Abs(rooms[0].Z - rooms[1].Z) > 3 ? "stairs" : rooms[0].Word == "the wall walk" && rooms[1].Word == "the wall walk" ? "wall walk narrows" : "passage";
                }
                float a = _field[s.Out[0]], b = _field[s.Out[1]];
                s.Foe = a < b ? 0 : b < a ? 1 : rooms[0].Inside <= rooms[1].Inside ? 0 : 1;
                Plug(s);
                s.Rooms = rooms;
            }
        }

        private Room Beyond(int from, bool cells)
        {
            Spread(_one, from, 28);
            var r = new Room { Cells = new List<int>() };
            var z = new List<float>(); var wide = new List<float>();
            int inside = 0, wall = 0, all = 0;
            foreach (int i in _one.Reached) if (_one.Metres[i] < 22) all++;
            for (int less = 5; less >= 0 && z.Count == 0; less -= 5)
                foreach (int i in _one.Reached)
                {
                    float m = _one.Metres[i];
                    if (cells && less == 5 && m <= 28 && !_wall[i] && _clear[i] > 0.4f) r.Cells.Add(i);
                    if (m >= 22 || m <= less && less > 0) continue;
                    z.Add(_z[i]); wide.Add(2 * _clear[i]);
                    if (Inside(i)) inside++;
                    if (_wall[i]) wall++;
                }
            if (z.Count == 0) { z.Add(_z[from]); wide.Add(2 * _clear[from]); }
            z.Sort(); wide.Sort();
            r.Inside = (double)inside / z.Count; r.Wall = (double)wall / z.Count; r.Z = z[z.Count / 2]; r.Width = wide[wide.Count / 2]; r.Area = all * Cell * Cell;
            r.Word = r.Inside < 0.4 ? "the field" : r.Wall > 0.5 && r.Width < 6 ? "the wall walk" : r.Width > 5 ? "the yard" : "a lane";
            return r;
        }

        // ---------------------------------------------------------------- men in ranks

        /// <summary>The ground under a point, of the storeys within 2.5 m the nearest: its height and its group's last digit.</summary>
        private bool Stand(double x, double y, double near, out double z, out int digit)
        {
            z = 0; digit = -1;
            if (!_faceAt.TryGetValue((int)(y / 4) * 100000 + (int)(x / 4), out List<int> l)) return false;
            double best = 2.5;
            foreach (int i in l)
            {
                int[] f = _faces[i];
                for (int half = 0; half < f.Length - 2; half++)
                {
                    int a = 3 * f[0], b = 3 * f[half + 1], c = 3 * f[half + 2];
                    double area = ((double)_v[b] - _v[a]) * (_v[c + 1] - _v[a + 1]) - ((double)_v[b + 1] - _v[a + 1]) * (_v[c] - _v[a]);
                    if (!(Math.Abs(area) > 1e-9)) continue;
                    double p = ((_v[b] - x) * (_v[c + 1] - y) - (_v[b + 1] - y) * (_v[c] - x)) / area, q = ((_v[c] - x) * (_v[a + 1] - y) - (_v[c + 1] - y) * (_v[a] - x)) / area, r = 1 - p - q;
                    if (p < -1e-6 || q < -1e-6 || r < -1e-6) continue;
                    double h = p * _v[a + 2] + q * _v[b + 2] + r * _v[c + 2], d = Math.Abs(h - near);
                    if (d < best) { best = d; z = h; digit = Digit(_faceGroup[i]); }
                }
            }
            return digit >= 0;
        }

        /// <summary>
        /// The places a formation gets, as the game deals them: a file every so far, each second rank half a file to the right, a place only where its middle lies on
        /// ground whose group ends in the same digit as that of the order's own point. After three ranks without any the game gives no more. Checked against four
        /// recorded storms: the ranks come out right.
        /// </summary>
        private List<bool[]> Ranks(double x, double y, double z, int digit, double fx, double fy, int files, double file, int most)
        {
            var rows = new List<bool[]>();
            var under = new double[files];
            for (int f = 0; f < files; f++) under[f] = z;
            for (int r = 0, empty = 0; r < most && empty < 3; r++)
            {
                var row = new bool[files];
                bool any = false;
                for (int f = 0; f < files; f++)
                {
                    double side = (f - (files - 1) / 2.0 + (r % 2 == 1 ? 0.5 : 0)) * file, px = x + fy * side - fx * r * Man, py = y - fx * side - fy * r * Man;
                    if (!Stand(px, py, under[f], out double h, out int d) && !Stand(px, py, under[files / 2], out h, out d)) continue;
                    under[f] = h;
                    row[f] = d == digit;
                    any |= row[f];
                }
                empty = any ? 0 : empty + 1;
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>
        /// Where a shield wall closes the place: from its narrow line inwards, the first point where no gap is left in the two front ranks and three ranks and more
        /// find ground. A gate's own strip is no such point, its ground has another digit; and a breach is held from a metre behind it, for its opening is wider
        /// than the ground in it.
        /// </summary>
        private void Plug(Spot s)
        {
            double sign = s.Foe == 0 ? 1 : -1, fx = s.Dx * sign, fy = s.Dy * sign;
            s.Px = s.X; s.Py = s.Y; s.Pz = s.Z;
            int least = (int)(s.W / Man) + 1;
            foreach (double back in new[] { 0.0, 1, 2, 3, 4, 5, 6, 8 })
            {
                if (back == 0 && s.Kind == "breach") continue;
                double x = s.X - fx * back, y = s.Y - fy * back;
                if (!Stand(x, y, s.Z, out double z, out int digit)) continue;
                double beside = s.W / 2 + (back == 0 ? 0.4 : 1.6);
                var free = new List<double>();
                for (double t = -beside; t <= beside; t += 0.1) if (Stand(x + fy * t, y - fx * t, z, out double h, out int d) && d == digit && Math.Abs(h - z) < 1.2) free.Add(t);
                for (int files = least; files <= least + 4; files++)
                {
                    List<bool[]> rows = Ranks(x, y, z, digit, fx, fy, files, Man, files + 6);
                    double gap = 0;
                    foreach (double t in free)
                    {
                        double near = 9;
                        for (int r = 0; r < 2 && r < rows.Count; r++) for (int f = 0; f < files; f++) if (rows[r][f]) near = Math.Min(near, Math.Abs(t - (f - (files - 1) / 2.0 + (r == 1 ? 0.5 : 0)) * Man));
                        gap = Math.Max(gap, near);
                    }
                    if (free.Count == 0 || gap > Gap) continue;
                    int places = 0;
                    foreach (bool[] row in rows) foreach (bool one in row) if (one) places++;
                    int men = Math.Min(places, (files + 1) * (files + 1) - 1);        // with more the game makes the front wider by itself
                    if (places >= 2 * files && men > s.Men) { s.Men = men; s.Files = files; s.Px = x; s.Py = y; s.Pz = z; }      // one rank closes nothing
                    break;
                }
                if (s.Files > 0 && s.Men >= Math.Min(3 * s.Files, (s.Files + 1) * (s.Files + 1) - 1)) break;
            }
            int wide = Math.Max(1, s.Files > 0 ? s.Files : least), deep = 0;
            if (Stand(s.Px, s.Py, s.Pz, out double pz, out int own))
                foreach (bool[] row in Ranks(s.Px, s.Py, pz, own, fx, fy, wide, Man, 39))
                {
                    int on = 0;
                    foreach (bool one in row) if (one) on++;
                    if (2 * on < wide) break;
                    deep++;
                }
            s.Deep = deep * Man;
        }

        // ---------------------------------------------------------------- the wall walk

        /// <summary>The middle of the wall walk, a point every three metres, joined into straight and level stretches.</summary>
        private void Walk()
        {
            var ridge = new List<int>();
            for (int i = 0; i < _n; i++)
            {
                if (!_wall[i] && !(_rim[i] && _clear[i] <= 2.2f) || _clear[i] <= 0.5f) continue;        // narrow, a walk above the field is wall walk too when a terrace lies behind it
                int wider = 0;
                for (int k = 0; k < 8; k++) if (_link[8 * i + k] >= 0 && _clear[_link[8 * i + k]] > _clear[i] + 0.02f) wider++;
                if (wider <= 2) ridge.Add(i);
            }
            ridge.Sort((a, b) => _clear[a] != _clear[b] ? _clear[b].CompareTo(_clear[a]) : a.CompareTo(b));
            const double step = 3;
            var at = new Dictionary<int, List<int>>();
            var points = new List<Spot>();
            foreach (int i in ridge)
            {
                if (MainAway(X(i), Y(i), Mains) > NearWall) continue;
                int kx = (int)(X(i) / step), ky = (int)(Y(i) / step);
                bool near = false;
                for (int a = -1; a <= 1 && !near; a++) for (int b = -1; b <= 1 && !near; b++)
                    if (at.TryGetValue((ky + b) * 100000 + kx + a, out List<int> l)) foreach (int j in l) if (Far(X(i), Y(i), X(j), Y(j)) < step && Math.Abs(_z[i] - _z[j]) < step) near = true;
                if (near) continue;
                Spot s = Across(i, 10);
                if (s == null) continue;
                if (!at.TryGetValue(ky * 100000 + kx, out List<int> own)) at[ky * 100000 + kx] = own = new List<int>();
                own.Add(i);
                points.Add(s);
            }
            Time();
            var joined = new List<int>[points.Count];
            for (int i = 0; i < points.Count; i++) joined[i] = new List<int>();
            for (int i = 0; i < points.Count; i++)
                for (int j = i + 1; j < points.Count; j++)
                {
                    Spot a = points[i], b = points[j];
                    double d = Far(a.X, a.Y, b.X, b.Y), dz = Math.Abs(a.Z - b.Z);
                    if (d < 0.5 || d > step * 2.1 || dz > 0.2 * d + 0.3) continue;
                    double ux = (b.X - a.X) / d, uy = (b.Y - a.Y) / d;
                    if (Math.Abs(ux * a.Dx + uy * a.Dy) > 0.82 && Math.Abs(ux * b.Dx + uy * b.Dy) > 0.82) { joined[i].Add(j); joined[j].Add(i); }
                }
            var starts = new List<int>();
            for (int i = 0; i < points.Count; i++) starts.Add(i);
            starts.Sort((a, b) => joined[a].Count != joined[b].Count ? joined[a].Count.CompareTo(joined[b].Count) : a.CompareTo(b));
            var used = new bool[points.Count];
            foreach (int start in starts)
            {
                if (used[start]) continue;
                used[start] = true;
                var chain = new List<int> { start };
                for (int end = 0; end < 2; end++, chain.Reverse())
                    while (true)
                    {
                        Spot last = points[chain[chain.Count - 1]], first = points[chain[0]];
                        double rx = last.X - first.X, ry = last.Y - first.Y, r = Math.Sqrt(rx * rx + ry * ry), best = 0.93;
                        int next = -1;
                        foreach (int j in joined[chain[chain.Count - 1]])
                        {
                            if (used[j]) continue;
                            double dx = points[j].X - last.X, dy = points[j].Y - last.Y, d = Math.Sqrt(dx * dx + dy * dy);
                            double same = r < 1e-6 ? Math.Abs(dx * last.Dx + dy * last.Dy) / d : (dx * rx + dy * ry) / d / r;
                            if (same > best) { best = same; next = j; }
                        }
                        if (next < 0) break;
                        used[next] = true;
                        chain.Add(next);
                    }
                Keep(points, chain, step);
            }
        }

        private int Mains { get { int n = 0; while (n < _spots.Count && (_spots[n].Kind == "gate" || _spots[n].Kind == "breach")) n++; return n; } }

        private void Keep(List<Spot> points, List<int> chain, double step)
        {
            Spot a = points[chain[0]], b = points[chain[chain.Count - 1]], m = points[chain[chain.Count / 2]];
            double d = Far(a.X, a.Y, b.X, b.Y);
            if (d + step < 6) return;
            var w = new Stretch { Ax = a.X, Ay = a.Y, Bx = b.X, By = b.Y, Length = d + step };
            var across = new List<double>();
            foreach (int i in chain) { w.Points.Add(points[i].At); across.Add(points[i].W); }
            across.Sort();
            w.Across = across[across.Count / 2];
            if (w.Across > 7.5 || Math.Abs(a.Z - b.Z) > 0.15 * d + 0.5) return;       // a terrace, a ramp
            double ux = (b.X - a.X) / d, uy = (b.Y - a.Y) / d, off = (m.X - a.X) * uy - (m.Y - a.Y) * ux;
            w.X = (a.X + b.X) / 2 + uy * off; w.Y = (a.Y + b.Y) / 2 - ux * off;
            if (!Stand(w.X, w.Y, m.Z, out double z, out int digit)) { w.X = m.X; w.Y = m.Y; if (!Stand(w.X, w.Y, m.Z, out z, out digit)) return; }
            w.Z = z;
            w.Main = Math.Min(MainAway(a.X, a.Y, Mains), Math.Min(MainAway(b.X, b.Y, Mains), MainAway(w.X, w.Y, Mains)));
            // outwards is where the field lies below; with no field in sight, away from the middle of the castle
            double[] field = { 99, 99 };
            for (int side = 0; side < 2; side++)
                for (double t = w.Across / 2 + 1; t < 40 && field[side] == 99; t++)
                {
                    double sign = side == 0 ? 1 : -1, x = w.X + sign * uy * t, y = w.Y - sign * ux * t;
                    int ix = (int)((x - _x0) / Cell), iy = (int)((y - _y0) / Cell);
                    if (ix < 0 || iy < 0 || ix >= _nx || iy >= _ny) break;
                    for (int i = _first[iy * _nx + ix]; i < _first[iy * _nx + ix + 1]; i++) if (_z[i] < z - 2 && !Inside(i)) field[side] = t;
                }
            if (field[0] == field[1]) { Middle(out double cx, out double cy); field[(w.X - cx) * uy - (w.Y - cy) * ux > 0 ? 0 : 1] = 0; }
            double o = field[0] <= field[1] ? 1 : -1;
            w.Ox = o * uy; w.Oy = -o * ux;
            w.Below = z - _low[Metre(w.X + w.Ox * (w.Across / 2 + 2.5), w.Y + w.Oy * (w.Across / 2 + 2.5))];
            foreach (bool on in Ranks(w.X, w.Y, z, digit, w.Ox, w.Oy, Math.Max(1, (int)(w.Length / InLine) + 1), InLine, 1)[0]) if (on) w.Line++;
            if (w.Line > 0) _stretches.Add(w);
        }

        private double _cx = double.NaN, _cy;
        private void Middle(out double x, out double y)
        {
            if (double.IsNaN(_cx))
            {
                double a = 0, b = 0; int n = 0;
                for (int i = 0; i < _n; i++) if (Inside(i)) { a += X(i); b += Y(i); n++; }
                _cx = n > 0 ? a / n : 0; _cy = n > 0 ? b / n : 0;
            }
            x = _cx; y = _cy;
        }

        // ---------------------------------------------------------------- the words

        private static string At(string side) => side == "left" ? "on the left" : side == "right" ? "on the right" : side == "middle" ? "in the middle" : "far back";

        /// <summary>left, middle or right by the nearest piece that has a side; far when none lies within 45 m.</summary>
        private string SideOf(double x, double y)
        {
            string side = null; double best = 45;
            bool told = false;
            foreach (Mark k in _known) if (!string.IsNullOrEmpty(k.Side)) { told = true; double d = Far(x, y, k.X, k.Y); if (d < best) { best = d; side = k.Side; } }
            if (!told)
            {
                foreach (Section w in _sections) { double d = Far(x, y, w.X, w.Y); if (d < best) { best = d; side = w.Side; } }
                foreach (Thing g in _gates) { double d = Far(x, y, g.X, g.Y); if (d < best) { best = d; side = GateSide; } }
            }
            return side ?? "far";
        }

        /// <summary>The side the gate is on: what the game says of it, else the one that has no wall section of its own to storm, else the middle.</summary>
        private string GateSide
        {
            get
            {
                foreach (Mark k in _known) if (!string.IsNullOrEmpty(k.Side) && Says(k.Name, "gate") && !Says(k.Name, "wall")) return k.Side;
                foreach (string side in new[] { "middle", "left", "right" }) if (!_sections.Exists(w => w.Side == side)) return side;
                return "middle";
            }
        }

        /// <summary>The game's own name for what stands here, once.</summary>
        private string Known(Func<Mark, double> away, double most)
        {
            Mark best = null;
            foreach (Mark k in _known) { if (k.Taken) continue; double d = away(k); if (d < most) { most = d; best = k; } }
            if (best == null) return null;
            best.Taken = true;
            return best.Name;
        }

        private static bool Says(string text, string word) => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;

        internal List<CastlePlace> Told(int most)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Mark k in _known) names.Add(k.Name);
            var spots = new List<Spot>();
            foreach (Spot s in _spots) if (s.Rooms != null) spots.Add(s);
            double level = double.NaN; string over = null;
            foreach (Spot s in spots)
            {
                if (s.Kind != "gate" && s.Kind != "breach") continue;
                string own = s.Kind == "gate" ? Known(k => Says(k.Name, "gate") && !Says(k.Name, "wall") ? Far(s.X, s.Y, k.X, k.Y) + (Says(k.Name, s.Name) ? 0 : 6) : 999, 18)
                    : Known(k => k.Side == s.Side && Says(k.Name, "wall") ? Far(s.X, s.Y, k.X, k.Y) : 999, 40);
                s.Name = own ?? Free(names, s.Name);
                if (double.IsNaN(level) || s.Kind == "gate" && over != "the gate") { level = s.Z; over = s.Kind == "gate" ? "the gate" : "the breach"; }
            }
            foreach (Spot s in spots) if (s.Kind != "gate" && s.Kind != "breach") s.Side = SideOf(s.X, s.Y);
            // ground with a drop beside it that is no wall: a ledge in the yard, a lane's edge
            _stretches.RemoveAll(w => w.Below < 1);
            foreach (Stretch w in _stretches)
            {
                w.Side = SideOf(w.X, w.Y);
                w.Name = Known(k => Says(k.Name, "wall") && (double.IsNaN(k.Z) || Math.Abs(k.Z - w.Z) < 3) ? Beside(w, k.X, k.Y) : 999, 5);
            }
            // the nearest first in each kind, a share of the room for each kind, and what is left to whatever lies nearest
            var picked = new List<object>();
            var rest = new List<KeyValuePair<double, object>>();
            foreach (Spot s in spots) if (s.Kind == "gate" || s.Kind == "breach") picked.Add(s);
            int room = Math.Max(0, most - picked.Count);
            void Take(string kind, double share)
            {
                var l = new List<KeyValuePair<double, object>>();
                foreach (Spot s in spots) if (s.Kind == kind) l.Add(new KeyValuePair<double, object>(s.Main + (kind == "wall walk narrows" ? 60 : 0), s));
                if (kind == "wall stretch") foreach (Stretch w in _stretches) l.Add(new KeyValuePair<double, object>(w.Name != null ? -100 : w.Main - Math.Min(20, w.Length), w));
                l.Sort((a, b) => a.Key.CompareTo(b.Key));
                for (int i = 1; i < l.Count; i++)       // a tower's top is cut into several short stretches: one of them is enough
                    for (int j = 0; j < i; j++)
                        if (l[i].Value is Stretch b && b.Name == null && b.Length < 12 && l[j].Value is Stretch a && Math.Abs(a.Z - b.Z) < 2 && Beside(a, b.X, b.Y) < 7
                            || l[i].Value is Stretch c && c.Name == null && c.Length < 8 && l[j].Value is Stretch d && Math.Abs(c.Z - d.Z) >= 2 && Far(c.X, c.Y, d.X, d.Y) < 9 && (d.Length < 8 || c.Z > d.Z + 4)) { l.RemoveAt(i--); break; }        // nor its floors one above the other
                int own = (int)(room * share);
                for (int i = 0; i < l.Count; i++) if (i < own) picked.Add(l[i].Value); else rest.Add(l[i]);
            }
            Take("stairs", 0.25); Take("passage", 0.25); Take("wall stretch", 0.35); Take("wall walk narrows", 0.1);
            rest.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (KeyValuePair<double, object> r in rest) { if (picked.Count >= most) break; picked.Add(r.Value); }
            if (picked.Count > most) picked.RemoveRange(most, picked.Count - most);
            var told = new List<CastlePlace>();
            foreach (string kind in new[] { "gate", "breach", "stairs", "passage", "wall walk narrows", "wall stretch" })
            {
                var count = new Dictionary<string, int>();
                string Number(string side) { string name; do { count.TryGetValue(side, out int n); count[side] = ++n; name = kind + " " + n + " " + At(side); } while (!names.Add(name)); return name; }
                foreach (object o in picked)
                {
                    if (o is Spot s && s.Kind == kind)
                    {
                        if (s.Name == null) s.Name = Number(s.Side);
                        told.Add(Tell(s, level, over));
                    }
                    else if (o is Stretch w && kind == "wall stretch")
                    {
                        if (w.Name == null) w.Name = Number(w.Side);
                        told.Add(Tell(w));
                    }
                }
            }
            return told;
        }

        private static string Free(HashSet<string> names, string name)
        {
            string own = name;
            for (int n = 2; !names.Add(own); n++) own = name + " " + n;
            return own;
        }

        private static double Beside(Stretch w, double x, double y)
        {
            double dx = w.Bx - w.Ax, dy = w.By - w.Ay, t = Math.Max(0, Math.Min(1, ((x - w.Ax) * dx + (y - w.Ay) * dy) / Math.Max(1e-6, dx * dx + dy * dy)));
            return Far(x, y, w.Ax + dx * t, w.Ay + dy * t);
        }

        private static double R(double v) => Math.Round(v, 1);
        private static string Metres(double v) => Math.Round(v).ToString("0", CultureInfo.InvariantCulture) + " m";

        /// <summary>So wide men get through at least, whatever ground is drawn there (battle-siege.breach-least, gate-least).</summary>
        private const double BreachLeast = 3, GateLeast = 2.2;

        private static CastlePlace Tell(Spot s, double level, string over)
        {
            double sign = s.Foe == 0 ? 1 : -1, up = double.IsNaN(level) ? 0 : s.Z - level;
            Room foe = s.Rooms[s.Foe], own = s.Rooms[1 - s.Foe];
            double opening = s.Kind == "breach" ? Math.Max(BreachLeast, s.W) : s.Kind == "gate" ? Math.Max(GateLeast, s.W) : 0;
            string says = (foe.Word == own.Word ? "on " + (own.Word == "a lane" ? "a lane" : own.Word) : "between " + foe.Word + " and " + own.Word)
                + (s.Kind == "stairs" && Math.Abs(own.Z - foe.Z) >= 1.5 ? ", " + Metres(Math.Abs(own.Z - foe.Z)) + (own.Z > foe.Z ? " up" : " down") : "")
                + (over == null || s.Kind == "gate" || Math.Abs(up) < 1.5 ? "" : ", " + Metres(Math.Abs(up)) + (up > 0 ? " above " : " below ") + over)
                + (s.Round < 0 ? ", no other way" : ", the way round is " + Metres(s.Round))
                + (R(opening) > R(s.W) ? ", so wide men get through in a press, and " + R(s.W).ToString("0.0", CultureInfo.InvariantCulture) + " m of it is ground for ranks" : "");
            return new CastlePlace
            {
                Name = s.Name, Kind = s.Kind, Side = s.Side, X = R(s.Px), Y = R(s.Py), Z = R(s.Pz), Facing = new[] { Math.Round(s.Dx * sign, 2), Math.Round(s.Dy * sign, 2) }, Width = R(s.W), Opening = R(opening), Deep = R(s.Deep),
                Says = says, PlugFiles = s.Files, PlugMen = s.Men, Ends = new[] { R(s.Ends[0]), R(s.Ends[1]), R(s.Ends[2]), R(s.Ends[3]) }
            };
        }

        private static CastlePlace Tell(Stretch w)
        {
            int ranks = Math.Max(1, (int)(w.Across / 1.56) + 1);
            // a stretch on which one rank finds far less ground than it is long is broken up: how many have ground on it isn't told then
            bool whole = w.Line * InLine >= 0.5 * w.Length;
            return new CastlePlace
            {
                Name = w.Name, Kind = "wall stretch", Side = w.Side, X = R(w.X), Y = R(w.Y), Z = R(w.Z), Facing = new[] { Math.Round(w.Ox, 2), Math.Round(w.Oy, 2) }, Width = R(w.Length), Deep = R(w.Across), Line = w.Line, Room = whole ? w.Line * ranks : 0,
                Says = (w.Below >= 1 && w.Below < 100 ? Metres(w.Below) + " above the ground outside, " : "") + "room for " + (ranks == 1 ? "one rank" : ranks + " ranks") + " in line", Ends = new[] { R(w.Ax), R(w.Ay), R(w.Bx), R(w.By) }
            };
        }
    }
}
