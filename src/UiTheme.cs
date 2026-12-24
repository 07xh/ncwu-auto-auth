// NCWU 校园网自动认证 — Apple 风格主题、圆角绘图与图标工具
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace CampusAuth
{
    static class UiTheme
    {
        public static readonly Color AppBg = Color.FromArgb(242, 245, 250);
        public static readonly Color SidebarBg = Color.FromArgb(236, 240, 246);
        public static readonly Color SidebarPill = Color.FromArgb(219, 224, 232);
        public static readonly Color CardBg = Color.FromArgb(255, 255, 255);
        public static readonly Color CardSoft = Color.FromArgb(248, 250, 252);
        public static readonly Color CardBorder = Color.FromArgb(218, 224, 232);
        public static readonly Color Hairline = Color.FromArgb(234, 238, 244);

        public static readonly Color Ink = Color.FromArgb(29, 29, 31);
        public static readonly Color InkSecondary = Color.FromArgb(82, 82, 86);
        public static readonly Color InkMuted = Color.FromArgb(120, 120, 125);

        public static readonly Color Blue = Color.FromArgb(0, 122, 255);
        public static readonly Color BlueHover = Color.FromArgb(0, 107, 224);
        public static readonly Color BluePress = Color.FromArgb(0, 92, 194);
        public static readonly Color BlueSoft = Color.FromArgb(228, 241, 255);

        public static readonly Color Green = Color.FromArgb(52, 199, 89);
        public static readonly Color GreenInk = Color.FromArgb(30, 130, 56);
        public static readonly Color GreenSoft = Color.FromArgb(228, 248, 233);

        public static readonly Color Amber = Color.FromArgb(255, 159, 10);
        public static readonly Color AmberInk = Color.FromArgb(159, 93, 0);
        public static readonly Color AmberSoft = Color.FromArgb(255, 242, 222);

        public static readonly Color Red = Color.FromArgb(255, 59, 48);
        public static readonly Color RedInk = Color.FromArgb(198, 40, 40);
        public static readonly Color RedSoft = Color.FromArgb(254, 232, 230);

        public static readonly Color ControlTrack = Color.FromArgb(222, 226, 232);
        public static readonly Color ControlHover = Color.FromArgb(245, 247, 250);
        public static readonly Color ControlPress = Color.FromArgb(235, 238, 243);

        static float _dpiScale = 1f;
        static bool _dpiInitialized;

        public static float Scale
        {
            get
            {
                if (!_dpiInitialized) InitDpi();
                return _dpiScale;
            }
        }

        public static void InitDpi()
        {
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float s = g.DpiX / 96f;
                    _dpiScale = s >= 0.75f && s <= 4f ? s : 1f;
                }
            }
            catch { _dpiScale = 1f; }
            _dpiInitialized = true;
        }

        public static int S(int px) { return (int)Math.Round(px * Scale); }
        public static float Sf(float px) { return px * Scale; }
        public static Size SizeS(int w, int h) { return new Size(S(w), S(h)); }
        public static Point PointS(int x, int y) { return new Point(S(x), S(y)); }

        public static Font MakeFont(float size, FontStyle style)
        {
            try { return new Font("Microsoft YaHei UI", size, style); }
            catch
            {
                try { return new Font("Segoe UI", size, style); }
                catch { return new Font(FontFamily.GenericSansSerif, size, style); }
            }
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0)
            {
                path.AddRectangle(new RectangleF(r.X, r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height)));
                return path;
            }
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Color Blend(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            int r = (int)Math.Round(a.R + (b.R - a.R) * t);
            int g = (int)Math.Round(a.G + (b.G - a.G) * t);
            int bl = (int)Math.Round(a.B + (b.B - a.B) * t);
            int al = (int)Math.Round(a.A + (b.A - a.A) * t);
            return Color.FromArgb(al, r, g, bl);
        }

        public static void UseQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static void DrawWifiGlyph(Graphics g, RectangleF bounds, Color color, float width)
        {
            float cx = bounds.X + bounds.Width / 2f;
            float by = bounds.Y + bounds.Height * 0.80f;
            float s = Math.Min(bounds.Width, bounds.Height);
            using (var pen = new Pen(color, width))
            using (var brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float r1 = s * 0.24f;
                float r2 = s * 0.44f;
                float r3 = s * 0.64f;
                g.DrawArc(pen, cx - r1, by - r1, r1 * 2f, r1 * 2f, 222, 96);
                g.DrawArc(pen, cx - r2, by - r2, r2 * 2f, r2 * 2f, 222, 96);
                g.DrawArc(pen, cx - r3, by - r3, r3 * 2f, r3 * 2f, 222, 96);
                float dr = Math.Max(1.4f, width * 0.9f);
                g.FillEllipse(brush, cx - dr, by - dr, dr * 2f, dr * 2f);
            }
        }

        public static void DrawClockGlyph(Graphics g, RectangleF bounds, Color color, float width)
        {
            float pad = width;
            var r = new RectangleF(bounds.X + pad, bounds.Y + pad, bounds.Width - pad * 2f, bounds.Height - pad * 2f);
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            using (var pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawEllipse(pen, r);
                g.DrawLine(pen, cx, cy, cx, cy - r.Height * 0.24f);
                g.DrawLine(pen, cx, cy, cx + r.Width * 0.18f, cy + r.Height * 0.12f);
            }
        }

        public static void DrawGearGlyph(Graphics g, RectangleF bounds, Color color, float width)
        {
            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;
            float outer = Math.Min(bounds.Width, bounds.Height) * 0.42f;
            float inner = outer * 0.72f;
            using (var pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, cx - inner, cy - inner, inner * 2f, inner * 2f);
                for (int i = 0; i < 8; i++)
                {
                    double ang = i * Math.PI / 4.0;
                    float x1 = cx + (float)Math.Cos(ang) * (inner - 0.5f);
                    float y1 = cy + (float)Math.Sin(ang) * (inner - 0.5f);
                    float x2 = cx + (float)Math.Cos(ang) * (outer + 0.5f);
                    float y2 = cy + (float)Math.Sin(ang) * (outer + 0.5f);
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
                float core = inner * 0.42f;
                g.DrawEllipse(pen, cx - core, cy - core, core * 2f, core * 2f);
            }
        }

        public static void DrawCheckGlyph(Graphics g, RectangleF bounds, Color color, float width)
        {
            float x = bounds.X;
            float y = bounds.Y;
            float w = bounds.Width;
            float h = bounds.Height;
            using (var pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new PointF[] {
                    new PointF(x + w * 0.18f, y + h * 0.52f),
                    new PointF(x + w * 0.42f, y + h * 0.76f),
                    new PointF(x + w * 0.84f, y + h * 0.28f)
                });
            }
        }

        public static void DrawCrossGlyph(Graphics g, RectangleF bounds, Color color, float width)
        {
            float x = bounds.X;
            float y = bounds.Y;
            float w = bounds.Width;
            float h = bounds.Height;
            using (var pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x + w * 0.24f, y + h * 0.24f, x + w * 0.76f, y + h * 0.76f);
                g.DrawLine(pen, x + w * 0.76f, y + h * 0.24f, x + w * 0.24f, y + h * 0.76f);
            }
        }

        public static void DrawWarnGlyph(Graphics g, RectangleF bounds, Color color, float width)
        {
            float cx = bounds.X + bounds.Width / 2f;
            float w = bounds.Width;
            float h = bounds.Height;
            using (var pen = new Pen(color, width))
            using (var brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawEllipse(pen, bounds.X + width, bounds.Y + width, w - width * 2f, h - width * 2f);
                g.DrawLine(pen, cx, bounds.Y + h * 0.28f, cx, bounds.Y + h * 0.58f);
                float dr = Math.Max(1.0f, width * 0.65f);
                g.FillEllipse(brush, cx - dr, bounds.Y + h * 0.72f - dr, dr * 2f, dr * 2f);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        static extern bool DestroyIcon(IntPtr handle);

        public static Icon CreateTrayIcon(string state)
        {
            Color dot = InkMuted;
            if (state == "online") dot = Green;
            else if (state == "offline") dot = Red;
            else if (state == "limited" || state == "internet_only") dot = Amber;
            else if (state == "busy") dot = Blue;

            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                UseQuality(g);
                g.Clear(Color.Transparent);
                using (var bg = new SolidBrush(Color.FromArgb(248, 250, 252)))
                using (var border = new Pen(Color.FromArgb(200, 208, 218), 1.5f))
                using (var path = RoundRect(new RectangleF(1.5f, 1.5f, 29f, 29f), 8f))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(border, path);
                }
                DrawWifiGlyph(g, new RectangleF(5f, 5f, 22f, 20f), Blue, 2.6f);
                using (var ring = new SolidBrush(Color.White))
                using (var fill = new SolidBrush(dot))
                {
                    g.FillEllipse(ring, 18f, 18f, 12f, 12f);
                    g.FillEllipse(fill, 20f, 20f, 8f, 8f);
                }
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }
    }
}
