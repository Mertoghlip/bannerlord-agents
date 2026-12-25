using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace BannerlordAgents.BattleRoom
{
    /// <summary>One square picture with the army's own metres laid over it: ahead is up, beside is to the right. It draws shapes and finds room for the names.</summary>
    internal sealed class Canvas : IDisposable
    {
        public readonly int Side;
        public readonly double A0, A1, B0, B1, Scale;   // the metres shown, and points a metre
        public readonly RectangleF Map;
        public readonly Graphics G;
        public readonly bool Big;
        private readonly Bitmap _bmp;
        private readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();
        private readonly List<(RectangleF box, float weight)> _taken = new List<(RectangleF, float)>();

        public static readonly Color Paper = Color.FromArgb(250, 250, 248), Ink = Color.FromArgb(35, 35, 35);

        public Canvas(int side, double a0, double a1, double b0, double b1)
        {
            Side = Math.Max(28, side / 28 * 28);
            Big = Side >= 900;
            float left = Big ? 50 : 42, bottom = Big ? 40 : 34, top = Big ? 30 : 25, right = Big ? 12 : 9;
            Map = new RectangleF(left, top, Math.Max(10, Side - left - right), Math.Max(10, Side - top - bottom));
            double wide = Math.Max(1, b1 - b0), deep = Math.Max(1, a1 - a0);
            Scale = Math.Min(Map.Width / wide, Map.Height / deep);
            // what is left over is shared out, so that the picture is full
            double ma = (a0 + a1) / 2, mb = (b0 + b1) / 2, ha = Map.Height / Scale / 2, hb = Map.Width / Scale / 2;
            A0 = ma - ha; A1 = ma + ha; B0 = mb - hb; B1 = mb + hb;
            _bmp = new Bitmap(Side, Side, PixelFormat.Format32bppArgb);
            G = Graphics.FromImage(_bmp);
            G.SmoothingMode = SmoothingMode.AntiAlias;
            G.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            G.Clear(Paper);
        }

        public PointF P(double ahead, double beside) => new PointF((float)(Map.X + (beside - B0) * Scale), (float)(Map.Y + (A1 - ahead) * Scale));
        public PointF P(double[] p) => P(p[0], p[1]);
        public double[] Metres(double x, double y) => new[] { A1 - (y - Map.Y) / Scale, B0 + (x - Map.X) / Scale };
        public bool Shows(double[] p, double pad = 0) => p[0] >= A0 - pad && p[0] <= A1 + pad && p[1] >= B0 - pad && p[1] <= B1 + pad;

        /// <summary>The ground painted point by point: the caller gives each point's colour from its place in metres.</summary>
        public void Paint(Func<double, double, int> colour)
        {
            int x0 = (int)Map.X, y0 = (int)Map.Y, w = (int)Math.Ceiling(Map.Right) - x0, h = (int)Math.Ceiling(Map.Bottom) - y0;
            BitmapData d = _bmp.LockBits(new Rectangle(x0, y0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new int[w];
                for (int y = 0; y < h; y++)
                {
                    double a = A1 - (y0 + y + 0.5 - Map.Y) / Scale;
                    for (int x = 0; x < w; x++) row[x] = colour(a, B0 + (x0 + x + 0.5 - Map.X) / Scale);
                    Marshal.Copy(row, 0, d.Scan0 + y * d.Stride, w);
                }
            }
            finally { _bmp.UnlockBits(d); }
        }

        public void ClipMap() => G.SetClip(Map);
        public void NoClip() => G.ResetClip();

        public Font F(float size, bool bold = true)
        {
            string key = size + (bold ? "b" : "");
            if (!_fonts.TryGetValue(key, out Font f)) _fonts[key] = f = new Font("Arial", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }

        public SizeF Measure(string text, Font f) => G.MeasureString(text, f, 10000, StringFormat.GenericTypographic);

        /// <summary>Text with a light rim, so that it reads on any ground; its middle at this point.</summary>
        public void Halo(string text, Font f, Color c, float x, float y, Color? rim = null)
        {
            SizeF s = Measure(text, f);
            float left = x - s.Width / 2, up = y - s.Height / 2;
            using (var b = new SolidBrush(rim ?? Color.FromArgb(235, 255, 255, 255)))
                for (int dx = -2; dx <= 2; dx++)
                    for (int dy = -2; dy <= 2; dy++)
                        if ((dx != 0 || dy != 0) && dx * dx + dy * dy <= 5) G.DrawString(text, f, b, left + dx, up + dy, StringFormat.GenericTypographic);
            using var ink = new SolidBrush(c);
            G.DrawString(text, f, ink, left, up, StringFormat.GenericTypographic);
        }

        /// <summary>Text in a filled tag; its middle at this point.</summary>
        public void Tag(string text, Font f, Color back, Color ink, RectangleF box)
        {
            using (var b = new SolidBrush(back)) G.FillRectangle(b, box);
            using (var p = new Pen(Color.White, 1)) G.DrawRectangle(p, box.X, box.Y, box.Width, box.Height);
            SizeF s = Measure(text, f);
            using var i = new SolidBrush(ink);
            G.DrawString(text, f, i, box.X + (box.Width - s.Width) / 2, box.Y + (box.Height - s.Height) / 2 + 0.5f, StringFormat.GenericTypographic);
        }

        // ---------- room for names ----------

        public void Take(RectangleF box, float weight) => _taken.Add((box, weight));
        public void Take(IEnumerable<PointF> shape, float weight)
        {
            PointF[] p = shape.ToArray();
            float x0 = p.Min(q => q.X), x1 = p.Max(q => q.X), y0 = p.Min(q => q.Y), y1 = p.Max(q => q.Y);
            // a slanted shape is taken as a few smaller boxes along it, not as the whole box round it
            const int n = 6;
            if (p.Length == 4 && (x1 - x0) > 14 && (y1 - y0) > 14)
            {
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        PointF m = Mix(Mix(p[0], p[1], (i + 0.5f) / n), Mix(p[3], p[2], (i + 0.5f) / n), (j + 0.5f) / 2);
                        float r = Math.Max(3, Math.Max(Len(p[0], p[1]) / n, Len(p[0], p[3]) / 2) / 2);
                        _taken.Add((new RectangleF(m.X - r, m.Y - r, 2 * r, 2 * r), weight / 2));
                    }
                return;
            }
            _taken.Add((new RectangleF(x0, y0, Math.Max(2, x1 - x0), Math.Max(2, y1 - y0)), weight));
        }

        private static PointF Mix(PointF a, PointF b, float t) => new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        public static float Len(PointF a, PointF b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        public float Cost(RectangleF box)
        {
            float cost = 0;
            foreach ((RectangleF t, float weight) in _taken)
            {
                float w = Math.Min(t.Right, box.Right) - Math.Max(t.X, box.X), h = Math.Min(t.Bottom, box.Bottom) - Math.Max(t.Y, box.Y);
                if (w > 0 && h > 0) cost += weight * (0.15f + w * h / Math.Max(1, Math.Min(box.Width * box.Height, 900)));
            }
            return cost;
        }

        /// <summary>The best free spot for a box of this size near a thing on the picture: beside it, above, below, or farther out. The spot is taken.</summary>
        public RectangleF Room(SizeF size, RectangleF thing, float reach, float weight = 10)
        {
            RectangleF best = default;
            float least = float.MaxValue;
            float cx = thing.X + thing.Width / 2, cy = thing.Y + thing.Height / 2;
            foreach (float d in new[] { 3f, 10f, 20f, 32f, 46f, 62f, 80f, 100f, 125f, 150f })
            {
                if (d > reach && d > 3) break;
                for (int k = 0; k < 16; k++)
                {
                    double t = k * Math.PI / 8;
                    float ux = (float)Math.Cos(t), uy = (float)Math.Sin(t);
                    // the box's middle on a rounded square round the thing
                    float m = Math.Max(Math.Abs(ux), Math.Abs(uy));
                    float x = cx + ux / m * (thing.Width / 2 + size.Width / 2 + d), y = cy + uy / m * (thing.Height / 2 + size.Height / 2 + d);
                    var box = new RectangleF(x - size.Width / 2, y - size.Height / 2, size.Width, size.Height);
                    if (box.X < Map.X + 2 || box.Y < Map.Y + 2 || box.Right > Map.Right - 2 || box.Bottom > Map.Bottom - 2) continue;
                    float cost = Cost(box) + d * 0.02f + (k % 8 == 0 ? 0 : k % 4 == 0 ? 0.02f : 0.05f);
                    if (cost < least) { least = cost; best = box; }
                }
                if (least < 0.2f + d * 0.02f) break;
            }
            if (least == float.MaxValue)
            {
                float x = Math.Min(Math.Max(cx - size.Width / 2, Map.X + 2), Map.Right - 2 - size.Width), y = Math.Min(Math.Max(cy - size.Height / 2, Map.Y + 2), Map.Bottom - 2 - size.Height);
                best = new RectangleF(x, y, size.Width, size.Height);
            }
            Take(best, weight);
            return best;
        }

        /// <summary>A thin line from a name to its thing, when they stand apart.</summary>
        public void Lead(RectangleF box, PointF to, Color c, float from = 12)
        {
            float x = Math.Min(Math.Max(to.X, box.X), box.Right), y = Math.Min(Math.Max(to.Y, box.Y), box.Bottom);
            var a = new PointF(x, y);
            if (Len(a, to) < from) return;
            using (var w = new Pen(Color.FromArgb(220, 255, 255, 255), 3.5f)) G.DrawLine(w, a, to);
            using var p = new Pen(c, 1.4f);
            G.DrawLine(p, a, to);
        }

        public void Arrow(PointF from, PointF to, Color c, float width)
        {
            float len = Len(from, to);
            if (len < 2) return;
            float ux = (to.X - from.X) / len, uy = (to.Y - from.Y) / len, s = 4 + width * 2.4f;
            PointF neck = new PointF(to.X - ux * s, to.Y - uy * s);
            PointF[] head = { to, new PointF(to.X - ux * s * 1.25f - uy * s * 0.7f, to.Y - uy * s * 1.25f + ux * s * 0.7f), new PointF(to.X - ux * s * 1.25f + uy * s * 0.7f, to.Y - uy * s * 1.25f - ux * s * 0.7f) };
            using (var w = new Pen(Color.FromArgb(230, 255, 255, 255), width + 2.5f)) { G.DrawLine(w, from, neck); w.Width = 3; G.DrawPolygon(w, head); }
            using var p = new Pen(c, width);
            G.DrawLine(p, from, neck);
            using var b = new SolidBrush(c);
            G.FillPolygon(b, head);
        }

        public byte[] Png()
        {
            G.Flush();
            using var ms = new MemoryStream();
            _bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }

        public void Dispose()
        {
            foreach (Font f in _fonts.Values) f.Dispose();
            G.Dispose();
            _bmp.Dispose();
        }
    }
}
