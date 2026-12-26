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
        private const double Beside = 1.5;             // how far beside the line a station may lie
        private const double Across1 = 8;              // from an inner edge to the outer edge of the same wall
        private const double InTower = 12;             // so far from the line's way through a tower its other floors reach
        private const double Before = 15;              // so far before the line, seen from above, a bastion or a front walk still belongs to it
        private const double Lower = 4;                // a front walk lies no more than this below or above the line
        private const double OnFoot = 60;              // and is reached from it on foot within this (metres, stairs included)
        private const double Level = 1.5;              // what lies more than this above or below the line is another floor
        private const double Piece = 3;                // a shorter piece goes with the one before it
        private const double Perch = 6;                // on another height, with no stair to it, a shorter piece isn't meant: a wall walk is no wider
        private const double Even = 0.5;               // edges as near as this to each other: my look decides
        private const double Closed = 0.2;             // below this share of the length the squares of a line lean nowhere: a ring that is nearly closed
        private const double End = 1.5;                // an end this near to where nobody can stand goes on up to it

        private enum Kind { Open, Outer, Inner }

        private sealed class Point
        {
            internal double X, Y, Z, S, Ux, Uy, Nx, Ny;   // S: metres along the line; U: along it; N: where the men look
            internal bool Ok;
            internal Kind Kind;
        }

        internal static ShapedResult Plan(ShapedAsk ask, IShapedGround ground, ShapedCastle castle)
        {
            var r = new ShapedResult();
            if (ask.Men <= 0) { r.Why = "nobody is there to stand"; return r; }
            if (ask.Line == null || ask.Line.Count < 2) { r.Why = "a line needs two points"; return r; }
            List<Point> way = Follow(ask, ground, castle, r), ok = way.FindAll(p => p.Ok);
            if (ok.Count == 0) { r.Why = r.Held > r.LeftOut ? "the enemy holds all of it" : "nobody can stand along it"; return r; }
            Pieces(ask, castle, way);
            Face(ask, way);
            var fill = new ShapedFill(0.9 * Math.Min(ask.Across, ask.Deep), ask.Taken);
            if (!Mixed(ask, ground, castle, ok, fill, r) && !Stations(ask, ground, castle, ok, fill, r)) Ranks(ask, ground, castle, ok, fill, r);
            Wait(ask, ground, castle, ok, fill, r);
            Order(r);
            return r;
        }

        // ---------------------------------------------------------------- the line itself

        /// <summary>Follows the line over the ground: which floor it is on and where one can stand.</summary>
        private static List<Point> Follow(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, ShapedResult r)
        {
            List<double[]> line = Ends(ask.Line, ground);
            var way = new List<Point>();
            double along = 0, now = line[0][2];
            bool stood = false;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double[] a = line[i], b = line[i + 1];
                double dx = b[0] - a[0], dy = b[1] - a[1], length = Math.Sqrt(dx * dx + dy * dy);
                for (; along < r.Length + length; along += Step)
                {
                    double t = (along - r.Length) / length;
                    var p = new Point { X = a[0] + dx * t, Y = a[1] + dy * t, S = along };
                    way.Add(p);
                    // the height under the cursor, unless it leaps to another floor and the ground goes on here
                    double drawn = t < 0.5 ? a[2] : b[2], z;
                    bool leaps = stood && Math.Abs(drawn - now) > Jump;
                    if (!ground.Stand(p.X, p.Y, leaps ? now : drawn, out z) && !ground.Stand(p.X, p.Y, leaps ? drawn : now, out z) && !ground.Stand(p.X, p.Y, a[2] + (b[2] - a[2]) * t, out z)
                        && !Under(p, drawn, ground, castle, out z) && !Aside(p, dx / length, dy / length, stood ? now : drawn, ground, castle, out z)) { r.LeftOut += Step; continue; }
                    p.Z = now = z;
                    stood = true;
                    if (castle != null && (castle.Stair(p.X, p.Y, z) || ask.Mounted && castle.Floor(p.X, p.Y, z) != 0)) r.LeftOut += Step;
                    else if (ground.Held(p.X, p.Y, z)) r.Held += Step;
                    else { p.Ok = true; r.Stands += Step; }
                }
                r.Length += length;
            }
            Levels(way, r);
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
            if (runs.Count < 2 || !runs.Exists(n => (n[1] - n[0] + 1) * Step >= Perch)) return;
            foreach (int[] n in runs)
            {
                if ((n[1] - n[0] + 1) * Step >= Perch) continue;
                for (int i = n[0]; i <= n[1]; i++)
                {
                    if (!way[i].Ok) continue;
                    way[i].Ok = false;
                    r.Stands -= Step;
                    r.LeftOut += Step;
                }
            }
        }

        /// <summary>The line was drawn over a roof: the ground under it is meant.</summary>
        private static bool Under(Point p, double drawn, IShapedGround ground, ShapedCastle castle, out double z)
        {
            z = 0;
            int i = castle == null ? -1 : castle.Under(p.X, p.Y, drawn);
            return i >= 0 && ground.Stand(p.X, p.Y, castle.Place(i)[2], out z);
        }

        /// <summary>Drawn over the teeth of a wall, where the cursor hits their tops: the walk beside them is meant, up to 2 m off.</summary>
        private static bool Aside(Point p, double ux, double uy, double near, IShapedGround ground, ShapedCastle castle, out double z)
        {
            z = 0;
            if (castle == null) return false;
            for (double off = 0.4; off < 2.01; off += 0.4)
                for (int side = -1; side <= 1; side += 2)
                    for (int down = 0; down < 2; down++)
                    {
                        double x = p.X - uy * off * side, y = p.Y + ux * off * side;
                        if (!ground.Stand(x, y, near - 1.8 * down, out z) || castle.Floor(x, y, z) == 0) continue;
                        p.X = x;
                        p.Y = y;
                        return true;
                    }
            return false;
        }

        /// <summary>Both ends go on up to a wall or an edge that is near: nobody slips past them.</summary>
        private static List<double[]> Ends(List<double[]> drawn, IShapedGround ground)
        {
            var line = new List<double[]>(drawn);
            for (int side = 0; side < 2; side++)
            {
                double[] end = line[side == 0 ? 0 : line.Count - 1], next = end;
                for (int n = 1; n < line.Count; n++)
                {
                    next = line[side == 0 ? n : line.Count - 1 - n];
                    if (Math.Abs(next[0] - end[0]) + Math.Abs(next[1] - end[1]) > 0.5) break;
                }
                double dx = end[0] - next[0], dy = end[1] - next[1], l = Math.Sqrt(dx * dx + dy * dy), z = end[2];
                if (l < 1e-6 || !ground.Stand(end[0], end[1], z, out z)) continue;
                dx /= l;
                dy /= l;
                double last = 0;
                for (double t = 0.2; t <= End + 0.01; t += 0.2)
                {
                    if (ground.Stand(end[0] + dx * t, end[1] + dy * t, z, out double on)) { last = t; z = on; continue; }
                    if (last > 0.3) line.Insert(side == 0 ? 0 : line.Count, new[] { end[0] + dx * last, end[1] + dy * last, z });
                    break;
                }
            }
            return line;
        }

        /// <summary>Which ground each piece of the line runs over: open, or a wall, and there which of its edges is nearer.</summary>
        private static void Pieces(ShapedAsk ask, ShapedCastle castle, List<Point> way)
        {
            if (castle == null) return;
            foreach (Point p in way)
            {
                if (!p.Ok || castle.Floor(p.X, p.Y, p.Z) == 0) continue;
                bool outer = castle.Edge(p.X, p.Y, p.Z, false, out double ox, out double oy, out double far), inner = castle.Edge(p.X, p.Y, p.Z, true, out double ix, out double iy, out double near);
                if (!outer && !inner) continue;
                bool inside = ask.Edge == "inner" || ask.Edge != "outer" && inner && (!outer || near < far - Even || Math.Abs(near - far) <= Even && ask.Look != null && ask.Look[0] * ix + ask.Look[1] * iy > ask.Look[0] * ox + ask.Look[1] * oy);
                p.Kind = inside && inner || !outer ? Kind.Inner : Kind.Outer;
            }
            // runs of one kind; what is too short, and what one can't stand on, goes with the run before it
            var runs = new List<int[]>();
            for (int i = 0; i < way.Count; i++)
            {
                if (!way[i].Ok) continue;
                if (runs.Count == 0 || way[runs[runs.Count - 1][0]].Kind != way[i].Kind) runs.Add(new[] { i, i });
                else runs[runs.Count - 1][1] = i;
            }
            for (int n = 0; n < runs.Count; n++)
            {
                if ((runs[n][1] - runs[n][0] + 1) * Step >= Piece || runs.Count == 1) continue;
                Kind other = way[runs[n > 0 ? n - 1 : 1][0]].Kind;
                for (int i = runs[n][0]; i <= runs[n][1]; i++) way[i].Kind = other;
            }
        }

        /// <summary>
        /// Where the men look. On a wall over its nearer edge. In the open square to the line at each man's place, all on one side of it: the one my look leans to. A ring
        /// that is nearly closed leans nowhere: standing in it I mean a ring round my own men, standing outside one round the enemy.
        /// </summary>
        private static void Face(ShapedAsk ask, List<Point> way)
        {
            bool walls = way.Exists(p => p.Kind != Kind.Open);
            int n = (int)((walls ? 1.5 : 3.0) / Step);
            double sx = 0, sy = 0, area = 0;
            int open = 0;
            for (int i = 0; i < way.Count; i++)
            {
                Point p = way[i], a = way[Math.Max(0, i - n)], b = way[Math.Min(way.Count - 1, i + n)];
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
                Point q = way[(i + 1) % way.Count];
                area += (p.X - way[0].X) * (q.Y - way[0].Y) - (q.X - way[0].X) * (p.Y - way[0].Y);
            }
            bool turn = false;
            if (open > 0 && Math.Sqrt(sx * sx + sy * sy) < Closed * open)
            {
                bool outwards = ask.From == null || Within(way, ask.From[0], ask.From[1]);
                turn = area > 0 == outwards;           // drawn against the clock, left is inwards
            }
            else if (ask.Look != null) turn = sx * ask.Look[0] + sy * ask.Look[1] < 0;
            if (turn) foreach (Point p in way) if (p.Kind == Kind.Open) { p.Nx = -p.Nx; p.Ny = -p.Ny; }
        }

        private static bool Within(List<Point> ring, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                if (ring[i].Y > y != ring[j].Y > y && x < (ring[j].X - ring[i].X) * (y - ring[i].Y) / (ring[j].Y - ring[i].Y) + ring[i].X) inside = !inside;
            return inside;
        }

        /// <summary>On a wall: the square to the line turned to the edge the men look over.</summary>
        private static void Turn(ShapedCastle castle, Point p)
        {
            if (p.Kind == Kind.Open || !castle.Edge(p.X, p.Y, p.Z, p.Kind == Kind.Inner, out double fx, out double fy, out double _)) return;
            double lean = fx * p.Nx + fy * p.Ny;
            if (lean < -0.2) { p.Nx = -p.Nx; p.Ny = -p.Ny; }
            else if (lean < 0.2) { p.Nx = fx; p.Ny = fy; }                             // the line runs straight at the edge
        }

        // ---------------------------------------------------------------- in ranks

        private static void Ranks(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, List<Point> ok, ShapedFill fill, ShapedResult r)
        {
            if (castle != null) foreach (Point p in ok) Turn(castle, p);
            double stands = ok.Count * Step;
            int slots = Math.Max(1, (int)((stands - Step) / ask.Across + 1e-6) + 1), front = Math.Min(ask.Men, slots);
            // fewer men than places: evenly, and one at each end, so that nobody slips past
            double gap = front >= slots ? ask.Across : front > 1 ? (stands - Step) / (front - 1) : stands, first = front < slots && front == 1 ? stands / 2 : Math.Max(0, (stands - Step - (front - 1) * gap) / 2);
            var files = new List<double[]>();          // for each file: metres over ground one can stand on, and the last man's place in it
            for (int i = 0; i < front; i++)
            {
                double at = first + i * gap;
                Point p = Between(ok, at, out double x, out double y);
                if (!Room(fill, ground, x, y, p.Z, out double z)) continue;
                files.Add(new[] { at, x, y, z });
                Put(r, fill, castle, p, x, y, z, 0);
            }
            for (int row = 1, empty = 0; r.Places.Count < ask.Men && empty < 3 && row < 200; row++)
            {
                int had = r.Places.Count, left = ask.Men - had, from = Math.Max(0, (files.Count - left) / 2);      // a last rank that isn't full stands in the middle
                for (int f = 0; f < files.Count; f++)
                {
                    double[] file = files[f];
                    if (double.IsNaN(file[3])) continue;
                    Point p = Between(ok, Math.Min(stands - Step, file[0] + (row % 2 == 1 ? gap / 2 : 0)), out double x, out double y);
                    x -= p.Nx * row * ask.Deep;
                    y -= p.Ny * row * ask.Deep;
                    // straight back from the man before him: never over a wall or down an edge
                    if (!ground.Stand((x + file[1]) / 2, (y + file[2]) / 2, file[3], out double mid) || !ground.Stand(x, y, mid, out double z) || castle != null && castle.Stair(x, y, z)) { file[3] = double.NaN; continue; }
                    file[1] = x;
                    file[2] = y;
                    file[3] = z;
                    if (f < from || r.Places.Count >= ask.Men || ground.Held(x, y, z) || !fill.Room(x, y, z)) continue;
                    Put(r, fill, castle, p, x, y, z, row);
                }
                empty = r.Places.Count == had ? empty + 1 : 0;
                if (row > 2 && left > files.Count && (r.Places.Count - had) * 3 < files.Count) break;      // in a lane behind the line they would only stand deep: they wait
            }
            r.CanShoot = Math.Min(ask.Shooters, files.Count);
        }

        /// <summary>The place so many metres along the ground one can stand on.</summary>
        private static Point Between(List<Point> ok, double at, out double x, out double y)
        {
            int i = Math.Max(0, Math.Min(ok.Count - 1, (int)(at / Step)));
            Point p = ok[i];
            double t = Math.Max(0, Math.Min(Step, at - i * Step));
            if (i + 1 == ok.Count || ok[i + 1].S - p.S > 1.5 * Step) t = 0;
            x = p.X + p.Ux * t;
            y = p.Y + p.Uy * t;
            return p;
        }

        private static bool Room(ShapedFill fill, IShapedGround ground, double x, double y, double near, out double z)
        {
            return ground.Stand(x, y, near, out z) && !ground.Held(x, y, z) && fill.Room(x, y, z);
        }

        private static void Put(ShapedResult r, ShapedFill fill, ShapedCastle castle, Point p, double x, double y, double z, int row)
        {
            r.Places.Add(new ShapedPlace { X = x, Y = y, Z = z, Fx = p.Nx, Fy = p.Ny, Row = row, Along = p.S, Floor = castle == null ? 0 : castle.Floor(x, y, z) });
            fill.Stand(x, y, z);
        }

        // ---------------------------------------------------------------- archers on a wall

        /// <summary>
        /// A line of archers that runs over open ground and on a wall: each piece gets its share of the men by its length. The wall's piece fills its stations; whom it has no
        /// room for, and the rest, stand in ranks on the open pieces. False: the line is of one kind.
        /// </summary>
        private static bool Mixed(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, List<Point> ok, ShapedFill fill, ShapedResult r)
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
            if (!wall.Contains(true) || !wall.Contains(false)) return false;
            var high = new List<Point>();
            double open = 0;
            for (int n = 0; n < runs.Count; n++) if (wall[n]) high.AddRange(runs[n]); else open += runs[n].Count;
            int share = (int)Math.Round(ask.Men * high.Count / (open + high.Count));
            if (share > 0) Stations(Part(ask, share, Math.Min(ask.Shooters, share)), ground, castle, high, fill, r);
            int can = r.CanShoot, shooters = Math.Max(0, ask.Shooters - r.Places.Count);
            for (int n = 0; n < runs.Count; n++)
            {
                if (wall[n]) continue;
                int men = (int)Math.Round((ask.Men - r.Places.Count) * runs[n].Count / open);
                open -= runs[n].Count;
                if (men <= 0) continue;
                Ranks(Part(ask, r.Places.Count + men, Math.Min(shooters, men)), ground, castle, runs[n], fill, r);
                can += r.CanShoot;
                shooters = Math.Max(0, shooters - men);
            }
            r.CanShoot = can;
            return true;
        }

        /// <summary>The same order for some of the men.</summary>
        private static ShapedAsk Part(ShapedAsk ask, int men, int shooters)
        {
            return new ShapedAsk { Line = ask.Line, Men = men, Shooters = shooters, Across = ask.Across, Deep = ask.Deep, Mounted = ask.Mounted, Look = ask.Look, From = ask.From, Edge = ask.Edge, Taken = ask.Taken };
        }

        /// <summary>False when nobody can shoot from here: then the men stand in ranks along the line.</summary>
        private static bool Stations(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, List<Point> ok, ShapedFill fill, ShapedResult r)
        {
            if (castle == null || !castle.Ready || ask.Shooters <= 0 || ask.Mounted) return false;
            List<Point> walls = ok.FindAll(p => p.Kind != Kind.Open);
            if (walls.Count * Step < 2) return false;
            foreach (Point p in ok) Turn(castle, p);
            var along = new Dictionary<ShapedCastle.Station, Point>();
            List<ShapedCastle.Station> line = Along(walls, castle, ground, along);
            int pieces = Math.Max(1, (int)(walls.Count * Step / 4)), most = Math.Max(1, (int)Math.Ceiling(ask.Shooters / (double)pieces));
            fill.Take(line, ask.Shooters, null, s => (int)(along[s].S / 4), most);
            fill.Take(line, ask.Shooters - fill.Chosen.Count, null, null, 0);
            // men who look into the yard, and more than it has stations for: the others go to the outer edge and look out
            List<Point> inner = walls.FindAll(p => p.Kind == Kind.Inner);
            if (fill.Chosen.Count < ask.Shooters && inner.Count > 0) fill.Take(Outer(inner, castle, ground, along), ask.Shooters - fill.Chosen.Count, null, null, 0);
            int onLine = fill.Chosen.Count;
            if (onLine == 0) return false;
            if (onLine < ask.Shooters)
            {
                // before anybody waits: the other floors of what the line passes, and what lies between it and the field
                List<ShapedCastle.Station> more = Storeys(ok, castle, ground, along);
                more.AddRange(Front(ok, castle, ground, along));
                fill.Take(more, ask.Shooters - onLine, null, null, 0);
            }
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
            return true;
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
                foreach (ShapedCastle.Station s in close) Nearer(s, p, away, along);
            }
            return Free(away.Keys, ground);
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
            return Free(away.Keys, ground);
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
            return Free(away.Keys, ground);
        }

        /// <summary>
        /// Stations that lie straight before one of the line's points, on the side of the field: a bastion, a widening of its walk, the walk's front edge when the line runs
        /// along its middle, a front walk a little lower or higher.
        /// </summary>
        private static List<ShapedCastle.Station> Front(List<Point> ok, ShapedCastle castle, IShapedGround ground, Dictionary<ShapedCastle.Station, Point> along)
        {
            var away = new Dictionary<ShapedCastle.Station, double>();
            var close = new List<ShapedCastle.Station>();
            var starts = new List<int>();
            for (int i = 0; i < ok.Count; i += 2)
            {
                Point p = ok[i];
                if (p.Kind == Kind.Inner || castle.Floor(p.X, p.Y, p.Z) == 0) continue;
                starts.Add(castle.Near(p.X, p.Y, p.Z, 1.2));
                close.Clear();
                castle.Around(p.X, p.Y, p.Z, Before, Lower, false, close);
                foreach (ShapedCastle.Station s in close)
                {
                    double dx = s.X - p.X, dy = s.Y - p.Y;
                    if (along.ContainsKey(s) && !away.ContainsKey(s) || dx * p.Nx + dy * p.Ny <= 0 || Math.Abs(dx * p.Ux + dy * p.Uy) > 1) continue;
                    Nearer(s, p, away, along);
                }
            }
            if (away.Count == 0) return new List<ShapedCastle.Station>();
            Dictionary<int, float> metres = castle.Metres(starts, OnFoot);
            return Free(away.Keys, ground).FindAll(s => metres.ContainsKey(castle.Knot(s.Cell)));
        }

        private static void Nearer(ShapedCastle.Station s, Point p, Dictionary<ShapedCastle.Station, double> away, Dictionary<ShapedCastle.Station, Point> along)
        {
            double d = (s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y);
            if (away.TryGetValue(s, out double had) && had <= d) return;
            away[s] = d;
            along[s] = p;
        }

        private static List<ShapedCastle.Station> Free(ICollection<ShapedCastle.Station> all, IShapedGround ground)
        {
            var l = new List<ShapedCastle.Station>();
            foreach (ShapedCastle.Station s in all) if (s.Sees.Count > 0 && !ground.Held(s.X, s.Y, s.Z)) l.Add(s);
            l.Sort((a, b) => a.Number.CompareTo(b.Number));
            return l;
        }

        // ---------------------------------------------------------------- whoever has no place

        /// <summary>Those the front has no room for: below in the yard near the way up; where there is none, behind the line.</summary>
        private static void Wait(ShapedAsk ask, IShapedGround ground, ShapedCastle castle, List<Point> ok, ShapedFill fill, ShapedResult r)
        {
            int left = ask.Men - r.Places.Count, wide = Math.Max(1, r.Places.FindAll(p => p.Row == 0).Count), row = 0;
            if (left <= 0) return;
            foreach (ShapedPlace p in r.Places) row = Math.Max(row, p.Row);
            Point mid = ok[ok.Count / 2];
            var room = new List<double[]>();
            if (castle != null && !ask.Mounted && castle.Floor(mid.X, mid.Y, mid.Z) != 0)
                foreach (double[] q in castle.Room(castle.Below(mid.X, mid.Y, mid.Z), left, ask.Across, p => Room(fill, ground, p[0], p[1], p[2], out double _)))
                    if (Room(fill, ground, q[0], q[1], q[2], out double z)) { fill.Stand(q[0], q[1], z); room.Add(new[] { q[0], q[1], z }); }
            // behind the middle of the line, ring by ring
            double step = Math.Max(1, Math.Max(ask.Across, ask.Deep));
            for (int ring = 2; ring < 60 && room.Count < left; ring++)
                for (int u = -ring; u <= ring && room.Count < left; u++)
                {
                    double x = mid.X - mid.Nx * ring * step + mid.Ux * u * step, y = mid.Y - mid.Ny * ring * step + mid.Uy * u * step;
                    if (Room(fill, ground, x, y, mid.Z, out double z) && (castle == null || !castle.Stair(x, y, z))) { fill.Stand(x, y, z); room.Add(new[] { x, y, z }); }
                }
            // whoever finds nothing even there stands at the middle: the game itself moves men apart who stand in each other
            while (room.Count < left) room.Add(new[] { mid.X, mid.Y, mid.Z });
            double rx = mid.Ny, ry = -mid.Nx;          // to the right of where they look
            for (int i = 0; i < room.Count; i++)
                r.Places.Add(new ShapedPlace { X = room[i][0], Y = room[i][1], Z = room[i][2], Fx = mid.Nx, Fy = mid.Ny, Row = row + 1 + i / wide, Waits = true, Along = (room[i][0] - mid.X) * rx + (room[i][1] - mid.Y) * ry });
            r.Waiting = room.Count;
        }

        // ---------------------------------------------------------------- the rows

        /// <summary>Row by row, and in each from left to right as the men see it.</summary>
        private static void Order(ShapedResult r)
        {
            if (r.Places.Count == 0) { r.Why = "nobody can stand along it"; return; }
            r.Places.Sort((a, b) => a.Row.CompareTo(b.Row));
            int last = r.Places[0].Row, row = 0;
            foreach (ShapedPlace p in r.Places) { if (p.Row != last) { last = p.Row; row++; } p.Row = row; }           // empty rows close up
            if (FromRight(r)) foreach (ShapedPlace p in r.Places) if (!p.Waits) p.Along = r.Length - p.Along;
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
