using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using BannerlordAgents.Common;
using Newtonsoft.Json.Linq;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>One thing drawn on a picture (contract battle-picture).</summary>
    internal sealed class PictureMark
    {
        public string Kind;      // height, wood, water, bridge, blocked, edge, zone, wall, breach, gate, ladder, tower, ram, engine, post, place, own, theirs, general, ruler, words
        public string Name;      // the name written on it, the same as in the words; null when it has none
        public double X, Y;      // its middle in the picture, in points
        public string Text;      // what is written there, whole ("infantry 905"); null when nothing is
    }

    internal sealed class Picture
    {
        public byte[] Png;
        public int Side;
        public List<PictureMark> Marks = new List<PictureMark>();
        public List<string> NotKnown = new List<string>();
        public double MetresPerPoint;
        internal double OriginX, OriginY;   // where [0, 0] lies

        /// <summary>The army's own metres to points.</summary>
        public double[] ToPicture(double ahead, double beside) => new[] { OriginX + beside / MetresPerPoint, OriginY - ahead / MetresPerPoint };
    }

    /// <summary>
    /// The field from straight above, drawn for a model to read: flat colours, few layers, every name on the thing itself, the agent's own metres along the edges. Ahead is up, so
    /// in the field the agent's side is at the bottom and in a siege the castle at the top. What isn't known is written on it.
    /// </summary>
    internal static class BattlePictures
    {
        private static readonly Color Open = Color.FromArgb(243, 239, 224), WoodC = Color.FromArgb(158, 197, 138), WoodRim = Color.FromArgb(66, 118, 58), WaterC = Color.FromArgb(142, 190, 230),
            WaterRim = Color.FromArgb(40, 95, 150), BlockedC = Color.FromArgb(176, 170, 164), BlockedStripe = Color.FromArgb(128, 121, 115), BridgeC = Color.FromArgb(205, 160, 90), WallC = Color.FromArgb(108, 84, 92),
            HeightC = Color.FromArgb(158, 112, 62), OutsideC = Color.FromArgb(206, 206, 210), EdgeC = Color.FromArgb(60, 60, 60), Own = Color.FromArgb(18, 72, 178), Theirs = Color.FromArgb(190, 24, 24),
            ThingC = Color.FromArgb(82, 48, 20), BreachC = Color.FromArgb(214, 96, 0), PlaceC = Color.FromArgb(92, 28, 122), NotC = Color.FromArgb(160, 30, 30);

        /// <summary>The field with everything the wake holds. map may be null (its files couldn't be read or trusted): then what only the files know is not known.</summary>
        /// <remarks>named: all names of places are written on it, however many there are: when no picture of the castle from closer by goes along that could hold them.</remarks>
        internal static Picture Field(JObject wake, JObject moment, FieldMap map, int side, bool named = false, FieldCrossings crossings = null) => new Drawing(wake, moment, map, crossings) { AllNames = named }.Whole(side);

        /// <summary>
        /// The part of the field where the things and the armies are, from closer by; for sieges, where the castle is small on the whole field. Formations outside it are named at its
        /// rim. Null when it would show nearly the whole field anyway.
        /// </summary>
        /// <remarks>named: it is the large one, on which all names of places stand, whatever size large is set to; null: by its size.</remarks>
        internal static Picture Near(JObject wake, JObject moment, FieldMap map, int side, bool? named = null, FieldCrossings crossings = null) => new Drawing(wake, moment, map, crossings) { AllNames = named }.Part(side);

        /// <summary>One formation as it stands: every man a dot with the way he faces, its width and depth in metres, the ground under it, its neighbours by name.</summary>
        internal static Picture Formation(JObject wake, JObject moment, string name, IList<double[]> men, FieldMap map, int side, FieldCrossings crossings = null) => new Drawing(wake, moment, map, crossings).One(name, men, side);

        /// <summary>One formation as it is drawn, in the army's own metres: At is the middle of its front rank, and its block reaches back from there by its depth.</summary>
        internal sealed class Block
        {
            public string Name, Order;
            public bool Mine;
            public double Men, Width, Depth, Speed;
            public double[] At, Facing, Heading;
            /// <summary>The middle of the front rank as the game has planned it, by which places in orders go. At is the front of the ground its men really stand on, where that is known.</summary>
            public double[] Front;
            /// <summary>Width and depth of the planned ranks.</summary>
            public double RanksWide, RanksDeep;

            public static Block Of(JObject f, bool mine, Frame frame)
            {
                double[] at = Js.Pair(f["at"]);
                if (at == null && Js.Pair(f["map"]) is double[] m) at = frame.FromMap(m[0], m[1]);
                if (at == null) return null;
                double w = Js.Had(f["width"]), d = Js.Had(f["depth"]), v = Js.Had(f["speed"]);
                double[] front = at, facing = Unit(Js.Pair(f["facing"])) ?? new[] { mine ? 1.0 : -1.0, 0 };
                double wide = double.IsNaN(w) ? 0 : w, deep = double.IsNaN(d) ? 0 : d;
                // the ground its men stand on: in a castle the planned ranks reach far over ground that isn't there
                if (Js.Pair(f["centre"]) is double[] mid && Js.Pair(f["block"]) is double[] block) { w = block[0]; d = block[1]; at = new[] { mid[0] + facing[0] * d / 2, mid[1] + facing[1] * d / 2 }; }
                return new Block
                {
                    Front = front, RanksWide = wide, RanksDeep = deep,
                    Name = Js.Str(f["name"]) ?? (mine ? "ours" : "theirs"), Mine = mine, Men = Js.Had(f["men"]), At = at, Width = double.IsNaN(w) ? 0 : w, Depth = double.IsNaN(d) ? 0 : d, Speed = double.IsNaN(v) ? 0 : v,
                    Facing = facing, Heading = Unit(Js.Pair(f["heading"]))
                };
            }

            private static double[] Unit(double[] p)
            {
                double len = p == null ? 0 : Math.Sqrt(p[0] * p[0] + p[1] * p[1]);
                return len > 1e-3 ? new[] { p[0] / len, p[1] / len } : null;
            }

            /// <summary>Its corners: front left, front right, back right, back left; never smaller than this.</summary>
            public double[][] Corners(double least)
            {
                double w = Math.Max(Width, least) / 2, d = Math.Max(Depth, least) / 2, fa = Facing[0], fb = Facing[1];
                double[] C(double front, double right) => new[] { At[0] + fa * front - fb * right, At[1] + fb * front + fa * right };
                return new[] { C(0, -w), C(0, w), C(-2 * d, w), C(-2 * d, -w) };
            }

            /// <summary>The middle of its men.</summary>
            public double[] Middle => new[] { At[0] - Facing[0] * Depth / 2, At[1] - Facing[1] * Depth / 2 };

            /// <summary>The metres between the edges of two formations; 0 when they touch.</summary>
            public static double Between(Block a, Block b)
            {
                double[][] p = a.Corners(1), q = b.Corners(1);
                if (GroundPieces.Inside(p.ToList(), b.Middle[0], b.Middle[1]) || GroundPieces.Inside(q.ToList(), a.Middle[0], a.Middle[1])) return 0;
                double least = double.MaxValue;
                for (int i = 0; i < 4; i++)
                    for (int j = 0; j < 4; j++)
                    {
                        if (Cross(p[i], p[(i + 1) % 4], q[j], q[(j + 1) % 4])) return 0;
                        least = Math.Min(least, Math.Min(ToLine(p[i], q[j], q[(j + 1) % 4]), ToLine(q[j], p[i], p[(i + 1) % 4])));
                    }
                return least;
            }

            private static double ToLine(double[] p, double[] a, double[] b)
            {
                double dx = b[0] - a[0], dy = b[1] - a[1], len = dx * dx + dy * dy, t = len < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / len));
                double ex = a[0] + t * dx - p[0], ey = a[1] + t * dy - p[1];
                return Math.Sqrt(ex * ex + ey * ey);
            }

            private static bool Cross(double[] a, double[] b, double[] c, double[] d)
            {
                double S(double[] p, double[] q, double[] r) => (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0]);
                return S(a, b, c) * S(a, b, d) < 0 && S(c, d, a) * S(c, d, b) < 0;
            }
        }

        private sealed class Drawing
        {
            private readonly JObject _wake, _moment, _ground;
            private readonly FieldMap _map;
            private readonly Frame _f;
            private readonly bool _siege;
            private readonly List<double[]> _edge, _zone;
            private readonly List<Block> _own, _theirs;
            private readonly Picture _p = new Picture();
            private Canvas _c;
            private Ground _g;

            /// <summary>Null: not known.</summary>
            private readonly FieldCrossings _crossings;

            public Drawing(JObject wake, JObject moment, FieldMap map, FieldCrossings crossings)
            {
                _wake = wake ?? new JObject();
                _moment = moment ?? _wake["moment"] as JObject ?? new JObject();
                _ground = _wake["ground"] as JObject ?? new JObject();
                _map = map;
                _crossings = crossings;
                _f = Frame.Of(_wake["frame"]);
                _siege = Js.Yes(_ground["siege"]) || Js.Yes(_wake["about"]?["siege"]);
                _edge = Js.Points(_ground["edge"]).Select(p => _f.FromMap(p[0], p[1])).ToList();
                // only while men can be set down (battle-picture.zone-while-placing)
                _zone = Battle.SetsDown(_wake) ? Js.Points(_ground["zone"]).Select(p => _f.FromMap(p[0], p[1])).ToList() : new List<double[]>();
                _own = Js.Rows(_moment["own"]).Select(f => Block.Of(f, true, _f)).Where(b => b != null).ToList();
                _theirs = Js.Rows(_moment["theirs"]).Select(f => Block.Of(f, false, _f)).Where(b => b != null).ToList();
            }

            private double[] Spot(JObject o)
            {
                double x = Js.Num(o["x"]), y = Js.Num(o["y"]);
                return double.IsFinite(x) && double.IsFinite(y) ? _f.FromMap(x, y) : Js.Pair(o["at"]) ?? (Js.Pair(o["map"]) is double[] m ? _f.FromMap(m[0], m[1]) : null);
            }

            private double[] General => _moment["general"] is JObject g ? Js.Pair(g["at"]) ?? (Js.Pair(g["map"]) is double[] m ? _f.FromMap(m[0], m[1]) : null) : null;

            // ---------- the whole field ----------

            public Picture Whole(int side)
            {
                var all = new List<double[]>(_edge);
                List<double[]> inner = _own.Concat(_theirs).SelectMany(b => b.Corners(2)).ToList();
                if (General != null) inner.Add(General);
                inner.AddRange(Js.Rows(_ground["things"]).Select(Spot).Where(p => p != null));
                double pad = 8;
                if (_edge.Count < 3) { inner.AddRange(_zone); pad = 60; }
                all.AddRange(inner);
                if (all.Count == 0) all.AddRange(new[] { new[] { -150.0, -150 }, new[] { 150.0, 150 } });
                Begin(side, all.Min(p => p[0]) - pad, all.Max(p => p[0]) + pad, all.Min(p => p[1]) - pad, all.Max(p => p[1]) + pad);
                Draw(true, 50, 100);
                Words((_siege ? "Siege" : "Field") + When() + (_siege ? ". Ahead is up: the castle is at the top." : ". Ahead is up."));
                return End();
            }

            /// <summary>The castle, its things and the formations round it, from closer by.</summary>
            public Picture Part(int side)
            {
                List<double[]> things = Js.Rows(_ground["things"]).Where(t => Js.Str(t["kind"]) is "gate" or "wall" or "ladder").Select(Spot).Where(p => p != null).ToList();
                if (things.Count == 0) return null;
                double a0 = things.Min(p => p[0]), a1 = things.Max(p => p[0]), b0 = things.Min(p => p[1]), b1 = things.Max(p => p[1]);
                foreach (Block b in _own.Concat(_theirs))
                {
                    double[] m = b.Middle;
                    if (m[0] < a0 - 90 || m[0] > a1 + 90 || m[1] < b0 - 90 || m[1] > b1 + 90) continue;
                    foreach (double[] c in b.Corners(2)) { things.Add(c); }
                }
                a0 = things.Min(p => p[0]) - 15; a1 = things.Max(p => p[0]) + 15; b0 = things.Min(p => p[1]) - 15; b1 = things.Max(p => p[1]) + 15;
                double whole = _edge.Count < 3 ? double.MaxValue : Math.Max(_edge.Max(p => p[0]) - _edge.Min(p => p[0]), _edge.Max(p => p[1]) - _edge.Min(p => p[1]));
                if (Math.Max(a1 - a0, b1 - b0) > 0.75 * whole) return null;
                Begin(side, a0, a1, b0, b1);
                Draw(false, 20, 50, 100);
                Outside(_own.Concat(_theirs), null);
                Words("The castle" + When() + ", from closer by. Ahead is up.");
                return End();
            }

            private string When() => double.IsNaN(Js.Num(_moment["t"])) ? "" : " at " + Js.N(Js.Num(_moment["t"])) + " s";

            private void Draw(bool whole, params int[] steps)
            {
                PaintGround();
                Crossed();
                OutsideAndEdge();
                Zone();
                Rulers(steps);
                Pieces(whole);
                Things(!whole);
                Armies(null);
                GeneralMark();
                Names();
            }

            // ---------- one formation ----------

            public Picture One(string name, IList<double[]> men, int side)
            {
                Block me = _own.Concat(_theirs).FirstOrDefault(b => string.Equals(b.Name.Trim(), (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
                if (me == null) return null;
                if (!me.Mine) men = null;   // of my formations it sees the block, as from afar, and never the single men
                List<double[]> dots = (men ?? new List<double[]>()).Where(m => m != null && m.Length >= 2 && double.IsFinite(m[0]) && double.IsFinite(m[1])).Select(m =>
                {
                    double[] at = _f.FromMap(m[0], m[1]);
                    double turn = m.Length > 2 && double.IsFinite(m[2]) ? m[2] : double.NaN;
                    double[] d = double.IsNaN(turn) ? new[] { double.NaN, double.NaN } : _f.TurnFromMap(Math.Cos(turn), Math.Sin(turn));
                    return new[] { at[0], at[1], d[0], d[1], m.Length > 3 && m[3] > 0 ? 1 : 0 };
                }).ToList();
                double[] mid = me.Middle;
                double half = Math.Max(35, Math.Max(me.Width, me.Depth) * 0.75 + 12);
                if (dots.Count > 0)
                {
                    // the nine in ten men nearest to its middle are shown for certain; a few who stand far off don't shrink the rest
                    List<double> off = dots.Select(d => Math.Max(Math.Abs(d[0] - mid[0]), Math.Abs(d[1] - mid[1]))).OrderBy(v => v).ToList();
                    half = Math.Min(Math.Max(half, off[(int)(0.9 * (off.Count - 1))] + 10), 250);
                }
                Begin(side, mid[0] - half, mid[0] + half, mid[1] - half, mid[1] + half);
                if (dots.Count == 0) _p.NotKnown.Add("its single men");
                PaintGround();
                Crossed();
                OutsideAndEdge();
                Rulers(10, 20, 50, 100);
                Pieces(false);
                Things(inner: true);
                Armies(me);
                Close(me);
                Dots(dots, me);
                GeneralMark();
                Names();
                Outside(_own.Concat(_theirs), me);
                int gone = dots.Count(d => !_c.Shows(d));
                Words(me.Name + When() + "."
                      + (dots.Count > 0 ? " Each dot a man, the line the way he faces" + (gone > 0 ? "; " + gone + " farther off" : "") + "." : ""));
                return End();
            }

            private void Begin(int side, double a0, double a1, double b0, double b1)
            {
                _c = new Canvas(side, a0, a1, b0, b1);
                _p.Side = _c.Side;
                _p.MetresPerPoint = 1 / _c.Scale;
                PointF o = _c.P(0, 0);
                _p.OriginX = o.X; _p.OriginY = o.Y;
                // the ground is read for all the picture shows, corners included
                var corners = new[] { _f.ToMap(_c.A0, _c.B0), _f.ToMap(_c.A0, _c.B1), _f.ToMap(_c.A1, _c.B0), _f.ToMap(_c.A1, _c.B1) };
                List<double[]> e = Js.Points(_ground["edge"]);
                if (e.Count < 3) e = corners.ToList();
                double x0 = Math.Max(corners.Min(p => p[0]), e.Min(p => p[0])), x1 = Math.Min(corners.Max(p => p[0]), e.Max(p => p[0])), y0 = Math.Max(corners.Min(p => p[1]), e.Min(p => p[1])), y1 = Math.Min(corners.Max(p => p[1]), e.Max(p => p[1]));
                _g = new Ground(_ground, _map, x0, y0, Math.Max(x1, x0 + 1), Math.Max(y1, y0 + 1));
                // the words are the contract's; what a recording's own survey knows is known (Ground)
                if (!_g.HeightKnown) _p.NotKnown.Add("heights");
                if (!_g.WoodKnown) _p.NotKnown.Add("woods");
                // the game's own survey, which only a recording has, knows water and bridges
                if (!_g.WaterKnown) { _p.NotKnown.Add("water"); if (!_siege && _crossings == null) _p.NotKnown.Add("crossings"); }
                if (!_g.WalkKnown) _p.NotKnown.Add("where men can walk");
                string kind = Js.Str(_wake["kind"]);
                List<JObject> theirs = Js.Rows(_moment["theirs"]).ToList();
                if (_theirs.Count == 0 && (theirs.Count > 0 || kind == "field" || kind == "opening")) _p.NotKnown.Add("where their formations stand");
                if (_edge.Count < 3) _p.NotKnown.Add("the field's edge");
            }

            private Picture End()
            {
                _p.Png = _c.Png();
                _c.Dispose();
                return _p;
            }

            private void Mark(string kind, string name, PointF at, string text) => _p.Marks.Add(new PictureMark { Kind = kind, Name = name, X = at.X, Y = at.Y, Text = text });
            private static PointF Mid(RectangleF r) => new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);

            // ---------- the ground ----------

            private static int Mixed(double r, double g, double b) => unchecked((int)0xFF000000) | (Byte(r) << 16) | (Byte(g) << 8) | Byte(b);
            private static int Byte(double v) => v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + 0.5);

            private double _low, _high, _lines;

            private void PaintGround()
            {
                double m = 1 / _c.Scale;   // metres a point
                _lines = 5;
                if (_g.HeightKnown)
                {
                    _low = double.MaxValue; _high = double.MinValue;
                    for (int i = 0; i <= 40; i++)
                        for (int j = 0; j <= 40; j++)
                        {
                            double a = _c.A0 + (_c.A1 - _c.A0) * i / 40, b = _c.B0 + (_c.B1 - _c.B0) * j / 40;
                            if (!GroundPieces.Inside(_edge, a, b)) continue;
                            double[] q = _f.ToMap(a, b);
                            double h = _g.Height(q[0], q[1]);
                            _low = Math.Min(_low, h); _high = Math.Max(_high, h);
                        }
                    if (_high < _low) { _low = 0; _high = 1; }
                }
                double span = Math.Max(20, _high - _low), e = Math.Max(2.5, m);
                bool heights = _g.HeightKnown, woods = _g.WoodKnown, walk = _g.WalkKnown;
                _c.Paint((a, b) =>
                {
                    double x = _f.X + a * _f.Ax + b * _f.Ay, y = _f.Y + a * _f.Ay - b * _f.Ax;
                    Color c = Open;
                    double k = 1, line = 0;
                    if (heights)
                    {
                        double h = _g.Height(x, y), dx = (_g.Height(x + e, y) - _g.Height(x - e, y)) / (2 * e), dy = (_g.Height(x, y + e) - _g.Height(x, y - e)) / (2 * e);
                        // lit from the top left of the picture; higher ground a little lighter
                        double up = dx * _f.Ax + dy * _f.Ay, right = dx * _f.Ay - dy * _f.Ax, len = Math.Sqrt(1 + dx * dx + dy * dy);
                        double lit = (1.6 + right * 1.1 - up * 1.1) / (len * 1.6);
                        k = (0.90 + 0.10 * (h - _low) / span) * (0.80 + 0.20 * Math.Max(0, Math.Min(1.25, lit)));
                        double slope = Math.Sqrt(dx * dx + dy * dy), off = h / _lines - Math.Floor(h / _lines);
                        off = Math.Min(off, 1 - off) * _lines;
                        if (slope > 0.01) line = Math.Max(0, Math.Min(1, 1.1 - off / slope / m)) * Math.Min(0.7, 0.35 + 1.2 * _lines / slope / m / 40);
                    }
                    bool hatch = false;
                    double water = _g.WaterKnown ? _g.Water(x, y) : 0;
                    if (woods)
                    {
                        double t = _g.Trees(x, y);
                        if (t >= Ground.WoodFrom) c = WoodC;
                    }
                    if (water > 0.3) { c = WaterC; k = 1; line = 0; }
                    if (walk && !(water > 0.3) && _g.Blocked(x, y)) { c = BlockedC; hatch = true; line *= 0.4; }
                    if (_g.Bridge(x, y)) { c = BridgeC; k = 1; hatch = false; }
                    if (_g.WallKnown && _g.Wall(x, y)) { c = WallC; k = 1; line = 0; hatch = false; }
                    if (hatch) { double s = (a + b) * _c.Scale / 7; if (s - Math.Floor(s) < 0.28) c = BlockedStripe; }
                    double r0 = c.R * k, g0 = c.G * k, b0 = c.B * k;
                    if (line > 0) { r0 += (HeightC.R - r0) * line; g0 += (HeightC.G - g0) * line; b0 += (HeightC.B - b0) * line; }
                    return Mixed(r0, g0, b0);
                });
            }

            /// <summary>
            /// Each crossing told is drawn as the ground it is, over the hatching, as wide as it is there, with its name (battle-picture.crossing-drawn). In a picture of a part of the field only those
            /// of which something lies in it: a name at the rim would make one that is far away look near.
            /// </summary>
            private void Crossed()
            {
                if (_crossings == null || _siege) return;
                _c.ClipMap();
                foreach (FieldCrossing x in _crossings.Told)
                {
                    double[] heart = _f.FromMap(x.Middle[0], x.Middle[1]);
                    if (!_c.Shows(heart))
                    {
                        // its middle lies outside: the name goes to the point of it in the picture that is nearest to the middle
                        double Far(double[] p) => (p[0] - heart[0]) * (p[0] - heart[0]) + (p[1] - heart[1]) * (p[1] - heart[1]);
                        heart = x.Path.Select(p => _f.FromMap(p[0], p[1])).Where(p => _c.Shows(p)).OrderBy(Far).FirstOrDefault();
                        if (heart == null) continue;
                    }
                    List<(PointF at, float wide)> way = x.Path.Select(p => (_c.P(_f.FromMap(p[0], p[1])), (float)Math.Max(3, 2 * p[2] * _c.Scale))).ToList();
                    // where it opens out it is drawn no wider than at its narrowest and a little more: the ground beside it is drawn already
                    float most = (float)Math.Max(3, (x.Width + 2) * _c.Scale);
                    foreach ((Color ink, float rim) in new[] { (Canvas.Ink, 2.4f), (BridgeC, 0f) })
                        for (int i = 0; i + 1 < way.Count; i++)
                        {
                            using var pen = new Pen(ink, Math.Min(most, (way[i].wide + way[i + 1].wide) / 2) + rim) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                            _c.G.DrawLine(pen, way[i].at, way[i + 1].at);
                        }
                    PointF mid = _c.P(heart);
                    string name = x.Name;
                    Mark("crossing", name, mid, name);
                    _late.Add(() =>
                    {
                        Font f = _c.F(_c.Big ? 15 : 12);
                        SizeF s = _c.Measure(name, f);
                        RectangleF box = _c.Room(s, new RectangleF(mid.X - 4, mid.Y - 4, 8, 8), 70, 7);
                        _c.Halo(name, f, Color.FromArgb(120, 74, 10), box.X + box.Width / 2, box.Y + box.Height / 2);
                    });
                }
                _c.NoClip();
            }

            private void OutsideAndEdge()
            {
                if (_edge.Count < 3) return;
                PointF[] pts = _edge.Select(p => _c.P(p)).ToArray();
                _c.ClipMap();
                using (var path = new GraphicsPath(FillMode.Alternate))
                {
                    path.AddRectangle(RectangleF.Inflate(_c.Map, 4000, 4000));
                    path.AddPolygon(pts);
                    using var b = new SolidBrush(OutsideC);
                    _c.G.FillPath(b, path);
                }
                using (var pen = new Pen(EdgeC, _c.Big ? 3 : 2.5f) { LineJoin = LineJoin.Round }) _c.G.DrawPolygon(pen, pts);
                _c.NoClip();
            }

            private void Zone()
            {
                if (_zone.Count < 3) return;
                PointF[] pts = _zone.Select(p => _c.P(p)).ToArray();
                _c.ClipMap();
                using (var b = new SolidBrush(Color.FromArgb(26, Own))) _c.G.FillPolygon(b, pts);
                using (var w = new Pen(Color.FromArgb(200, 255, 255, 255), 4.5f)) _c.G.DrawPolygon(w, pts);
                using (var pen = new Pen(Own, 2.4f) { DashPattern = new[] { 5f, 3f } }) _c.G.DrawPolygon(pen, pts);
                _c.NoClip();
            }

            private void Rulers(params int[] steps)
            {
                int step = steps.FirstOrDefault(s => s * _c.Scale >= (_c.Big ? 46 : 42));
                if (step == 0) step = steps[steps.Length - 1];
                Font f = _c.F(_c.Big ? 14 : 12);
                using var grid = new Pen(Color.FromArgb(46, 60, 60, 60), 1);
                using var zero = new Pen(Color.FromArgb(100, 40, 40, 40), 1.3f);
                using var ink = new SolidBrush(Canvas.Ink);
                RectangleF m = _c.Map;
                double room = 0;
                for (double b = Math.Ceiling(_c.B0 / step) * step; b <= _c.B1; b += step)
                {
                    PointF p = _c.P(0, b);
                    string t = Js.N(b);
                    SizeF s = _c.Measure(t, f);
                    _c.G.DrawLine(Math.Abs(b) < 1e-6 ? zero : grid, p.X, m.Y, p.X, m.Bottom);
                    if (p.X - s.Width / 2 < m.X - 4 || p.X + s.Width / 2 > _c.Side - 1 || p.X - s.Width / 2 < room) continue;
                    room = p.X + s.Width / 2 + 4;
                    _c.G.DrawString(t, f, ink, p.X - s.Width / 2, m.Bottom + 3, StringFormat.GenericTypographic);
                    Mark("ruler", null, new PointF(p.X, m.Bottom + 3 + s.Height / 2), t);
                }
                for (double a = Math.Ceiling(_c.A0 / step) * step; a <= _c.A1; a += step)
                {
                    PointF p = _c.P(a, 0);
                    string t = Js.N(a);
                    SizeF s = _c.Measure(t, f);
                    _c.G.DrawLine(Math.Abs(a) < 1e-6 ? zero : grid, m.X, p.Y, m.Right, p.Y);
                    if (p.Y - s.Height / 2 < m.Y - 6 || p.Y + s.Height / 2 > m.Bottom + 4) continue;
                    _c.G.DrawString(t, f, ink, m.X - 5 - s.Width, p.Y - s.Height / 2, StringFormat.GenericTypographic);
                    Mark("ruler", null, new PointF(m.X - 5 - s.Width / 2, p.Y), t);
                }
                Font n = _c.F(_c.Big ? 13 : 11);
                using var soft = new SolidBrush(Color.FromArgb(80, 80, 80));
                string words = "metres beside: right is +, left is -";
                SizeF ws = _c.Measure(words, n);
                _c.G.DrawString(words, n, soft, m.X + (m.Width - ws.Width) / 2, _c.Side - ws.Height - 1, StringFormat.GenericTypographic);
                GraphicsState st = _c.G.Save();
                words = "metres ahead";
                ws = _c.Measure(words, n);
                _c.G.TranslateTransform(1, m.Y + (m.Height + ws.Width) / 2);
                _c.G.RotateTransform(-90);
                _c.G.DrawString(words, n, soft, 0, 0, StringFormat.GenericTypographic);
                _c.G.Restore(st);
                using var rim = new Pen(Canvas.Ink, 1);
                _c.G.DrawRectangle(rim, m.X, m.Y, m.Width, m.Height);
            }

            // what gets its name only at the end, when all shapes stand and room is known
            private readonly List<Action> _late = new List<Action>();

            private void Pieces(bool whole)
            {
                var lay = new GroundPieces(_g, _f, _edge, _c.A0, _c.B0, _c.A1, _c.B1);
                void Kind(string kind, string word, Color ink, Func<Ground, double, double, bool> holds, double least, double named, int most)
                {
                    int n = 0;
                    foreach (Patch p in lay.Of(holds, least))
                    {
                        PointF at = _c.P(p.Heart);
                        bool write = p.Area >= named && n < most;
                        Mark(kind, null, at, write ? word : null);
                        if (!write) continue;
                        n++;
                        _late.Add(() =>
                        {
                            Font f = _c.F(_c.Big ? 15 : 12);
                            SizeF s = _c.Measure(word, f);
                            RectangleF box = Room(s, at, 60, 5);
                            _c.Halo(word, f, ink, box.X + box.Width / 2, box.Y + box.Height / 2);
                        });
                    }
                }
                double scale = _p.MetresPerPoint * _p.MetresPerPoint;
                if (_g.WoodKnown) Kind("wood", "wood", Color.FromArgb(28, 84, 30), (g, x, y) => g.InWood(x, y), Math.Max(140, 40 * scale), 1700 * scale, whole ? 14 : 4);
                if (_g.WaterKnown) Kind("water", "water", WaterRim, (g, x, y) => g.Water(x, y) > 0.3 && !g.Bridge(x, y), Math.Max(60, 40 * scale), 1500 * scale, 6);
                if (_g.WaterKnown) Kind("bridge", "bridge", Color.FromArgb(120, 74, 10), (g, x, y) => g.Bridge(x, y), 0, 0, 5);
                if (_g.WalkKnown) Kind("blocked", "can't cross", Color.FromArgb(70, 62, 58), (g, x, y) => g.Blocked(x, y) && !(g.Water(x, y) > 0.3) && !g.Wall(x, y), Math.Max(30, 25 * scale), 3200 * scale, 6);
                if (_g.WallKnown) Kind("wall", "wall", Color.FromArgb(74, 40, 52), (g, x, y) => g.Wall(x, y), Math.Max(30, 30 * scale), 2500 * scale, 3);
                if (!_g.HeightKnown) return;
                foreach (double[] t in lay.Tops(whole ? 8 : 3))
                {
                    PointF at = _c.P(t);
                    string word = "top " + Js.N(t[2]) + " m";
                    Mark("height", null, at, word);
                    _c.Take(new RectangleF(at.X - 6, at.Y - 6, 12, 11), 2);
                    _late.Add(() =>
                    {
                        using (var b = new SolidBrush(HeightC)) _c.G.FillPolygon(b, new[] { new PointF(at.X, at.Y - 6), new PointF(at.X + 6, at.Y + 4), new PointF(at.X - 6, at.Y + 4) });
                        Font f = _c.F(_c.Big ? 13 : 11);
                        RectangleF box = _c.Room(_c.Measure(word, f), new RectangleF(at.X - 5, at.Y - 5, 10, 10), 40, 4);
                        _c.Halo(word, f, Color.FromArgb(112, 72, 30), box.X + box.Width / 2, box.Y + box.Height / 2);
                    });
                }
                _late.Add(() => LineHeights(whole ? 16 : 6));
            }

            /// <summary>Room for a word that belongs on the spot itself: there if it is free, else close by.</summary>
            private RectangleF Room(SizeF s, PointF at, float reach, float weight)
            {
                var here = new RectangleF(at.X - s.Width / 2, at.Y - s.Height / 2, s.Width, s.Height);
                if (_c.Cost(here) < 0.2f && _c.Map.Contains(here)) { _c.Take(here, weight); return here; }
                return _c.Room(s, new RectangleF(at.X - 3, at.Y - 3, 6, 6), reach, weight);
            }

            /// <summary>The height written on some of the lines, spread over the picture.</summary>
            private void LineHeights(int most)
            {
                Font f = _c.F(_c.Big ? 12 : 10.5f);
                var done = new List<(PointF p, double level)>();
                RectangleF m = _c.Map;
                float apart = m.Width / 5.5f;
                const int step = 9;
                int nx = (int)(m.Width / step), ny = (int)(m.Height / step), all = nx * ny;
                for (int k = 0; k < all && done.Count < most; k++)
                {
                    int i = (int)((long)k * 7919 % all);   // spread, and the same in every picture of this ground
                    var at = new PointF(m.X + (i % nx + 0.5f) * step, m.Y + (i / nx + 0.5f) * step);
                    double[] a = _c.Metres(at.X, at.Y), q = _f.ToMap(a[0], a[1]);
                    if (!GroundPieces.Inside(_edge, a[0], a[1]) || _g.Water(q[0], q[1]) > 0.3 || _g.Wall(q[0], q[1])) continue;
                    double h = _g.Height(q[0], q[1]), level = Math.Round(h / _lines) * _lines;
                    double e = 3, gx = (_g.Height(q[0] + e, q[1]) - _g.Height(q[0] - e, q[1])) / (2 * e), gy = (_g.Height(q[0], q[1] + e) - _g.Height(q[0], q[1] - e)) / (2 * e), slope = Math.Sqrt(gx * gx + gy * gy);
                    if (slope < 0.03 || Math.Abs(h - level) / slope * _c.Scale > 2) continue;
                    if (done.Any(d => Canvas.Len(d.p, at) < (d.level == level ? apart * 1.6f : apart * 0.75f))) continue;
                    string t = Js.N(level) + " m";
                    SizeF s = _c.Measure(t, f);
                    var box = new RectangleF(at.X - s.Width / 2, at.Y - s.Height / 2, s.Width, s.Height);
                    if (_c.Cost(box) > 0 || !m.Contains(box)) continue;
                    _c.Take(box, 3);
                    _c.Halo(t, f, Color.FromArgb(128, 84, 38), at.X, at.Y);
                    Mark("height", null, at, t);
                    done.Add((at, level));
                }
                if (done.Count > 0 || _p.Marks.Any(k => k.Kind == "height")) return;
                // ground without a line on it: its height said once
                double[] o = _c.Metres(m.X + m.Width / 2, m.Y + m.Height / 2), z = _f.ToMap(o[0], o[1]);
                string flat = "all about " + Js.N(_g.Height(z[0], z[1])) + " m high";
                RectangleF room = Room(_c.Measure(flat, f), new PointF(m.X + m.Width / 2, m.Y + m.Height / 2), 150, 3);
                _c.Halo(flat, f, Color.FromArgb(128, 84, 38), room.X + room.Width / 2, room.Y + room.Height / 2);
                Mark("height", null, Mid(room), flat);
            }

            // ---------- a siege's things and named places ----------

            /// <summary>
            /// With more places than this their names stand only in the large picture of the castle. In every other one they would bury the field: there each place is a point, and only
            /// those that an order in force names are written on.
            /// </summary>
            private const int NamesMost = 12;

            internal bool? AllNames;

            private void Things(bool inner)
            {
                string orders = string.Join("\n", Js.Rows(_moment["own"]).Select(r => Js.Str(r["order"]) ?? ""));
                bool few = Js.Rows(_ground["things"]).Count(t => Js.Str(t["kind"]) is null or "place" or "post") <= NamesMost || (AllNames ?? (inner && _c.Big));
                foreach (JObject t in Js.Rows(_ground["things"]))
                {
                    double[] at = Spot(t);
                    if (at == null || (inner && !_c.Shows(at))) continue;
                    string kind = (Js.Str(t["kind"]) ?? "place").ToLowerInvariant(), name = Js.Str(t["name"]), state = Js.Str(t["state"]);
                    double hp = Js.Had(t["hp"]), width = Js.Had(t["width"]);
                    if (double.IsNaN(width) || width <= 0) width = kind == "wall" ? 12 : kind == "gate" ? 5 : 3;
                    double[] face = Js.Pair(t["facing"]);
                    face = face == null || Math.Abs(face[0]) + Math.Abs(face[1]) < 1e-3 ? new[] { -1.0, 0 } : _f.TurnFromMap(face[0], face[1]);
                    PointF p = _c.P(at);
                    bool broken = state != null && state.IndexOf("breach", StringComparison.OrdinalIgnoreCase) >= 0;
                    string drawn = kind == "wall" && broken ? "breach" : new[] { "gate", "wall", "ladder", "tower", "ram", "engine", "post", "place" }.Contains(kind) ? kind : "place";
                    // engines are of one army or the other; everything else of a castle is neither's
                    Color own = kind != "engine" ? ThingC : name != null && name.StartsWith("their ", StringComparison.OrdinalIgnoreCase) ? Color.FromArgb(150, 20, 20) : Color.FromArgb(16, 58, 146);
                    RectangleF shape = Shape(drawn, p, face, width, state, own);
                    _c.Take(shape, 3);
                    string text = name ?? kind;
                    if (!string.IsNullOrWhiteSpace(state) && text.IndexOf(state, StringComparison.OrdinalIgnoreCase) < 0) text += ", " + state;
                    if (kind == "engine" && state != null && !new[] { "out of use", "destroyed" }.Any(s => state.StartsWith(s, StringComparison.OrdinalIgnoreCase))) text = name ?? kind;   // what it aims at stands in the words
                    if (hp > 0 && hp < 0.995) text += " " + Js.N(hp * 100) + "%";
                    bool written = few || !(kind is "place" or "post") || (name != null && Named(orders, name));
                    Mark(drawn, name, p, written ? text : null);
                    Color ink = drawn == "breach" ? Color.FromArgb(170, 66, 0) : kind == "stones" ? ThingC : drawn == "post" || drawn == "place" ? PlaceC : own;
                    bool small = drawn == "post" || drawn == "engine" || kind == "stones" || (kind == "wall" && !broken);
                    int order = drawn == "gate" || drawn == "breach" ? 0 : small ? 2 : 1;
                    if (!written) continue;
                    _names.Add((order, () =>
                    {
                        Font f = _c.F(small ? (_c.Big ? 13 : 11) : _c.Big ? 15 : 12);
                        SizeF s = _c.Measure(text, f);
                        RectangleF box = _c.Room(new SizeF(s.Width + 2, s.Height), shape, 150, 9);
                        _c.Lead(box, p, ink, Math.Max(12, Math.Min(shape.Width, shape.Height) / 2 + 8));
                        _c.Halo(text, f, ink, box.X + box.Width / 2, box.Y + box.Height / 2);
                    }));
                }
            }

            /// <summary>The words name this place, and not one whose name only begins like it ("spot 1" in "spot 12").</summary>
            private static bool Named(string words, string name)
            {
                for (int i = words.IndexOf(name, StringComparison.OrdinalIgnoreCase); i >= 0; i = words.IndexOf(name, i + 1, StringComparison.OrdinalIgnoreCase))
                    if (i + name.Length == words.Length || !char.IsLetterOrDigit(words[i + name.Length])) return true;
                return false;
            }

            private readonly List<(int order, Action write)> _names = new List<(int, Action)>();

            /// <summary>One thing's shape, in its true width where that is large enough to see. Gives the box it fills.</summary>
            private RectangleF Shape(string kind, PointF p, double[] face, double width, string state, Color own)
            {
                Graphics g = _c.G;
                double len = Math.Sqrt(face[0] * face[0] + face[1] * face[1]);
                // along: the thing's own right as it looks out; outward: the way it looks (both on the picture)
                float fx = (float)(face[1] / len), fy = (float)(-face[0] / len), rx = -fy, ry = fx;
                float half = (float)Math.Max(width * _c.Scale / 2, _c.Big ? 5 : 4);
                PointF At(float along, float outward) => new PointF(p.X + rx * along + fx * outward, p.Y + ry * along + fy * outward);
                RectangleF Box(params PointF[] q) { float x0 = q.Min(v => v.X), y0 = q.Min(v => v.Y); return new RectangleF(x0, y0, Math.Max(4, q.Max(v => v.X) - x0), Math.Max(4, q.Max(v => v.Y) - y0)); }
                using var white = new Pen(Color.FromArgb(235, 255, 255, 255), 2);
                using var ink = new Pen(ThingC, 2);
                using var fill = new SolidBrush(ThingC);
                float th = _c.Big ? 5 : 4;
                switch (kind)
                {
                    case "wall":
                    case "gate":
                    case "breach":
                    {
                        PointF[] q = { At(-half, th), At(half, th), At(half, -th), At(-half, -th) };
                        bool open = state != null && (state.IndexOf("open", StringComparison.OrdinalIgnoreCase) >= 0 || state.IndexOf("destroy", StringComparison.OrdinalIgnoreCase) >= 0 || state.IndexOf("broken", StringComparison.OrdinalIgnoreCase) >= 0);
                        using var c = new SolidBrush(kind == "wall" ? WallC : kind == "breach" ? BreachC : open ? Color.White : ThingC);
                        g.FillPolygon(c, q);
                        g.DrawPolygon(white, q);
                        if (kind == "gate") g.DrawPolygon(ink, q);
                        if (kind == "breach") { using var gap = new Pen(Color.White, 2); g.DrawLine(gap, At(-half * 0.35f, th), At(-half * 0.1f, -th)); g.DrawLine(gap, At(half * 0.35f, th), At(half * 0.1f, -th)); }
                        return Box(q);
                    }
                    case "ladder":
                    {
                        float l = _c.Big ? 9 : 7, w = _c.Big ? 4 : 3;
                        using var rim = new Pen(Color.White, 5);
                        g.DrawLine(rim, At(0, l), At(0, -l));
                        for (int s = -1; s <= 1; s += 2) g.DrawLine(ink, At(s * w, l), At(s * w, -l));
                        for (float o = -l + 2; o < l; o += 4) g.DrawLine(ink, At(-w, o), At(w, o));
                        return Box(At(-w, l), At(w, l), At(w, -l), At(-w, -l));
                    }
                    case "tower":
                    {
                        float s = Math.Max(half, _c.Big ? 8 : 6);
                        PointF[] q = { At(-s, s), At(s, s), At(s, -s), At(-s, -s) };
                        g.FillPolygon(fill, q); g.DrawPolygon(white, q);
                        using var w2 = new Pen(Color.White, 2);
                        g.DrawLine(w2, At(-s * 0.5f, -s * 0.5f), At(s * 0.5f, s * 0.5f)); g.DrawLine(w2, At(-s * 0.5f, s * 0.5f), At(s * 0.5f, -s * 0.5f));
                        return Box(q);
                    }
                    case "ram":
                    {
                        float s = _c.Big ? 11 : 9, w = _c.Big ? 5 : 4;
                        PointF[] q = { At(0, s + 4), At(w, s - 3), At(w, -s), At(-w, -s), At(-w, s - 3) };
                        g.FillPolygon(fill, q); g.DrawPolygon(white, q);
                        return Box(q);
                    }
                    case "engine":
                    {
                        float s = _c.Big ? 6 : 5;
                        using var side = new SolidBrush(own);
                        g.FillEllipse(side, p.X - s, p.Y - s, 2 * s, 2 * s); g.DrawEllipse(white, p.X - s, p.Y - s, 2 * s, 2 * s);
                        return new RectangleF(p.X - s, p.Y - s, 2 * s, 2 * s);
                    }
                    default:
                    {
                        float s = kind == "post" ? (_c.Big ? 5 : 4) : (_c.Big ? 7 : 5.5f);
                        PointF[] q = kind == "post" ? new[] { new PointF(p.X, p.Y - s), new PointF(p.X + s, p.Y + s), new PointF(p.X - s, p.Y + s) } : new[] { new PointF(p.X, p.Y - s), new PointF(p.X + s, p.Y), new PointF(p.X, p.Y + s), new PointF(p.X - s, p.Y) };
                        using var c = new SolidBrush(PlaceC);
                        g.FillPolygon(c, q); g.DrawPolygon(white, q);
                        return new RectangleF(p.X - s, p.Y - s, 2 * s, 2 * s);
                    }
                }
            }

            // ---------- the armies ----------

            private static PointF[] Quad(Canvas c, Block b) => b.Corners((c.Big ? 7 : 6) / c.Scale).Select(q => c.P(q)).ToArray();

            private void Armies(Block but)
            {
                _c.ClipMap();
                foreach (Block b in _theirs.Concat(_own))
                {
                    if (b == but || !_c.Shows(b.At, Math.Max(b.Width, b.Depth))) continue;
                    Color c = b.Mine ? Own : Theirs;
                    PointF[] q = Quad(_c, b);
                    using (var fill = new SolidBrush(Color.FromArgb(165, c))) _c.G.FillPolygon(fill, q);
                    using (var w = new Pen(Color.White, 3.6f) { LineJoin = LineJoin.Round }) _c.G.DrawPolygon(w, q);
                    using (var p = new Pen(c, 2) { Alignment = PenAlignment.Inset }) _c.G.DrawPolygon(p, q);
                    Nose(b, q);
                    _c.Take(q, 6);
                    Ahead(b, q);
                }
                foreach (Block b in _theirs.Concat(_own))
                {
                    if (b == but || !_c.Shows(b.At, Math.Max(b.Width, b.Depth))) continue;
                    PointF at = _c.P(b.At);
                    PointF[] q = Quad(_c, b);
                    if (b.Speed > 0.3 && b.Heading != null) Going(b, q);
                    string text = b.Name + (double.IsNaN(b.Men) ? "" : " " + Js.N(b.Men));
                    if (!_c.Shows(b.At)) continue;   // it reaches into the picture, but its place lies outside: it is named at the rim
                    Mark(b.Mine ? "own" : "theirs", b.Name, at, text);
                    _names.Add((b.Mine ? -1 : -2, () =>
                    {
                        Font f = _c.F(_c.Big ? 16 : 13);
                        SizeF s = _c.Measure(text, f);
                        var thing = new RectangleF(q.Min(v => v.X), q.Min(v => v.Y), q.Max(v => v.X) - q.Min(v => v.X), q.Max(v => v.Y) - q.Min(v => v.Y));
                        RectangleF box = _c.Room(new SizeF(s.Width + 8, s.Height + 3), thing, 150);
                        Color c = b.Mine ? Own : Theirs;
                        _c.Lead(box, Nearest(box, q, at), c, 7);
                        _c.Tag(text, f, c, Color.White, box);
                    }));
                }
                _c.NoClip();
            }

            /// <summary>The spot of a formation nearest to its name, where the line from the name ends.</summary>
            private static PointF Nearest(RectangleF box, PointF[] q, PointF mid)
            {
                PointF m = Mid(box), best = mid;
                float least = float.MaxValue;
                for (int i = 0; i < 4; i++)
                    for (int k = 0; k <= 4; k++)
                    {
                        PointF a = q[i], b = q[(i + 1) % 4];
                        var p = new PointF(a.X + (b.X - a.X) * k / 4, a.Y + (b.Y - a.Y) * k / 4);
                        if (Canvas.Len(p, m) < least) { least = Canvas.Len(p, m); best = p; }
                    }
                return new PointF(best.X + (mid.X - best.X) * 0.15f, best.Y + (mid.Y - best.Y) * 0.15f);
            }

            /// <summary>
            /// The way it faces: a white point inside the block whose tip touches the front. Nothing of a formation is drawn beyond its front, so that the front's place can be read.
            /// </summary>
            private void Nose(Block b, PointF[] q)
            {
                var front = new PointF((q[0].X + q[1].X) / 2, (q[0].Y + q[1].Y) / 2);
                float fx = (float)b.Facing[1], fy = (float)-b.Facing[0], deep = Canvas.Len(q[0], q[3]), len = Math.Min(deep - 1.5f, _c.Big ? 13 : 11), wide = Math.Min(Canvas.Len(q[0], q[1]) / 2 - 1, len * 1.1f);
                PointF tip = new PointF(front.X - fx * 1.2f, front.Y - fy * 1.2f), back = new PointF(front.X - fx * len, front.Y - fy * len);
                using var f = new SolidBrush(Color.White);
                _c.G.FillPolygon(f, new[] { tip, new PointF(back.X - fy * wide, back.Y + fx * wide), new PointF(back.X + fy * wide, back.Y - fx * wide) });
            }

            /// <summary>The strip right before a front is kept free of names as far as there is other room.</summary>
            private void Ahead(Block b, PointF[] q)
            {
                float fx = (float)b.Facing[1], fy = (float)-b.Facing[0], deep = _c.Big ? 22 : 18;
                _c.Take(new[] { new PointF(q[0].X + fx * deep, q[0].Y + fy * deep), new PointF(q[1].X + fx * deep, q[1].Y + fy * deep), q[1], q[0] }, 1.2f);
            }

            /// <summary>
            /// An arrow for the way it moves, longer the faster: as far as it gets in about fifteen seconds. To a side or back it starts at the rim; to its front its tip ends just behind
            /// the front, and its tail trails behind the block.
            /// </summary>
            private void Going(Block b, PointF[] q)
            {
                float hx = (float)b.Heading[1], hy = (float)-b.Heading[0];
                PointF at = _c.P(b.Middle);
                float len = (float)Math.Max(_c.Big ? 24 : 20, Math.Min(_c.Big ? 90 : 64, b.Speed * 15 * _c.Scale)), side = Canvas.Len(q[0], q[1]) / 2;
                PointF from, to;
                float ahead = (float)(b.Heading[0] * b.Facing[0] + b.Heading[1] * b.Facing[1]);
                if (ahead > 0.02f)
                {
                    // beside the white point, so that both can be seen; the more it slants, the farther back, so that no part of its head reaches over the front
                    float fx = (float)b.Facing[1], fy = (float)-b.Facing[0], off = Math.Min(side * 0.55f, _c.Big ? 26 : 21), in_ = 2.5f + (_c.Big ? 9 : 8) * (float)Math.Sqrt(Math.Max(0, 1 - ahead * ahead));
                    to = new PointF((q[0].X + q[1].X) / 2 - fy * off - fx * in_, (q[0].Y + q[1].Y) / 2 + fx * off - fy * in_);
                    from = new PointF(to.X - hx * len, to.Y - hy * len);
                }
                else
                {
                    float reach = q.Max(v => (v.X - at.X) * hx + (v.Y - at.Y) * hy) + 2;
                    from = new PointF(at.X + hx * reach, at.Y + hy * reach);
                    to = new PointF(from.X + hx * len, from.Y + hy * len);
                }
                _c.Arrow(from, to, b.Mine ? Color.FromArgb(10, 44, 120) : Color.FromArgb(128, 8, 8), _c.Big ? 3 : 2.4f);
                _c.Take(new RectangleF(Math.Min(from.X, to.X) - 3, Math.Min(from.Y, to.Y) - 3, Math.Abs(to.X - from.X) + 6, Math.Abs(to.Y - from.Y) + 6), 3);
            }

            private void GeneralMark()
            {
                double[] at = General;
                if (at == null || !_c.Shows(at)) return;
                string name = Js.Str(_moment["general"]?["name"]) ?? "general";
                PointF p = _c.P(at);
                float r = _c.Big ? 10 : 8;
                PointF[] star = Enumerable.Range(0, 10).Select(i => { double t = -Math.PI / 2 + i * Math.PI / 5, q = i % 2 == 0 ? r : r * 0.45; return new PointF(p.X + (float)(Math.Cos(t) * q), p.Y + (float)(Math.Sin(t) * q)); }).ToArray();
                using (var w = new Pen(Color.White, 3.5f)) _c.G.DrawPolygon(w, star);
                using (var b = new SolidBrush(Color.FromArgb(255, 196, 0))) _c.G.FillPolygon(b, star);
                using (var o = new Pen(Own, 1.6f)) _c.G.DrawPolygon(o, star);
                var box = new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r);
                _c.Take(box, 6);
                string text = name + (name.IndexOf("general", StringComparison.OrdinalIgnoreCase) >= 0 ? "" : " (general)");
                Mark("general", name, p, text);
                _names.Add((0, () =>
                {
                    Font f = _c.F(_c.Big ? 15 : 12);
                    SizeF s = _c.Measure(text, f);
                    RectangleF at2 = _c.Room(new SizeF(s.Width + 2, s.Height), box, 150, 9);
                    _c.Lead(at2, p, Own, r + 6);
                    _c.Halo(text, f, Color.FromArgb(12, 48, 128), at2.X + at2.Width / 2, at2.Y + at2.Height / 2);
                }));
            }

            /// <summary>The names, once all shapes stand: the armies' first, then the general and what a siege turns on, then the ground's.</summary>
            private void Names()
            {
                if (_edge.Count >= 3)
                    _late.Insert(0, () => OnLine(_edge, "edge of the field", "edge", EdgeC));
                if (_zone.Count >= 3)
                    _late.Insert(0, () => OnLine(_zone, "your zone", "zone", Own));
                foreach (var n in _names.OrderBy(n => n.order)) n.write();
                foreach (Action a in _late) a();
            }

            /// <summary>A line's name, at the middle of the stretch of it that has the most room.</summary>
            private void OnLine(List<double[]> line, string word, string kind, Color ink)
            {
                Font f = _c.F(_c.Big ? 14 : 11.5f);
                SizeF s = _c.Measure(word, f);
                RectangleF best = default;
                float least = float.MaxValue;
                for (int i = 0; i < line.Count; i++)
                {
                    PointF a = _c.P(line[i]), b = _c.P(line[(i + 1) % line.Count]);
                    float len = Canvas.Len(a, b);
                    for (int k = 1; k < 8; k++)
                    {
                        var m = new PointF(a.X + (b.X - a.X) * k / 8, a.Y + (b.Y - a.Y) * k / 8);
                        foreach (float off in new[] { s.Height * 0.9f, -s.Height * 0.9f })
                        {
                            float nx = -(b.Y - a.Y) / Math.Max(1, len), ny = (b.X - a.X) / Math.Max(1, len), wide = Math.Abs(nx) * s.Width / 2;
                            var box = new RectangleF(m.X + nx * (off + Math.Sign(off) * wide) - s.Width / 2, m.Y + ny * off - s.Height / 2, s.Width, s.Height);
                            if (box.X < _c.Map.X + 2 || box.Right > _c.Map.Right - 2 || box.Y < _c.Map.Y + 2 || box.Bottom > _c.Map.Bottom - 2) continue;
                            float cost = _c.Cost(box) * 100 - len * Math.Abs(b.X - a.X) / Math.Max(1, len) * 0.05f + Math.Abs(k - 4);
                            if (cost < least) { least = cost; best = box; }
                        }
                    }
                }
                if (least == float.MaxValue)
                {
                    if (line.Any(p => _c.Shows(p, 1))) Mark(kind, null, _c.P(line.First(p => _c.Shows(p, 1))), null);
                    return;
                }
                _c.Take(best, 6);
                _c.Halo(word, f, ink, best.X + best.Width / 2, best.Y + best.Height / 2);
                Mark(kind, null, Mid(best), word);
            }

            // ---------- a formation from close by ----------

            private void Close(Block me)
            {
                PointF[] q = me.Corners(1).Select(p => _c.P(p)).ToArray();
                Color c = me.Mine ? Own : Theirs;
                using (var fill = new SolidBrush(Color.FromArgb(34, c))) _c.G.FillPolygon(fill, q);
                using (var p = new Pen(c, 2) { DashPattern = new[] { 4f, 3f } }) _c.G.DrawPolygon(p, q);
                Nose(me, q);
                if (me.Speed > 0.3 && me.Heading != null) Going(me, q);
                string text = me.Name + (double.IsNaN(me.Men) ? "" : " " + Js.N(me.Men));
                Mark(me.Mine ? "own" : "theirs", me.Name, _c.P(me.At), text);
                var box = new RectangleF(q.Min(v => v.X), q.Min(v => v.Y), q.Max(v => v.X) - q.Min(v => v.X), q.Max(v => v.Y) - q.Min(v => v.Y));
                _c.Take(q, 8);
                _names.Add((-3, () =>
                {
                    Font f = _c.F(_c.Big ? 18 : 15);
                    SizeF s = _c.Measure(text, f);
                    RectangleF at = _c.Room(new SizeF(s.Width + 8, s.Height + 3), box, 80);
                    _c.Tag(text, f, c, Color.White, at);
                    string size = Js.N(me.Width) + " m wide, " + Js.N(me.Depth) + " m deep";
                    Font f2 = _c.F(_c.Big ? 15 : 12.5f);
                    SizeF s2 = _c.Measure(size, f2);
                    RectangleF at2 = _c.Room(new SizeF(s2.Width + 4, s2.Height + 2), box, 80);
                    _c.Halo(size, f2, c, at2.X + at2.Width / 2, at2.Y + at2.Height / 2);
                    Mark("words", null, Mid(at2), size);
                }));
            }

            private void Dots(List<double[]> men, Block me)
            {
                Color c = me.Mine ? Own : Theirs;
                float foot = (float)Math.Max(2.1, Math.Min(5, 0.42 * _c.Scale)), horse = foot * 1.7f, line = (float)Math.Max(5, Math.Min(12, 1.1 * _c.Scale));
                _c.ClipMap();
                using var fill = new SolidBrush(c);
                using var pen = new Pen(Color.FromArgb(20, 20, 20), 1.2f);
                using var rim = new Pen(Color.FromArgb(200, 255, 255, 255), 0.8f);
                using var ring = new Pen(c, 1.8f);
                foreach (double[] m in men)
                {
                    if (!_c.Shows(m)) continue;
                    PointF p = _c.P(m);
                    if (!double.IsNaN(m[2])) _c.G.DrawLine(pen, p.X, p.Y, p.X + (float)m[3] * line, p.Y - (float)m[2] * line);
                    if (m[4] > 0) { _c.G.FillEllipse(Brushes.White, p.X - horse, p.Y - horse, 2 * horse, 2 * horse); _c.G.DrawEllipse(ring, p.X - horse, p.Y - horse, 2 * horse, 2 * horse); }
                    _c.G.FillEllipse(fill, p.X - foot, p.Y - foot, 2 * foot, 2 * foot);
                    if (m[4] <= 0) _c.G.DrawEllipse(rim, p.X - foot, p.Y - foot, 2 * foot, 2 * foot);
                }
                _c.NoClip();
                if (men.Any(m => m[4] > 0) && men.Any(m => m[4] <= 0)) _riders = true;
            }

            private bool _riders;

            /// <summary>The nearest formations that lie outside the picture, named at its rim with the way to them; from one formation, also with the metres to them.</summary>
            private void Outside(IEnumerable<Block> all, Block me)
            {
                double[] mid = me?.Middle ?? new[] { (_c.A0 + _c.A1) / 2, (_c.B0 + _c.B1) / 2 };
                double Far(Block b) => me != null ? Block.Between(me, b) : Math.Sqrt((b.At[0] - mid[0]) * (b.At[0] - mid[0]) + (b.At[1] - mid[1]) * (b.At[1] - mid[1]));
                var rims = new List<(Block b, PointF at, RectangleF box)>();
                foreach (Block b in all.Where(b => b != me && !_c.Shows(b.At)).OrderBy(Far).Take(6))
                {
                    PointF from = _c.P(mid), to = _c.P(b.At);
                    RectangleF m = RectangleF.Inflate(_c.Map, -16, -16);
                    float dx = to.X - from.X, dy = to.Y - from.Y, t = 1;
                    if (dx > 0) t = Math.Min(t, (m.Right - from.X) / dx); else if (dx < 0) t = Math.Min(t, (m.X - from.X) / dx);
                    if (dy > 0) t = Math.Min(t, (m.Bottom - from.Y) / dy); else if (dy < 0) t = Math.Min(t, (m.Y - from.Y) / dy);
                    var rim = new PointF(from.X + dx * t, from.Y + dy * t);
                    float len = Math.Max(1, Canvas.Len(from, to));
                    _c.Arrow(new PointF(rim.X - dx / len * 16, rim.Y - dy / len * 16), new PointF(rim.X + dx / len * 12, rim.Y + dy / len * 12), b.Mine ? Own : Theirs, 2.4f);
                    var box = new RectangleF(rim.X - 13, rim.Y - 13, 26, 26);
                    _c.Take(box, 8);
                    rims.Add((b, rim, box));
                }
                foreach ((Block b, PointF rim, RectangleF box) in rims)
                {
                    string text = b.Name + (double.IsNaN(b.Men) ? "" : " " + Js.N(b.Men)) + (me != null ? ", " + Js.N(Far(b)) + " m away" : " at " + Js.At(b.At));
                    Font f = _c.F(_c.Big ? 14 : 12);
                    SizeF s = _c.Measure(text, f);
                    RectangleF at = _c.Room(new SizeF(s.Width + 8, s.Height + 3), box, 80);
                    _c.Lead(at, rim, b.Mine ? Own : Theirs, 18);
                    _c.Tag(text, f, b.Mine ? Own : Theirs, Color.White, at);
                    Mark("words", null, Mid(at), text);
                }
            }

            // ---------- the strip above ----------

            private void Words(string title)
            {
                if (_riders) title += " A ring is a rider.";
                Font f = _c.F(_c.Big ? 15 : 12), n = _c.F(_c.Big ? 15 : 12);
                using var ink = new SolidBrush(Canvas.Ink);
                SizeF s = _c.Measure(title, f);
                float y = (_c.Map.Y - s.Height) / 2;
                _c.G.DrawString(title, f, ink, _c.Map.X, y, StringFormat.GenericTypographic);
                Mark("words", null, new PointF(_c.Map.X + s.Width / 2, y + s.Height / 2), title);
                // what isn't known: in the strip as long as there is room, then in rows inside the picture's upper left corner
                float x = _c.Map.X + s.Width + 14, row = _c.Map.Y + 6;
                foreach (string what in _p.NotKnown)
                {
                    string t = what + " not known";
                    SizeF w = _c.Measure(t, n);
                    float cx, cy;
                    if (x + w.Width <= _c.Map.Right) { cx = x + w.Width / 2; cy = y + w.Height / 2; x += w.Width + 14; }
                    else { cx = _c.Map.X + 8 + w.Width / 2; cy = row + w.Height / 2; row += w.Height + 3; }
                    _c.Halo(t, n, NotC, cx, cy);
                    Mark("words", null, new PointF(cx, cy), t);
                }
            }
        }
    }
}
