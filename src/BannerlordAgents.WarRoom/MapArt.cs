using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using BannerlordAgents.Routes;

namespace BannerlordAgents.WarRoom
{
    /// <summary>
    /// War room 0.25.0 (docs/MAPS.md): the maps' drawing, with GDI+. Drawn as the mock-ups Mert approved on Dec 13: walkable ground light, mountain and cliff dark,
    /// river and lake blue; the ways between towns and castles and their chokepoints (narrow passes, bridges, fords) with spot names; the game's own map coordinates
    /// along the edges; every mark labelled on the map; each picture's sides whole multiples of 28 pixels, so the model gets it unresized and its positions exact.
    /// </summary>
    internal sealed class MapCanvas : IDisposable
    {
        public readonly float X0, X1, Y0, Y1, S;
        public readonly int W, H, Ox, Oy, Mw, Mh;
        private const int TitleH = 74, Rule = 26;
        private readonly Bitmap _bmp;
        public readonly Graphics G;
        private readonly List<RectangleF> _boxes = new List<RectangleF>();
        private readonly WalkMap _m;

        public static readonly Color Own = Color.FromArgb(31, 79, 168), Ally = Color.FromArgb(46, 125, 50), Grey = Color.FromArgb(120, 120, 120), Way = Color.FromArgb(122, 92, 58);
        private static readonly Color[] EnemyColours = { Color.FromArgb(179, 38, 30), Color.FromArgb(196, 104, 14), Color.FromArgb(106, 27, 154), Color.FromArgb(120, 70, 40) };
        public static readonly Color High = Color.FromArgb(200, 30, 30), Some = Color.FromArgb(230, 120, 0), Low = Color.FromArgb(60, 140, 70), None = Color.FromArgb(150, 150, 150);

        public MapCanvas(WalkMap m, float x0, float x1, float y0, float y1, int width, string title, string subtitle, float[] reach = null)
        {
            _m = m;
            X0 = Math.Max(m.X0, x0); X1 = Math.Min(m.X0 + m.W * m.Cell, x1); Y0 = Math.Max(m.Y0, y0); Y1 = Math.Min(m.Y0 + m.H * m.Cell, y1);
            width = (int)Math.Ceiling(width / 28.0) * 28;
            Mw = width - 2 * Rule;
            S = Mw / (X1 - X0);
            Mh = (int)Math.Round((Y1 - Y0) * S);
            W = width;
            H = (int)Math.Ceiling((TitleH + 2 * Rule + Mh) / 28.0) * 28;
            Ox = Rule; Oy = TitleH + Rule;
            _bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            G = Graphics.FromImage(_bmp);
            G.SmoothingMode = SmoothingMode.AntiAlias;
            G.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            G.Clear(Color.FromArgb(250, 249, 245));
            DrawGround(reach);
            Header(title, subtitle);
        }

        public PointF P(float x, float y) => new PointF(Ox + (x - X0) * S, Oy + (Y1 - y) * S);
        public bool InBox(float x, float y, float pad = 0) => x >= X0 - pad && x <= X1 + pad && y >= Y0 - pad && y <= Y1 + pad;
        private RectangleF MapRect => new RectangleF(Ox, Oy, Mw, Mh);

        // ---------- the ground ----------

        private static Color GroundColour(byte g, bool walk)
        {
            switch (g)
            {
                case Ground.Plain: case Ground.RuralArea: return Color.FromArgb(246, 243, 234);
                case Ground.Desert: case Ground.Dune: return Color.FromArgb(243, 235, 212);
                case Ground.Snow: return Color.FromArgb(240, 244, 247);
                case Ground.Forest: return Color.FromArgb(226, 234, 214);
                case Ground.Steppe: return Color.FromArgb(239, 233, 212);
                case Ground.Fording: return Color.FromArgb(150, 196, 222);
                case Ground.Swamp: return Color.FromArgb(221, 230, 216);
                case Ground.Bridge: return Color.FromArgb(201, 160, 92);
                case Ground.Beach: return Color.FromArgb(240, 231, 206);
                case Ground.Lake: case Ground.Water: case Ground.River: case Ground.CoastalSea: case Ground.OpenSea: case Ground.NonNavigableRiver: case Ground.SeaRestriction: case Ground.UnderBridge:
                    return Color.FromArgb(150, 180, 204);
                case Ground.Cliff: return Color.FromArgb(110, 104, 97);
                case Ground.None: return Color.FromArgb(200, 200, 200);
                default: return walk ? Color.FromArgb(246, 243, 234) : Color.FromArgb(128, 121, 112);
            }
        }

        /// <summary>The ground at the map's own cells, shaded a little by the heights, then smoothed up to the picture; enemy reach tinted where asked.</summary>
        private void DrawGround(float[] reach)
        {
            int cx0 = Math.Max(0, (int)((X0 - _m.X0) / _m.Cell)), cx1 = Math.Min(_m.W, (int)Math.Ceiling((X1 - _m.X0) / _m.Cell));
            int cy0 = Math.Max(0, (int)((Y0 - _m.Y0) / _m.Cell)), cy1 = Math.Min(_m.H, (int)Math.Ceiling((Y1 - _m.Y0) / _m.Cell));
            int w = Math.Max(1, cx1 - cx0), h = Math.Max(1, cy1 - cy0);
            using var small = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = small.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var px = new byte[data.Stride * h];
            float[] hs = _m.Heights;
            int hw = _m.Meta.HeightWidth, hh = _m.Meta.HeightHeight, step = Math.Max(1, _m.Meta.HeightStep);
            for (int row = 0; row < h; row++)
            {
                int cy = cy1 - 1 - row;
                for (int c = 0; c < w; c++)
                {
                    int cx = cx0 + c, i = cy * _m.W + cx;
                    byte g = _m.Ground[i];
                    Color col = GroundColour(g, _m.Walk[i]);
                    double k = 1.0;
                    if (hs != null && hw > 2 && hh > 2)
                    {
                        int hx = Math.Min(hw - 2, Math.Max(1, cx / step)), hy = Math.Min(hh - 2, Math.Max(1, cy / step));
                        float dzdx = (hs[hy * hw + hx + 1] - hs[hy * hw + hx - 1]) / (2 * step * _m.Cell), dzdy = (hs[(hy + 1) * hw + hx] - hs[(hy - 1) * hw + hx]) / (2 * step * _m.Cell);
                        double nx = -dzdx, ny = -dzdy, len = Math.Sqrt(nx * nx + ny * ny + 1);
                        double lit = (nx * -0.55 + ny * 0.55 + 0.63) / len;
                        k = 0.86 + 0.2 * Math.Max(0, Math.Min(1, lit));
                    }
                    double r = col.R * k, gg = col.G * k, b = col.B * k;
                    if (reach != null && _m.Walk[i])
                    {
                        float t = reach[i];
                        double a = t <= 24 ? 0.17 : t <= 48 ? 0.07 : 0;
                        if (a > 0) { r = r * (1 - a) + 200 * a; gg = gg * (1 - a) + 40 * a; b = b * (1 - a) + 40 * a; }
                    }
                    int o = row * data.Stride + c * 4;
                    px[o] = Clamp(b); px[o + 1] = Clamp(gg); px[o + 2] = Clamp(r); px[o + 3] = 255;
                }
            }
            Marshal.Copy(px, 0, data.Scan0, px.Length);
            small.UnlockBits(data);
            var old = G.InterpolationMode;
            G.InterpolationMode = InterpolationMode.HighQualityBilinear;
            G.PixelOffsetMode = PixelOffsetMode.Half;
            // the cells the picture shows, placed exactly: their edges in map units
            float ex0 = _m.X0 + cx0 * _m.Cell, ey1 = _m.Y0 + cy1 * _m.Cell;
            PointF tl = P(ex0, ey1);
            G.SetClip(MapRect);
            G.DrawImage(small, new RectangleF(tl.X, tl.Y, w * _m.Cell * S, h * _m.Cell * S));
            G.ResetClip();
            G.InterpolationMode = old;
            G.PixelOffsetMode = PixelOffsetMode.Default;
        }

        private static byte Clamp(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round(v)));

        private void Header(string title, string subtitle)
        {
            using var band = new SolidBrush(Color.FromArgb(34, 40, 49));
            G.FillRectangle(band, 0, 0, W, TitleH);
            using var f1 = new Font("Arial", 22, FontStyle.Bold, GraphicsUnit.Pixel);
            using var f2 = new Font("Arial", 14, FontStyle.Regular, GraphicsUnit.Pixel);
            G.DrawString(title, f1, Brushes.White, 14, 10);
            using var b2 = new SolidBrush(Color.FromArgb(205, 212, 222));
            G.DrawString(subtitle, f2, b2, new RectangleF(14, 42, W - 28, 30));
        }

        public void Rulers(float step)
        {
            using var f = new Font("Arial Narrow", 13, FontStyle.Bold, GraphicsUnit.Pixel);
            using var grid = new Pen(Color.FromArgb(40, 90, 90, 90), 1);
            using var ink = new SolidBrush(Color.FromArgb(60, 60, 60));
            for (float x = (float)Math.Ceiling(X0 / step) * step; x <= X1; x += step)
            {
                PointF p = P(x, Y1);
                G.DrawLine(grid, p.X, Oy, p.X, Oy + Mh);
                string t = x.ToString("0", CultureInfo.InvariantCulture);
                SizeF sz = G.MeasureString(t, f);
                G.DrawString(t, f, ink, p.X - sz.Width / 2, TitleH + 5);
                G.DrawString(t, f, ink, p.X - sz.Width / 2, Oy + Mh + 5);
            }
            for (float y = (float)Math.Ceiling(Y0 / step) * step; y <= Y1; y += step)
            {
                PointF p = P(X0, y);
                G.DrawLine(grid, Ox, p.Y, Ox + Mw, p.Y);
                string t = y.ToString("0", CultureInfo.InvariantCulture);
                SizeF sz = G.MeasureString(t, f);
                foreach (float x in new[] { 3f, Ox + Mw + 3f })
                {
                    var st = G.Save();
                    G.TranslateTransform(x + sz.Height / 2 + 1, p.Y + sz.Width / 2);
                    G.RotateTransform(-90);
                    G.DrawString(t, f, ink, 0, -sz.Height / 2);
                    G.Restore(st);
                }
            }
            using var edge = new Pen(Color.FromArgb(60, 60, 60), 1);
            G.DrawRectangle(edge, Ox, Oy, Mw, Mh);
        }

        // ---------- lines ----------

        public void Line(IList<float[]> pts, Color c, float width, float dash = 0, bool arrow = false)
        {
            if (pts == null || pts.Count < 2) return;
            var p = pts.Select(q => P(q[0], q[1])).ToArray();
            G.SetClip(MapRect);
            using var pen = new Pen(c, width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (dash > 0) { pen.DashPattern = new[] { dash / width, dash / width }; pen.DashCap = DashCap.Round; }
            G.DrawLines(pen, p);
            if (arrow)
            {
                PointF a = p[p.Length - 2], b = p[p.Length - 1];
                float L = (float)Math.Max(1e-3, Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y))), ux = (b.X - a.X) / L, uy = (b.Y - a.Y) / L, s = 11;
                using var br = new SolidBrush(c);
                G.FillPolygon(br, new[] { b, new PointF(b.X - ux * s - uy * s * 0.55f, b.Y - uy * s + ux * s * 0.55f), new PointF(b.X - ux * s + uy * s * 0.55f, b.Y - uy * s - ux * s * 0.55f) });
            }
            G.ResetClip();
        }

        public void Ways(MapWays ways)
        {
            foreach (var w in ways.Ways.Where(w => w.Any(q => InBox(q[0], q[1], 60)))) Line(w, Color.FromArgb(230, 255, 255, 255), 7);
            foreach (var w in ways.Ways.Where(w => w.Any(q => InBox(q[0], q[1], 60)))) Line(w, Color.FromArgb(235, Way), 3);
        }

        public void Chokes(MapWays ways, bool labels)
        {
            foreach (var c in ways.Chokes.Where(c => InBox(c.X, c.Y)))
            {
                PointF p = P(c.X, c.Y);
                if (!labels)
                {
                    if (c.Kind == "narrow")
                    {
                        using var pen = new Pen(Color.FromArgb(20, 20, 20), 4) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                        float r = 9;
                        G.DrawLines(pen, new[] { new PointF(p.X - r, p.Y - r), new PointF(p.X - 3, p.Y), new PointF(p.X - r, p.Y + r) });
                        G.DrawLines(pen, new[] { new PointF(p.X + r, p.Y - r), new PointF(p.X + 3, p.Y), new PointF(p.X + r, p.Y + r) });
                    }
                    else if (c.Kind == "ford")
                    {
                        using var br = new SolidBrush(Color.FromArgb(40, 120, 180));
                        G.FillEllipse(br, p.X - 7, p.Y - 7, 14, 14); G.DrawEllipse(new Pen(Color.White, 2), p.X - 7, p.Y - 7, 14, 14);
                    }
                    else
                    {
                        using var br = new SolidBrush(Color.FromArgb(150, 100, 30));
                        G.FillRectangle(br, p.X - 8, p.Y - 4, 16, 8); G.DrawRectangle(new Pen(Color.White, 2), p.X - 8, p.Y - 4, 16, 8);
                    }
                    Reserve(c.X, c.Y, 9);
                    continue;
                }
                string name = c.Kind == "narrow" ? "narrow pass" : c.Kind;
                string w = c.Width > 0 && c.Width < 50 ? ", " + Math.Round(c.Width).ToString(CultureInfo.InvariantCulture) + " across" : "";
                Label(c.X, c.Y, new[] { name + w, MapWays.Spot(c.X, c.Y) }, Color.FromArgb(30, 30, 30), 10, force: false);
            }
        }

        // ---------- marks ----------

        public void Reserve(float x, float y, float r) { PointF p = P(x, y); _boxes.Add(new RectangleF(p.X - r, p.Y - r, 2 * r, 2 * r)); }

        public Color EnemyColour(MapView v, string faction)
        {
            int i = v.EnemyRealms.IndexOf(faction);
            return i < 0 ? EnemyColours[0] : EnemyColours[Math.Min(i, EnemyColours.Length - 1)];
        }

        public void Holding(MapPlace s, Color c)
        {
            PointF p = P(s.X, s.Y);
            using var br = new SolidBrush(c);
            using var white = new Pen(Color.White, 2);
            using var f = new Font("Arial", 12, FontStyle.Bold, GraphicsUnit.Pixel);
            if (s.Kind == "town") { G.FillRectangle(br, p.X - 9, p.Y - 9, 18, 18); G.DrawRectangle(white, p.X - 9, p.Y - 9, 18, 18); G.DrawString("T", f, Brushes.White, p.X - 5, p.Y - 7); }
            else
            {
                var d = new[] { new PointF(p.X, p.Y - 10), new PointF(p.X + 10, p.Y), new PointF(p.X, p.Y + 10), new PointF(p.X - 10, p.Y) };
                G.FillPolygon(br, d); G.DrawPolygon(white, d); G.DrawString("C", f, Brushes.White, p.X - 5, p.Y - 7);
            }
            Reserve(s.X, s.Y, 11);
        }

        public float Party(MapParty pt, Color c, bool triangle, bool hollow)
        {
            PointF p = P(pt.X, pt.Y);
            float r = 5 + (float)Math.Min(11, Math.Sqrt(Math.Max(1, pt.AllMen)) / 6);
            using var br = new SolidBrush(c);
            using var edge = new Pen(hollow ? c : Color.White, hollow ? 3 : 2);
            using var fill = new SolidBrush(Color.FromArgb(200, 255, 255, 255));
            if (triangle)
            {
                var pts = new[] { new PointF(p.X, p.Y - r), new PointF(p.X + r * 0.95f, p.Y + r * 0.7f), new PointF(p.X - r * 0.95f, p.Y + r * 0.7f) };
                G.FillPolygon(hollow ? fill : br, pts); G.DrawPolygon(edge, pts);
            }
            else { G.FillEllipse(hollow ? fill : br, p.X - r, p.Y - r, 2 * r, 2 * r); G.DrawEllipse(edge, p.X - r, p.Y - r, 2 * r, 2 * r); }
            if (pt.Army)
            {
                using var f = new Font("Arial", 12, FontStyle.Bold, GraphicsUnit.Pixel);
                using var t = new SolidBrush(hollow ? c : Color.White);
                G.DrawString("A", f, t, p.X - 5, p.Y - 7);
            }
            Reserve(pt.X, pt.Y, r + 1);
            return r;
        }

        public void Ring(float x, float y, float r, Color c, float width)
        {
            PointF p = P(x, y);
            using var pen = new Pen(c, width);
            G.DrawEllipse(pen, p.X - r, p.Y - r, 2 * r, 2 * r);
        }

        public void Number(float x, float y, int n, Color c)
        {
            PointF p = P(x, y);
            p = new PointF(p.X + 14, p.Y - 14);
            using var pen = new Pen(c, 3);
            G.FillEllipse(Brushes.White, p.X - 11, p.Y - 11, 22, 22); G.DrawEllipse(pen, p.X - 11, p.Y - 11, 22, 22);
            using var f = new Font("Arial", 13, FontStyle.Bold, GraphicsUnit.Pixel);
            using var br = new SolidBrush(c);
            string t = n.ToString(CultureInfo.InvariantCulture);
            SizeF sz = G.MeasureString(t, f);
            G.DrawString(t, f, br, p.X - sz.Width / 2 + 1, p.Y - sz.Height / 2 + 1);
            _boxes.Add(new RectangleF(p.X - 12, p.Y - 12, 24, 24));
        }

        // ---------- labels: placed where they cover nothing, with a white halo ----------

        public void Label(float x, float y, IList<string> lines, Color c, float r = 8, bool force = true)
        {
            using var fb = new FontFamily("Arial Narrow");
            float[] sizes = lines.Select((_, i) => i == 0 ? 15f : 13f).ToArray();
            FontStyle[] styles = lines.Select((_, i) => i == 0 ? FontStyle.Bold : FontStyle.Regular).ToArray();
            float w = 0, h = 4;
            for (int i = 0; i < lines.Count; i++)
            {
                using var f = new Font(fb, sizes[i], styles[i], GraphicsUnit.Pixel);
                w = Math.Max(w, G.MeasureString(lines[i], f).Width);
                h += i == 0 ? 17 : 15;
            }
            w += 4;
            PointF p = P(x, y);
            var cands = new[]
            {
                new PointF(p.X + r + 4, p.Y - h / 2), new PointF(p.X - r - 4 - w, p.Y - h / 2), new PointF(p.X - w / 2, p.Y - r - 4 - h), new PointF(p.X - w / 2, p.Y + r + 4),
                new PointF(p.X + r + 2, p.Y - h - r + 2), new PointF(p.X + r + 2, p.Y + r - 2), new PointF(p.X - w - r - 2, p.Y - h - r + 2), new PointF(p.X - w - r - 2, p.Y + r - 2)
            };
            RectangleF best = RectangleF.Empty;
            double bestOver = double.MaxValue;
            foreach (PointF cand in cands)
            {
                var b = new RectangleF(cand.X, cand.Y, w, h);
                double over = 0;
                foreach (RectangleF o in _boxes) { RectangleF i = RectangleF.Intersect(b, o); if (!i.IsEmpty) over += i.Width * i.Height; }
                if (!MapRect.Contains(b)) over += w * h * 2;
                if (over < bestOver) { best = b; bestOver = over; }
                if (over == 0) break;
            }
            if (!force && bestOver > 0) return;
            _boxes.Add(best);
            float ty = best.Y + 1;
            using var halo = new Pen(Color.FromArgb(235, 255, 255, 255), 4) { LineJoin = LineJoin.Round };
            using var ink = new SolidBrush(c);
            for (int i = 0; i < lines.Count; i++)
            {
                using var path = new GraphicsPath();
                path.AddString(lines[i], fb, (int)styles[i], sizes[i], new PointF(best.X + 2, ty), StringFormat.GenericDefault);
                G.DrawPath(halo, path);
                G.FillPath(ink, path);
                ty += i == 0 ? 17 : 15;
            }
        }

        // ---------- the key ----------

        public sealed class KeyItem { public Action<Graphics, float, float> Draw; public string Text; }

        public void Key(IList<KeyItem> items, bool right = false)
        {
            using var f = new Font("Arial Narrow", 13, FontStyle.Regular, GraphicsUnit.Pixel);
            float w = items.Max(i => G.MeasureString(i.Text, f).Width) + 40, h = 8 + 19 * items.Count;
            float x = right ? Ox + Mw - w - 10 : Ox + 10, y = Oy + Mh - h - 10;
            using var bg = new SolidBrush(Color.FromArgb(228, 255, 255, 255));
            G.FillRectangle(bg, x, y, w, h); G.DrawRectangle(new Pen(Color.FromArgb(120, 120, 120)), x, y, w, h);
            float yy = y + 5;
            using var ink = new SolidBrush(Color.FromArgb(40, 40, 40));
            foreach (KeyItem it in items) { it.Draw?.Invoke(G, x + 16, yy + 9); G.DrawString(it.Text, f, ink, x + 30, yy + 1); yy += 19; }
            _boxes.Add(new RectangleF(x, y, w, h));
        }

        public static KeyItem KeyLine(Color c, string text, float width = 3) => new KeyItem { Text = text, Draw = (g, x, y) => { using var p = new Pen(c, width); g.DrawLine(p, x - 9, y, x + 9, y); } };
        public static KeyItem KeyDot(Color c, string text, bool hollow = false) => new KeyItem { Text = text, Draw = (g, x, y) => { using var b = new SolidBrush(c); using var p = new Pen(c, 2); if (hollow) g.DrawEllipse(p, x - 6, y - 6, 12, 12); else g.FillEllipse(b, x - 6, y - 6, 12, 12); } };
        public static KeyItem KeyTri(Color c, string text, bool hollow = false) => new KeyItem
        {
            Text = text,
            Draw = (g, x, y) => { var pts = new[] { new PointF(x, y - 7), new PointF(x + 7, y + 5), new PointF(x - 7, y + 5) }; using var b = new SolidBrush(c); using var p = new Pen(c, 2); if (hollow) g.DrawPolygon(p, pts); else g.FillPolygon(b, pts); }
        };
        public static KeyItem KeySquare(Color c, string text) => new KeyItem { Text = text, Draw = (g, x, y) => { using var b = new SolidBrush(c); g.FillRectangle(b, x - 7, y - 6, 14, 12); } };
        public static KeyItem KeyRing(Color c, string text) => new KeyItem { Text = text, Draw = (g, x, y) => { using var p = new Pen(c, 3); g.DrawEllipse(p, x - 7, y - 7, 14, 14); } };
        public static KeyItem KeyText(string text) => new KeyItem { Text = text };

        public static IEnumerable<KeyItem> GroundKey() => new[]
        {
            new KeyItem { Text = "walkable way between towns and castles", Draw = (g, x, y) => { using var w = new Pen(Color.White, 6); using var b = new Pen(Way, 3); g.DrawLine(w, x - 9, y, x + 9, y); g.DrawLine(b, x - 9, y, x + 9, y); } },
            new KeyItem { Text = "narrow pass on a way (its width in map units)", Draw = (g, x, y) => { using var p = new Pen(Color.FromArgb(20, 20, 20), 3); g.DrawLines(p, new[] { new PointF(x - 8, y - 6), new PointF(x - 3, y), new PointF(x - 8, y + 6) }); g.DrawLines(p, new[] { new PointF(x + 8, y - 6), new PointF(x + 3, y), new PointF(x + 8, y + 6) }); } },
            KeySquare(Color.FromArgb(150, 100, 30), "bridge"),
            KeyDot(Color.FromArgb(40, 120, 180), "ford"),
            KeySquare(Color.FromArgb(128, 121, 112), "mountain or cliff: no way through"),
            KeySquare(Color.FromArgb(150, 180, 204), "river or lake: crossed only at bridges and fords")
        };

        // ---------- out ----------

        public byte[] Png()
        {
            using var ms = new MemoryStream();
            _bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }

        public static void WriteFile(string path, byte[] png)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, png);
            File.Move(tmp, path, true);   // never a half-written picture where the agent reads (a broken image file spoils a session)
        }

        public int Tokens => (int)(Math.Ceiling(W / 28.0) * Math.Ceiling(H / 28.0));

        public void Dispose() { G.Dispose(); _bmp.Dispose(); }
    }
}
