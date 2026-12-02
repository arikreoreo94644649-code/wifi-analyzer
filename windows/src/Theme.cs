using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WifiAnalyzer
{
    public static class Theme
    {
        public static Color Hex(int v) { return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }

        public static readonly Color Bg = Hex(0x0B1220);
        public static readonly Color Side = Hex(0x070C17);
        public static readonly Color Surface = Hex(0x111B2E);
        public static readonly Color Surface2 = Hex(0x18243B);
        public static readonly Color Border = Hex(0x22304C);
        public static readonly Color Text = Hex(0xE6EDF7);
        public static readonly Color Muted = Hex(0x8A9BB8);
        public static readonly Color Faint = Hex(0x56688A);
        public static readonly Color Accent = Hex(0x22D3EE);
        public static readonly Color Accent2 = Hex(0xA78BFA);
        public static readonly Color Good = Hex(0x34D399);
        public static readonly Color Warn = Hex(0xFBBF24);
        public static readonly Color Bad = Hex(0xF87171);
        public static readonly Color OnAccent = Hex(0x06202A);

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static string iconFamily;

        static Font Get(string family, float size, FontStyle st)
        {
            string key = family + "|" + size + "|" + st;
            Font f;
            if (!fonts.TryGetValue(key, out f)) { f = new Font(family, size, st); fonts[key] = f; }
            return f;
        }

        public static Font Ui(float size) { return Get("Yu Gothic UI", size, FontStyle.Regular); }
        public static Font UiBold(float size) { return Get("Yu Gothic UI Semibold", size, FontStyle.Regular); }
        public static Font Num(float size) { return Get(Has("Bahnschrift") ? "Bahnschrift" : "Segoe UI Semibold", size, FontStyle.Regular); }
        public static Font NumBold(float size) { return Get(Has("Bahnschrift SemiBold") ? "Bahnschrift SemiBold" : "Segoe UI Semibold", size, FontStyle.Regular); }
        public static Font Mono(float size) { return Get(Has("Cascadia Mono") ? "Cascadia Mono" : "Consolas", size, FontStyle.Regular); }

        public static Font Icon(float size)
        {
            if (iconFamily == null) iconFamily = Has("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
            return Get(iconFamily, size, FontStyle.Regular);
        }

        static HashSet<string> installed;
        static bool Has(string family)
        {
            if (installed == null)
                using (var fc = new InstalledFontCollection())
                    installed = new HashSet<string>(fc.Families.Select(f => f.Name));
            return installed.Contains(family);
        }

        // アイコン (Segoe Fluent Icons / MDL2)
        public const string IcoList = "", IcoChart = "", IcoHistory = "", IcoStar = "",
            IcoNetwork = "", IcoWifi = "", IcoRefresh = "", IcoPause = "", IcoPlay = "",
            IcoSave = "", IcoSearch = "", IcoWarn = "", IcoShield = "", IcoSignal = "",
            IcoTarget = "", IcoLink = "", IcoInfo = "", IcoChevron = "", IcoCode = "";

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float rad)
        {
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, Color c, RectangleF r, float rad, float w)
        {
            using (var p = Round(r, rad)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p);
        }

        public static Color Alpha(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        /// <summary>角丸の「ピル」ラベルを描いて幅を返す</summary>
        public static float Pill(Graphics g, string text, Font f, float x, float y, Color fg, float s)
        {
            var sz = g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic);
            float w = sz.Width + 14 * s, h = sz.Height + 5 * s;
            FillRound(g, Alpha(fg, 38), new RectangleF(x, y, w, h), h / 2);
            DrawRound(g, Alpha(fg, 90), new RectangleF(x, y, w, h), h / 2, 1);
            using (var b = new SolidBrush(fg)) g.DrawString(text, f, b, x + 7 * s, y + 2.5f * s, StringFormat.GenericTypographic);
            return w;
        }

        public static void Str(Graphics g, string t, Font f, Color c, RectangleF r, StringAlignment h, StringAlignment v)
        {
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat(StringFormatFlags.NoWrap) { Alignment = h, LineAlignment = v, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(t ?? "", f, b, r, sf);
        }

        public static void Str(Graphics g, string t, Font f, Color c, RectangleF r)
        {
            Str(g, t, f, c, r, StringAlignment.Near, StringAlignment.Center);
        }

        public static Color BandColor(Band b)
        {
            switch (b)
            {
                case Band.B24: return Hex(0xFBBF24);
                case Band.B5: return Hex(0x22D3EE);
                case Band.B6: return Hex(0xC084FC);
                default: return Muted;
            }
        }

        public static Color SecurityColor(string s)
        {
            switch (s)
            {
                case "オープン":
                case "WEP": return Warn;
                case "WPA": return Hex(0xFB923C);
                case "WPA3":
                case "WPA2/WPA3":
                case "OWE": return Good;
                case "エンタープライズ": return Accent2;
                default: return Hex(0x60A5FA);
            }
        }

        /// <summary>4 本の電波バー</summary>
        public static void SignalBars(Graphics g, int rssi, float x, float y, float w, float h)
        {
            int level = rssi >= -55 ? 4 : rssi >= -67 ? 3 : rssi >= -75 ? 2 : rssi >= -85 ? 1 : 0;
            var on = Util.SignalColor(rssi);
            float bw = w / 5.5f;
            for (int i = 0; i < 4; i++)
            {
                float bh = h * (i + 1) / 4f;
                FillRound(g, i < level ? on : Border, new RectangleF(x + i * bw * 1.5f, y + h - bh, bw, bh), bw / 3);
            }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr h, string app, string id);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        /// <summary>タイトルバーをダークにする (Windows 10 2004 以降 / 11)</summary>
        public static void DarkTitle(Form f)
        {
            try
            {
                int on = 1;
                DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
                int cap = Side.R | (Side.G << 8) | (Side.B << 16);
                DwmSetWindowAttribute(f.Handle, 35, ref cap, 4);
                int txt = Text.R | (Text.G << 8) | (Text.B << 16);
                DwmSetWindowAttribute(f.Handle, 36, ref txt, 4);
            }
            catch (Exception) { }
        }

        public static void DarkScrollbars(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { }
        }

        public static void CueBanner(TextBox t, string text)
        {
            try { SendMessage(t.Handle, 0x1501, (IntPtr)1, text); } catch (Exception) { }
        }

        public static ContextMenuStrip Menu()
        {
            var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkColors()), ShowImageMargin = false, Font = Ui(9.5f) };
            m.ForeColor = Text;
            m.BackColor = Surface;
            return m;
        }

        class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Surface; } }
            public override Color MenuItemSelected { get { return Surface2; } }
            public override Color MenuItemBorder { get { return Border; } }
            public override Color MenuBorder { get { return Border; } }
            public override Color ImageMarginGradientBegin { get { return Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Surface; } }
            public override Color ImageMarginGradientEnd { get { return Surface; } }
            public override Color SeparatorDark { get { return Border; } }
            public override Color SeparatorLight { get { return Border; } }
        }
    }
}
