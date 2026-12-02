using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace WifiAnalyzer
{
    static class DbScale
    {
        public const int Top = -20, Bottom = -100;

        public static float Y(int db, float top, float bottom)
        {
            int v = Math.Max(Bottom, Math.Min(Top, db));
            return top + (float)(Top - v) / (Top - Bottom) * (bottom - top);
        }
    }

    /// <summary>チャンネルの重なりグラフ（横スクロール・縦軸固定）</summary>
    public class ChannelGraph : Canvas
    {
        public List<AccessPoint> Aps = new List<AccessPoint>();
        public string Connected;
        public Band Band { get; private set; }
        float min = -1, max = 16, unit;
        int[] ticks = Enumerable.Range(1, 14).ToArray();
        float scrollX;
        public event Action<string> ApClicked;

        readonly List<KeyValuePair<GraphicsPath, AccessPoint>> hit = new List<KeyValuePair<GraphicsPath, AccessPoint>>();
        readonly ToolTip tip = new ToolTip();
        string tipFor, hoverKey;
        int dragX = -1;
        float dragStart;
        bool dragged;

        float Gutter { get { return 46 * S; } }
        float PlotW { get { return Width - Gutter - 12 * S; } }
        float ContentW { get { return unit > 0 ? Math.Max(PlotW, unit * S * (max - min)) : PlotW; } }
        float MaxScroll { get { return Math.Max(0, ContentW - PlotW); } }

        public ChannelGraph()
        {
            BackColor = Theme.Surface;
            SetBand(Band.B24);
        }

        public void SetBand(Band b)
        {
            Band = b;
            scrollX = 0;
            switch (b)
            {
                case Band.B24:
                    min = -1; max = 16; unit = 0; ticks = Enumerable.Range(1, 14).ToArray(); break;
                case Band.B5:
                    min = 28; max = 181; unit = 9;
                    ticks = Enumerable.Range(0, 8).Select(i => 36 + i * 4)
                        .Concat(Enumerable.Range(0, 12).Select(i => 100 + i * 4))
                        .Concat(Enumerable.Range(0, 8).Select(i => 149 + i * 4)).ToArray();
                    break;
                default:
                    min = -5; max = 239; unit = 6; ticks = Enumerable.Range(0, 15).Select(i => 1 + i * 16).ToArray(); break;
            }
            Invalidate();
        }

        float X(float ch) { return Gutter + (ch - min) / (max - min) * ContentW - scrollX; }

        AccessPoint HitTest(Point p)
        {
            for (int i = hit.Count - 1; i >= 0; i--)
                if (hit[i].Key.IsVisible(p)) return hit[i].Value;
            return null;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (MaxScroll <= 0) return;
            scrollX = Math.Max(0, Math.Min(MaxScroll, scrollX - e.Delta * 60 * S / 120));
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            dragX = e.X;
            dragStart = scrollX;
            dragged = false;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragged && e.Button == MouseButtons.Left)
            {
                var ap = HitTest(e.Location);
                if (ap != null && ApClicked != null) ApClicked(ap.Bssid);
            }
            dragX = -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragX >= 0 && e.Button == MouseButtons.Left && MaxScroll > 0)
            {
                if (Math.Abs(e.X - dragX) > 4) dragged = true;
                if (dragged)
                {
                    scrollX = Math.Max(0, Math.Min(MaxScroll, dragStart - (e.X - dragX)));
                    Cursor = Cursors.SizeWE;
                    Invalidate();
                    return;
                }
            }
            var ap = HitTest(e.Location);
            string key = ap == null ? null : ap.Bssid;
            Cursor = ap != null ? Cursors.Hand : MaxScroll > 0 ? Cursors.SizeWE : Cursors.Default;
            if (key != hoverKey) { hoverKey = key; Invalidate(); }
            if (key == tipFor) return;
            tipFor = key;
            if (ap == null) tip.Hide(this);
            else tip.Show(string.Format("{0}\n{1}  ·  {2}\nCH {3} (中心 {4}) · {5} MHz 幅 · {6} dBm",
                ap.DisplayName, ap.Bssid.ToUpper(), ap.VendorText, ap.Channel, ap.CenterChannel, ap.WidthMhz, ap.Rssi), this, e.X + 16, e.Y + 16);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            tipFor = null;
            hoverKey = null;
            tip.Hide(this);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            float s = S;
            float top = 30 * s, bottom = Height - 40 * s, left = Gutter, right = Width - 12 * s;
            scrollX = Math.Max(0, Math.Min(MaxScroll, scrollX));

            foreach (var kv in hit) kv.Key.Dispose();
            hit.Clear();

            // 縦軸 (固定)
            using (var grid = new Pen(Theme.Alpha(Theme.Border, 200)))
            {
                grid.DashStyle = DashStyle.Dot;
                for (int db = DbScale.Bottom; db <= DbScale.Top; db += 10)
                {
                    float y = DbScale.Y(db, top, bottom);
                    g.DrawLine(grid, left, y, right, y);
                    Theme.Str(g, db.ToString(), Theme.Num(8f), Theme.Faint, new RectangleF(0, y - 10 * s, left - 8 * s, 20 * s), StringAlignment.Far, StringAlignment.Center);
                }
            }
            Theme.Str(g, "dBm", Theme.Num(8f), Theme.Faint, new RectangleF(0, 4 * s, left - 8 * s, 20 * s), StringAlignment.Far, StringAlignment.Center);

            var st = g.Save();
            g.SetClip(new RectangleF(left, 0, right - left, Height));

            if (Band == Band.B5)
            {
                float l = X(50), r = X(146);
                using (var b = new SolidBrush(Theme.Alpha(Theme.Accent2, 16))) g.FillRectangle(b, l, top, r - l, bottom - top);
                Theme.Str(g, "DFS 帯  W53 / W56", Theme.UiBold(8.5f), Theme.Alpha(Theme.Accent2, 200), new RectangleF(l, bottom - 26 * s, r - l, 20 * s), StringAlignment.Center, StringAlignment.Center);
            }
            foreach (int ch in ticks)
            {
                float px = X(ch);
                using (var p = new Pen(Theme.Alpha(Theme.Border, 120))) g.DrawLine(p, px, top, px, bottom);
                Theme.Str(g, ch.ToString(), Theme.Num(8.5f), Theme.Muted, new RectangleF(px - 20 * s, bottom + 8 * s, 40 * s, 18 * s), StringAlignment.Center, StringAlignment.Center);
            }
            using (var p = new Pen(Theme.Border, 2 * s)) g.DrawLine(p, left, bottom, right, bottom);

            var label = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far };
            foreach (var ap in Aps.OrderBy(a => a.Rssi))
            {
                var c = Util.ApColor(ap.Bssid);
                bool conn = ap.Bssid == Connected, hov = ap.Bssid == hoverKey;
                bool dim = hoverKey != null && !hov;
                float half = ap.WidthMhz / 10f;
                float l = X(ap.CenterChannel - half), r = X(ap.CenterChannel + half);
                float t = DbScale.Y(ap.Rssi, top, bottom), bw = r - l;
                var path = new GraphicsPath();
                path.AddBezier(l, bottom, l, bottom + (t - bottom) * 2 / 3f, l + bw * 0.2f / 3f, t, l + bw * 0.2f, t);
                path.AddLine(l + bw * 0.2f, t, r - bw * 0.2f, t);
                path.AddBezier(r - bw * 0.2f, t, r - bw * 0.2f / 3f, t, r, t + (bottom - t) / 3f, r, bottom);
                path.CloseFigure();
                int a1 = dim ? 25 : hov || conn ? 150 : 95;
                using (var lg = new LinearGradientBrush(new RectangleF(l, t - 1, Math.Max(1, bw), bottom - t + 2), Theme.Alpha(c, a1), Theme.Alpha(c, 4), 90f))
                    g.FillPath(lg, path);
                if (conn || hov)
                    using (var glow = new Pen(Theme.Alpha(c, 70), 7 * s) { LineJoin = LineJoin.Round }) g.DrawPath(glow, path);
                using (var pen = new Pen(Theme.Alpha(c, dim ? 90 : 255), (conn || hov ? 2.6f : 1.6f) * s) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
                using (var b = new SolidBrush(Theme.Alpha(c, dim ? 90 : 255)))
                    g.DrawString(ap.DisplayName, conn || hov ? Theme.UiBold(8.5f) : Theme.Ui(8f), b, (l + r) / 2, t - 3 * s, label);
                hit.Add(new KeyValuePair<GraphicsPath, AccessPoint>(path, ap));
            }
            g.Restore(st);

            if (Aps.Count == 0)
                Theme.Str(g, "この帯域のアクセスポイントはありません", Theme.Ui(10.5f), Theme.Muted, new RectangleF(left, top, right - left, bottom - top), StringAlignment.Center, StringAlignment.Center);

            // 横スクロールバー
            if (MaxScroll > 0)
            {
                float track = right - left;
                float tw = Math.Max(40 * s, track * PlotW / ContentW);
                float tx = left + (track - tw) * scrollX / MaxScroll;
                Theme.FillRound(g, Theme.Surface2, new RectangleF(left, Height - 9 * s, track, 5 * s), 2.5f * s);
                Theme.FillRound(g, Theme.Alpha(Theme.Muted, 150), new RectangleF(tx, Height - 9 * s, tw, 5 * s), 2.5f * s);
            }
        }
    }

    /// <summary>信号強度の時系列グラフ</summary>
    public class TimeGraph : Canvas
    {
        public Dictionary<string, List<Sample>> Series = new Dictionary<string, List<Sample>>();
        public DateTime Now = DateTime.MinValue;

        public TimeGraph() { BackColor = Theme.Surface; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            float s = S;
            float left = 50 * s, right = Width - 18 * s, top = 22 * s, bottom = Height - 36 * s;
            double win = Scanner.HistoryWindow.TotalSeconds;
            var start = Now - Scanner.HistoryWindow;
            Func<DateTime, float> x = t => left + (float)((t - start).TotalSeconds / win) * (right - left);

            using (var grid = new Pen(Theme.Alpha(Theme.Border, 200)) { DashStyle = DashStyle.Dot })
            {
                for (int db = DbScale.Bottom; db <= DbScale.Top; db += 10)
                {
                    float y = DbScale.Y(db, top, bottom);
                    g.DrawLine(grid, left, y, right, y);
                    Theme.Str(g, db.ToString(), Theme.Num(8f), Theme.Faint, new RectangleF(0, y - 10 * s, left - 8 * s, 20 * s), StringAlignment.Far, StringAlignment.Center);
                }
                for (int sec = 0; sec <= (int)win; sec += 30)
                {
                    float px = x(Now.AddSeconds(-sec));
                    g.DrawLine(grid, px, top, px, bottom);
                    var al = sec == 0 ? StringAlignment.Far : sec == (int)win ? StringAlignment.Near : StringAlignment.Center;
                    float bx = al == StringAlignment.Far ? px - 60 * s : al == StringAlignment.Near ? px : px - 30 * s;
                    Theme.Str(g, sec == 0 ? "現在" : sec + "秒前", Theme.Ui(8f), Theme.Muted, new RectangleF(bx, bottom + 8 * s, 60 * s, 18 * s), al, StringAlignment.Center);
                }
            }
            // 信号の目安帯
            float yGood = DbScale.Y(-67, top, bottom);
            using (var b = new SolidBrush(Theme.Alpha(Theme.Good, 10))) g.FillRectangle(b, left, top, right - left, yGood - top);
            Theme.Str(g, "快適 (-67 dBm 以上)", Theme.Ui(8f), Theme.Alpha(Theme.Good, 160), new RectangleF(left + 8 * s, top + 2 * s, 200 * s, 18 * s));
            if (Now == DateTime.MinValue) return;

            var st = g.Save();
            g.SetClip(new RectangleF(left, 0, right - left + 8 * s, Height));
            foreach (var kv in Series)
            {
                if (kv.Value.Count == 0) continue;
                var c = Util.ApColor(kv.Key);
                var segs = new List<List<PointF>>();
                var seg = new List<PointF>();
                Sample prev = null;
                foreach (var smp in kv.Value)
                {
                    if (prev != null && (smp.Time - prev.Time).TotalSeconds > 20) { segs.Add(seg); seg = new List<PointF>(); }
                    seg.Add(new PointF(x(smp.Time), DbScale.Y(smp.Rssi, top, bottom)));
                    prev = smp;
                }
                segs.Add(seg);
                foreach (var sg in segs.Where(z => z.Count > 1))
                {
                    var pts = sg.ToArray();
                    using (var glow = new Pen(Theme.Alpha(c, 45), 7 * s) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLines(glow, pts);
                    using (var pen = new Pen(c, 2.2f * s) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLines(pen, pts);
                }
                var last = kv.Value[kv.Value.Count - 1];
                float lx = x(last.Time), ly = DbScale.Y(last.Rssi, top, bottom);
                using (var b = new SolidBrush(Theme.Alpha(c, 70))) g.FillEllipse(b, lx - 7 * s, ly - 7 * s, 14 * s, 14 * s);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, lx - 3.5f * s, ly - 3.5f * s, 7 * s, 7 * s);
            }
            g.Restore(st);
        }
    }
}
