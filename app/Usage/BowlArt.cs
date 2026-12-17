using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Assistail.Usage
{
    /// <summary>
    /// B6: paints the food bowl (design B, "paw tag", chosen 2026-12-16 from <c>design/usage-bowl.html</c>): a terracotta
    /// bowl whose kibble goes down as the 5-hour limit is used, with a round tag showing the status colour and icon.
    /// Drawn in the design's own units (172 × 118, bowl body 128 wide) and scaled, so it matches the gallery exactly.
    /// Output is premultiplied BGRA for <see cref="LayeredSurface"/>.
    /// </summary>
    public static class BowlArt
    {
        /// <summary>The design's canvas: x −6…166, y −8…110; the bowl body spans x 16…144 and stands at y 97.</summary>
        public const double UnitsW = 172, UnitsH = 118, BodyLeft = 22, BodyRight = 150, Foot = 105, BodyW = 128;

        public static readonly Color None = Color.FromArgb(0x8d, 0x8a, 0x84), Good = Color.FromArgb(0x0a, 0xac, 0x23),
                                     Warn = Color.FromArgb(0xfb, 0xb3, 0x15), Crit = Color.FromArgb(0xdc, 0x3c, 0x3d);

        public static Color ColorOf(BowlStep s) => s switch
        {
            BowlStep.NoData => None,
            BowlStep.Low => Warn,
            BowlStep.Almost or BowlStep.Empty => Crit,
            _ => Good,
        };

        public static string IconOf(BowlStep s) => s switch
        {
            BowlStep.NoData => "?",
            BowlStep.Low => "▲",
            BowlStep.Almost => "!",
            BowlStep.Empty => "✕",
            _ => "✓",
        };

        public static string LabelOf(BowlStep s) => s switch
        {
            BowlStep.NoData => "No data yet",
            BowlStep.Plenty => "Plenty",
            BowlStep.Half => "Half",
            BowlStep.Low => "Getting low",
            BowlStep.Almost => "Almost empty",
            _ => "Empty",
        };

        /// <summary>Canvas size in pixels for a bowl body <paramref name="bodyPx"/> wide.</summary>
        public static (int W, int H) Size(double bodyPx)
        {
            double s = bodyPx / BodyW;
            return ((int)Math.Ceiling(UnitsW * s), (int)Math.Ceiling(UnitsH * s));
        }

        /// <param name="remaining">0–1: how much food is left (1 − % used).</param>
        public static uint[] Draw(int w, int h, BowlStep step, double remaining, bool stale, bool sparkle)
        {
            double s = w / UnitsW;
            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.Transparent);
                g.ScaleTransform((float)s, (float)s);
                g.TranslateTransform(6, 8);
                if (step == BowlStep.Empty) { g.TranslateTransform(80, 97); g.RotateTransform(-6); g.TranslateTransform(-80, -97); }
                DrawBowl(g, step, step == BowlStep.NoData ? 0 : Math.Clamp(remaining, 0, 1));
                if (sparkle) DrawSparkles(g);
            }
            if (stale) FadeTo(bmp, 0.5);
            if (stale)
            {
                using var g = Graphics.FromImage(bmp);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform((float)s, (float)s);
                g.TranslateTransform(6, 8);
                DrawClock(g);
            }
            return ToBuffer(bmp);
        }

        private static readonly Color Terracotta = Color.FromArgb(0xc2, 0x60, 0x3f), Rim = Color.FromArgb(0xd9, 0x77, 0x57),
                                      Inside = Color.FromArgb(0x4e, 0x2f, 0x17);

        private static GraphicsPath BodyPath()
        {
            var p = new GraphicsPath();
            p.AddBezier(16, 52, 19, 78, 32, 95, 50, 97);
            p.AddLine(50, 97, 110, 97);
            p.AddBezier(110, 97, 128, 95, 141, 78, 144, 52);
            p.CloseFigure();
            return p;
        }

        private static void DrawBowl(Graphics g, BowlStep step, double r)
        {
            bool none = step == BowlStep.NoData;
            using (var shadow = new SolidBrush(Color.FromArgb(0x44, 0, 0, 0))) g.FillEllipse(shadow, 14, 93, 132, 12);
            using var body = BodyPath();
            using (var b = new SolidBrush(none ? Color.FromArgb(90, Terracotta) : Terracotta)) g.FillPath(b, body);
            using (var shade = new LinearGradientBrush(new PointF(16, 0), new PointF(144, 0), Color.Black, Color.Black))
            {
                shade.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(46, 0, 0, 0), Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(64, 0, 0, 0) },
                    Positions = new[] { 0f, 0.35f, 0.6f, 1f },
                };
                g.FillPath(shade, body);
            }
            using (var b = new SolidBrush(none ? Color.FromArgb(90, Rim) : Rim)) g.FillEllipse(b, 16, 38, 128, 28);
            using (var b = new SolidBrush(none ? Color.FromArgb(128, Inside) : Inside)) g.FillEllipse(b, 24, 41.5f, 112, 21);
            if (none)
            {
                using var dash = new Pen(Color.White, 2) { DashPattern = new[] { 2.5f, 2f } };
                g.DrawPath(dash, body);
                g.DrawEllipse(dash, 16, 38, 128, 28);
            }
            DrawKibble(g, r);
            DrawTag(g, step);
        }

        private static double Rnd(int i) { double x = Math.Sin(i * 12.9898) * 43758.5453; return x - Math.Floor(x); }

        /// <summary>Kibble: a heap above the rim while more than ~a third is left, then a layer, then crumbs.</summary>
        private static void DrawKibble(Graphics g, double r)
        {
            if (r <= 0) return;
            var cols = new[] { Color.FromArgb(0xb9, 0x77, 0x2f), Color.FromArgb(0x9c, 0x5d, 0x22), Color.FromArgb(0xcf, 0x94, 0x47), Color.FromArgb(0xa8, 0x68, 0x2a) };
            double top = 52 - 40 * Math.Max(0, r - 0.35) / 0.65;
            if (r > 0.12)
            {
                double lvl = r > 0.35 ? 52 : 52 + 8 * (0.35 - r) / 0.23;
                double rx = r > 0.35 ? 55 : 40 + 15 * (r - 0.12) / 0.23, ry = r > 0.35 ? 10.5 : 7;
                using var b = new SolidBrush(Color.FromArgb(0x8a, 0x53, 0x1f));
                g.FillEllipse(b, (float)(80 - rx), (float)(lvl - ry), (float)(rx * 2), (float)(ry * 2));
            }
            if (r > 0.35)
            {
                using var heap = new GraphicsPath();
                // Quadratic Q80,(2·top − 52) as a cubic.
                float cy = (float)(2 * top - 52);
                heap.AddBezier(25, 52, 25 + 2f / 3 * (80 - 25), 52 + 2f / 3 * (cy - 52), 135 + 2f / 3 * (80 - 135), 52 + 2f / 3 * (cy - 52), 135, 52);
                heap.CloseFigure();
                using var b = new SolidBrush(Color.FromArgb(0xa8, 0x68, 0x2a));
                g.FillPath(b, heap);
            }
            int n = (int)Math.Round(10 + 56 * r);
            using var outline = new Pen(Color.FromArgb(0x6b, 0x3e, 0x14), 0.6f);
            for (int k = 0; k < n; k++)
            {
                double u = Rnd(k + 1), v = Rnd(k + 101), x, y;
                if (r > 0.35) { x = 30 + u * 100; double t = (x - 80) / 55, surf = 52 - (52 - top) * (1 - t * t); y = surf + v * (54 - surf) + 1; }
                else { x = 80 + (u - 0.5) * (r > 0.12 ? 72 : 46); y = 55 + v * 5 + (r > 0.12 ? 0 : 3); }
                float rot = (float)Math.Round(Rnd(k + 7) * 180);
                var state = g.Save();
                g.TranslateTransform((float)x, (float)y);
                g.RotateTransform(rot);
                using var b = new SolidBrush(cols[k % 4]);
                if (k % 5 == 0)
                {
                    // A little bone.
                    g.FillRectangle(b, -4.5f, -1.4f, 9, 2.8f);
                    foreach (var (cx, cy) in new[] { (-4.5f, -1.4f), (-4.5f, 1.4f), (4.5f, -1.4f), (4.5f, 1.4f) })
                        g.FillEllipse(b, cx - 1.6f, cy - 1.6f, 3.2f, 3.2f);
                }
                else
                {
                    g.FillEllipse(b, -3.4f, -2.7f, 6.8f, 5.4f);
                    g.DrawEllipse(outline, -3.4f, -2.7f, 6.8f, 5.4f);
                }
                g.Restore(state);
            }
        }

        private static void DrawTag(Graphics g, BowlStep step)
        {
            using (var ring = new Pen(Color.FromArgb(0xdd, 0xdd, 0xdd), 2)) g.DrawLine(ring, 80, 62, 80, 66);
            using (var b = new SolidBrush(ColorOf(step))) g.FillEllipse(b, 66, 66, 28, 28);
            using (var p = new Pen(Color.White, 2.5f)) g.DrawEllipse(p, 66, 66, 28, 28);
            using (var toe = new SolidBrush(Color.FromArgb(0x55, 255, 255, 255)))
                foreach (var (x, y) in new[] { (73f, 73f), (78f, 70.5f), (83f, 70.5f), (88f, 73f) }) g.FillEllipse(toe, x - 2.4f, y - 2.4f, 4.8f, 4.8f);
            using var font = new Font("Segoe UI Symbol", 15, FontStyle.Bold, GraphicsUnit.Pixel);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var white = new SolidBrush(Color.White);
            g.DrawString(IconOf(step), font, white, new RectangleF(66, 68, 28, 28), fmt);
        }

        private static void DrawSparkles(Graphics g)
        {
            using var b = new SolidBrush(Color.FromArgb(0xff, 0xf6, 0xb0));
            foreach (var (x, y, r) in new[] { (30f, 22f, 7f), (128f, 18f, 9f), (104f, 4f, 5f), (52f, 6f, 5f) })
            {
                float k = r * 0.3f;
                g.FillPolygon(b, new[] { new PointF(x, y - r), new PointF(x + k, y - k), new PointF(x + r, y), new PointF(x + k, y + k),
                                          new PointF(x, y + r), new PointF(x - k, y + k), new PointF(x - r, y), new PointF(x - k, y - k) });
            }
        }

        private static void DrawClock(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(0x33, 0x32, 0x2f))) g.FillEllipse(b, 129, 9, 22, 22);
            using var p = new Pen(Color.White, 1.5f);
            g.DrawEllipse(p, 129, 9, 22, 22);
            using var hand = new Pen(Color.White, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(hand, new[] { new PointF(140, 13), new PointF(140, 20), new PointF(145, 23) });
        }

        /// <summary>Multiplies every (premultiplied) pixel by <paramref name="opacity"/>.</summary>
        private static void FadeTo(Bitmap bmp, double opacity)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                uint k = (uint)(opacity * 256);
                var row = new int[bmp.Width];
                for (int y = 0; y < bmp.Height; y++)
                {
                    IntPtr line = data.Scan0 + y * data.Stride;
                    System.Runtime.InteropServices.Marshal.Copy(line, row, 0, row.Length);
                    for (int i = 0; i < row.Length; i++)
                    {
                        uint c = (uint)row[i];
                        uint rb = ((c & 0x00FF00FF) * k >> 8) & 0x00FF00FF;
                        uint ag = (((c >> 8) & 0x00FF00FF) * k) & 0xFF00FF00;
                        row[i] = (int)(rb | ag);
                    }
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, line, row.Length);
                }
            }
            finally { bmp.UnlockBits(data); }
        }

        private static uint[] ToBuffer(Bitmap bmp)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var buf = new uint[bmp.Width * bmp.Height];
                for (int y = 0; y < bmp.Height; y++)
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, (int[])(object)buf, y * bmp.Width, bmp.Width);
                return buf;
            }
            finally { bmp.UnlockBits(data); }
        }
    }
}
