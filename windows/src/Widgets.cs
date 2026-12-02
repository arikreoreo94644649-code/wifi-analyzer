using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace WifiAnalyzer
{
    public class PropRow
    {
        public string Group, Key, Value;
        public bool Warn;
        public string Tag;

        public PropRow(string g, string k, string v) { Group = g; Key = k; Value = v; }
        public PropRow(string g, string k, string v, bool warn) { Group = g; Key = k; Value = v; Warn = warn; }
    }

    /// <summary>自前描画コントロールの共通基底</summary>
    public class Canvas : Control
    {
        public Canvas()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
        }

        protected float S { get { return DeviceDpi / 96f; } }
    }

    /// <summary>縦スクロール可能な自前描画コントロール</summary>
    public abstract class ScrollView : Canvas
    {
        protected int ScrollY;
        int dragY = -1, dragStart;

        protected virtual int HeaderHeight { get { return 0; } }
        protected abstract int ContentHeight { get; }
        protected abstract void PaintContent(Graphics g);
        protected virtual void PaintHeader(Graphics g) { }
        protected virtual void BeforePaint(Graphics g) { }

        protected int ViewH { get { return Math.Max(1, Height - HeaderHeight); } }
        int MaxScroll { get { return Math.Max(0, ContentHeight - ViewH); } }

        public void ClampScroll() { ScrollY = Math.Max(0, Math.Min(ScrollY, MaxScroll)); }
        protected int ContentY(int y) { return y - HeaderHeight + ScrollY; }

        public void ScrollIntoView(int top, int bottom)
        {
            if (top < ScrollY) ScrollY = top;
            else if (bottom > ScrollY + ViewH) ScrollY = bottom - ViewH;
            ClampScroll();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollY -= e.Delta * (int)(48 * S) / 120;
            ClampScroll();
            Invalidate();
        }

        RectangleF Thumb()
        {
            if (MaxScroll == 0) return RectangleF.Empty;
            float track = ViewH - 8 * S;
            float th = Math.Max(36 * S, track * ViewH / ContentHeight);
            float ty = HeaderHeight + 4 * S + (track - th) * ScrollY / MaxScroll;
            return new RectangleF(Width - 9 * S, ty, 5 * S, th);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (MaxScroll > 0 && e.X >= Width - 16 * S && e.Y > HeaderHeight)
            {
                dragY = e.Y;
                dragStart = ScrollY;
                return;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragY >= 0)
            {
                ScrollY = dragStart + (int)((e.Y - dragY) * (float)ContentHeight / ViewH);
                ClampScroll();
                Invalidate();
                return;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragY >= 0) { dragY = -1; return; }
            base.OnMouseUp(e);
        }

        protected bool Dragging { get { return dragY >= 0; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            BeforePaint(g);
            ClampScroll();
            var st = g.Save();
            g.SetClip(new Rectangle(0, HeaderHeight, Width, ViewH));
            g.TranslateTransform(0, HeaderHeight - ScrollY);
            PaintContent(g);
            g.Restore(st);
            PaintHeader(g);
            var t = Thumb();
            if (!t.IsEmpty) Theme.FillRound(g, Theme.Alpha(Theme.Muted, dragY >= 0 ? 200 : 110), t, t.Width / 2);
        }
    }

    // ───────────────────────── サイドバー ─────────────────────────

    public class SideNav : Canvas
    {
        public string[] Labels, Icons;
        int selected, hover = -1;
        public bool Live = true;
        public bool Pulse;
        public string[] StatusLines = new string[0];
        public event Action<int> SelectedChanged;

        public int Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); if (SelectedChanged != null) SelectedChanged(value); }
        }

        public SideNav() { BackColor = Theme.Side; Cursor = Cursors.Hand; }

        float ItemTop(int i) { return 110 * S + i * 46 * S; }

        int HitItem(Point p)
        {
            if (Labels == null) return -1;
            for (int i = 0; i < Labels.Length; i++)
                if (p.Y >= ItemTop(i) && p.Y < ItemTop(i) + 40 * S) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitItem(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = HitItem(e.Location);
            if (h >= 0 && h != selected) Selected = h;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            float s = S;

            // ロゴ
            var logo = new RectangleF(20 * s, 26 * s, 42 * s, 42 * s);
            using (var lg = new LinearGradientBrush(logo, Theme.Accent, Theme.Accent2, 45f))
            using (var p = Theme.Round(logo, 12 * s)) g.FillPath(lg, p);
            Theme.Str(g, Theme.IcoWifi, Theme.Icon(16f), Theme.OnAccent, logo, StringAlignment.Center, StringAlignment.Center);
            Theme.Str(g, "Yukue Wi-Fi", Theme.NumBold(14f), Theme.Text, new RectangleF(72 * s, 24 * s, Width - 76 * s, 26 * s));
            Theme.Str(g, "ANALYZER", Theme.Num(8.5f), Theme.Accent, new RectangleF(73 * s, 48 * s, Width - 76 * s, 18 * s));

            for (int i = 0; i < Labels.Length; i++)
            {
                var r = new RectangleF(12 * s, ItemTop(i), Width - 24 * s, 40 * s);
                bool sel = i == selected;
                if (sel)
                {
                    using (var lg = new LinearGradientBrush(r, Theme.Alpha(Theme.Accent, 46), Theme.Alpha(Theme.Accent2, 12), 0f))
                    using (var p = Theme.Round(r, 10 * s)) g.FillPath(lg, p);
                    Theme.FillRound(g, Theme.Accent, new RectangleF(r.X, r.Y + 10 * s, 3 * s, r.Height - 20 * s), 1.5f * s);
                }
                else if (i == hover) Theme.FillRound(g, Theme.Surface, r, 10 * s);
                var c = sel ? Theme.Accent : i == hover ? Theme.Text : Theme.Muted;
                Theme.Str(g, Icons[i], Theme.Icon(12f), c, new RectangleF(r.X + 14 * s, r.Y, 24 * s, r.Height), StringAlignment.Center, StringAlignment.Center);
                Theme.Str(g, Labels[i], sel ? Theme.UiBold(10.5f) : Theme.Ui(10.5f), sel ? Theme.Text : c, new RectangleF(r.X + 46 * s, r.Y, r.Width - 50 * s, r.Height));
            }

            // ステータス
            float y = Height - (28 + StatusLines.Length * 20) * s;
            var dot = Live ? Theme.Good : Theme.Warn;
            float pr = Pulse && Live ? 9 * s : 6 * s;
            using (var b = new SolidBrush(Theme.Alpha(dot, 60))) g.FillEllipse(b, 24 * s - pr, y + 9 * s - pr, pr * 2, pr * 2);
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, 20 * s, y + 5 * s, 8 * s, 8 * s);
            Theme.Str(g, Live ? "LIVE スキャン中" : "一時停止中", Theme.UiBold(9f), dot, new RectangleF(36 * s, y - 2 * s, Width - 40 * s, 22 * s));
            for (int i = 0; i < StatusLines.Length; i++)
                Theme.Str(g, StatusLines[i], Theme.Ui(8.5f), Theme.Faint, new RectangleF(20 * s, y + (20 + i * 20) * s, Width - 28 * s, 20 * s));
        }
    }

    // ───────────────────────── 要点カード ─────────────────────────

    public class Kpi
    {
        public string Icon, Label, Value, Sub;
        public Color Color;
    }

    public class KpiStrip : Canvas
    {
        public List<Kpi> Items = new List<Kpi>();

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            if (Items.Count == 0) return;
            float s = S, gap = 12 * s;
            float w = (Width - gap * (Items.Count - 1)) / Items.Count;
            for (int i = 0; i < Items.Count; i++)
            {
                var k = Items[i];
                var r = new RectangleF(i * (w + gap), 0, w, Height - 1);
                Theme.FillRound(g, Theme.Surface, r, 14 * s);
                using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, 3 * s + 1), Theme.Alpha(k.Color, 200), Theme.Alpha(k.Color, 0), 0f))
                using (var clip = Theme.Round(r, 14 * s))
                {
                    var st = g.Save();
                    g.SetClip(clip);
                    g.FillRectangle(lg, r.X, r.Y, r.Width, 3 * s);
                    g.Restore(st);
                }
                Theme.DrawRound(g, Theme.Border, r, 14 * s, 1);
                var ic = new RectangleF(r.X + 14 * s, r.Y + 14 * s, 28 * s, 28 * s);
                Theme.FillRound(g, Theme.Alpha(k.Color, 40), ic, 8 * s);
                Theme.Str(g, k.Icon, Theme.Icon(10.5f), k.Color, ic, StringAlignment.Center, StringAlignment.Center);
                Theme.Str(g, k.Label, Theme.Ui(9f), Theme.Muted, new RectangleF(ic.Right + 10 * s, ic.Y, r.Right - ic.Right - 18 * s, ic.Height));
                Theme.Str(g, k.Value, Theme.NumBold(17f), k.Color, new RectangleF(r.X + 14 * s, r.Y + 46 * s, r.Width - 26 * s, 30 * s));
                Theme.Str(g, k.Sub, Theme.Ui(8.5f), Theme.Muted, new RectangleF(r.X + 14 * s, r.Y + 76 * s, r.Width - 26 * s, 20 * s));
            }
        }
    }

    // ───────────────────────── 小物 ─────────────────────────

    public class Segmented : Canvas
    {
        public string[] Options;
        int selected, hover = -1;
        public event Action<int> Changed;

        public int Selected
        {
            get { return selected; }
            set { if (value == selected) return; selected = value; Invalidate(); if (Changed != null) Changed(value); }
        }

        public Segmented(params string[] options)
        {
            Options = options;
            Cursor = Cursors.Hand;
            Height = 34;
        }

        public void FitWidth()
        {
            float s = S;
            using (var g = CreateGraphics())
            {
                float w = 6 * s;
                foreach (var o in Options) w += g.MeasureString(o, Theme.UiBold(9.5f)).Width + 22 * s;
                Width = (int)w;
                Height = (int)(34 * s);
            }
        }

        RectangleF[] Segs(Graphics g)
        {
            float s = S, x = 3 * s;
            var res = new RectangleF[Options.Length];
            for (int i = 0; i < Options.Length; i++)
            {
                float w = g.MeasureString(Options[i], Theme.UiBold(9.5f)).Width + 22 * s;
                res[i] = new RectangleF(x, 3 * s, w, Height - 6 * s);
                x += w;
            }
            return res;
        }

        int Hit(Point p)
        {
            using (var g = CreateGraphics())
            {
                var segs = Segs(g);
                for (int i = 0; i < segs.Length; i++) if (segs[i].Contains(p)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hover) { hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0) Selected = h; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float s = S;
            var all = new RectangleF(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, Theme.Surface, all, all.Height / 2);
            Theme.DrawRound(g, Theme.Border, all, all.Height / 2, 1);
            var segs = Segs(g);
            for (int i = 0; i < segs.Length; i++)
            {
                var r = segs[i];
                if (i == selected)
                {
                    using (var lg = new LinearGradientBrush(r, Theme.Accent, Theme.Mix(Theme.Accent, Theme.Accent2, 0.55f), 0f))
                    using (var p = Theme.Round(r, r.Height / 2)) g.FillPath(lg, p);
                }
                else if (i == hover) Theme.FillRound(g, Theme.Surface2, r, r.Height / 2);
                Theme.Str(g, Options[i], Theme.UiBold(9.5f), i == selected ? Theme.OnAccent : Theme.Muted, r, StringAlignment.Center, StringAlignment.Center);
            }
        }
    }

    public class FlatButton : Canvas
    {
        public string Icon;
        public bool Primary, Active;
        bool hover, down;

        public FlatButton(string icon, string text)
        {
            Icon = icon;
            Text = text;
            Cursor = Cursors.Hand;
        }

        public void FitWidth()
        {
            using (var g = CreateGraphics())
            {
                float s = S;
                Width = (int)(g.MeasureString(Text, Theme.UiBold(9.5f)).Width + (Icon != null ? 52 : 28) * s);
                Height = (int)(36 * s);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float s = S;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fg;
            if (Primary || Active)
            {
                var c1 = Active ? Theme.Warn : Theme.Accent;
                var c2 = Active ? Theme.Hex(0xFB923C) : Theme.Mix(Theme.Accent, Theme.Accent2, 0.6f);
                if (hover) { c1 = Theme.Mix(c1, Color.White, 0.15f); c2 = Theme.Mix(c2, Color.White, 0.15f); }
                using (var lg = new LinearGradientBrush(r, c1, c2, 0f))
                using (var p = Theme.Round(r, 10 * s)) g.FillPath(lg, p);
                fg = Theme.OnAccent;
            }
            else
            {
                Theme.FillRound(g, down ? Theme.Border : hover ? Theme.Surface2 : Theme.Surface, r, 10 * s);
                Theme.DrawRound(g, hover ? Theme.Faint : Theme.Border, r, 10 * s, 1);
                fg = Theme.Text;
            }
            float x = 14 * s;
            if (Icon != null)
            {
                Theme.Str(g, Icon, Theme.Icon(10.5f), fg, new RectangleF(x, 0, 18 * s, Height), StringAlignment.Center, StringAlignment.Center);
                x += 26 * s;
            }
            Theme.Str(g, Text, Theme.UiBold(9.5f), fg, new RectangleF(x, 0, Width - x - 8 * s, Height));
        }
    }

    /// <summary>角丸の検索ボックス</summary>
    public class SearchBox : Canvas
    {
        public readonly TextBox Box;

        public SearchBox(string cue)
        {
            Box = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Ui(10f) };
            Controls.Add(Box);
            Box.HandleCreated += (s, e) => Theme.CueBanner(Box, cue);
            Cursor = Cursors.IBeam;
            Click += (s, e) => Box.Focus();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            float s = S;
            Box.SetBounds((int)(36 * s), (Height - Box.Height) / 2, Width - (int)(48 * s), Box.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float s = S;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, Theme.Surface, r, r.Height / 2);
            Theme.DrawRound(g, Box.Focused ? Theme.Accent : Theme.Border, r, r.Height / 2, 1);
            Theme.Str(g, Theme.IcoSearch, Theme.Icon(10f), Theme.Muted, new RectangleF(12 * s, 0, 18 * s, Height), StringAlignment.Center, StringAlignment.Center);
        }
    }

    /// <summary>警告バナー</summary>
    public class Banner : Canvas
    {
        public readonly FlatButton ActionButton;
        public string Message = "";

        public Banner()
        {
            ActionButton = new FlatButton(Theme.IcoChevron, "位置情報の設定を開く");
            Controls.Add(ActionButton);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            ActionButton.FitWidth();
            ActionButton.Location = new Point(Width - ActionButton.Width - (int)(14 * S), (Height - ActionButton.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            float s = S;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f - 10 * s);
            Theme.FillRound(g, Theme.Alpha(Theme.Bad, 30), r, 12 * s);
            Theme.DrawRound(g, Theme.Alpha(Theme.Bad, 120), r, 12 * s, 1);
            Theme.Str(g, Theme.IcoWarn, Theme.Icon(13f), Theme.Bad, new RectangleF(16 * s, r.Y, 24 * s, r.Height), StringAlignment.Center, StringAlignment.Center);
            using (var b = new SolidBrush(Theme.Text))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(Message, Theme.Ui(9.5f), b, new RectangleF(50 * s, r.Y, (ActionButton.Visible ? ActionButton.Left : Width) - 64 * s, r.Height), sf);
        }
    }

    // ───────────────────────── AP テーブル ─────────────────────────

    public class ApTable : ScrollView
    {
        class TCol
        {
            public string H;
            public float W;
            public int Priority;
            public bool Right;
            public Func<AccessPoint, IComparable> Key;
            public Action<Graphics, AccessPoint, RectangleF> Draw;
        }

        readonly List<TCol> cols = new List<TCol>();
        List<AccessPoint> items = new List<AccessPoint>();
        public string Connected, Selected;
        int hover = -1;
        public int SortCol = 1;
        public bool SortAsc;
        public event Action<string> Activate;

        float RowH { get { return 50 * S; } }
        protected override int HeaderHeight { get { return (int)(36 * S); } }
        protected override int ContentHeight { get { return (int)(items.Count * RowH + 8 * S); } }

        public List<AccessPoint> Items { get { return items; } }

        public ApTable()
        {
            BackColor = Theme.Surface;
            Func<AccessPoint, ApDetails> D = a => a.Details;
            Add("ネットワーク", 0, 0, false, a => a.Hidden ? "￿" : a.Ssid.ToLower(), DrawName);
            Add("信号", 150, 0, false, a => a.Rssi, DrawSignal);
            Add("チャンネル", 112, 0, false, a => a.Frequency, DrawChannel);
            Add("規格", 112, 2, false, a => a.Standard, DrawStandard);
            Add("セキュリティ", 124, 1, false, a => a.Security, DrawSecurity);
            Add("最大速度", 96, 3, true, a => { string x; return PhyRate.Max(a, out x); }, DrawSpeed);
            Add("混雑", 104, 4, false, a => D(a).StationCount ?? -1, DrawLoad);
            Add("k/v/r", 74, 5, false, a => (D(a).Dot11k ? 4 : 0) + (D(a).Dot11v ? 2 : 0) + (D(a).Dot11r ? 1 : 0), DrawKvr);
        }

        void Add(string h, float w, int pri, bool right, Func<AccessPoint, IComparable> key, Action<Graphics, AccessPoint, RectangleF> draw)
        {
            cols.Add(new TCol { H = h, W = w, Priority = pri, Right = right, Key = key, Draw = draw });
        }

        public void SetItems(List<AccessPoint> list)
        {
            var key = cols[SortCol].Key;
            items = SortAsc ? list.OrderBy(key).ToList() : list.OrderByDescending(key).ToList();
            ClampScroll();
            Invalidate();
        }

        /// <summary>幅に応じて優先度の低い列を隠し、残りを名前列に割り当てる</summary>
        List<KeyValuePair<TCol, RectangleF>> ColumnLayout()
        {
            float s = S, pad = 16 * s, minName = 230 * s;
            var visible = cols.ToList();
            while (true)
            {
                float fixedW = visible.Where(c => c.W > 0).Sum(c => c.W * s);
                if (Width - pad * 2 - fixedW >= minName || visible.Count <= 3) break;
                var drop = visible.Where(c => c.Priority > 0).OrderByDescending(c => c.Priority).FirstOrDefault();
                if (drop == null) break;
                visible.Remove(drop);
            }
            float fixedSum = visible.Where(c => c.W > 0).Sum(c => c.W * s);
            float nameW = Math.Max(minName, Width - pad * 2 - fixedSum);
            var res = new List<KeyValuePair<TCol, RectangleF>>();
            float x = pad;
            foreach (var c in visible)
            {
                float w = c.W > 0 ? c.W * s : nameW;
                res.Add(new KeyValuePair<TCol, RectangleF>(c, new RectangleF(x, 0, w, 0)));
                x += w;
            }
            return res;
        }

        protected override void PaintHeader(Graphics g)
        {
            float s = S;
            using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, 0, 0, Width, HeaderHeight);
            foreach (var kv in ColumnLayout())
            {
                var c = kv.Key;
                int idx = cols.IndexOf(c);
                var r = new RectangleF(kv.Value.X + 6 * s, 0, kv.Value.Width - 12 * s, HeaderHeight);
                string arrow = idx == SortCol ? (SortAsc ? "  ▲" : "  ▼") : "";
                Theme.Str(g, c.H + arrow, Theme.UiBold(8.5f), idx == SortCol ? Theme.Accent : Theme.Muted, r,
                    c.Right ? StringAlignment.Far : StringAlignment.Near, StringAlignment.Center);
            }
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, 0, HeaderHeight - 1, Width, HeaderHeight - 1);
        }

        protected override void PaintContent(Graphics g)
        {
            float s = S, rh = RowH;
            var layout = ColumnLayout();
            int first = Math.Max(0, (int)(ScrollY / rh) - 1), last = Math.Min(items.Count - 1, (int)((ScrollY + ViewH) / rh) + 1);
            for (int i = first; i <= last; i++)
            {
                var ap = items[i];
                var row = new RectangleF(6 * s, i * rh + 3 * s, Width - 18 * s, rh - 4 * s);
                bool sel = ap.Bssid == Selected, conn = ap.Bssid == Connected;
                if (sel)
                {
                    Theme.FillRound(g, Theme.Alpha(Theme.Accent, 34), row, 10 * s);
                    Theme.DrawRound(g, Theme.Alpha(Theme.Accent, 110), row, 10 * s, 1);
                }
                else if (i == hover) Theme.FillRound(g, Theme.Surface2, row, 10 * s);
                else if (conn) Theme.FillRound(g, Theme.Alpha(Theme.Good, 18), row, 10 * s);
                foreach (var kv in layout)
                {
                    var cell = new RectangleF(kv.Value.X + 6 * s, row.Y, kv.Value.Width - 12 * s, row.Height);
                    var st = g.Save();
                    g.SetClip(RectangleF.Intersect(cell, g.ClipBounds));
                    kv.Key.Draw(g, ap, cell);
                    g.Restore(st);
                }
            }
            if (items.Count == 0)
                Theme.Str(g, "アクセスポイントを探しています…", Theme.Ui(10.5f), Theme.Muted,
                    new RectangleF(0, 40 * s, Width, 40 * s), StringAlignment.Center, StringAlignment.Center);
        }

        // ── セル描画 ──
        RectangleF Line1(RectangleF c) { return new RectangleF(c.X, c.Y + 6 * S, c.Width, c.Height / 2 - 4 * S); }
        RectangleF Line2(RectangleF c) { return new RectangleF(c.X, c.Y + c.Height / 2 + 1 * S, c.Width, c.Height / 2 - 6 * S); }

        void DrawName(Graphics g, AccessPoint ap, RectangleF c)
        {
            float s = S;
            var col = Util.ApColor(ap.Bssid);
            using (var b = new SolidBrush(Theme.Alpha(col, 50))) g.FillEllipse(b, c.X - 1 * s, c.Y + c.Height / 2 - 8 * s, 16 * s, 16 * s);
            using (var b = new SolidBrush(col)) g.FillEllipse(b, c.X + 3 * s, c.Y + c.Height / 2 - 4 * s, 8 * s, 8 * s);
            float x = c.X + 24 * s;
            var l1 = Line1(c);
            var f = ap.Hidden ? Theme.Ui(10.5f) : Theme.UiBold(10.5f);
            float nameW = Math.Min(g.MeasureString(ap.DisplayName, f).Width, c.Right - x - (ap.Bssid == Connected ? 70 * s : 0));
            Theme.Str(g, ap.DisplayName, f, ap.Hidden ? Theme.Muted : Theme.Text, new RectangleF(x, l1.Y, nameW + 4 * s, l1.Height));
            if (ap.Bssid == Connected) Theme.Pill(g, "接続中", Theme.UiBold(7f), x + nameW + 8 * s, l1.Y, Theme.Good, s);
            string v = ap.VendorText;
            Theme.Str(g, ap.Bssid.ToUpper() + (v.Length > 0 ? "  ·  " + v : ""), Theme.Ui(8.5f), Theme.Muted, new RectangleF(x, Line2(c).Y, c.Right - x, Line2(c).Height));
        }

        void DrawSignal(Graphics g, AccessPoint ap, RectangleF c)
        {
            float s = S;
            var l1 = Line1(c);
            Theme.SignalBars(g, ap.Rssi, c.X, l1.Y + 2 * s, 20 * s, 15 * s);
            Theme.Str(g, ap.Rssi + " dBm", Theme.NumBold(11f), Util.SignalColor(ap.Rssi), new RectangleF(c.X + 28 * s, l1.Y - 2 * s, c.Width - 28 * s, l1.Height + 2 * s));
            var bar = new RectangleF(c.X, Line2(c).Y + 6 * s, c.Width - 46 * s, 5 * s);
            Theme.FillRound(g, Theme.Border, bar, bar.Height / 2);
            var fill = new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * ap.Quality / 100f), bar.Height);
            using (var lg = new LinearGradientBrush(new RectangleF(bar.X - 1, bar.Y, bar.Width + 2, bar.Height), Theme.Alpha(Util.SignalColor(ap.Rssi), 120), Util.SignalColor(ap.Rssi), 0f))
            using (var p = Theme.Round(fill, bar.Height / 2)) g.FillPath(lg, p);
            Theme.Str(g, ap.Quality + "%", Theme.Num(8.5f), Theme.Muted, new RectangleF(bar.Right + 6 * s, Line2(c).Y, 40 * s, Line2(c).Height));
        }

        void DrawChannel(Graphics g, AccessPoint ap, RectangleF c)
        {
            float s = S;
            Theme.Str(g, "CH " + ap.Channel, Theme.NumBold(11f), Theme.Text, Line1(c));
            float w = Theme.Pill(g, ap.Band.Label(), Theme.UiBold(7.5f), c.X, Line2(c).Y + 1 * s, Theme.BandColor(ap.Band), s);
            Theme.Str(g, ap.WidthMhz + "M", Theme.Num(8.5f), Theme.Muted, new RectangleF(c.X + w + 6 * s, Line2(c).Y, 50 * s, Line2(c).Height));
        }

        void DrawStandard(Graphics g, AccessPoint ap, RectangleF c)
        {
            string std = ap.Standard ?? "";
            int p = std.IndexOf(" (");
            string main = p > 0 ? std.Substring(0, p) : std;
            string sub = p > 0 ? std.Substring(p + 2).TrimEnd(')') : "";
            var col = std.Contains("7") ? Theme.Accent2 : std.Contains("6") ? Theme.Accent : Theme.Text;
            Theme.Str(g, main, Theme.UiBold(10f), col, Line1(c));
            Theme.Str(g, sub + " · " + ap.Details.Streams + "x" + ap.Details.Streams, Theme.Ui(8.5f), Theme.Muted, Line2(c));
        }

        void DrawSecurity(Graphics g, AccessPoint ap, RectangleF c)
        {
            float s = S;
            var col = Theme.SecurityColor(ap.Security);
            Theme.Pill(g, ap.Security, Theme.UiBold(8f), c.X, c.Y + c.Height / 2 - 11 * s, col, s);
        }

        void DrawSpeed(Graphics g, AccessPoint ap, RectangleF c)
        {
            string x;
            double r = PhyRate.Max(ap, out x);
            Theme.Str(g, r.ToString("0"), Theme.NumBold(12f), Theme.Text, Line1(c), StringAlignment.Far, StringAlignment.Center);
            Theme.Str(g, "Mbps", Theme.Num(8.5f), Theme.Muted, Line2(c), StringAlignment.Far, StringAlignment.Center);
        }

        void DrawLoad(Graphics g, AccessPoint ap, RectangleF c)
        {
            float s = S;
            var d = ap.Details;
            if (!d.StationCount.HasValue) { Theme.Str(g, "—", Theme.Ui(10f), Theme.Faint, c); return; }
            Theme.Str(g, d.StationCount + " 台", Theme.NumBold(10.5f), Theme.Text, Line1(c));
            int u = d.ChannelUtil ?? 0;
            var col = u >= 60 ? Theme.Bad : u >= 35 ? Theme.Warn : Theme.Good;
            var bar = new RectangleF(c.X, Line2(c).Y + 6 * s, c.Width - 40 * s, 5 * s);
            Theme.FillRound(g, Theme.Border, bar, bar.Height / 2);
            Theme.FillRound(g, col, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * u / 100f), bar.Height), bar.Height / 2);
            Theme.Str(g, u + "%", Theme.Num(8.5f), Theme.Muted, new RectangleF(bar.Right + 5 * s, Line2(c).Y, 36 * s, Line2(c).Height));
        }

        void DrawKvr(Graphics g, AccessPoint ap, RectangleF c)
        {
            float s = S, x = c.X, sz = 18 * s;
            var d = ap.Details;
            var flags = new[] { new KeyValuePair<string, bool>("k", d.Dot11k), new KeyValuePair<string, bool>("v", d.Dot11v), new KeyValuePair<string, bool>("r", d.Dot11r) };
            foreach (var f in flags)
            {
                var r = new RectangleF(x, c.Y + c.Height / 2 - sz / 2, sz, sz);
                if (f.Value) Theme.FillRound(g, Theme.Alpha(Theme.Accent, 45), r, 5 * s);
                else Theme.DrawRound(g, Theme.Border, r, 5 * s, 1);
                Theme.Str(g, f.Key, Theme.NumBold(8.5f), f.Value ? Theme.Accent : Theme.Faint, r, StringAlignment.Center, StringAlignment.Center);
                x += sz + 4 * s;
            }
        }

        // ── 操作 ──
        int RowAt(int y)
        {
            if (y < HeaderHeight) return -1;
            int i = (int)(ContentY(y) / RowH);
            return i >= 0 && i < items.Count ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Dragging) return;
            int h = RowAt(e.Y);
            if (h != hover) { hover = h; Invalidate(); }
            Cursor = e.Y < HeaderHeight || h >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Dragging) return;
            if (e.Y < HeaderHeight)
            {
                foreach (var kv in ColumnLayout())
                {
                    if (e.X >= kv.Value.X && e.X < kv.Value.Right)
                    {
                        int idx = cols.IndexOf(kv.Key);
                        if (SortCol == idx) SortAsc = !SortAsc;
                        else { SortCol = idx; SortAsc = idx == 0 || idx == 2 || idx == 4; }
                        SetItems(items);
                    }
                }
                return;
            }
            int r = RowAt(e.Y);
            if (r >= 0) { Selected = items[r].Bssid; Invalidate(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int r = RowAt(e.Y);
            if (r >= 0 && Activate != null) Activate(items[r].Bssid);
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int cur = items.FindIndex(a => a.Bssid == Selected);
            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                int n = Math.Max(0, Math.Min(items.Count - 1, cur + (e.KeyCode == Keys.Down ? 1 : -1)));
                if (items.Count > 0)
                {
                    Selected = items[n].Bssid;
                    ScrollIntoView((int)(n * RowH), (int)((n + 1) * RowH));
                    Invalidate();
                }
            }
            else if (e.KeyCode == Keys.Enter && cur >= 0 && Activate != null) Activate(Selected);
            else if (e.Control && e.KeyCode == Keys.C && cur >= 0) Clipboard.SetText(Selected.ToUpper());
        }
    }

    // ───────────────────────── カード型の項目一覧 ─────────────────────────

    public class PropertyView : ScrollView
    {
        List<PropRow> rows = new List<PropRow>();
        public int MaxColumns = 2;
        public event Action<string> RowActivated;

        class Placed { public PropRow Row; public RectangleF Rect; public float KeyW; }
        class Card { public string Title; public RectangleF Rect; }

        readonly List<Placed> placed = new List<Placed>();
        readonly List<Card> cards = new List<Card>();
        int contentH;
        bool dirty = true;
        PropRow hoverRow;

        protected override int ContentHeight { get { return contentH; } }

        public PropertyView()
        {
            var m = Theme.Menu();
            m.Items.Add("すべてコピー", null, (s, e) => Clipboard.SetText(string.Join("\r\n",
                rows.Select(r => "[" + r.Group + "] " + r.Key + "\t" + r.Value).ToArray())));
            ContextMenuStrip = m;
        }

        public void SetRows(List<PropRow> r)
        {
            rows = r;
            dirty = true;
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); dirty = true; }

        protected override void BeforePaint(Graphics g)
        {
            if (!dirty) return;
            dirty = false;
            placed.Clear();
            cards.Clear();
            float s = S, gap = 14 * s, pad = 16 * s;
            int ncol = Math.Max(1, Math.Min(MaxColumns, (int)((Width - 14 * s) / (420 * s))));
            float colW = (Width - 14 * s - gap * (ncol - 1)) / ncol;
            var colY = new float[ncol];
            var fKey = Theme.Ui(9.5f);
            var fVal = Theme.Ui(9.5f);
            foreach (var grp in rows.GroupBy(r => r.Group))
            {
                int ci = Array.IndexOf(colY, colY.Min());
                float x = ci * (colW + gap), y = colY[ci];
                float keyW = Math.Min(colW * 0.42f, 170 * s);
                float cy = y + 44 * s;
                foreach (var r in grp)
                {
                    float vw = colW - pad * 2 - keyW;
                    var sz = g.MeasureString(r.Value ?? "", fVal, (int)vw);
                    var ks = g.MeasureString(r.Key ?? "", fKey, (int)keyW);
                    float h = Math.Max(28 * s, Math.Max(sz.Height, ks.Height) + 10 * s);
                    placed.Add(new Placed { Row = r, Rect = new RectangleF(x + pad, cy, colW - pad * 2, h), KeyW = keyW });
                    cy += h;
                }
                var card = new Card { Title = grp.Key, Rect = new RectangleF(x, y, colW, cy - y + 10 * s) };
                cards.Add(card);
                colY[ci] = card.Rect.Bottom + gap;
            }
            contentH = (int)(colY.Max() + 4 * s);
        }

        protected override void PaintContent(Graphics g)
        {
            float s = S;
            foreach (var c in cards)
            {
                Theme.FillRound(g, Theme.Surface, c.Rect, 14 * s);
                Theme.DrawRound(g, Theme.Border, c.Rect, 14 * s, 1);
                using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, c.Rect.X + 16 * s, c.Rect.Y + 19 * s, 6 * s, 6 * s);
                Theme.Str(g, c.Title, Theme.UiBold(10.5f), Theme.Text, new RectangleF(c.Rect.X + 30 * s, c.Rect.Y + 8 * s, c.Rect.Width - 40 * s, 28 * s));
            }
            using (var line = new Pen(Theme.Alpha(Theme.Border, 160)))
            using (var sfWrap = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.Character })
            {
                foreach (var p in placed)
                {
                    var r = p.Rect;
                    if (p.Row == hoverRow && p.Row.Tag != null) Theme.FillRound(g, Theme.Surface2, new RectangleF(r.X - 6 * s, r.Y, r.Width + 12 * s, r.Height), 8 * s);
                    g.DrawLine(line, r.X, r.Y, r.Right, r.Y);
                    var keyR = new RectangleF(r.X, r.Y + 1, p.KeyW, r.Height);
                    using (var b = new SolidBrush(Theme.Muted)) g.DrawString(p.Row.Key ?? "", Theme.Ui(9.5f), b, keyR, sfWrap);
                    var valR = new RectangleF(r.X + p.KeyW, r.Y + 1, r.Width - p.KeyW, r.Height);
                    var col = p.Row.Warn ? Theme.Bad : p.Row.Tag != null ? Theme.Accent : Theme.Text;
                    string v = (p.Row.Warn ? "⚠ " : "") + (p.Row.Value ?? "");
                    if (v.StartsWith("✓")) col = Theme.Good;
                    else if (v.StartsWith("✗")) col = Theme.Faint;
                    using (var b = new SolidBrush(col)) g.DrawString(v, Theme.Ui(9.5f), b, valR, sfWrap);
                }
            }
        }

        PropRow RowAt(Point pt)
        {
            float y = ContentY(pt.Y);
            foreach (var p in placed) if (p.Rect.Contains(pt.X, y)) return p.Row;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var r = RowAt(e.Location);
            if (r != hoverRow) { hoverRow = r; Cursor = r != null && r.Tag != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var r = RowAt(e.Location);
            if (r != null && r.Tag != null && e.Button == MouseButtons.Left && RowActivated != null) RowActivated(r.Tag);
        }
    }

    // ───────────────────────── 凡例リスト ─────────────────────────

    public class LegendItem
    {
        public string Key, Name, Sub, Value;
        public Color Color, ValueColor;
        public bool On = true;
    }

    public class LegendView : ScrollView
    {
        public List<LegendItem> Items = new List<LegendItem>();
        public bool Toggleable;
        public string Title = "";
        int hover = -1;
        public event Action<LegendItem> Toggled;
        public event Action<string> Activate;

        float RowH { get { return 42 * S; } }
        protected override int HeaderHeight { get { return (int)(38 * S); } }
        protected override int ContentHeight { get { return (int)(Items.Count * RowH + 6 * S); } }

        public LegendView() { BackColor = Theme.Surface; }

        protected override void PaintHeader(Graphics g)
        {
            float s = S;
            using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, 0, 0, Width, HeaderHeight);
            Theme.Str(g, Title, Theme.UiBold(9.5f), Theme.Text, new RectangleF(14 * s, 0, Width - 20 * s, HeaderHeight));
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, 0, HeaderHeight - 1, Width, HeaderHeight - 1);
        }

        protected override void PaintContent(Graphics g)
        {
            float s = S;
            for (int i = 0; i < Items.Count; i++)
            {
                var it = Items[i];
                var r = new RectangleF(6 * s, i * RowH + 3 * s, Width - 20 * s, RowH - 4 * s);
                if (i == hover) Theme.FillRound(g, Theme.Surface2, r, 9 * s);
                float cx = r.X + 16 * s, cy = r.Y + r.Height / 2;
                if (it.On)
                {
                    using (var b = new SolidBrush(Theme.Alpha(it.Color, 60))) g.FillEllipse(b, cx - 8 * s, cy - 8 * s, 16 * s, 16 * s);
                    using (var b = new SolidBrush(it.Color)) g.FillEllipse(b, cx - 4.5f * s, cy - 4.5f * s, 9 * s, 9 * s);
                }
                else using (var p = new Pen(Theme.Faint, 1.5f * s)) g.DrawEllipse(p, cx - 5 * s, cy - 5 * s, 10 * s, 10 * s);
                float x = r.X + 34 * s, vw = 88 * s;
                Theme.Str(g, it.Name, Theme.UiBold(9.5f), it.On ? Theme.Text : Theme.Faint, new RectangleF(x, r.Y + 3 * s, r.Width - x - vw, r.Height / 2));
                Theme.Str(g, it.Sub, Theme.Ui(8f), Theme.Muted, new RectangleF(x, r.Y + r.Height / 2, r.Width - x - vw, r.Height / 2 - 3 * s));
                Theme.Str(g, it.Value, Theme.NumBold(10f), it.On ? it.ValueColor : Theme.Faint, new RectangleF(r.Right - vw, r.Y, vw - 8 * s, r.Height), StringAlignment.Far, StringAlignment.Center);
            }
        }

        int RowAt(int y)
        {
            if (y < HeaderHeight) return -1;
            int i = (int)(ContentY(y) / RowH);
            return i >= 0 && i < Items.Count ? i : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = RowAt(e.Y);
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int r = RowAt(e.Y);
            if (r < 0 || e.Button != MouseButtons.Left || e.X >= Width - 16 * S) return;
            if (Toggleable)
            {
                Items[r].On = !Items[r].On;
                Invalidate();
                if (Toggled != null) Toggled(Items[r]);
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int r = RowAt(e.Y);
            if (r >= 0 && Activate != null) Activate(Items[r].Key);
        }
    }

    // ───────────────────────── チャンネル評価 ─────────────────────────

    public class RatingView : ScrollView
    {
        public List<ChannelScore> Scores = new List<ChannelScore>();
        public ChannelScore Recommended, Best;
        public string RecommendLabel = "";
        public int Current = -1;
        public bool GroupHeaders;

        float RowH { get { return 40 * S; } }
        float TopH { get { return 150 * S; } }

        protected override int ContentHeight
        {
            get
            {
                int groups = GroupHeaders ? Scores.Select(x => x.Group).Distinct().Count() : 0;
                return (int)(TopH + Scores.Count * RowH + groups * 34 * S + 16 * S);
            }
        }

        static Color StarColor(int stars)
        {
            return stars >= 4 ? Theme.Good : stars == 3 ? Theme.Warn : Theme.Bad;
        }

        void BigCard(Graphics g, RectangleF r, string label, ChannelScore sc, Color accent, string note)
        {
            float s = S;
            Theme.FillRound(g, Theme.Surface, r, 16 * s);
            using (var lg = new LinearGradientBrush(r, Theme.Alpha(accent, 40), Theme.Alpha(accent, 0), 30f))
            using (var p = Theme.Round(r, 16 * s)) g.FillPath(lg, p);
            Theme.DrawRound(g, Theme.Alpha(accent, 110), r, 16 * s, 1);
            Theme.Str(g, label, Theme.Ui(9f), Theme.Muted, new RectangleF(r.X + 18 * s, r.Y + 12 * s, r.Width - 30 * s, 22 * s));
            if (sc == null) return;
            Theme.Str(g, "CH", Theme.Num(12f), accent, new RectangleF(r.X + 18 * s, r.Y + 46 * s, 40 * s, 40 * s), StringAlignment.Near, StringAlignment.Far);
            Theme.Str(g, sc.Channel.ToString(), Theme.NumBold(30f), Theme.Text, new RectangleF(r.X + 50 * s, r.Y + 30 * s, 120 * s, 60 * s));
            Theme.Str(g, sc.StarText, Theme.Ui(13f), StarColor(sc.Stars), new RectangleF(r.X + 18 * s, r.Y + 90 * s, r.Width - 30 * s, 24 * s));
            Theme.Str(g, note, Theme.Ui(8.5f), Theme.Muted, new RectangleF(r.X + 140 * s, r.Y + 50 * s, r.Width - 150 * s, 30 * s), StringAlignment.Far, StringAlignment.Center);
        }

        protected override void PaintContent(Graphics g)
        {
            float s = S, gap = 14 * s;
            float w = (Width - 14 * s - gap * 2) / 3f;
            BigCard(g, new RectangleF(0, 0, w, 126 * s), RecommendLabel, Recommended, Theme.Accent,
                Recommended != null ? Recommended.Count + " 台が重なる" : "");
            BigCard(g, new RectangleF(w + gap, 0, w, 126 * s), "最も空いているチャンネル", Best, Theme.Good,
                Best != null ? Best.Count + " 台が重なる" : "");
            var cur = Scores.FirstOrDefault(x => x.Channel == Current);
            BigCard(g, new RectangleF((w + gap) * 2, 0, w, 126 * s), "現在接続中のチャンネル", cur, Theme.Accent2,
                cur == null ? "" : cur.Count + " 台が重なる");
            if (cur == null)
                Theme.Str(g, "この帯域には接続していません", Theme.Ui(9.5f), Theme.Faint, new RectangleF((w + gap) * 2 + 18 * s, 50 * s, w - 30 * s, 40 * s));

            float y = TopH;
            string lastGroup = null;
            float barX = 250 * s, barW = Math.Max(80 * s, Width - barX - 250 * s);
            foreach (var sc in Scores)
            {
                if (GroupHeaders && sc.Group != lastGroup)
                {
                    lastGroup = sc.Group;
                    Theme.Str(g, sc.Group, Theme.UiBold(9.5f), Theme.Accent, new RectangleF(8 * s, y + 4 * s, 300 * s, 28 * s));
                    y += 34 * s;
                }
                var r = new RectangleF(0, y + 2 * s, Width - 14 * s, RowH - 4 * s);
                bool isCur = sc.Channel == Current;
                Theme.FillRound(g, isCur ? Theme.Alpha(Theme.Accent2, 36) : Theme.Surface, r, 10 * s);
                if (isCur) Theme.DrawRound(g, Theme.Alpha(Theme.Accent2, 140), r, 10 * s, 1);
                Theme.Str(g, "CH " + sc.Channel, Theme.NumBold(11f), Theme.Text, new RectangleF(r.X + 16 * s, r.Y, 80 * s, r.Height));
                Theme.Str(g, sc.StarText, Theme.Ui(11f), StarColor(sc.Stars), new RectangleF(r.X + 100 * s, r.Y, 140 * s, r.Height));
                var track = new RectangleF(barX, r.Y + r.Height / 2 - 4 * s, barW, 8 * s);
                Theme.FillRound(g, Theme.Border, track, 4 * s);
                if (sc.PowerDbm.HasValue)
                {
                    float frac = (float)Math.Max(0.03, Math.Min(1, (sc.PowerDbm.Value + 100) / 70));
                    var fill = new RectangleF(track.X, track.Y, track.Width * frac, track.Height);
                    using (var lg = new LinearGradientBrush(new RectangleF(track.X - 1, track.Y, track.Width + 2, track.Height), Theme.Good, Theme.Bad, 0f))
                    {
                        var blend = new ColorBlend(3) { Colors = new[] { Theme.Good, Theme.Warn, Theme.Bad }, Positions = new[] { 0f, 0.5f, 1f } };
                        lg.InterpolationColors = blend;
                        using (var p = Theme.Round(fill, 4 * s)) g.FillPath(lg, p);
                    }
                }
                float tx = track.Right + 16 * s;
                Theme.Str(g, sc.Count + " 台", Theme.Num(10f), Theme.Text, new RectangleF(tx, r.Y, 52 * s, r.Height));
                Theme.Str(g, sc.PowerDbm.HasValue ? sc.PowerDbm.Value.ToString("0") + " dBm" : "—", Theme.Num(10f), Theme.Muted, new RectangleF(tx + 52 * s, r.Y, 90 * s, r.Height));
                if (sc == Recommended) Theme.Pill(g, "おすすめ", Theme.UiBold(7.5f), tx + 140 * s, r.Y + r.Height / 2 - 10 * s, Theme.Accent, s);
                else if (isCur) Theme.Pill(g, "接続中", Theme.UiBold(7.5f), tx + 140 * s, r.Y + r.Height / 2 - 10 * s, Theme.Accent2, s);
                y += RowH;
            }
        }
    }

    // ───────────────────────── メーター ─────────────────────────

    public class Gauge : Canvas
    {
        int? rssi;
        public int? Rssi { get { return rssi; } set { rssi = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            float s = S;
            float stroke = Math.Max(8 * s, Math.Min(Width, Height) * 0.075f);
            float d = Math.Min(Width, Height) - stroke - 12 * s;
            var rect = new RectangleF((Width - d) / 2, (Height - d) / 2, d, d);
            float cx = Width / 2f, cy = Height / 2f;

            // 目盛り
            using (var p = new Pen(Theme.Border, 1.5f * s))
            {
                for (int i = 0; i <= 20; i++)
                {
                    double a = (135 + 270.0 * i / 20) * Math.PI / 180;
                    float r1 = d / 2 - stroke * 0.9f, r2 = r1 - (i % 5 == 0 ? 7 : 4) * s;
                    g.DrawLine(p, cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1, cx + (float)Math.Cos(a) * r2, cy + (float)Math.Sin(a) * r2);
                }
            }
            using (var track = new Pen(Theme.Surface2, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(track, rect, 135, 270);

            var sfc = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            if (!rssi.HasValue)
            {
                using (var b = new SolidBrush(Theme.Muted)) g.DrawString("未接続", Theme.UiBold(11f), b, cx, cy, sfc);
                return;
            }
            int q = Math.Max(0, Math.Min(100, (rssi.Value + 100) * 2));
            var c = Util.SignalColor(rssi.Value);
            if (q > 0)
            {
                using (var glow = new Pen(Theme.Alpha(c, 50), stroke * 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(glow, rect, 135, 270f * q / 100f);
                using (var lg = new LinearGradientBrush(rect, Theme.Accent2, c, 0f))
                using (var p = new Pen(lg, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, rect, 135, 270f * q / 100f);
            }
            float fs = Math.Max(14f, d / s / 5.2f);
            using (var b = new SolidBrush(Theme.Text)) g.DrawString(rssi.Value.ToString(), Theme.NumBold(fs), b, cx, cy - d * 0.07f, sfc);
            using (var b = new SolidBrush(Theme.Muted)) g.DrawString("dBm", Theme.Num(Math.Max(8f, fs / 3.4f)), b, cx, cy + d * 0.1f, sfc);
            using (var b = new SolidBrush(c)) g.DrawString(Util.SignalLabel(rssi.Value) + "  " + q + "%", Theme.UiBold(Math.Max(7.5f, fs / 4.2f)), b, cx, cy + d * 0.24f, sfc);
        }
    }
}
