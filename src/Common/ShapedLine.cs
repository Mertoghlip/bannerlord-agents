using System;
using System.Collections.Generic;

namespace BannerlordAgents.Battle
{
    /// <summary>
    /// The places along a line I drew. The line is the front, bends and all. In the open the men stand along it in ranks and look to the side I look to; round a breach
    /// they all face it. On a wall the nearer edge decides, and those with something to shoot take the stations beside the line, then those on the other floors of what
    /// it passes; one row waits close behind them and the rest below.
    /// </summary>
    internal static class ShapedLine
    {
        private const double Step = 0.4;               // the line is followed in steps of this length (metres)
        private const double Jump = 2;                 // a leap of the cursor to another floor
        private const double WaitFar = 300;            // and so far when neither those yards nor the walk have room
        private const double WaitReach = 75;           // so far on foot from the line's nearest point those who wait go for room in the yard
        private const double Beside = 1.5;             // how far beside the line a station may lie
        private const double Across1 = 8;              // from an inner edge to the outer edge of the same wall
        private const double InTower = 12;             // so far from the line's way through a tower its other floors reach
        private const double Before = 15;              // so far before the line, seen from above, a bastion or a front walk still belongs to it
        private const double Lower = 4;                // a front walk lies no more than this below or above the line
        private const double OnFoot = 60;              // and is reached from it on foot within this (metres, stairs included)
        private const double Level = 1.5;              // what lies more than this above or below the line is another floor
        private const double Piece = 3;                // a shorter piece goes with its longer neighbour
        private const int Gap = 8;                     // so many steps beside a place where nobody can stand it still belongs to what lies next to it
        private const double Perch = 6;                // on another height, with no stair to it, a shorter piece isn't meant: a wall walk is no wider
        private const double RightAt = 1;              // so near to an edge a line is drawn along that one, whatever the walk does beside it
        private const double Even = 0.5;               // edges as near as this to each other: my look decides
        private const double Closed = 0.2;             // below this share of the length the squares of a line lean nowhere: a ring that is nearly closed
        private const double End = 1.5;                // an end this near to where nobody can stand goes on up to it
        private const double Alike = 0.85;             // two directions as alike as this: the line runs the same way (30 degrees)
        private const double OffMiddle = 0.05;         // few archers on a wall: a metre from the middle of his piece of the line counts as much as this share of what is seen from the place
        private const double Close = 4, Poor = 0.75;   // a place with less than this share of the view of another one so near to it is a poor one, behind a tooth
        private const double Roof = 6;                 // so far under a roof the floor is meant
        private const double Column = 1.2;             // the ground behind the front is asked in files no farther apart than this, and closer where one ends (metres)
        private const double Bulge = 0.8;              // where they spread on the way back, this far apart from the start
        private const double Stride = 0.8;             // and on the way back this often, at least twice for each rank
        private const double Pace = 0.4;               // the way to each man from the one before him this often: a fence can be as thin as this
        private const double Chest = 0.8;              // what stands between two men is looked for this high above their feet
        private const double Thin = 0.7;               // what stops one man on his way back stops whoever would come within this of him, too, and within half a place: no file goes by between two men
        private const double Sample = 0.55;            // the way to where somebody waits is asked this often
        private const double Loose = 0.6;              // corners are rounded: only what lies nearer by more than this, close behind the front by three tenths of the way, counts as another part of the line
        private const int Archers = 2, Foot = 4;       // on a wall archers stand no more than two deep in ranks, foot soldiers no more than four: the walk stays free
        private const double Wide = 1.5;               // whoever waits keeps this far from the men of other formations
        private const double Farthest = 100;           // no farther than this beyond the ranks anybody waits, and only when there is no room nearer
        private const double OneSided = 0.05;         // a line whose looks together come to less than this of its length has no side that lies behind the whole of it: a ring that is closed

        private const int MostLooks = 8000;            // so often one plan asks the ground, no more
        private const int MostRays = 600;              // and so often whether something solid stands between two men: farther back its files go by the ground alone

        private enum Kind { Open, Outer, Inner }

        /// <summary>
        /// The ground as one plan may ask it. Each question costs the game's time, and while I draw a plan is worked out many times a second. After so many nobody can stand anywhere any more, and
        /// whoever has no place by then gets none.
        /// </summary>
        private sealed class Looks : IShapedGround
        {
            private readonly IShapedGround _ground;
            private int _left = MostLooks, _rays = MostRays;
            internal Looks(IShapedGround ground) { _ground = ground; }
            public bool Stand(double x, double y, double near, out double z) { z = near; return _left-- > 0 && _ground.Stand(x, y, near, out z); }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) { return _rays-- <= 0 || _ground.Free(ax, ay, az, bx, by, bz); }
            public bool Held(double x, double y, double z) { return _ground.Held(x, y, z); }
        }

        private sealed class Point
        {
            internal double X, Y, Z, S, Ux, Uy, Nx, Ny;   // S: metres along the line; U: along it; N: where the men look
            internal double Drawn, Between, Metres;       // the height under the cursor, the same between two points of it, and how much of the line it stands for
            internal int No;                              // its number along the line
            internal bool Ok, Cut;                        // Cut: the line doesn't go on here from the point before, my hand began anew
            internal bool Added;                          // not drawn: up to a wall or a tree close to the line's end
            internal bool Away;                           // on a floor to which nobody gets on foot
            internal Kind Kind;
            internal double[] Edges;                      // on a wall: how far off its edge over the field is and the way there, x and y, then the same of the one over the yard; null: not on a wall
            internal List<Point> Piece;                   // what was drawn in one go
            internal double Low, Was, Got, Most;          // behind it: the ground's height where its file has got to, the same one rank before, how far back that is, and how far back the file may go
            internal bool Shut, Begins;                   // its file has ended; it is the first behind a piece of the front

            /// <summary>A point between this one and another, t of the way.</summary>
            internal Point To(Point o, double t)
            {
                double nx = Nx + (o.Nx - Nx) * t, ny = Ny + (o.Ny - Ny) * t, l = Math.Sqrt(nx * nx + ny * ny);
                Point near = t < 0.5 ? this : o;
                return new Point
                {
                    X = X + (o.X - X) * t, Y = Y + (o.Y - Y) * t, Z = Z + (o.Z - Z) * t, S = S + (o.S - S) * t, Low = Low + (o.Low - Low) * t, Was = Was + (o.Was - Was) * t, Most = Math.Min(Most, o.Most),
                    Nx = l < 0.1 ? near.Nx : nx / l, Ny = l < 0.1 ? near.Ny : ny / l, Ux = near.Ux, Uy = near.Uy, Kind = near.Kind, No = near.No, Ok = true
                };
            }
        }

        /// <summary>Why nobody gets a place where another formation has them all.</summary>
        internal const string AllHeld = "other men stand along it already";

        internal static ShapedResult Plan(ShapedAsk ask, IShapedGround all, ShapedCastle castle)
        {
            var r = new ShapedResult();
            var ground = new Looks(all);
            if (ask.Men <= 0) { r.Why = "nobody is there to stand"; return r; }
            r.NoRoom = ask.Men;
            if (ask.Line == null || ask.Line.Count < 2) { r.Why = "a line needs two points"; return r; }
            ask = Placed(ask, castle);
            if (castle != null && !ask.Later) castle.Yard(ask.Line, all);
            List<Point> way = Follow(ask, ground, castle, r);
            Levels(way, r);
            Ends(way, ground, castle, r);
            for (int i = 0; i < way.Count; i++) { way[i].No = i; way[i].Low = way[i].Z; }
            List<Point> ok = way.FindAll(p => p.Ok);
            if (ok.Count == 0) { r.Why = r.Held > r.LeftOut ? "the enemy holds all of it" : 2 * way.FindAll(p => p.Away).Count >= way.Count ? ShapedCastle.NoWay : "nobody can stand along it"; return r; }
            Sides(ask, castle, way);
            var fill = new ShapedFill(0.9 * Math.Min(ask.Across, ask.Deep), ask.Taken, castle) { Firm = s => ground.Stand(s.X, s.Y, s.Z, out double _) };
            if (!Mixed(ask, ground, castle, way, ok, fill, r)) Ranks(ask, ask.Men, ask.Men - ask.Shooters, ground, castle, way, ok, fill, r);
            r.CanShoot = Math.Min(ask.Shooters, r.CanShoot);
            Wait(ask, ground, castle, way, ok, fill, r);
            r.NoRoom = Math.Max(0, ask.Men - r.Places.Count);
            if (r.Places.Count == 0) r.Why = fill.Others ? AllHeld : "nobody can stand along it";
            else Order(r, way[way.Count - 1].S);
            return r;
        }

        // ---------------------------------------------------------------- the line itself

        private static double Way(double ax, double ay, double bx, double by) { return Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)); }
        private static double Way(Point a, Point b) { return Way(a.X, a.Y, b.X, b.Y); }

        /// <summary>The line in steps of 0.4 m, each with the height under the cursor. What I drew twice, because my hand went back and on again, counts once.</summary>
        private static List<Point> Steps(ShapedAsk ask)
        {
            List<double[]> line = ask.Line;
            double all = 0, before = 0, twice = Math.Max(1, 0.9 * Math.Min(ask.Across, ask.Deep));
            for (int n = 0; n + 1 < line.Count; n++) all += Way(line[n][0], line[n][1], line[n + 1][0], line[n + 1][1]);
            var pieces = new List<List<Point>>();
            var near = new Dictionary<long, List<Point>>();
            List<Point> now = null;
            int i = 0;
            double length = Way(line[0][0], line[0][1], line[1][0], line[1][1]);
            for (double at = 0; all > 1e-6; at = at + Step < all - Step / 2 ? at + Step : all)
            {
                while ((at > before + length + 1e-9 || length < 1e-9) && i + 2 < line.Count) { before += length; i++; length = Way(line[i][0], line[i][1], line[i + 1][0], line[i + 1][1]); }
                double[] a = line[i], b = line[i + 1];
                double t = length < 1e-9 ? 0 : Math.Min(1, (at - before) / length), dx = b[0] - a[0], dy = b[1] - a[1];
                var p = new Point { X = a[0] + dx * t, Y = a[1] + dy * t, Drawn = t < 0.5 ? a[2] : b[2], Between = a[2] + (b[2] - a[2]) * t, Ux = length < 1e-9 ? 0 : dx / length, Uy = length < 1e-9 ? 0 : dy / length };
                if (now == null && (now = pieces.Find(l => Beyond(l, p, twice, true) || Beyond(l, p, twice, false))) != null && !Beyond(now, p, twice, false))
                {
                    now.Reverse();                     // my hand went back past the beginning: the line grows there
                    double from = now[0].S;
                    foreach (Point q in now) q.S = from - q.S;
                }
                if (now != null) p.S = now[now.Count - 1].S + Way(now[now.Count - 1], p);
                if (Drawn(near, now, p, twice)) now = null;
                else
                {
                    if (now == null) pieces.Add(now = new List<Point>());
                    p.Piece = now;
                    now.Add(p);
                    long key = Square(p.X, p.Y, twice);
                    if (!near.TryGetValue(key, out List<Point> l)) near[key] = l = new List<Point>();
                    l.Add(p);
                }
                if (at >= all) break;
            }
            // a short piece beside the line is a slip of my hand
            double most = 0;
            foreach (List<Point> l in pieces) most = Math.Max(most, l[l.Count - 1].S);
            var way = new List<Point>();
            foreach (List<Point> l in pieces)
            {
                if (l[l.Count - 1].S < Math.Min(most, Piece)) continue;
                double from = way.Count == 0 ? 0 : way[way.Count - 1].S + Math.Max(3 * Step, Way(way[way.Count - 1], l[0]));
                l[0].Cut = way.Count > 0;
                for (int n = 0; n < l.Count; n++) { l[n].Metres = n + 1 < l.Count ? l[n + 1].S - l[n].S : 0; l[n].S += from; }
                way.AddRange(l);
            }
            return way;
        }

        private static long Square(double x, double y, double size) { return ((long)Math.Floor(x / size) << 32) ^ (uint)(int)Math.Floor(y / size); }

        /// <summary>The line drawn so far would go on to this point from one of its ends: from its beginning, or from its end.</summary>
        private static bool Beyond(List<Point> piece, Point p, double within, bool beginning)
        {
            Point end = piece[beginning ? 0 : piece.Count - 1], next = piece[beginning ? Math.Min(1, piece.Count - 1) : Math.Max(0, piece.Count - 2)];
            double d = Way(end, p), l = Way(end, next), ux = beginning ? -end.Ux : end.Ux, uy = beginning ? -end.Uy : end.Uy;
            if (d >= within) return false;
            if (l > 1e-6) { ux = (end.X - next.X) / l; uy = (end.Y - next.Y) / l; }
            return (p.X - end.X) * ux + (p.Y - end.Y) * uy > Step / 2 && Math.Abs(p.Ux * ux + p.Uy * uy) > Alike;
        }

        /// <summary>The line lies here already: it runs the same way or back, close by, and this point isn't only its next one.</summary>
        private static bool Drawn(Dictionary<long, List<Point>> near, List<Point> now, Point p, double within)
        {
            for (int u = -1; u <= 1; u++)
                for (int v = -1; v <= 1; v++)
                {
                    if (!near.TryGetValue(Square(p.X + u * within, p.Y + v * within, within), out List<Point> l)) continue;
                    foreach (Point a in l)
                    {
                        double d = Way(a, p);
                        if (d >= within || Math.Abs(a.Drawn - p.Drawn) > 3 || Math.Abs(a.Ux * p.Ux + a.Uy * p.Uy) < Alike) continue;
                        if (a.Piece == now && d > 0.15 && p.S - a.S <= 1.5 * d + 0.1 || Beyond(a.Piece, p, within, true) || Beyond(a.Piece, p, within, false)) continue;
                        return true;
                    }
                }
            return false;
        }

        /// <summary>Follows the line over the ground: which floor it is on and where one can stand.</summary>
        private static List<Point> Follow(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, ShapedResult r)
        {
            List<Point> way = Steps(ask);
            if (castle != null) foreach (Point p in way) { p.Drawn = castle.UnderRoof(p.X, p.Y, p.Drawn); p.Between = castle.UnderRoof(p.X, p.Y, p.Between); }
            double now = way.Count == 0 ? 0 : way[0].Drawn;
            bool stood = false;
            foreach (Point p in way)
            {
                r.Length += p.Metres;
                if (p.Cut) { now = p.Drawn; stood = false; }
                // the height under the cursor, unless it leaps to another floor and the ground goes on here
                double z;
                bool leaps = stood && Math.Abs(p.Drawn - now) > Jump;
                double other = leaps ? p.Drawn : now;
                if (!ground.Stand(p.X, p.Y, leaps ? now : p.Drawn, out z) && !(Math.Abs(now - p.Drawn) > 0.1 && ground.Stand(p.X, p.Y, other, out z)) && !(Math.Abs(p.Between - p.Drawn) > 0.1 && ground.Stand(p.X, p.Y, p.Between, out z))
                    && !Aside(p, stood ? now : p.Drawn, stood ? 1 : 2, ground, castle, out z) && !Under(p, ground, castle, out z) && !Aside(p, stood ? now : p.Drawn, 2, ground, castle, out z) && !Down(p, ground, out z)) { r.LeftOut += p.Metres; continue; }
                p.Z = now = z;
                stood = true;
                p.Away = castle != null && castle.Unreached(p.X, p.Y, z);
                if (p.Away || castle != null && (castle.Stair(p.X, p.Y, z) || ask.Mounted && castle.Floor(p.X, p.Y, z) != 0)) r.LeftOut += p.Metres;
                else if (ground.Held(p.X, p.Y, z)) r.Held += p.Metres;
                else { p.Ok = true; r.Stands += p.Metres; }
            }
            return way;
        }

        /// <summary>
        /// Where an arc in the yard runs into a wall, the cursor hits its top. A short piece up there, with no stair to it, isn't meant: it is left out.
        /// </summary>
        private static void Levels(List<Point> way, ShapedResult r)
        {
            var runs = new List<int[]>();
            Point last = null;
            for (int i = 0; i < way.Count; i++)
            {
                if (!way[i].Ok) continue;
                if (last == null || Math.Abs(way[i].Z - last.Z) > Math.Max(Jump, way[i].S - last.S)) runs.Add(new[] { i, i });
                else runs[runs.Count - 1][1] = i;
                last = way[i];
            }
            if (runs.Count < 2 || !runs.Exists(n => way[n[1]].S - way[n[0]].S + Step >= Perch)) return;
            foreach (int[] n in runs)
            {
                if (way[n[1]].S - way[n[0]].S + Step >= Perch) continue;
                for (int i = n[0]; i <= n[1]; i++)
                {
                    if (!way[i].Ok) continue;
                    way[i].Ok = false;
                    r.Stands -= way[i].Metres;
                    r.LeftOut += way[i].Metres;
                }
            }
        }

        /// <summary>The line was drawn over a roof: the ground under it is meant.</summary>
        private static bool Under(Point p, IShapedGround ground, ShapedCastle castle, out double z)
        {
            z = 0;
            int i = castle == null ? -1 : castle.Under(p.X, p.Y, p.Drawn);
            return i >= 0 && ground.Stand(p.X, p.Y, castle.Place(i)[2], out z);
        }

        /// <summary>The same where no castle knows its floors: the highest ground under the roof, wherever the line begins.</summary>
        private static bool Down(Point p, IShapedGround ground, out double z)
        {
            z = 0;
            for (double down = 2; down <= Roof; down += 2) if (ground.Stand(p.X, p.Y, p.Drawn - down, out z) && z <= p.Drawn && z >= p.Drawn - Roof) return true;
            return false;
        }

        /// <summary>
        /// Drawn over the teeth of a wall, where the cursor hits their tops: the walk beside them is meant, up to 2 m off. heights: 1: only at this height, for where the line has a walk already a
        /// covered one under the teeth doesn't pull it down; 2: also a man's height lower.
        /// </summary>
        private static bool Aside(Point p, double near, int heights, IShapedGround ground, ShapedCastle castle, out double z)
        {
            z = 0;
            if (castle == null) return false;
            for (double off = 0.4; off < 2.01; off += 0.4)
                for (int side = -1; side <= 1; side += 2)
                    for (int down = 0; down < heights; down++)
                    {
                        double x = p.X - p.Uy * off * side, y = p.Y + p.Ux * off * side;
                        if (castle.Floor(x, y, near - 1.8 * down) == 0 || !ground.Stand(x, y, near - 1.8 * down, out z) || castle.Floor(x, y, z) == 0) continue;
                        p.X = x;
                        p.Y = y;
                        return true;
                    }
            return false;
        }

        /// <summary>Both ends go on up to a wall or an edge that is near: nobody slips past them.</summary>
        private static void Ends(List<Point> way, IShapedGround ground, ShapedCastle castle, ShapedResult r)
        {
            for (int side = 0; side < 2 && way.Count > 1; side++)
            {
                int last = way.Count - 1;
                Point end = way[side == 0 ? 0 : last], next = end, inner = end;
                if (!end.Ok) continue;
                for (int n = 1; n <= last && Way(end, inner) < 2; n++)
                {
                    Point q = way[side == 0 ? n : last - n];
                    if (Way(end, next) < 0.5) next = q;
                    if (q.Ok) inner = q;
                }
                double l = Way(end, next);
                if (l < 1e-6) continue;
                double[] to = null;
                foreach (double turn in Turns)
                {
                    // straight on; else aslant, where the line runs at a wall, but not where the wall goes along beside it
                    double c = Math.Cos(turn), s = Math.Sin(turn), dx = ((end.X - next.X) * c - (end.Y - next.Y) * s) / l, dy = ((end.X - next.X) * s + (end.Y - next.Y) * c) / l;
                    double[] hit = Shut(end, dx, dy, ground);
                    if (hit == null || turn != 0 && (castle != null && castle.Floor(end.X, end.Y, end.Z) != 0 || Shut(inner, dx, dy, ground) != null)) continue;
                    to = hit;
                    break;
                }
                double more = to == null ? 0 : Way(end.X, end.Y, to[0], to[1]);
                if (more < 0.05 || ground.Held(to[0], to[1], to[2]) || castle != null && castle.Stair(to[0], to[1], to[2])) continue;
                if (side == 0) foreach (Point p in way) p.S += more;
                int steps = (int)Math.Ceiling(more / Step);
                for (int n = 1; n <= steps; n++)
                {
                    double t = n / (double)steps;
                    way.Insert(side == 0 ? 0 : way.Count, new Point { X = end.X + (to[0] - end.X) * t, Y = end.Y + (to[1] - end.Y) * t, Z = end.Z + (to[2] - end.Z) * t, S = end.S + (side == 0 ? -t : t) * more, Metres = more / steps, Ok = true, Added = true });
                }
                r.Length += more;
                r.Stands += more;
            }
        }

        private static readonly double[] Turns = { 0, 0.45, -0.45, 0.9, -0.9 };

        /// <summary>The last place one can stand on that way, when the ground ends within 1.5 m; else null.</summary>
        private static double[] Shut(Point from, double dx, double dy, IShapedGround ground)
        {
            double z = from.Z;
            for (int n = 1; n <= 5; n++)
            {
                double t = End * n / 5, on;
                if (ground.Stand(from.X + dx * t, from.Y + dy * t, z, out on)) { z = on; continue; }
                double last = End * (n - 1) / 5;
                for (int k = 1; k <= 5; k++)
                {
                    t = End * (n - 1 + k / 6.0) / 5;
                    if (!ground.Stand(from.X + dx * t, from.Y + dy * t, z, out on)) break;
                    last = t;
                    z = on;
                }
                return new[] { from.X + dx * last, from.Y + dy * last, z };
            }
            return null;
        }

        // ---------------------------------------------------------------- which way they look

        /// <summary>The ground as the castle itself knows it. It is the same all battle long, whoever stands on it, and costs no question to the game.</summary>
        private sealed class Cells : IShapedGround
        {
            private readonly ShapedCastle _castle;
            internal Cells(ShapedCastle castle) { _castle = castle; }
            public bool Stand(double x, double y, double near, out double z) { return _castle.Known(x, y, near, out z); }
            public bool Free(double ax, double ay, double az, double bx, double by, double bz) { return true; }
            public bool Held(double x, double y, double z) { return false; }
        }

        /// <summary>
        /// Settles which way the men look all along a line. When several share it that comes before it is cut: a corner or a ring would have each of them choose his own side, and two could stand with their
        /// backs to each other (battle-shaped.look-mean). It is always worked out from the same one of the line's two ends, whichever I began at: what one step hands on to the next can't make a difference
        /// then (battle-shaped.either-way). Null: there is no line.
        /// </summary>
        internal static ShapedSide Settle(ShapedAsk whole, ShapedCastle castle)
        {
            if (whole.Line == null || whole.Line.Count < 2) return null;
            ShapedAsk ask = whole;
            if (Backwards(whole.Line)) { var line = new List<double[]>(whole.Line); line.Reverse(); ask = whole.Along(line); }
            ask = Placed(ask, castle);
            List<Point> way = castle == null ? Steps(ask) : Follow(ask, new Cells(castle), castle, new ShapedResult());
            Pieces(whole, castle, way);
            Face(whole, null, way);
            if (castle != null) Over(whole, null, castle, way);
            var side = new ShapedSide(whole.Line, castle != null);
            for (int i = 0; i < way.Count; i++)
            {
                Point p = way[i];
                // a gap in a wall says nothing: whoever stands beside it goes by the wall. Beyond the ground the castle knows all is open
                if (castle == null || !Between(way, i, q => q.Ok)) side.Add(p.X, p.Y, p.Ok ? p.Z : p.Drawn, p.Nx, p.Ny, (int)p.Kind);
            }
            return side;
        }

        /// <summary>Nobody can stand at this point, and close to it along the line lies one of that kind.</summary>
        private static bool Between(List<Point> way, int i, Func<Point, bool> kind)
        {
            if (way[i].Ok) return false;
            for (int n = Math.Max(0, i - Gap); n <= i + Gap && n < way.Count; n++) if (way[n].Ok && kind(way[n])) return true;
            return false;
        }

        private const double Rim = 0.5;                // so far from the edge that was said its line is laid (metres)

        /// <summary>The same with the line where it is meant to lie: along the edge that was said.</summary>
        private static ShapedAsk Placed(ShapedAsk ask, ShapedCastle castle)
        {
            if (castle == null || ask.Edge == null || ask.Stays) return ask;
            ShapedAsk on = ask.Along(Laid(ask.Line, ask.Edge, castle));
            on.Stays = true;
            return on;
        }

        /// <summary>
        /// Who says which edge wants his men there: on a wall the line is laid along that edge, wherever on the walk it was drawn, round its corners too (battle-shaped.edge-said). Where no such edge
        /// lies within 7 m it stays.
        /// </summary>
        internal static List<double[]> Laid(List<double[]> line, string edge, ShapedCastle castle)
        {
            if (line == null || line.Count < 2 || edge == null || castle == null) return line;
            var ask = new ShapedAsk { Line = line, Edge = edge, Stays = true, Across = 1, Deep = 1 };
            List<Point> way = Follow(ask, new Cells(castle), castle, new ShapedResult());
            if (way.Exists(p => p.Cut)) return line;   // drawn in several goes: between them it doesn't run anywhere
            Pieces(ask, castle, way);
            Face(ask, null, way);
            Over(ask, null, castle, way);
            Kind kind = edge == "inner" ? Kind.Inner : Kind.Outer;
            var laid = new List<double[]>();
            for (int i = 0; i < way.Count; i++)
            {
                Point p = way[i];
                if (Between(way, i, q => q.Kind == kind)) continue;       // a stair's head beside the inner edge: at the other one the walk goes on
                double[] at = p.Ok && p.Kind == kind ? AtEdge(p, kind == Kind.Inner, castle) : null;
                if (at == null && p.Ok && p.Kind == kind && Gapped(way, i, kind, castle)) continue;      // nor does anybody stay behind where that edge breaks off for a few metres
                at = at ?? new[] { p.X, p.Y, p.Ok ? p.Z : p.Drawn };
                if (laid.Count == 0 || Way(laid[laid.Count - 1][0], laid[laid.Count - 1][1], at[0], at[1]) > 0.05) laid.Add(at);
            }
            return laid.Count < 2 ? line : laid;
        }

        /// <summary>Close to this point, both before it and behind it along the line, somebody gets to that edge.</summary>
        private static bool Gapped(List<Point> way, int i, Kind kind, ShapedCastle castle)
        {
            foreach (int on in new[] { -1, 1 })
            {
                bool gets = false;
                for (int n = i + on; !gets && n >= 0 && n < way.Count && Math.Abs(n - i) <= Gap; n += on) gets = way[n].Ok && way[n].Kind == kind && AtEdge(way[n], kind == Kind.Inner, castle) != null;
                if (!gets) return false;
            }
            return true;
        }

        /// <summary>From here straight on to that edge, square to the line; round a corner, where it doesn't lie straight ahead, to the nearest piece of it. Null: there is none.</summary>
        private static double[] AtEdge(Point p, bool inner, ShapedCastle castle)
        {
            double fx = p.Nx, fy = p.Ny, off = castle.Off(p.X, p.Y, p.Z, fx, fy, inner);
            if (off >= 99 && !castle.Edge(p.X, p.Y, p.Z, inner, out fx, out fy, out off)) return null;
            for (double on = off - Rim; on > 0.1; on -= 0.2)
                if (castle.Known(p.X + fx * on, p.Y + fy * on, p.Z, out double z)) return new[] { p.X + fx * on, p.Y + fy * on, z };
            return new[] { p.X, p.Y, p.Z };
        }

        /// <summary>Of its two ends the one farther west counts as the beginning, or the one farther south; of two alike the points next to them say it. True: that is the end of this line.</summary>
        private static bool Backwards(List<double[]> line)
        {
            for (int i = 0, k = line.Count - 1; i < k; i++, k--)
                for (int n = 0; n < 2; n++) if (line[i][n] != line[k][n]) return line[i][n] > line[k][n];
            return false;
        }

        /// <summary>Where everybody along the line looks: as it was settled for the whole of which this is a share, or for this line alone.</summary>
        private static void Sides(ShapedAsk ask, ShapedCastle castle, List<Point> way)
        {
            ShapedSide side = ask.Side != null && ask.Side.Walls == (castle != null) ? ask.Side : Settle(ask, castle);
            if (castle != null) foreach (Point p in way) if (p.Ok && side.At(p.X, p.Y, p.Z, 0, 0) is double[] s) p.Kind = (Kind)(int)s[5];
            Face(ask, side, way);
            if (castle != null) Over(ask, side, castle, way);
        }

        /// <summary>
        /// My look leans to this way and not to its opposite. Drawn straight along my look a line leans to neither: then its men look to the right of it, and without a look to the north, or the east. Never
        /// does it matter from which end the line was drawn.
        /// </summary>
        private static bool Leans(ShapedAsk ask, double x, double y)
        {
            double l = Math.Sqrt(x * x + y * y);
            if (ask.Look != null)
            {
                double a = ask.Look[0], b = ask.Look[1], least = 1e-6 * l * Math.Sqrt(a * a + b * b);
                if (Math.Abs(a * x + b * y) > least) return a * x + b * y > 0;
                if (Math.Abs(b * x - a * y) > least) return b * x - a * y > 0;
            }
            return Math.Abs(y) > 1e-6 * l ? y > 0 : x > 0;
        }

        /// <summary>Points of a line, one after the other, of which the same holds.</summary>
        private sealed class Run
        {
            internal int From, To, What;
            internal double Metres;
            internal bool Stays;                       // however short it is
            internal bool Short { get { return !Stays && Metres < Piece - 1e-6; } }
        }

        /// <summary>The runs of these points. known: only these say something, the others lie in between.</summary>
        private static List<Run> Runs(List<Point> l, Func<int, bool> known, Func<int, int> what, Func<int, bool> stays)
        {
            var runs = new List<Run>();
            for (int i = 0; i < l.Count; i++)
            {
                if (!known(i)) continue;
                Run last = runs.Count == 0 ? null : runs[runs.Count - 1];
                if (last == null || last.What != what(i) || last.Stays != stays(i)) runs.Add(last = new Run { From = i, What = what(i), Stays = stays(i) });
                last.To = i;
                last.Metres = l[i].S - l[last.From].S + Step;
            }
            return runs;
        }

        /// <summary>Several short runs one after the other are looked at as one: together they can be a piece of the line. mean: what holds for all from here to there.</summary>
        private static void Gather(List<Point> l, List<Run> runs, Func<int, int, int> mean)
        {
            for (int n = 0; n < runs.Count; n++)
            {
                int m = n;
                while (m < runs.Count && runs[m].Short) m++;
                if (m - n < 2) continue;
                var one = new Run { From = runs[n].From, To = runs[m - 1].To };
                one.Metres = l[one.To].S - l[one.From].S + Step;
                one.What = mean(one.From, one.To);
                runs.RemoveRange(n, m - n);
                runs.Insert(n, one);
            }
        }

        /// <summary>A run that is still too short goes with the longer of its two neighbours: the one drawn before it would be the other one, drawn from the other end.</summary>
        private static void Rest(List<Run> runs, Func<int, int, int> mean)
        {
            if (runs.Count < 2) return;
            for (int n = 0; n < runs.Count; n++)
            {
                if (!runs[n].Short) continue;          // two short ones never lie side by side here
                Run a = n > 0 ? runs[n - 1] : runs[n + 1], b = n + 1 < runs.Count ? runs[n + 1] : a;
                runs[n].What = a.What == b.What ? a.What : Math.Abs(a.Metres - b.Metres) < 0.1 ? mean(runs[n].From, runs[n].To) : a.Metres > b.Metres ? a.What : b.What;
            }
        }

        /// <summary>
        /// Which ground each piece of the line runs over: open, or a wall, and there which of its edges is nearer. Each piece of 3 m and more goes by its own ground, a shorter one with its longer
        /// neighbour.
        /// </summary>
        private static void Pieces(ShapedAsk ask, ShapedCastle castle, List<Point> way)
        {
            if (castle == null) return;
            List<Point> ok = way.FindAll(p => p.Ok);
            foreach (Point p in ok)
            {
                if (castle.Floor(p.X, p.Y, p.Z) == 0) continue;
                bool outer = castle.Edge(p.X, p.Y, p.Z, false, out double ox, out double oy, out double far), inner = castle.Edge(p.X, p.Y, p.Z, true, out double ix, out double iy, out double near);
                if (!outer && !inner) continue;
                p.Edges = new[] { far, ox, oy, near, ix, iy };
                p.Kind = Nearer(ask, p.Edges);
            }
            int Mean(int from, int to)
            {
                var e = new double[6];
                int walls = 0;
                for (int i = from; i <= to; i++)
                {
                    if (ok[i].Edges == null) continue;
                    walls++;
                    for (int k = 0; k < 6; k++) e[k] += ok[i].Edges[k];
                }
                if (2 * walls < to - from + 1) return (int)Kind.Open;
                e[0] /= walls;
                e[3] /= walls;
                return (int)Nearer(ask, e);
            }
            List<Run> runs = Runs(ok, i => true, i => (int)ok[i].Kind, i => false);
            Gather(ok, runs, Mean);
            Rest(runs, Mean);
            if (ask.Edge == null) Widened(ok, runs);
            foreach (Run r in runs) for (int i = r.From; i <= r.To; i++) ok[i].Kind = (Kind)r.What;
        }

        /// <summary>
        /// Where a line along one edge runs into a tower or onto a wider walk, that edge moves away and the other one seems the nearer: but the line wasn't drawn nearer to it. The piece keeps the edge of the
        /// one beside it (battle-shaped.walk-widens). Where that holds for both, on a narrow walk, the longer one says which.
        /// </summary>
        private static void Widened(List<Point> ok, List<Run> runs)
        {
            // how far that edge lies off at most of its points, where there is one within reach; 99: nowhere. At a tower's corner the line can end right at it: the mean would go by that
            double Off(Run r, Kind edge)
            {
                var l = new List<double>();
                int at = edge == Kind.Inner ? 3 : 0;
                for (int i = r.From; i <= r.To; i++) if (ok[i].Edges != null && ok[i].Edges[at] < 99) l.Add(ok[i].Edges[at]);
                l.Sort();
                return l.Count == 0 ? 99 : l[l.Count / 2];
            }
            bool Keeps(Run of, Run beside)             // the line lies as far from the edge it would turn to as beside it, and not right at it
            {
                double before = Off(beside, (Kind)of.What);
                return before < 99 && Off(of, (Kind)of.What) >= Math.Max(RightAt, before - Even);
            }
            var now = new int[runs.Count];
            for (int n = 0; n < runs.Count; n++) now[n] = runs[n].What;
            for (int n = 0; n + 1 < runs.Count; n++)
            {
                Run a = runs[n], b = runs[n + 1];
                if (a.What == b.What || a.What == (int)Kind.Open || b.What == (int)Kind.Open || ok[b.From].S - ok[a.To].S > 2) continue;       // a gap wider than a doorway: two walks
                bool first = Keeps(a, b), second = Keeps(b, a);
                if (first && second) { first = a.Metres < b.Metres - 0.1; second = b.Metres < a.Metres - 0.1; }
                if (first) now[n] = b.What;
                if (second) now[n + 1] = a.What;
            }
            for (int n = 0; n < runs.Count; n++) runs[n].What = now[n];
        }

        /// <summary>The nearer edge of a wall, or the one that was said. Where both are as near, my look decides. An edge that isn't there is 99 m off.</summary>
        private static Kind Nearer(ShapedAsk ask, double[] e)
        {
            double far = e[0], near = e[3];
            if (near >= 99 || far >= 99) return near < 99 ? Kind.Inner : Kind.Outer;
            if (ask.Edge != null) return ask.Edge == "inner" ? Kind.Inner : Kind.Outer;
            if (Math.Abs(near - far) > Even) return near < far ? Kind.Inner : Kind.Outer;
            return ask.Look != null && ask.Look[0] * e[4] + ask.Look[1] * e[5] > ask.Look[0] * e[1] + ask.Look[1] * e[2] ? Kind.Inner : Kind.Outer;
        }

        /// <summary>
        /// Where the men look. On a wall over its nearer edge. In the open square to the line at each man's place, all on one side of it: the one my look leans to. A ring
        /// that is nearly closed leans nowhere: standing in it I mean a ring round my own men, standing outside one round the enemy.
        /// </summary>
        private static void Face(ShapedAsk ask, ShapedSide side, List<Point> whole)
        {
            double wide = whole.Exists(p => p.Kind != Kind.Open) ? 1.5 : 3;
            for (int i = 0, k = 1; k <= whole.Count; k++) if (k == whole.Count || whole[k].Cut) { Face(ask, side, whole.GetRange(i, k - i), wide); i = k; }
        }

        private static void Face(ShapedAsk ask, ShapedSide side, List<Point> whole, double wide)
        {
            // what was added at an end can bend towards a wall: it doesn't turn the men on the drawn line, and whoever stands on it looks as the last of them
            List<Point> way = whole.FindAll(p => !p.Added);
            double sx = 0, sy = 0, area = 0, lx = 0, ly = 0, settled = 0;
            int open = 0;
            for (int i = 0; i < way.Count; i++)
            {
                Point p = way[i];
                // as far to the one side as to the other, so that a man at the end of an arc looks as square as one in its middle
                double reach = Math.Max(1.2, Math.Min(wide, Math.Min(p.S - way[0].S, way[way.Count - 1].S - p.S))) + 1e-6;
                int from = i, to = i;
                while (from > 0 && p.S - way[from - 1].S <= reach) from--;
                while (to + 1 < way.Count && way[to + 1].S - p.S <= reach) to++;
                Point a = way[from], b = way[to];
                double ux = b.X - a.X, uy = b.Y - a.Y, l = Math.Sqrt(ux * ux + uy * uy);
                if (l < 1e-6) { ux = 1; uy = 0; l = 1; }
                p.Ux = ux / l;
                p.Uy = uy / l;
                p.Nx = -p.Uy;                          // to the left of the way it was drawn, until something else is said
                p.Ny = p.Ux;
                if (p.Kind != Kind.Open) continue;
                open++;
                sx += p.Nx;
                sy += p.Ny;
                if (side?.At(p.X, p.Y, p.Z, p.Nx, p.Ny) is double[] s) settled += s[3] * p.Nx + s[4] * p.Ny;
                Point q = way[(i + 1) % way.Count];
                area += (p.X - way[0].X) * (q.Y - way[0].Y) - (q.X - way[0].X) * (p.Y - way[0].Y);
                if (i + 1 == way.Count || q.Kind != Kind.Open) continue;
                lx -= q.Y - p.Y;                       // left of all its open pieces together, each by its length
                ly += q.X - p.X;
            }
            bool turn = false;
            if (settled != 0) turn = settled < 0;
            else if (open > 0 && Math.Sqrt(sx * sx + sy * sy) < Closed * open)
            {
                bool outwards = ask.From == null || Within(way, ask.From[0], ask.From[1]);
                turn = area > 0 == outwards;           // drawn against the clock, left is inwards
            }
            else if (open > 0) turn = lx * lx + ly * ly > 1e-12 ? !Leans(ask, lx, ly) : !Leans(ask, sx, sy);
            if (turn) foreach (Point p in way) if (p.Kind == Kind.Open) { p.Nx = -p.Nx; p.Ny = -p.Ny; }
            foreach (Point p in whole)
            {
                if (!p.Added) continue;
                Point end = way[p.S < way[0].S ? 0 : way.Count - 1];
                p.Ux = end.Ux; p.Uy = end.Uy; p.Nx = end.Nx; p.Ny = end.Ny;
            }
        }

        private static bool Within(List<Point> ring, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                if (ring[i].Y > y != ring[j].Y > y && x < (ring[j].X - ring[i].X) * (y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X) inside = !inside;
            return inside;
        }

        /// <summary>On a wall: the squares to the line turned to the edge the men look over, piece by piece.</summary>
        private static void Over(ShapedAsk ask, ShapedSide side, ShapedCastle castle, List<Point> way)
        {
            var l = new List<Point>();
            foreach (Point p in way)
            {
                if (!p.Ok) continue;
                if (l.Count > 0 && (p.Cut || p.Kind != l[0].Kind)) { Over(ask, side, castle, l, l[0].Kind == Kind.Inner); l = new List<Point>(); }
                if (p.Kind != Kind.Open) l.Add(p);
            }
            if (l.Count > 0) Over(ask, side, castle, l, l[0].Kind == Kind.Inner);
        }

        private static void Over(ShapedAsk ask, ShapedSide side, ShapedCastle castle, List<Point> l, bool inner)
        {
            var turn = new int[l.Count];               // 1: his edge lies to the left of the line; -1: to its right; 0: nothing is known of one beside him; 2: both are as near
            var ahead = new bool[l.Count];             // the line runs straight at the edge
            var more = new double[l.Count];            // where that kind of ground lies on both sides, how much farther the right edge is than the left one; else no number
            bool both = false;
            for (int i = 0; i < l.Count; i++)
            {
                Point p = l[i];
                double fx, fy;
                more[i] = double.NaN;
                if (side != null)
                {
                    if (!(side.At(p.X, p.Y, p.Z, p.Nx, p.Ny) is double[] s)) continue;
                    fx = s[3];
                    fy = s[4];
                }
                else if (!castle.Edge(p.X, p.Y, p.Z, inner, out fx, out fy, out double _)) continue;
                double lean = fx * p.Nx + fy * p.Ny;
                if (ahead[i] = Math.Abs(lean) < 0.2) { p.Nx = fx; p.Ny = fy; continue; }
                turn[i] = lean > 0 ? 1 : -1;
                if (side != null) continue;
                double left = castle.Off(p.X, p.Y, p.Z, p.Nx, p.Ny, inner), right = castle.Off(p.X, p.Y, p.Z, -p.Nx, -p.Ny, inner);
                if (left >= 99 || right >= 99) continue;
                more[i] = right - left;
                both = true;
            }
            if (both) OneSide(ask, l, turn, more);
            for (int i = 0; i < l.Count; i++)
            {
                if (ahead[i]) continue;
                int t = turn[i] != 0 ? turn[i] : Like(ask, l, turn, i);
                if (t < 0) { l[i].Nx = -l[i].Nx; l[i].Ny = -l[i].Ny; }
            }
        }

        /// <summary>
        /// A wall between two yards, or a tower with the field on both sides: man by man the nearer edge would turn them about by turns. Each piece of 3 m and more has one side, the nearer one in the mean, and
        /// where both are as near the one my look leans to.
        /// </summary>
        private static void OneSide(ShapedAsk ask, List<Point> l, int[] turn, double[] more)
        {
            int Side(double m) { return Math.Abs(m) <= Even ? 2 : m > 0 ? 1 : -1; }
            int Mean(int from, int to)
            {
                double sum = 0;
                int n = 0;
                for (int i = from; i <= to; i++) if (!double.IsNaN(more[i])) { sum += more[i]; n++; }
                int side = Side(sum / n);
                if (side != 2) return side;
                double x = l[from].Y - l[to].Y, y = l[to].X - l[from].X;
                return (from == to ? Leans(ask, l[from].Nx, l[from].Ny) : Leans(ask, x, y)) ? 1 : -1;
            }
            for (int i = 0; i < l.Count; i++) if (!double.IsNaN(more[i])) turn[i] = Side(more[i]);
            List<Run> runs = Runs(l, i => turn[i] != 0, i => turn[i], i => double.IsNaN(more[i]));       // whoever has an edge on one side only looks over that one
            Gather(l, runs, Mean);
            foreach (Run r in runs) if (r.What == 2) r.What = Mean(r.From, r.To);
            Rest(runs, Mean);
            foreach (Run r in runs) for (int i = r.From; i <= r.To; i++) if (turn[i] != 0) turn[i] = r.What;
        }

        /// <summary>For a man beside whom no edge is known: the side of the nearest one of whom it is, along the line. Where two are as near and look apart, or there is nobody, my look decides.</summary>
        private static int Like(ShapedAsk ask, List<Point> l, int[] turn, int i)
        {
            int a = i, b = i;
            while (a >= 0 && turn[a] == 0) a--;
            while (b < l.Count && turn[b] == 0) b++;
            double before = a < 0 ? 1e9 : l[i].S - l[a].S, after = b == l.Count ? 1e9 : l[b].S - l[i].S;
            if (before < 1e9 && (before < after - 0.01 || after < 1e9 && turn[a] == turn[b])) return turn[a];
            if (after < before - 0.01) return turn[b];
            return Leans(ask, l[i].Nx, l[i].Ny) ? 1 : -1;
        }

        // ---------------------------------------------------------------- in ranks

        /// <summary>So many men in ranks along these points, so many of them on foot with nothing to shoot. On open ground those in front can shoot; on a wall whoever stands at no station can't.</summary>
        private static void Ranks(ShapedAsk ask, int men, int foot, IShapedGround ground, ShapedCastle castle, List<Point> way, List<Point> ok, ShapedFill fill, ShapedResult r)
        {
            int before = r.Places.Count;
            new Block(ask, ground, castle, fill).Stand(men, foot, way, ok, r);
            for (int i = before; i < r.Places.Count; i++) if (r.Places[i].Row == 0 && r.Places[i].Floor == 0) r.CanShoot++;
        }

        /// <summary>A piece of one rank without a gap: its points in order, where each lies in this rank, and how many metres along it.</summary>
        private sealed class Stretch
        {
            internal readonly List<Point> At = new List<Point>();
            internal readonly List<double> X = new List<double>(), Y = new List<double>(), Far = new List<double>();
            internal double Length { get { return Far.Count == 0 ? 0 : Far[Far.Count - 1]; } }

            /// <summary>The next point of it, so far behind the front.</summary>
            internal void Add(Point p, double back)
            {
                double x = p.X - p.Nx * back, y = p.Y - p.Ny * back;
                Add(p, x, y, Far.Count == 0 ? 0 : Length + Way(X[X.Count - 1], Y[Y.Count - 1], x, y));
            }

            internal void Add(Point p, double x, double y, double far) { At.Add(p); X.Add(x); Y.Add(y); Far.Add(far); }

            /// <summary>So many metres along it. j: where the last one asked for lay, for they come in order.</summary>
            internal Point Spot(double t, ref int j)
            {
                while (j > 0 && Far[j] > t) j--;
                while (j + 2 < At.Count && Far[j + 1] < t) j++;
                int k = Math.Min(j + 1, At.Count - 1);
                double l = Far[k] - Far[j], f = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (t - Far[j]) / l));
                Point p = At[j].To(At[k], f);
                p.X = X[j] + (X[k] - X[j]) * f;
                p.Y = Y[j] + (Y[k] - Y[j]) * f;
                p.Z = p.Low;
                return p;
            }

            /// <summary>Only from here to there.</summary>
            internal Stretch Part(double from, double to)
            {
                var part = new Stretch();
                int j = 0;
                Point p = Spot(from, ref j);
                part.Add(p, p.X, p.Y, 0);
                for (int i = 0; i < At.Count; i++) if (Far[i] > from + 0.01 && Far[i] < to - 0.01) part.Add(At[i], X[i], Y[i], Far[i] - from);
                p = Spot(to, ref j);
                part.Add(p, p.X, p.Y, to - from);
                return part;
            }

            /// <summary>Several as one: what lies between them counts no metres.</summary>
            internal static Stretch Join(List<Stretch> all)
            {
                if (all.Count == 1) return all[0];
                var one = new Stretch();
                foreach (Stretch s in all)
                {
                    double from = one.Length;
                    for (int i = 0; i < s.At.Count; i++) one.Add(s.At[i], s.X[i], s.Y[i], from + s.Far[i]);
                }
                return one;
            }
        }

        /// <summary>The men of a line in ranks: the front along it, each further rank along the same bends behind, as far as each file gets on foot.</summary>
        private sealed class Block
        {
            private readonly ShapedAsk _ask;
            private readonly IShapedGround _ground;
            private readonly ShapedCastle _castle;
            private readonly ShapedFill _fill;
            private readonly List<Point> _line = new List<Point>();      // the whole line, every so manieth point of it
            private readonly List<double[]> _stops = new List<double[]>();                           // where somebody's way back ended between two ranks: the place he would have had, and how far behind the front
            private double _back;                                        // so far behind the front lies the rank that is given its places

            internal Block(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, ShapedFill fill) { _ask = ask; _ground = ground; _castle = castle; _fill = fill; }

            /// <summary>Gives so many men their places.</summary>
            internal void Stand(int men, int foot, List<Point> way, List<Point> ok, ShapedResult r)
            {
                List<Stretch> front = Left(Front(way, ok));
                List<Point> rank = Lay(front, men, false, false);
                int wide = rank.Count, left = men - wide;
                Put(r, rank, 0);
                for (int i = 0, some = Math.Max(1, way.Count / 120); i < way.Count; i += some) _line.Add(way[i]);
                var files = new List<Point>();
                if (left > 0) foreach (Stretch s in front) files.AddRange(Files(s));
                // behind a bulge the ranks grow longer, but not fuller: about the middle, twice the usual gap from man to man at most, as long as that brings them all in
                double span = 2 * _ask.Across * Math.Max(1, wide - 1) + Column;
                for (int row = 1; left > 0 && wide > 0 && row < 200; row++)
                {
                    int stood = _fill.Count;
                    bool last, all;
                    _back = row * _ask.Deep;
                    for (;;)
                    {
                        List<Stretch> now = Left(Deeper(files, _back, span, out all));
                        rank = left < wide && (_castle == null || row < Archers) ? Last(now, wide, left, row) : null;
                        last = rank != null;
                        if (!last) rank = Lay(now, wide, row % 2 == 1, false);
                        if (all || rank.Count >= Math.Min(left, wide)) break;
                        _fill.Back(stood);
                        span *= 1.5;
                    }
                    if (!last)
                    {
                        if (row >= Archers) rank = Shallow(rank, stood, row, ref foot);
                        if (row > 2 && rank.Count * 3 < wide) { _fill.Back(stood); break; }      // in a lane behind the line they would only stand deep: they wait
                        if (rank.Count > left)
                        {
                            _fill.Back(stood);
                            rank = Middle(rank, left);
                            foreach (Point p in rank) _fill.Stand(p.X, p.Y, p.Z);
                        }
                    }
                    Put(r, rank, row);
                    left -= rank.Count;
                }
            }

            /// <summary>A last rank that isn't full stands about the middle of the places there are.</summary>
            private static List<Point> Middle(List<Point> rank, int men) { return rank.GetRange((rank.Count - men) / 2, men); }

            /// <summary>The last men, without asking the ground for the places nobody will stand on. Null: it isn't as it seemed, and every place of the rank has to be asked for.</summary>
            private List<Point> Last(List<Stretch> now, int wide, int men, int row)
            {
                int stood = _fill.Count;
                List<Point> rank = Lay(now, wide, row % 2 == 1, true);
                _fill.Back(stood);
                if (rank.Count < men || row > 2 && rank.Count * 3 < wide) return null;
                rank = Middle(rank, men);
                foreach (Point p in rank)
                {
                    if (!_fill.Room(p.X, p.Y, p.Z) || !Fits(p)) { _fill.Back(stood); return null; }
                    _fill.Stand(p.X, p.Y, p.Z);
                }
                return rank;
            }

            /// <summary>On a wall only foot soldiers stand in a third and fourth rank, as many as there are, and nobody behind them.</summary>
            private List<Point> Shallow(List<Point> rank, int stood, int row, ref int foot)
            {
                if (_castle == null) return rank;
                List<Point> high = rank.FindAll(p => _castle.Floor(p.X, p.Y, p.Z) != 0);
                int may = row >= Foot ? 0 : Math.Min(foot, high.Count);
                foot -= may;
                if (may == high.Count) return rank;
                var gone = new HashSet<Point>(high);
                gone.ExceptWith(high.GetRange((high.Count - may) / 2, may));
                rank.RemoveAll(gone.Contains);
                _fill.Back(stood);
                foreach (Point p in rank) _fill.Stand(p.X, p.Y, p.Z);
                return rank;
            }

            private void Put(ShapedResult r, List<Point> rank, int row)
            {
                foreach (Point p in rank) r.Places.Add(new ShapedPlace { X = p.X, Y = p.Y, Z = p.Z, Fx = p.Nx, Fy = p.Ny, Row = row, Along = p.S, Floor = _castle == null ? 0 : _castle.Floor(p.X, p.Y, p.Z) });
            }

            // ---- where a rank can stand

            private List<Stretch> Front(List<Point> way, List<Point> ok)
            {
                var all = new List<Stretch>();
                for (int i = 0; i < ok.Count; i++)
                {
                    Point p = ok[i], e;
                    if (i == 0 || ok[i - 1].No + 1 != p.No || p.Cut)
                    {
                        all.Add(new Stretch());
                        if (!p.Cut && p.No > 0 && (e = Edge(p, way[p.No - 1])) != null) all[all.Count - 1].Add(e, 0);
                    }
                    all[all.Count - 1].Add(p, 0);
                    Point next = p.No + 1 < way.Count ? way[p.No + 1] : null;
                    if (next != null && !next.Cut && (e = Edge(p, next)) != null) all[all.Count - 1].Add(e, 0);
                }
                return all;
            }

            /// <summary>The ground ends between these two points of the line: how far one gets.</summary>
            private Point Edge(Point p, Point beyond)
            {
                if (beyond.Ok) return null;
                for (double t = 0.75; t > 0.2; t -= 0.25)
                {
                    double x = p.X + (beyond.X - p.X) * t, y = p.Y + (beyond.Y - p.Y) * t;
                    if (Room(_fill, _ground, x, y, p.Z, out double z) && !Barred(x, y, z))
                        return new Point { X = x, Y = y, Z = z, Low = z, S = p.S + (beyond.S - p.S) * t, Ux = p.Ux, Uy = p.Uy, Nx = p.Nx, Ny = p.Ny, Kind = p.Kind, No = p.No, Ok = true };
                }
                return null;
            }

            /// <summary>A stair stays free, and riders stand on no floor.</summary>
            private bool Barred(double x, double y, double z) { return _castle != null && (_castle.Stair(x, y, z) || _ask.Mounted && _castle.Floor(x, y, z) != 0); }

            /// <summary>What other formations leave of it: a piece beside their men counts only when two of mine have room there side by side.</summary>
            private List<Stretch> Left(List<Stretch> all)
            {
                if (!_fill.Others) return all;
                var left = new List<Stretch>();
                foreach (Stretch s in all)
                {
                    double from = -1, to = 0;
                    int j = 0;
                    for (double t = 0; ; t = t + 0.1 < s.Length ? t + 0.1 : s.Length)
                    {
                        Point p = s.Spot(t, ref j);
                        bool free = !_fill.Other(p.X, p.Y, p.Z), end = t >= s.Length;
                        if (free) { if (from < 0) from = t; to = t; }
                        if (from >= 0 && (end || !free))
                        {
                            if (from == 0 && end && free) left.Add(s); else if (to - from >= _ask.Across) left.Add(s.Part(from, to));
                            from = -1;
                        }
                        if (end) break;
                    }
                }
                return left;
            }

            /// <summary>The files behind a piece of the front, and how far back each may go: never past the centre of a bend.</summary>
            private static List<Point> Files(Stretch front)
            {
                var files = new List<Point>();
                double last = 0;
                for (int i = 0; i < front.At.Count; i++)
                {
                    Point p = front.At[i], q = files.Count == 0 ? p : files[files.Count - 1];
                    bool spread = (p.Nx - q.Nx) * q.Ux + (p.Ny - q.Ny) * q.Uy < -0.005;
                    // round a sharp corner each point of the line has its file: straight from one side of it to the other a man would stand right beside the front
                    if (i > 0 && i + 1 < front.At.Count && front.Far[i] - last < (spread ? Bulge : Column) - 0.05 && p.Nx * q.Nx + p.Ny * q.Ny > 0.9) continue;
                    files.Add(p);
                    last = front.Far[i];
                }
                for (int i = 0; i < files.Count; i++)
                {
                    Point p = files[i], a = p, b = p;
                    for (int k = i; k >= 0 && p.S - files[k].S < 1.7; k--) a = files[k];
                    for (int k = i; k < files.Count && files[k].S - p.S < 1.7; k++) b = files[k];
                    double turn = b.S - a.S < 0.1 ? 0 : ((b.Nx - a.Nx) * p.Ux + (b.Ny - a.Ny) * p.Uy) / (b.S - a.S);
                    p.Most = turn > 0.001 ? 1 / turn : 1000;
                }
                files[0].Begins = true;
                return files;
            }

            /// <summary>So far back this file comes nearer to another part of the line than to its own: there other files stand.</summary>
            private bool Strays(Point p, double back)
            {
                double x = p.X - p.Nx * back, y = p.Y - p.Ny * back, near = back - Math.Min(Loose, 0.3 * back);
                foreach (Point q in _line) if ((q.X - x) * (q.X - x) + (q.Y - y) * (q.Y - y) < near * near) return true;
                return false;
            }

            private static double Apart(Point a, Point b, double back) { return b.Begins ? 0 : Way(a.X - a.Nx * back, a.Y - a.Ny * back, b.X - b.Nx * back, b.Y - b.Ny * back); }

            /// <summary>
            /// The next rank, so far behind the front: a file ends for good where a man can't go on. span: only so many metres of it, about the middle; the files beside them are asked when they are
            /// needed. all: there are no others.
            /// </summary>
            private List<Stretch> Deeper(List<Point> files, double back, double span, out bool all)
            {
                int from = 0, to = files.Count;
                double length = 0;
                for (int i = 1; i < files.Count; i++) length += Apart(files[i - 1], files[i], back);
                for (bool first = true; length > span && to - from > 1; first = !first)
                {
                    length -= first ? Apart(files[from], files[from + 1], back) : Apart(files[to - 2], files[to - 1], back);
                    if (first) from++; else to--;
                }
                all = from == 0 && to == files.Count;
                for (int i = from; i < to; i++) Go(files[i], back);
                // between a file that goes on and one that ends the ground ends somewhere, and between two that have spread far apart something may lie: look closer
                for (int i = from; i + 1 < to; i++)
                    while (Closer(files[i], files[i + 1], back))
                    {
                        Point a = files[i], b = files[i + 1], less = a.Got <= b.Got ? a : b, m = a.To(b, 0.5);
                        // as far back as both were open nothing lies between them
                        m.Got = Math.Min(back - _ask.Deep, less.Got);
                        m.Low = Math.Abs(a.Got - b.Got) < 0.01 ? (a.Was + b.Was) / 2 : less.Was;
                        Go(m, back);
                        files.Insert(i + 1, m);
                        to++;
                    }
                var open = new List<Stretch>();
                Point last = null;
                for (int i = from; i < to; i++)
                {
                    Point p = files[i];
                    if (!p.Shut)
                    {
                        if (last == null || p.Begins || last.Nx * p.Nx + last.Ny * p.Ny < 0) open.Add(new Stretch());
                        open[open.Count - 1].Add(p, back);
                    }
                    last = p.Shut ? null : p;
                }
                return open;
            }

            private static bool Closer(Point a, Point b, double back)
            {
                double along = b.S - a.S;
                if (b.Begins || a.Shut && b.Shut || along < 0.02 || a.Nx * b.Nx + a.Ny * b.Ny < 0) return false;
                return a.Shut != b.Shut ? along > 0.15 : Apart(a, b, back) > Column + 0.05;
            }

            /// <summary>One file goes on, rank by rank, until it is so far behind the front: never over a wall, down an edge or through water, up no stair, and not in among other files.</summary>
            private void Go(Point p, double to)
            {
                int steps = Strides;
                while (!p.Shut && p.Got < to - 0.01)
                {
                    double next = p.Got + _ask.Deep;
                    p.Was = p.Low;
                    if (p.Most < next || Strays(p, next) || Stopped(p.X, p.Y, p.Nx, p.Ny, next)) { p.Shut = true; return; }
                    for (int n = 1; n <= steps; n++)
                    {
                        double back = p.Got + _ask.Deep * n / steps, x = p.X - p.Nx * back, y = p.Y - p.Ny * back, z;
                        if (!_ground.Stand(x, y, p.Low, out z) || _castle != null && _castle.Stair(x, y, z)) { p.Shut = true; return; }
                        p.Low = z;
                    }
                    p.Got = next;
                }
            }

            /// <summary>The way back from this point of the front ends no deeper than this, because it did for a man close by.</summary>
            private bool Stopped(double x, double y, double nx, double ny, double back)
            {
                double near = Math.Max(Thin, _ask.Across / 2);
                foreach (double[] s in _stops) if (s[2] < back + 0.01 && Way(x - nx * s[2], y - ny * s[2], s[0], s[1]) < near) return true;
                return false;
            }

            /// <summary>
            /// From the man straight before him one gets to this place: the ground is asked closer than for the files, and nothing solid stands between the two. A fence is thinner than a file's stride,
            /// and a rock is not always cut out of the walking ground. Whatever stops him ends the files beside him for good (battle-shaped.first-obstacle).
            /// </summary>
            private bool Led(Point p)
            {
                double x = p.X + p.Nx * _ask.Deep, y = p.Y + p.Ny * _ask.Deep, z = p.Was;
                int steps = Strides;
                bool way = true;
                if (_ask.Deep / steps > Pace)          // in the middle between two spots the files have asked
                    for (int n = 0; way && n < steps; n++) way = _ground.Stand(x - p.Nx * _ask.Deep * (n + 0.5) / steps, y - p.Ny * _ask.Deep * (n + 0.5) / steps, z, out z);
                if (way && _ground.Free(x, y, p.Was + Chest, p.X, p.Y, p.Z + Chest)) return true;
                _stops.Add(new[] { p.X, p.Y, _back });
                return false;
            }

            private int Strides { get { return (int)Math.Ceiling(_ask.Deep / Math.Min(Stride, _ask.Deep / 2) - 1e-6); } }

            // ---- who stands where in it

            /// <summary>
            /// As many places as there are on these stretches, but no more than so many: one every Across metres, in the middle of each stretch; when there are more places than men, evenly from
            /// end to end. odd: every other rank stands half a place to the side, so that its men look between those before them. tried: without asking the ground.
            /// </summary>
            private List<Point> Lay(List<Stretch> all, int most, bool odd, bool tried)
            {
                var rank = new List<Point>();
                if (all.Count == 0 || most <= 0) return rank;
                int stood = _fill.Count, room = 0;
                var fits = new int[all.Count];
                var slack = new double[all.Count];
                double length = 0;
                for (int k = 0; k < fits.Length; k++)
                {
                    fits[k] = Walk(all[k], 0, _ask.Across, 100000, false, true, null, out double end);
                    slack[k] = all[k].Length - end;
                    room += fits[k];
                    length += all[k].Length;
                }
                _fill.Back(stood);
                var fewer = new bool[all.Count];
                if (room > most)
                {
                    Stretch one = Stretch.Join(all);
                    if (most == 1) { Walk(one, length / 2, _ask.Across, 1, false, tried, rank, out double _); if (rank.Count == 1) return rank; }
                    double gap = length / Math.Max(1, most - 1), open = Way(one.X[0], one.Y[0], one.X[one.X.Count - 1], one.Y[one.Y.Count - 1]), end = length;
                    if (open < Math.Min(gap, 2 * _ask.Across) && length > 4 * open) end = length + open - (length + open) / most;      // a ring: the last man stands before the first, not on him
                    if (gap >= _ask.Across)
                    {
                        if (Walk(one, 0, end / Math.Max(1, most - 1), most, odd, tried, rank, out double _, end) == most) return rank;
                        _fill.Back(stood);
                        rank.Clear();
                    }
                    for (; room > most; room--)
                    {
                        int least = -1;                // where one man less makes the smallest gap; a piece with one man last
                        double gaps = double.MaxValue;
                        for (int k = 0; k < fits.Length; k++)
                        {
                            double g = fits[k] == 0 ? double.MaxValue : fits[k] == 1 ? 1000 + all[k].Length : all[k].Length / fits[k];
                            if (g < gaps) { gaps = g; least = k; }
                        }
                        fits[least]--;
                        fewer[least] = true;
                    }
                }
                for (int k = 0; k < fits.Length; k++)
                {
                    if (fits[k] == 0) continue;
                    int before = _fill.Count, had = rank.Count;
                    bool even = fewer[k] && fits[k] > 1;
                    if (Walk(all[k], even ? 0 : fewer[k] ? all[k].Length / 2 : slack[k] / 2, even ? all[k].Length / (fits[k] - 1) : _ask.Across, fits[k], odd, tried, rank, out double _, even ? all[k].Length : -1) == fits[k]) continue;
                    // at a sharp corner they come too near to each other: once more from the end, close up
                    List<Point> first = rank.GetRange(had, rank.Count - had);
                    _fill.Back(before);
                    rank.RemoveRange(had, rank.Count - had);
                    if (Walk(all[k], 0, _ask.Across, fits[k], false, tried, rank, out double _) >= first.Count) continue;
                    _fill.Back(before);
                    rank.RemoveRange(had, rank.Count - had);
                    foreach (Point p in first) _fill.Stand(p.X, p.Y, p.Z);
                    rank.AddRange(first);
                }
                return rank;
            }

            /// <summary>
            /// Man after man along a stretch; where one can't stand, the next spot that is free. to: the last one stands there, and the gaps give way for it; -1: the gap stays as it is. tried: without
            /// asking the ground. end: where the last one stands.
            /// </summary>
            private int Walk(Stretch s, double from, double gap, int men, bool odd, bool tried, List<Point> into, out double end, double to = -1)
            {
                int j = 0, n = 0;
                end = from;
                for (double t = from; n < men && t <= s.Length + 1e-6;)
                {
                    // half a place to the side, but for the men at both ends; so the rank has as many places as the one before it
                    double aside = odd ? Math.Min(0.5, 0.08 * Math.Min(n, men - 1 - n)) * gap : 0;
                    Point p = s.Spot(t + aside, ref j);
                    if (!_fill.Room(p.X, p.Y, p.Z) || Stopped(p.X + p.Nx * _back, p.Y + p.Ny * _back, p.Nx, p.Ny, _back) || !tried && !Fits(p)) { t += 0.1; continue; }
                    _fill.Stand(p.X, p.Y, p.Z);
                    into?.Add(p);
                    end = t;
                    n++;
                    if (to >= 0 && n < men) gap = (to - t) / (men - n);
                    t += gap;
                }
                return n;
            }

            private bool Fits(Point p)
            {
                if (!_ground.Stand(p.X, p.Y, p.Z, out double z) || _ground.Held(p.X, p.Y, z) || Barred(p.X, p.Y, z)) return false;
                p.Z = z;
                return _back == 0 || Led(p);
            }
        }

        private static bool Room(ShapedFill fill, IShapedGround ground, double x, double y, double near, out double z)
        {
            z = near;                                  // whether somebody stands there costs less to know than the ground
            return fill.Room(x, y, near) && ground.Stand(x, y, near, out z) && !ground.Held(x, y, z) && fill.Room(x, y, z);
        }

        // ---------------------------------------------------------------- archers on a wall

        /// <summary>
        /// A line of archers that runs over a wall, or over a wall and open ground: each piece gets its share of the men by its length. The wall's part fills its stations. Whom they have no room for
        /// stands in ranks on the stretches of the wall that have none, and the rest in ranks on the open pieces. False: nobody can shoot from here, all stand in ranks along the line.
        /// </summary>
        private static bool Mixed(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, List<Point> way, List<Point> ok, ShapedFill fill, ShapedResult r)
        {
            if (castle == null || !castle.Ready || ask.Shooters <= 0 || ask.Mounted) return false;
            // runs over floors and over open ground
            var runs = new List<List<Point>>();
            var wall = new List<bool>();
            foreach (Point p in ok)
            {
                int cell = castle.Near(p.X, p.Y, p.Z, 1.2);
                bool up = p.Kind != Kind.Open || castle.IsFloor(cell >= 0 ? cell : castle.Start(p.X, p.Y, p.Z));
                if (runs.Count == 0 || wall[wall.Count - 1] != up) { runs.Add(new List<Point>()); wall.Add(up); }
                runs[runs.Count - 1].Add(p);
            }
            while (runs.Count > 1)
            {
                int n = 0;                             // the shortest: when it is no piece of its own it joins what lies on both sides of it
                for (int k = 1; k < runs.Count; k++) if (runs[k].Count < runs[n].Count) n = k;
                if (runs[n].Count * Step >= Piece) break;
                int from = Math.Max(0, n - 1), to = Math.Min(runs.Count - 1, n + 1);
                wall[from] = !wall[n];
                for (int k = from + 1; k <= to; k++) runs[from].AddRange(runs[k]);
                runs.RemoveRange(from + 1, to - from);
                wall.RemoveRange(from + 1, to - from);
            }
            var high = new List<Point>();
            var open = new List<List<Point>>();
            for (int n = 0; n < runs.Count; n++) if (wall[n]) high.AddRange(runs[n]); else open.Add(runs[n]);
            if (high.Count == 0) return false;
            int share = (int)Math.Round(ask.Men * high.Count / (double)ok.Count);
            List<List<Point>> bare = Stations(Part(ask, share, Math.Min(ask.Shooters, share)), ground, castle, high, fill, r);
            if (bare == null) return false;
            int foot = ask.Men - ask.Shooters - r.Places.FindAll(p => p.Row > 1).Count;       // the rows farther back behind the shooters are theirs
            Spread(ask, share - r.Places.Count, foot, ground, castle, way, bare, fill, r);
            Spread(ask, ask.Men - r.Places.Count, foot, ground, castle, way, open, fill, r);
            return true;
        }

        /// <summary>So many men in ranks over several pieces, each piece as many as its length asks for.</summary>
        private static void Spread(ShapedAsk ask, int men, int foot, IShapedGround ground, ShapedCastle castle, List<Point> way, List<List<Point>> pieces, ShapedFill fill, ShapedResult r)
        {
            double length = 0;
            foreach (List<Point> l in pieces) length += l.Count;
            foreach (List<Point> l in pieces)
            {
                int some = (int)Math.Round(men * l.Count / length), had = r.Places.Count;
                length -= l.Count;
                if (some > 0) Ranks(ask, some, foot, ground, castle, way, l, fill, r);
                men -= r.Places.Count - had;
                for (int i = had; i < r.Places.Count; i++) if (r.Places[i].Row >= Archers && r.Places[i].Floor != 0) foot--;
            }
        }

        /// <summary>The same order for some of the men.</summary>
        private static ShapedAsk Part(ShapedAsk ask, int men, int shooters)
        {
            return new ShapedAsk { Line = ask.Line, Men = men, Shooters = shooters, Across = ask.Across, Deep = ask.Deep, Mounted = ask.Mounted, Look = ask.Look, From = ask.From, Edge = ask.Edge, Stays = ask.Stays, Taken = ask.Taken, Side = ask.Side, Later = ask.Later };
        }

        /// <summary>Stretches of the line on a wall, 3 m or longer, with no station beside them.</summary>
        private static List<List<Point>> Bare(List<Point> walls, List<ShapedCastle.Station> line, Dictionary<ShapedCastle.Station, Point> along)
        {
            var near = new List<double>();
            foreach (ShapedCastle.Station s in line) if (s.Gate > 0 || s.Sees.Count >= ShapedFill.Least * s.Field) near.Add(along[s].S);
            near.Sort();
            var bare = new List<List<Point>>();
            int k = 0;
            Point last = null;
            foreach (Point p in walls)
            {
                while (k < near.Count && near[k] < p.S - Beside) k++;
                if (k < near.Count && near[k] <= p.S + Beside) { last = null; continue; }
                if (last == null || p.No != last.No + 1) bare.Add(new List<Point>());
                bare[bare.Count - 1].Add(p);
                last = p;
            }
            bare.RemoveAll(l => l.Count * Step < Piece);
            return bare;
        }

        /// <summary>
        /// Fewer archers than places hold all of the line (battle-shaped.fewer): it is cut into as many pieces as there are archers, all of one length, and each gets one. In his piece the best view counts
        /// (battle-shaped.best-view), and of places that see about as much the one nearer to its middle. Nobody is put behind a tooth for it with a gap close by, nor on a stretch from which less than half
        /// as much is seen as from the best: he goes where there is more.
        /// </summary>
        private static void Share(List<ShapedCastle.Station> line, int shooters, List<Point> ok, Dictionary<ShapedCastle.Station, Point> along, ShapedFill fill)
        {
            double View(ShapedCastle.Station s) { return s.Sees.Count / (double)s.Field; }
            double best = 0, each = ok.Count / (double)Math.Max(1, shooters);
            foreach (ShapedCastle.Station s in line) best = Math.Max(best, View(s));
            var at = new Dictionary<Point, double>();
            for (int i = 0; i < ok.Count; i++) at[ok[i]] = i / each;
            List<ShapedCastle.Station> good = line.FindAll(s => 2 * View(s) >= best && !line.Exists(t => Math.Abs(along[t].S - along[s].S) <= Close && View(s) < Poor * View(t)));
            double Off(double t) { return Math.Abs(t - Math.Floor(t) - 0.5) * each * Step; }       // metres from the middle of its piece
            fill.Take(good, shooters, s => Gate(s) - View(s) * Math.Min(0.5, OffMiddle * Off(at[along[s]])), s => (int)at[along[s]], 1);
        }

        /// <summary>
        /// The stations of a line on a wall, or of its part there. Gives the stretches that have none, for ranks; null: there is no station at all, on no floor and none before it, and nobody has a
        /// place yet.
        /// </summary>
        private static List<List<Point>> Stations(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, List<Point> ok, ShapedFill fill, ShapedResult r)
        {
            List<Point> walls = ok.FindAll(p => p.Kind != Kind.Open);
            var along = new Dictionary<ShapedCastle.Station, Point>();
            List<ShapedCastle.Station> line = Along(walls, castle, ground, along), front = null;
            List<List<Point>> bare = Bare(ok, line, along);
            if (bare.Count > 0 && ask.Shooters > 0)
            {
                // along the middle of a wide walk: the stations straight before it, on the same floor
                front = Front(ok, castle, ground, along);
                var far = new HashSet<Point>();
                foreach (List<Point> l in bare) far.UnionWith(l);
                line.AddRange(front.FindAll(s => far.Contains(along[s]) && Math.Abs(s.Z - along[s].Z) <= Level && s.Floor == castle.Floor(along[s].X, along[s].Y, along[s].Z)));
                bare = Bare(ok, line, along);
            }
            Share(line, ask.Shooters, ok, along, fill);
            fill.Take(line, ask.Shooters - fill.Chosen.Count, Gate, null, 0);
            // men who look into the yard, and more than it has stations for: the others go to the outer edge and look out
            List<Point> inner = walls.FindAll(p => p.Kind == Kind.Inner);
            if (fill.Chosen.Count < ask.Shooters && inner.Count > 0) fill.Take(Outer(inner, castle, ground, along), ask.Shooters - fill.Chosen.Count, Gate, null, 0);
            int onLine = fill.Chosen.Count;
            if (onLine < ask.Shooters)
            {
                // before anybody waits: the other floors of what the line passes, and what lies between it and the field
                List<ShapedCastle.Station> more = Storeys(ok, castle, ground, along);
                more.AddRange(front ?? Front(ok, castle, ground, along));
                fill.Take(more, ask.Shooters - onLine, Gate, null, 0);
            }
            if (fill.Chosen.Count == 0 && ask.Shooters > 0) return null;
            List<ShapedFill.Man> level = fill.Chosen.FindAll(m => Math.Abs(m.Z - along[m.At].Z) <= Level), other = fill.Chosen.FindAll(m => Math.Abs(m.Z - along[m.At].Z) > Level);
            onLine = level.Count;
            r.OtherFloors = other.Count;
            r.CanShoot = fill.Chosen.Count;
            level.AddRange(other);
            foreach (ShapedFill.Man m in level)
                r.Places.Add(new ShapedPlace { X = m.X, Y = m.Y, Z = m.Z, Fx = m.At.Fx, Fy = m.At.Fy, View = m.View, Along = along[m.At].S, Floor = m.At.Floor, Station = m.At.Number });
            // close behind the shooters on the line: one row of archers, and what there is room for of those who don't shoot
            int others = ask.Men - ask.Shooters, rows = others > 0 ? 3 : 1;
            double back = Math.Max(0.9, ask.Deep);
            for (int row = 1; row <= rows; row++)
                for (int i = 0; i < onLine && r.Places.Count < ask.Men; i++)
                {
                    if (row > 1 && others <= 0) break;     // archers stand one row deep there: only foot soldiers stand deeper
                    ShapedPlace before = r.Places[i];
                    if (!Room(fill, ground, before.X - before.Fx * row * back, before.Y - before.Fy * row * back, before.Z, out double z)) continue;
                    double x = before.X - before.Fx * row * back, y = before.Y - before.Fy * row * back;
                    if (Math.Abs(z - before.Z) > 0.8 || castle.Stair(x, y, z) || castle.Floor(x, y, z) != before.Floor) continue;
                    fill.Stand(x, y, z);
                    if (row > 1) others--;
                    r.Places.Add(new ShapedPlace { X = x, Y = y, Z = z, Fx = before.Fx, Fy = before.Fy, Row = row, Along = before.Along, Floor = before.Floor });
                }
            return bare;
        }

        /// <summary>The stations beside the line, over the edge its men look over, each with its place along the line.</summary>
        private static List<ShapedCastle.Station> Along(List<Point> walls, ShapedCastle castle, IShapedGround ground, Dictionary<ShapedCastle.Station, Point> along)
        {
            var away = new Dictionary<ShapedCastle.Station, double>();
            var close = new List<ShapedCastle.Station>();
            for (int i = 0; i < walls.Count; i += 2)
            {
                Point p = walls[i];
                close.Clear();
                castle.Around(p.X, p.Y, p.Z, Beside, 1.0, p.Kind == Kind.Inner, close);
                // with the same kind of ground on both sides only those over the edge his piece looks over (battle-shaped.one-side); round a corner some look aside. An opening above a gate has no side, but who
                // sees the court behind the gate from the wall beside it looks over an edge like any other
                close.RemoveAll(s => Gate(s) <= 0 && castle.Outward(s, p.Nx, p.Ny) < -0.5);
                if (p.Kind == Kind.Inner)
                {
                    // round the opening above a gate both sides are the castle's own
                    int yard = close.Count;
                    castle.Around(p.X, p.Y, p.Z, Beside, 1.0, false, close);
                    for (int k = close.Count - 1; k >= yard; k--) if (Gate(close[k]) <= 0) close.RemoveAt(k);
                }
                foreach (ShapedCastle.Station s in close) Nearer(s, p, away, along);
            }
            return Free(away.Keys, castle, ground);
        }

        /// <summary>Beside a line along the inner edge: the stations on the outer edge of the same wall.</summary>
        private static List<ShapedCastle.Station> Outer(List<Point> inner, ShapedCastle castle, IShapedGround ground, Dictionary<ShapedCastle.Station, Point> along)
        {
            var away = new Dictionary<ShapedCastle.Station, double>();
            var close = new List<ShapedCastle.Station>();
            for (int i = 0; i < inner.Count; i += 3)
            {
                Point p = inner[i];
                int floor = castle.Floor(p.X, p.Y, p.Z);
                close.Clear();
                castle.Around(p.X, p.Y, p.Z, Across1, 1.5, false, close);
                foreach (ShapedCastle.Station s in close)
                    if (s.Floor == floor && Math.Abs((s.X - p.X) * p.Ux + (s.Y - p.Y) * p.Uy) < 1.5) Nearer(s, p, away, along);
            }
            return Free(away.Keys, castle, ground);
        }

        /// <summary>
        /// Stations on the other floors of the tower or the covered walk the line passes, the top included. What it doesn't lead through or under is left alone.
        /// </summary>
        private static List<ShapedCastle.Station> Storeys(List<Point> ok, ShapedCastle castle, IShapedGround ground, Dictionary<ShapedCastle.Station, Point> along)
        {
            var floors = new Dictionary<int, List<Point>>();
            var here = new List<int>();
            for (int i = 0; i < ok.Count; i += 3)
            {
                here.Clear();
                castle.Storeys(ok[i].X, ok[i].Y, ok[i].Z, here);
                foreach (int f in here) { if (!floors.TryGetValue(f, out List<Point> l)) floors[f] = l = new List<Point>(); l.Add(ok[i]); }
            }
            var away = new Dictionary<ShapedCastle.Station, double>();
            if (floors.Count > 0)
                foreach (ShapedCastle.Station s in castle.Stations)
                {
                    if (s.Inside || along.ContainsKey(s) || !floors.TryGetValue(s.Floor, out List<Point> l)) continue;
                    Point best = null;
                    double least = InTower * InTower;
                    foreach (Point p in l) { double d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y); if (d < least) { least = d; best = p; } }
                    if (best != null) Nearer(s, best, away, along);
                }
            return Free(away.Keys, castle, ground);
        }

        /// <summary>
        /// Stations that lie straight before one of the line's points, on the side of the field: a bastion, a widening of its walk, the walk's front edge when the line runs
        /// along its middle, a front walk a little lower or higher. Where the men look into the yard: those at that edge of the same floor.
        /// </summary>
        private static List<ShapedCastle.Station> Front(List<Point> ok, ShapedCastle castle, IShapedGround ground, Dictionary<ShapedCastle.Station, Point> along)
        {
            var away = new Dictionary<ShapedCastle.Station, double>();
            var close = new List<ShapedCastle.Station>();
            var starts = new List<int>();
            for (int i = 0; i < ok.Count; i += 2)
            {
                Point p = ok[i];
                int floor = castle.Floor(p.X, p.Y, p.Z);
                if (floor == 0) continue;
                bool inner = p.Kind == Kind.Inner;
                starts.Add(castle.Near(p.X, p.Y, p.Z, 1.2));
                close.Clear();
                castle.Around(p.X, p.Y, p.Z, inner ? Across1 : Before, inner ? Level : Lower, inner, close);
                foreach (ShapedCastle.Station s in close)
                {
                    double dx = s.X - p.X, dy = s.Y - p.Y;
                    if (inner && (s.Floor != floor || castle.Outward(s, p.Nx, p.Ny) < 0.5)) continue;
                    if (along.ContainsKey(s) && !away.ContainsKey(s) || dx * p.Nx + dy * p.Ny <= 0 || Math.Abs(dx * p.Ux + dy * p.Uy) > 1) continue;
                    Nearer(s, p, away, along);
                }
            }
            if (away.Count == 0) return new List<ShapedCastle.Station>();
            Dictionary<int, float> metres = castle.Metres(starts, OnFoot);
            return Free(away.Keys, castle, ground).FindAll(s => metres.ContainsKey(castle.Knot(s.Cell)));
        }

        /// <summary>An opening above a gate shows nothing of the field. It counts all the same, after those that do.</summary>
        private static double Gate(ShapedCastle.Station s) { return s.Gate > 0 && s.Sees.Count < ShapedFill.Least * s.Field ? ShapedFill.Least * (1 + s.Gate) : 0; }

        private static void Nearer(ShapedCastle.Station s, Point p, Dictionary<ShapedCastle.Station, double> away, Dictionary<ShapedCastle.Station, Point> along)
        {
            double d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (away.TryGetValue(s, out double had) && had <= d) return;
            away[s] = d;
            along[s] = p;
        }

        /// <summary>Those of them that see something, that nobody holds, and that lie at the edge they look over: from the other side of a walk one sees out as well, but no line has its men there.</summary>
        private static List<ShapedCastle.Station> Free(ICollection<ShapedCastle.Station> all, ShapedCastle castle, IShapedGround ground)
        {
            var l = new List<ShapedCastle.Station>();
            foreach (ShapedCastle.Station s in all) if ((s.Sees.Count > 0 || s.Gate > 0) && castle.AtEdge(s) && !ground.Held(s.X, s.Y, s.Z)) l.Add(s);
            l.Sort((a, b) => a.Number.CompareTo(b.Number));
            return l;
        }

        // ---------------------------------------------------------------- whoever has no place

        /// <summary>Those the front has no room for: below in the yard near the way up; where there is none, behind the line.</summary>
        private static void Wait(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, List<Point> way, List<Point> ok, ShapedFill fill, ShapedResult r)
        {
            int left = ask.Men - r.Places.Count, wide = r.Places.FindAll(p => p.Row == 0).Count, row = -1;
            if (left <= 0) return;
            foreach (ShapedPlace p in r.Places) row = Math.Max(row, p.Row);
            Point mid = ok[ok.Count / 2];
            var room = new List<double[]>();
            Dictionary<int, float> near = null;        // on a wall: what lies so near on foot that they are back up in time. While there is room there nobody is sent farther to wait (battle-shaped.wait-reach)
            double[] below = null;
            var from = new List<int>();
            bool wall = castle != null && !ask.Mounted && castle.Floor(mid.X, mid.Y, mid.Z) != 0;
            void At(double[] foot)
            {
                foreach (double[] q in castle.Room(foot, left - room.Count, ask.Across, p => Room(fill, ground, p[0], p[1], p[2], out double _), near))
                    if (Room(fill, ground, q[0], q[1], q[2], out double z)) { fill.Stand(q[0], q[1], z); room.Add(new[] { q[0], q[1], z }); }
            }
            // from a wall nobody is sent out through an open gate to wait
            bool May(double x, double y, double z) { return !wall || (near == null || castle.Within(near, x, y, z)) && !castle.OnField(x, y, z); }
            if (wall)
            {
                for (int i = 0; i < ok.Count; i += 4) from.Add(castle.Near(ok[i].X, ok[i].Y, ok[i].Z, 1.2));
                near = castle.Metres(from, WaitReach);
                below = castle.Below(mid.X, mid.Y, mid.Z);
                if (below != null && castle.Within(near, below[0], below[1], below[2])) At(below);
                // where one comes down first there can be hardly more than a landing: then the next piece of yard
                if (room.Count < left) foreach (double[] foot in castle.Yards(from, near)) if (room.Count < left) At(foot);
            }
            if (room.Count < left)
            {
                double reach = 0;
                foreach (ShapedPlace p in r.Places) reach = Math.Max(reach, Way(mid.X, mid.Y, p.X, p.Y));
                // in the open what lies before the line is judged by all I drew, also where nobody can stand along it
                var side = new Side(castle == null ? way : ok);
                Behind(ask, left, mid, ok, side, reach, ground, castle, fill, room, May);
                if (near != null && room.Count < left)
                {
                    // the yards near by are full and the walk too: better far off than without a place, the nearest first
                    near = null;
                    At(below);
                    if (room.Count < left) foreach (double[] foot in castle.Yards(from, castle.Metres(from, WaitFar))) if (room.Count < left) At(foot);
                    if (room.Count < left) Behind(ask, left, mid, ok, side, reach, ground, castle, fill, room, May);
                }
            }
            if (wide == 0) wide = Math.Max(1, Math.Min(room.Count, (int)(r.Stands / ask.Across)));        // others hold the whole line
            double rx = mid.Ny, ry = -mid.Nx;          // to the right of where they look
            for (int i = 0; i < room.Count; i++)
                r.Places.Add(new ShapedPlace { X = room[i][0], Y = room[i][1], Z = room[i][2], Fx = mid.Nx, Fy = mid.Ny, Row = row + 1 + i / wide, Waits = true, Along = (room[i][0] - mid.X) * rx + (room[i][1] - mid.Y) * ry });
            r.Waiting = room.Count;
        }

        /// <summary>
        /// How far before the line a spot lies (metres); behind it that is less than nothing. Beside the line it is the look of the nearest man there that counts. Beyond one of its ends it is the look of
        /// the whole line as well: where two legs of a bent line both look away from it, all the ground behind them is behind the line. Where the men look along the line, straight across a wall's walk,
        /// what lies to its sides is behind them as well: else there would be nothing.
        /// </summary>
        private sealed class Side
        {
            private readonly List<Point> _line;
            private readonly int _some;
            private readonly double _x, _y;            // which way the whole line looks; 0, 0: every way

            internal Side(List<Point> line)
            {
                _line = line;
                _some = Math.Max(1, line.Count / 80);
                double x = 0, y = 0;
                foreach (Point p in line) { x += p.Nx; y += p.Ny; }
                double l = Math.Sqrt(x * x + y * y);
                if (l < OneSided * line.Count) return;
                _x = x / l;
                _y = y / l;
            }

            /// <summary>
            /// wide: how much more counts beyond an end that lies before the man there by his own look: 0 nothing of it, 1 all that is farther beyond it than before him. off: how far away the line is.
            /// </summary>
            internal double Ahead(double x, double y, int wide, out double off)
            {
                int at = 0, last = _line.Count - 1;
                off = double.MaxValue;
                for (int k = 0; ; k = Math.Min(last, k + _some))
                {
                    double d = Way(_line[k].X, _line[k].Y, x, y);
                    if (d < off) { off = d; at = k; }
                    if (k == last) break;
                }
                Point near = _line[at];
                double dx = x - near.X, dy = y - near.Y, ahead = dx * near.Nx + dy * near.Ny;
                if (ahead < 0.1 && Math.Abs(near.Ux * near.Nx + near.Uy * near.Ny) > 0.7) return Math.Min(ahead, 0.1 - off);
                if (last == 0 || at != 0 && at != last) return ahead;
                double beyond = (dx * near.Ux + dy * near.Uy) * (at == 0 ? -1 : 1);
                if (beyond <= 0.1) return ahead;
                return _x == 0 && _y == 0 ? Math.Max(ahead, off) : Math.Max(dx * _x + dy * _y, ahead - wide * beyond);
            }
        }

        /// <summary>
        /// Ground to wait on, the nearest to the line's middle first: wherever one gets on foot from the line without coming before it, and at least as far back as a second rank stands. Behind a ditch
        /// or a wall nobody is sent, unless there is a way round it, and nobody waits beside the front or before it (battle-shaped.no-room). First from one man's place straight to the next. Before they go
        /// off in a long thin file more of what lies beyond the line's ends counts as well, last nearly all of it: behind the gap of a ring that is almost closed there is little else. Only where that
        /// doesn't bring enough, over squares so small that no gate and no lane is missed: there are many of them. reach: how far from the line's middle the ranks go.
        /// </summary>
        private static void Behind(ShapedAsk ask, int men, Point mid, List<Point> ok, Side side, double reach, IShapedGround ground, ShapedCastle castle, ShapedFill fill, List<double[]> room, Func<double, double, double, bool> may)
        {
            double apart = Math.Max(1, Math.Max(ask.Across, ask.Deep));
            int fine = (int)Math.Ceiling(apart / Sample);
            var squares = new Squares(ground, mid, apart / fine, ask.Deep);
            void Look(double far, int wide, int jump) { if (room.Count < men) Behind(ask, men, mid, ok, reach + far, ground, castle, fill, room, squares, side, wide, fine, jump, may); }
            Look(Farthest / 4, 0, fine);
            Look(Farthest / 2, 1, fine);
            Look(Farthest / 2, 4, fine);
            Look(Farthest, 4, fine);
            Look(Farthest, 4, 1);
        }

        /// <summary>fine: how many squares lie from one man to the next. jump: how many of them one goes at once. With one at a time a man gets room between the others, too, in the end.</summary>
        private static void Behind(ShapedAsk ask, int men, Point mid, List<Point> ok, double reach, IShapedGround ground, ShapedCastle castle, ShapedFill fill, List<double[]> room, Squares squares, Side side, int wide, int fine, int jump, Func<double, double, double, bool> may)
        {
            double apart = squares.Step * fine, least = 0.9 * Math.Min(apart, ask.Deep) - 0.001;
            var heap = new ShapedHeap();
            var ways = new List<int[]>();              // to which square, to the side and back, and from which
            var heights = new List<double>();          // the height one comes from
            var seen = new HashSet<long>();
            var spare = new List<double[]>();
            void Offer(int u, int v, int fromU, int fromV, double z)
            {
                int ring = Math.Max(Math.Abs(u), Math.Abs(v));
                if (ring * squares.Step > reach || seen.Contains(((long)u << 32) ^ (uint)v)) return;
                heap.Push(ways.Count, -ring - 0.001 * (Math.Abs(u) + Math.Abs(v)));
                ways.Add(new[] { u, v, fromU, fromV });
                heights.Add(z);
            }
            for (int i = 0; i < ok.Count; i++)
            {
                double x = ok[i].X - mid.X, y = ok[i].Y - mid.Y;
                int u = (int)Math.Round((x * squares.Sx + y * squares.Sy) / squares.Step), v = (int)Math.Round((-(x * mid.Nx + y * mid.Ny) - squares.First) / squares.Step);
                Offer((int)Math.Round(u / (double)jump) * jump, (int)Math.Round(v / (double)jump) * jump, u, v, ok[i].Z);
            }
            for (int tries = 0; tries < 8000 && room.Count < men && heap.Pop(out int i, out double _); tries++)
            {
                int u = ways[i][0], v = ways[i][1];
                if (seen.Contains(((long)u << 32) ^ (uint)v)) continue;
                double x = squares.X(u, v), y = squares.Y(u, v), ahead = side.Ahead(x, y, wide, out double off);
                if (ahead > Sample || !squares.Leads(ways[i], heights[i], out double z)) continue;
                seen.Add(((long)u << 32) ^ (uint)v);
                if (!may(x, y, z)) continue;
                Offer(u, v + jump, u, v, z);
                Offer(u + jump, v, u, v, z);
                Offer(u - jump, v, u, v, z);
                Offer(u, v - jump, u, v, z);
                if (ground.Held(x, y, z) || castle != null && (castle.Stair(x, y, z) || ask.Mounted && castle.Floor(x, y, z) != 0) || fill.Other(x, y, z, Wide) || ahead > -least) continue;
                if (off < 1.9 * apart || ahead > -0.9 * apart || u % fine != 0 || v % fine != 0) { if (jump == 1) spare.Add(new[] { x, y, z }); }
                else if (fill.Room(x, y, z)) { fill.Stand(x, y, z); room.Add(new[] { x, y, z }); }
            }
            for (int i = 0; i < spare.Count && room.Count < men; i++)
                if (fill.Room(spare[i][0], spare[i][1], spare[i][2])) { fill.Stand(spare[i][0], spare[i][1], spare[i][2]); room.Add(spare[i]); }
        }

        /// <summary>The ground behind the line in squares of about half a metre. Each is asked once in a plan, on each floor of its own.</summary>
        private sealed class Squares
        {
            private readonly IShapedGround _ground;
            private readonly Point _mid;
            private readonly Dictionary<long, double> _known = new Dictionary<long, double>();       // its height; not a number where nobody can stand
            internal readonly double Step;

            /// <summary>Where the row of squares lies that would else be the front's own: moved back a little, so that one row lies just where the second rank stands.</summary>
            internal readonly double First;

            /// <summary>To the side: along the line. Where it runs straight at a wall's edge the men look along it, and to the side is across it; else all squares would lie in one row.</summary>
            internal readonly double Sx, Sy;

            internal Squares(IShapedGround ground, Point mid, double step, double deep)
            {
                _ground = ground; _mid = mid; Step = step;
                First = deep % step;
                if (First > step - 1e-6) First = 0;
                bool at = Math.Abs(mid.Ux * mid.Nx + mid.Uy * mid.Ny) > 0.7;
                Sx = at ? mid.Ny : mid.Ux;
                Sy = at ? -mid.Nx : mid.Uy;
            }

            internal double X(int u, int v) { return _mid.X + Sx * u * Step - _mid.Nx * (v * Step + First); }
            internal double Y(int u, int v) { return _mid.Y + Sy * u * Step - _mid.Ny * (v * Step + First); }

            private bool Stand(int u, int v, double near, out double z)
            {
                long key = ((u + 1000L) * 2000 + v + 1000) * 100000 + (long)Math.Round(near / 4) + 50000;
                if (!_known.TryGetValue(key, out z)) _known[key] = z = _ground.Stand(X(u, v), Y(u, v), near, out double on) ? on : double.NaN;
                return Math.Abs(z - near) <= 1.2;
            }

            /// <summary>From one square to another it is ground all along, first to the side and then back. z: its height at the end.</summary>
            internal bool Leads(int[] way, double from, out double z)
            {
                int u = way[2], v = way[3];
                if (!Stand(u, v, from, out z)) return false;
                while (u != way[0]) { u += Math.Sign(way[0] - u); if (!Stand(u, v, z, out z)) return false; }
                while (v != way[1]) { v += Math.Sign(way[1] - v); if (!Stand(u, v, z, out z)) return false; }
                return true;
            }
        }

        // ---------------------------------------------------------------- the rows

        /// <summary>Row by row, and in each from left to right as the men see it.</summary>
        private static void Order(ShapedResult r, double length)
        {
            r.Places.Sort((a, b) => a.Row.CompareTo(b.Row));
            int last = r.Places[0].Row, row = 0;
            foreach (ShapedPlace p in r.Places) { if (p.Row != last) { last = p.Row; row++; } p.Row = row; }           // empty rows close up
            if (FromRight(r)) foreach (ShapedPlace p in r.Places) if (!p.Waits) p.Along = length - p.Along;
            r.Places.Sort((a, b) => a.Row != b.Row ? a.Row.CompareTo(b.Row) : a.Along.CompareTo(b.Along));
        }

        /// <summary>The line was drawn from the men's right to their left.</summary>
        private static bool FromRight(ShapedResult r)
        {
            // each man's own right, against the way to the next one along the line
            var front = r.Places.FindAll(p => p.Row == 0);
            front.Sort((a, b) => a.Along.CompareTo(b.Along));
            double right = 0;
            for (int i = 0; i + 1 < front.Count; i++)
            {
                double dx = front[i + 1].X - front[i].X, dy = front[i + 1].Y - front[i].Y;
                if (dx * dx + dy * dy < 100) right += dx * front[i].Fy - dy * front[i].Fx;
            }
            return right < 0;
        }
    }
}
