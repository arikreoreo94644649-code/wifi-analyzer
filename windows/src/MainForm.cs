using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WifiAnalyzer
{
    /// <summary>角丸カード（中に 1 つのコントロールを入れる）</summary>
    public class CardPanel : Panel
    {
        public CardPanel(Control inner, int pad)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Padding = new Padding(pad);
            inner.Dock = DockStyle.Fill;
            Controls.Add(inner);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            float s = DeviceDpi / 96f;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.FillRound(g, Theme.Surface, r, 14 * s);
            Theme.DrawRound(g, Theme.Border, r, 14 * s, 1);
        }
    }

    /// <summary>ページ見出し（右側にボタン）</summary>
    public class PageHeader : Canvas
    {
        public string Title = "", Sub = "";

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = Width;
            foreach (Control c in Controls.Cast<Control>().Reverse())
            {
                x -= c.Width;
                c.Location = new Point(x, (Height - c.Height) / 2);
                x -= (int)(10 * S);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            float s = S;
            Theme.Str(g, Title, Theme.UiBold(17f), Theme.Text, new RectangleF(0, 2 * s, Width * 0.6f, 34 * s));
            Theme.Str(g, Sub, Theme.Ui(9.5f), Theme.Muted, new RectangleF(1 * s, 36 * s, Width * 0.6f, 22 * s));
        }
    }

    /// <summary>接続中ネットワークの要約カード</summary>
    public class ConnCard : Canvas
    {
        public ConnectionInfo Conn;
        public AccessPoint Ap;

        public ConnCard() { BackColor = Theme.Surface; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            float s = S, x = 18 * s, w = Width - 36 * s;
            if (Conn == null)
            {
                Theme.Str(g, "Wi-Fi に接続されていません", Theme.UiBold(11f), Theme.Muted, new RectangleF(x, 0, w, 40 * s), StringAlignment.Center, StringAlignment.Center);
                Theme.Str(g, "周囲の電波のスキャンは引き続き行われます", Theme.Ui(8.5f), Theme.Faint, new RectangleF(x, 34 * s, w, 24 * s), StringAlignment.Center, StringAlignment.Center);
                return;
            }
            Theme.Str(g, Conn.Ssid, Theme.UiBold(15f), Theme.Text, new RectangleF(x, 0, w, 32 * s), StringAlignment.Center, StringAlignment.Center);
            Theme.Str(g, Conn.Bssid.ToUpper(), Theme.Num(9f), Theme.Muted, new RectangleF(x, 30 * s, w, 20 * s), StringAlignment.Center, StringAlignment.Center);

            var pills = new List<KeyValuePair<string, Color>>();
            if (Ap != null)
            {
                pills.Add(new KeyValuePair<string, Color>(Ap.Band.Label(), Theme.BandColor(Ap.Band)));
                pills.Add(new KeyValuePair<string, Color>("CH " + Ap.Channel, Theme.Text));
                pills.Add(new KeyValuePair<string, Color>(Ap.WidthMhz + " MHz", Theme.Muted));
            }
            pills.Add(new KeyValuePair<string, Color>(Util.AuthName(Conn.Auth), Conn.Auth == 1 ? Theme.Bad : Theme.Good));
            float total = 0;
            foreach (var p in pills) total += g.MeasureString(p.Key, Theme.UiBold(7.5f), PointF.Empty, StringFormat.GenericTypographic).Width + 20 * s;
            float px = Math.Max(x, (Width - total) / 2), py = 58 * s;
            foreach (var p in pills)
            {
                float pw = g.MeasureString(p.Key, Theme.UiBold(7.5f), PointF.Empty, StringFormat.GenericTypographic).Width + 20 * s;
                if (px + pw > Width - x) { px = x; py += 26 * s; }
                Theme.Pill(g, p.Key, Theme.UiBold(7.5f), px, py, p.Value, s);
                px += pw;
            }

            float by = py + 40 * s, bw = (w - 12 * s) / 2;
            Stat(g, new RectangleF(x, by, bw, 64 * s), "受信", (Conn.RxKbps / 1000.0).ToString("0"), "Mbps", Theme.Accent);
            Stat(g, new RectangleF(x + bw + 12 * s, by, bw, 64 * s), "送信", (Conn.TxKbps / 1000.0).ToString("0"), "Mbps", Theme.Accent2);
            Theme.Str(g, Util.PhyName(Conn.PhyType), Theme.Ui(9f), Theme.Muted, new RectangleF(x, by + 74 * s, w, 22 * s), StringAlignment.Center, StringAlignment.Center);
        }

        void Stat(Graphics g, RectangleF r, string label, string value, string unit, Color c)
        {
            float s = S;
            Theme.FillRound(g, Theme.Surface2, r, 12 * s);
            Theme.Str(g, label, Theme.Ui(8.5f), Theme.Muted, new RectangleF(r.X + 12 * s, r.Y + 6 * s, r.Width - 20 * s, 18 * s));
            Theme.Str(g, value, Theme.NumBold(17f), c, new RectangleF(r.X + 12 * s, r.Y + 24 * s, r.Width - 20 * s, 34 * s));
            float vw = g.MeasureString(value, Theme.NumBold(17f)).Width;
            Theme.Str(g, unit, Theme.Num(8.5f), Theme.Muted, new RectangleF(r.X + 10 * s + vw, r.Y + 34 * s, 50 * s, 20 * s));
        }
    }

    public class MainForm : Form
    {
        readonly Scanner scanner = new Scanner();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        int tick;
        readonly float S;

        SideNav nav;
        PageHeader header;
        KpiStrip kpis;
        Banner banner;
        Panel[] pages;
        FlatButton pauseBtn;

        Segmented listBand;
        SearchBox search;
        ApTable table;

        Segmented chBand;
        ChannelGraph chGraph;
        LegendView chLegend;

        Segmented hBand;
        TimeGraph tGraph;
        LegendView hLegend;
        readonly HashSet<string> hidden = new HashSet<string>();

        Segmented rBand;
        RatingView rating;

        Gauge gauge;
        ConnCard connCard;
        PropertyView connProps;
        string pingText;
        int pinging;

        readonly List<DetailForm> details = new List<DetailForm>();
        public int StartTab;
        public bool StartDetail;

        static readonly string[] titles = { "アクセスポイント一覧", "チャンネルマップ", "信号の推移", "チャンネル評価", "接続とアダプター" };
        static readonly string[] subs =
        {
            "周囲の Wi-Fi をリアルタイムで解析しています。ダブルクリックで詳細を表示",
            "電波の重なり具合。マウスを乗せると強調、ホイール / ドラッグで横スクロール、クリックで詳細",
            "過去 3 分間の信号強度の変化。右の一覧をクリックで表示を切り替え",
            "重なっている電波の強さから、空いているチャンネルを提案します",
            "接続中のネットワークと、この PC の Wi-Fi アダプターの機能",
        };

        int Px(float v) { return (int)Math.Round(v * S); }

        public MainForm()
        {
            Text = "Yukue Wi-Fi Analyzer";
            Font = Theme.Ui(9.5f);
            using (var g = CreateGraphics()) S = g.DpiX / 96f;
            var wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Px(1360), wa.Width - Px(30)), Math.Min(Px(860), wa.Height - Px(30)));
            MinimumSize = new Size(Px(980), Px(600));
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Icon = MakeIcon();

            BuildUi();

            OuiDb.Init();
            if (!scanner.Init()) ShowBanner(scanner.Error, false);
            timer.Interval = 1000;
            timer.Tick += (s, e) => OnTick();
            Shown += (s, e) =>
            {
                DoRefresh();
                scanner.TriggerScan();
                timer.Start();
                if (StartTab > 0 && StartTab < pages.Length) nav.Selected = StartTab;
                if (StartDetail && scanner.Aps.Count > 0) OpenDetail(scanner.Aps[0].Bssid);
            };
            FormClosed += (s, e) => { timer.Stop(); scanner.Dispose(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitle(this);
        }

        public static Icon MakeIcon()
        {
            var bmp = new Bitmap(64, 64);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var lg = new LinearGradientBrush(new Rectangle(0, 0, 64, 64), Theme.Accent, Theme.Accent2, 45f))
                using (var p = Theme.Round(new RectangleF(2, 2, 60, 60), 16)) g.FillPath(lg, p);
                using (var p = new Pen(Theme.OnAccent, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(p, 12, 18, 40, 40, 225, 90);
                    g.DrawArc(p, 20, 26, 24, 24, 225, 90);
                }
                using (var b = new SolidBrush(Theme.OnAccent)) g.FillEllipse(b, 28, 41, 8, 8);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        // ───────────────────────── レイアウト ─────────────────────────

        static void Stack(Control parent, Control fill, params Control[] edgesOuterFirst)
        {
            if (fill != null) { fill.Dock = DockStyle.Fill; parent.Controls.Add(fill); }
            foreach (var c in edgesOuterFirst.Reverse()) parent.Controls.Add(c);
            if (fill != null) fill.BringToFront();
        }

        Panel Spacer(DockStyle d, int px)
        {
            var p = new Panel { Dock = d, BackColor = Theme.Bg };
            if (d == DockStyle.Top || d == DockStyle.Bottom) p.Height = Px(px); else p.Width = Px(px);
            return p;
        }

        FlowLayoutPanel Toolbar(params Control[] items)
        {
            var p = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(50), BackColor = Theme.Bg, WrapContents = false, Padding = new Padding(0, 0, 0, Px(8)) };
            foreach (var c in items)
            {
                c.Margin = new Padding(0, c is Label ? Px(9) : 0, Px(12), 0);
                p.Controls.Add(c);
            }
            return p;
        }

        Label Hint(string t)
        {
            return new Label { Text = t, AutoSize = true, ForeColor = Theme.Faint, BackColor = Theme.Bg, Font = Theme.Ui(9f) };
        }

        Segmented BandSeg(bool all, bool six)
        {
            var opts = new List<string>();
            if (all) opts.Add("すべて");
            opts.Add("2.4 GHz");
            opts.Add("5 GHz");
            if (six) opts.Add("6 GHz");
            var sg = new Segmented(opts.ToArray());
            sg.FitWidth();
            return sg;
        }

        static Band? BandOf(Segmented sg)
        {
            switch (sg.Options[sg.Selected])
            {
                case "2.4 GHz": return Band.B24;
                case "5 GHz": return Band.B5;
                case "6 GHz": return Band.B6;
                default: return null;
            }
        }

        void BuildUi()
        {
            nav = new SideNav
            {
                Dock = DockStyle.Left,
                Width = Px(220),
                Labels = new[] { "一覧", "チャンネル", "信号の推移", "チャンネル評価", "接続・アダプター" },
                Icons = new[] { Theme.IcoList, Theme.IcoChart, Theme.IcoHistory, Theme.IcoStar, Theme.IcoNetwork },
            };
            nav.SelectedChanged += i => ShowPage(i);

            var main = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(Px(26), Px(18), Px(26), Px(22)) };

            pauseBtn = new FlatButton(Theme.IcoPause, "一時停止");
            pauseBtn.FitWidth();
            pauseBtn.Click += (s, e) => TogglePause();
            var scanBtn = new FlatButton(Theme.IcoRefresh, "今すぐスキャン") { Primary = true };
            scanBtn.FitWidth();
            scanBtn.Click += (s, e) => { scanner.TriggerScan(); tick = 0; };
            var csvBtn = new FlatButton(Theme.IcoSave, "CSV 保存");
            csvBtn.FitWidth();
            csvBtn.Click += (s, e) => ExportCsv();

            header = new PageHeader { Dock = DockStyle.Top, Height = Px(64) };
            header.Controls.Add(csvBtn);
            header.Controls.Add(pauseBtn);
            header.Controls.Add(scanBtn);

            kpis = new KpiStrip { Dock = DockStyle.Top, Height = Px(104) };

            banner = new Banner { Dock = DockStyle.Top, Height = Px(64), Visible = false };
            banner.ActionButton.Click += (s, e) => { try { Process.Start("ms-settings:privacy-location"); } catch (Exception) { } };

            var host = new Panel { BackColor = Theme.Bg };
            pages = new[] { BuildListPage(), BuildChannelPage(), BuildHistoryPage(), BuildRatingPage(), BuildConnectionPage() };
            foreach (var p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; host.Controls.Add(p); }

            Stack(main, host, header, Spacer(DockStyle.Top, 8), kpis, Spacer(DockStyle.Top, 16), banner);
            Controls.Add(main);
            Controls.Add(nav);
            main.BringToFront();
            ShowPage(0);
        }

        Panel BuildListPage()
        {
            var page = new Panel { BackColor = Theme.Bg };
            listBand = BandSeg(true, true);
            listBand.Changed += i => UpdateList();
            search = new SearchBox("SSID・BSSID・メーカーで検索") { Width = Px(300), Height = Px(34) };
            search.Box.TextChanged += (s, e) => UpdateList();
            table = new ApTable();
            table.Activate += OpenDetail;
            var menu = Theme.Menu();
            menu.Items.Add("詳細を開く", null, (s, e) => OpenDetail(table.Selected));
            menu.Items.Add("BSSID をコピー", null, (s, e) => { if (table.Selected != null) Clipboard.SetText(table.Selected.ToUpper()); });
            menu.Items.Add("SSID をコピー", null, (s, e) =>
            {
                var ap = scanner.Aps.FirstOrDefault(a => a.Bssid == table.Selected);
                if (ap != null && !ap.Hidden) Clipboard.SetText(ap.Ssid);
            });
            table.ContextMenuStrip = menu;
            Stack(page, new CardPanel(table, Px(8)), Toolbar(listBand, search, Hint("列見出しクリックで並べ替え · ↑↓ で移動 · Enter で詳細")));
            return page;
        }

        Panel BuildChannelPage()
        {
            var page = new Panel { BackColor = Theme.Bg };
            chBand = BandSeg(false, true);
            chBand.Changed += i => { chGraph.SetBand(BandOf(chBand) ?? Band.B24); UpdateChannel(); };
            chGraph = new ChannelGraph();
            chGraph.ApClicked += OpenDetail;
            chLegend = new LegendView { Title = "この帯域のアクセスポイント" };
            chLegend.Activate += OpenDetail;
            var legendCard = new CardPanel(chLegend, Px(8)) { Dock = DockStyle.Right, Width = Px(330) };
            Stack(page, new CardPanel(chGraph, Px(10)), Toolbar(chBand, Hint("強い電波ほど山が高く、幅は使用中のチャンネル幅を表します")), legendCard, Spacer(DockStyle.Right, 14));
            return page;
        }

        Panel BuildHistoryPage()
        {
            var page = new Panel { BackColor = Theme.Bg };
            hBand = BandSeg(true, true);
            hBand.Changed += i => UpdateHistory();
            var allBtn = new FlatButton(null, "すべて表示");
            allBtn.FitWidth();
            allBtn.Click += (s, e) => { hidden.Clear(); UpdateHistory(); };
            var topBtn = new FlatButton(null, "上位 5 件");
            topBtn.FitWidth();
            topBtn.Click += (s, e) => { hidden.Clear(); foreach (var k in OrderedHistory().Skip(5)) hidden.Add(k); UpdateHistory(); };
            var noneBtn = new FlatButton(null, "すべて隠す");
            noneBtn.FitWidth();
            noneBtn.Click += (s, e) => { foreach (var k in OrderedHistory()) hidden.Add(k); UpdateHistory(); };
            tGraph = new TimeGraph();
            hLegend = new LegendView { Title = "クリックで表示切替 · ダブルクリックで詳細", Toggleable = true };
            hLegend.Toggled += it => { if (it.On) hidden.Remove(it.Key); else hidden.Add(it.Key); UpdateHistoryGraph(); };
            hLegend.Activate += OpenDetail;
            var legendCard = new CardPanel(hLegend, Px(8)) { Dock = DockStyle.Right, Width = Px(350) };
            Stack(page, new CardPanel(tGraph, Px(10)), Toolbar(hBand, allBtn, topBtn, noneBtn), legendCard, Spacer(DockStyle.Right, 14));
            return page;
        }

        Panel BuildRatingPage()
        {
            var page = new Panel { BackColor = Theme.Bg };
            rBand = BandSeg(false, false);
            rBand.Changed += i => UpdateRating();
            rating = new RatingView();
            Stack(page, rating, Toolbar(rBand, Hint("干渉の強さ = 重なっている電波の合計。★が多いほど空いています")));
            return page;
        }

        Panel BuildConnectionPage()
        {
            var page = new Panel { BackColor = Theme.Bg };
            var left = new Panel { BackColor = Theme.Surface };
            gauge = new Gauge { Dock = DockStyle.Top, Height = Px(240), BackColor = Theme.Surface };
            connCard = new ConnCard { Dock = DockStyle.Fill };
            left.Controls.Add(connCard);
            left.Controls.Add(gauge);
            var leftCard = new CardPanel(left, Px(12)) { Dock = DockStyle.Left, Width = Px(320) };
            connProps = new PropertyView();
            connProps.RowActivated += tag => { if (tag == Rows.PingTag) StartPing(); else OpenDetail(tag); };
            Stack(page, connProps, leftCard, Spacer(DockStyle.Left, 16));
            return page;
        }

        void ShowPage(int i)
        {
            if (pages == null) return;
            for (int k = 0; k < pages.Length; k++) pages[k].Visible = k == i;
            header.Title = titles[i];
            header.Sub = subs[i];
            header.Invalidate();
            UpdateCurrentPage();
        }

        // ───────────────────────── 更新 ─────────────────────────

        void ShowBanner(string text, bool locationButton)
        {
            banner.Message = text;
            banner.ActionButton.Visible = locationButton;
            banner.Visible = true;
            banner.Invalidate();
        }

        void TogglePause()
        {
            bool paused = !pauseBtn.Active;
            pauseBtn.Active = paused;
            pauseBtn.Icon = paused ? Theme.IcoPlay : Theme.IcoPause;
            pauseBtn.Text = paused ? "再開" : "一時停止";
            pauseBtn.FitWidth();
            header.PerformLayout();
            nav.Live = !paused;
            nav.Invalidate();
        }

        void OnTick()
        {
            nav.Pulse = !nav.Pulse;
            nav.Invalidate();
            if (pauseBtn.Active) return;
            tick++;
            if (tick % 2 == 0) DoRefresh();
            if (tick % 8 == 0) scanner.TriggerScan();
        }

        void DoRefresh()
        {
            if (!scanner.Ready) return;
            scanner.Refresh();
            if (scanner.AccessDenied)
                ShowBanner("位置情報へのアクセスが許可されていないため、周囲の Wi-Fi を取得できません。[設定] → [プライバシーとセキュリティ] → [位置情報] で「デスクトップ アプリに位置情報へのアクセスを許可する」をオンにしてください。", true);
            else if (scanner.Error != null) ShowBanner(scanner.Error, false);
            else banner.Visible = false;

            nav.StatusLines = new[]
            {
                scanner.Aps.Count + " 件のアクセスポイント",
                "最終更新 " + scanner.LastUpdate.ToString("HH:mm:ss"),
                scanner.AdapterName,
            };
            nav.Invalidate();
            UpdateKpis();
            UpdateCurrentPage();
            foreach (var d in details.ToList())
            {
                if (d.IsDisposed) details.Remove(d);
                else d.UpdateFrom(scanner);
            }
        }

        void UpdateKpis()
        {
            var aps = scanner.Aps;
            var list = new List<Kpi>();
            list.Add(new Kpi
            {
                Icon = Theme.IcoWifi, Label = "検出したアクセスポイント", Value = aps.Count + " 件", Color = Theme.Accent,
                Sub = "2.4G " + aps.Count(a => a.Band == Band.B24) + "  ·  5G " + aps.Count(a => a.Band == Band.B5) + "  ·  6G " + aps.Count(a => a.Band == Band.B6),
            });
            var strong = aps.OrderByDescending(a => a.Rssi).FirstOrDefault();
            list.Add(new Kpi
            {
                Icon = Theme.IcoSignal, Label = "最も強い電波", Color = strong != null ? Util.SignalColor(strong.Rssi) : Theme.Muted,
                Value = strong != null ? strong.Rssi + " dBm" : "—", Sub = strong != null ? strong.DisplayName : "",
            });
            var c = scanner.Connection;
            AccessPoint cap = c == null ? null : aps.FirstOrDefault(a => a.Bssid == c.Bssid);
            list.Add(new Kpi
            {
                Icon = Theme.IcoLink, Label = "接続中のネットワーク", Color = c != null ? Theme.Good : Theme.Muted,
                Value = c != null ? c.Ssid : "未接続",
                Sub = c == null ? "スキャンのみ実行中" : (c.Rssi.HasValue ? c.Rssi + " dBm  ·  " : "") + (c.RxKbps / 1000) + " Mbps" + (cap != null ? "  ·  " + cap.Band.Label() : ""),
            });
            var r24 = ChannelScore.Best(ChannelScore.Score24(aps.Where(a => a.Band == Band.B24).ToList()).Where(x => x.Channel == 1 || x.Channel == 6 || x.Channel == 11));
            var r5 = ChannelScore.Best(ChannelScore.Score5(aps.Where(a => a.Band == Band.B5).ToList()).Where(x => ChannelScore.W52.Contains(x.Channel)));
            list.Add(new Kpi
            {
                Icon = Theme.IcoTarget, Label = "おすすめチャンネル", Color = Theme.Accent2,
                Value = (r24 != null ? r24.Channel.ToString() : "—") + "  /  " + (r5 != null ? r5.Channel.ToString() : "—"),
                Sub = "2.4 GHz  /  5 GHz (W52)",
            });
            int bad = aps.Count(a => a.IsInsecure);
            list.Add(new Kpi
            {
                Icon = Theme.IcoShield, Label = "暗号化なしのネットワーク", Color = bad > 0 ? Theme.Warn : Theme.Good,
                Value = bad + " 件", Sub = "オープン / WEP のネットワーク数",
            });
            kpis.Items = list;
            kpis.Invalidate();
        }

        void StartPing()
        {
            if (scanner.Connection == null) return;
            if (Interlocked.CompareExchange(ref pinging, 1, 0) != 0) return;
            var ni = Rows.WifiInterface(scanner.InterfaceGuid);
            var gw = ni == null ? null : ni.GetIPProperties().GatewayAddresses
                .Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
            if (gw == null) { pinging = 0; return; }
            pingText = "測定中…";
            UpdateConnection();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    using (var p = new Ping())
                    {
                        var times = new List<long>();
                        int lost = 0;
                        for (int i = 0; i < 3; i++)
                        {
                            var r = p.Send(gw, 1000);
                            if (r.Status == IPStatus.Success) times.Add(r.RoundtripTime); else lost++;
                        }
                        pingText = times.Count == 0 ? "応答なし" :
                            string.Format("平均 {0:0} ms (最小 {1} / 最大 {2} ms, 損失 {3}/3)", times.Average(), times.Min(), times.Max(), lost);
                    }
                }
                catch (Exception) { pingText = "測定できません"; }
                finally { pinging = 0; }
            });
        }

        void UpdateCurrentPage()
        {
            if (pages == null) return;
            if (pages[0].Visible) UpdateList();
            else if (pages[1].Visible) UpdateChannel();
            else if (pages[2].Visible) UpdateHistory();
            else if (pages[3].Visible) UpdateRating();
            else if (pages[4].Visible) UpdateConnection();
        }

        string ConnectedBssid { get { return scanner.Connection != null ? scanner.Connection.Bssid : null; } }

        List<AccessPoint> Filtered()
        {
            var b = BandOf(listBand);
            string q = search.Box.Text.Trim().ToLower();
            return scanner.Aps.Where(a => (b == null || a.Band == b) &&
                (q.Length == 0 || a.DisplayName.ToLower().Contains(q) || a.Bssid.Contains(q) || a.VendorText.ToLower().Contains(q))).ToList();
        }

        void UpdateList()
        {
            table.Connected = ConnectedBssid;
            table.SetItems(Filtered());
        }

        void UpdateChannel()
        {
            var b = BandOf(chBand) ?? Band.B24;
            var aps = scanner.Aps.Where(a => a.Band == b).ToList();
            chGraph.Aps = aps;
            chGraph.Connected = ConnectedBssid;
            chGraph.Invalidate();
            chLegend.Title = b.Label() + " のアクセスポイント (" + aps.Count + ")";
            chLegend.Items = aps.OrderByDescending(a => a.Rssi).Select(a => new LegendItem
            {
                Key = a.Bssid, Name = a.DisplayName, Color = Util.ApColor(a.Bssid),
                Sub = "CH " + a.Channel + (a.CenterChannel != a.Channel ? " (中心 " + a.CenterChannel + ")" : "") + " · " + a.WidthMhz + " MHz",
                Value = a.Rssi + " dBm", ValueColor = Util.SignalColor(a.Rssi),
            }).ToList();
            chLegend.Invalidate();
        }

        List<string> OrderedHistory()
        {
            var b = BandOf(hBand);
            return scanner.History
                .Where(kv => { AccessPoint ap; return b == null || (scanner.Known.TryGetValue(kv.Key, out ap) && ap.Band == b); })
                .OrderByDescending(kv => kv.Value.Count > 0 ? kv.Value[kv.Value.Count - 1].Rssi : -127)
                .Select(kv => kv.Key).ToList();
        }

        void UpdateHistoryGraph()
        {
            tGraph.Series = OrderedHistory().Where(k => !hidden.Contains(k)).ToDictionary(k => k, k => scanner.History[k].ToList());
            tGraph.Now = scanner.LastUpdate;
            tGraph.Invalidate();
        }

        void UpdateHistory()
        {
            UpdateHistoryGraph();
            hLegend.Items = OrderedHistory().Select(k =>
            {
                AccessPoint ap;
                scanner.Known.TryGetValue(k, out ap);
                var h = scanner.History[k];
                var st = SignalStats.Of(h);
                int last = h[h.Count - 1].Rssi;
                return new LegendItem
                {
                    Key = k, Name = ap != null ? ap.DisplayName : k, Color = Util.ApColor(k), On = !hidden.Contains(k),
                    Sub = (ap != null ? ap.Band.Label() + " CH " + ap.Channel + "  ·  " : "") + "平均 " + st.Avg.ToString("0") + " / ±" + st.Sd.ToString("0.0"),
                    Value = last + " dBm", ValueColor = Util.SignalColor(last),
                };
            }).ToList();
            hLegend.Invalidate();
        }

        void UpdateRating()
        {
            bool b24 = BandOf(rBand) == Band.B24;
            var band = b24 ? Band.B24 : Band.B5;
            var aps = scanner.Aps.Where(a => a.Band == band).ToList();
            var scores = b24 ? ChannelScore.Score24(aps) : ChannelScore.Score5(aps);
            int cur = -1;
            var conn = scanner.Connection;
            if (conn != null)
            {
                var ap = scanner.Aps.FirstOrDefault(a => a.Bssid == conn.Bssid);
                if (ap != null && ap.Band == band) cur = ap.Channel;
            }
            rating.Scores = scores;
            rating.Current = cur;
            rating.GroupHeaders = !b24;
            if (b24)
            {
                rating.Recommended = ChannelScore.Best(scores.Where(s => s.Channel == 1 || s.Channel == 6 || s.Channel == 11));
                rating.RecommendLabel = "おすすめ（重ならない 1 / 6 / 11 から）";
                rating.Best = ChannelScore.Best(scores);
            }
            else
            {
                rating.Recommended = ChannelScore.Best(scores.Where(s => ChannelScore.W52.Contains(s.Channel)));
                rating.RecommendLabel = "おすすめ（W52：レーダー停止なしで安定）";
                rating.Best = ChannelScore.Best(scores.Where(s => s.Group != "その他"));
            }
            rating.Invalidate();
        }

        void UpdateConnection()
        {
            var c = scanner.Connection;
            gauge.Rssi = c == null ? null : c.Rssi;
            connCard.Conn = c;
            connCard.Ap = c == null ? null : scanner.Aps.FirstOrDefault(a => a.Bssid == c.Bssid);
            connCard.Invalidate();
            connProps.SetRows(Rows.Connection(scanner, pingText));
        }

        // ───────────────────────── 詳細・CSV ─────────────────────────

        void OpenDetail(string bssid)
        {
            if (bssid == null) return;
            var existing = details.FirstOrDefault(d => !d.IsDisposed && d.Bssid == bssid);
            if (existing != null) { existing.Activate(); return; }
            var f = new DetailForm(bssid, OpenDetail);
            f.UpdateFrom(scanner);
            details.Add(f);
            f.Show(this);
        }

        void ExportCsv()
        {
            using (var dlg = new SaveFileDialog { Filter = "CSV ファイル (*.csv)|*.csv", FileName = "wifi_scan_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Func<object, string> q = v => "\"" + (v == null ? "" : v.ToString()).Replace("\"", "\"\"") + "\"";
                var sb = new StringBuilder();
                sb.AppendLine(string.Join(",", new[] { "SSID", "BSSID", "メーカー", "信号(dBm)", "品質(%)", "周波数(MHz)", "CH", "中心CH", "帯域", "幅(MHz)",
                    "規格", "セキュリティ", "認証方式", "暗号", "PMF", "MIMO", "理論最大(Mbps)", "接続数", "使用率(%)", "802.11k", "802.11v", "802.11r", "国" }.Select(q).ToArray()));
                foreach (var ap in Filtered().OrderByDescending(a => a.Rssi))
                {
                    var d = ap.Details;
                    var r = d.Rsn;
                    string desc;
                    sb.AppendLine(string.Join(",", new object[]
                    {
                        ap.Hidden ? "" : ap.Ssid, ap.Bssid.ToUpper(), ap.VendorText, ap.Rssi, ap.Quality, ap.Frequency, ap.Channel, ap.CenterChannel,
                        ap.Band.Label(), ap.WidthMhz, ap.Standard, ap.Security,
                        r != null ? string.Join(" / ", r.Akm.ToArray()) : "", r != null ? string.Join(" / ", r.Pairwise.ToArray()) : "",
                        r == null ? "" : r.Mfpr ? "必須" : r.Mfpc ? "任意" : "なし",
                        d.Streams + "x" + d.Streams, PhyRate.Max(ap, out desc).ToString("0"), d.StationCount, d.ChannelUtil,
                        d.Dot11k ? "○" : "", d.Dot11v ? "○" : "", d.Dot11r ? "○" : "", d.CountryCode,
                    }.Select(q).ToArray()));
                }
                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
            }
        }
    }

    // ───────────────────────── 詳細ウィンドウ ─────────────────────────

    public class DetailHeader : Canvas
    {
        public AccessPoint Ap;
        public bool Live = true, Connected;
        public readonly Gauge Gauge;

        public DetailHeader()
        {
            Gauge = new Gauge { BackColor = Theme.Bg };
            Controls.Add(Gauge);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int sz = Height - (int)(8 * S);
            Gauge.SetBounds(0, 0, sz, sz);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(BackColor);
            if (Ap == null) return;
            float s = S, x = Height + 10 * s, w = Width - x - 10 * s;
            Theme.Str(g, Ap.DisplayName, Theme.UiBold(18f), Ap.Hidden ? Theme.Muted : Theme.Text, new RectangleF(x, 12 * s, w, 40 * s));
            Theme.Str(g, Ap.Bssid.ToUpper() + "   " + Ap.VendorText, Theme.Num(9.5f), Theme.Muted, new RectangleF(x, 50 * s, w, 22 * s));
            float px = x, py = 82 * s;
            var pills = new List<KeyValuePair<string, Color>>();
            if (Connected) pills.Add(new KeyValuePair<string, Color>("● 接続中", Theme.Good));
            if (!Live) pills.Add(new KeyValuePair<string, Color>("現在は圏外", Theme.Bad));
            pills.Add(new KeyValuePair<string, Color>(Ap.Band.Label(), Theme.BandColor(Ap.Band)));
            pills.Add(new KeyValuePair<string, Color>("CH " + Ap.Channel, Theme.Text));
            pills.Add(new KeyValuePair<string, Color>(Ap.WidthMhz + " MHz", Theme.Muted));
            pills.Add(new KeyValuePair<string, Color>(Ap.Security, Theme.SecurityColor(Ap.Security)));
            pills.Add(new KeyValuePair<string, Color>(Ap.Standard ?? "", Ap.Standard != null && Ap.Standard.Contains("7") ? Theme.Accent2 : Theme.Accent));
            foreach (var p in pills)
            {
                float pw = Theme.Pill(g, p.Key, Theme.UiBold(8f), px, py, p.Value, s);
                px += pw + 6 * s;
                if (px > Width - 90 * s) { px = x; py += 28 * s; }
            }
            string desc;
            double rate = PhyRate.Max(Ap, out desc);
            Theme.Str(g, "理論最大 " + rate.ToString("0") + " Mbps  ·  " + Ap.Details.Streams + "x" + Ap.Details.Streams + " MIMO  ·  推定距離 約 " + Ap.DistanceMeters.ToString("0.0") + " m",
                Theme.Ui(9f), Theme.Muted, new RectangleF(x, py + 34 * s, w, 22 * s));
        }
    }

    public class DetailForm : Form
    {
        public readonly string Bssid;
        readonly DetailHeader head;
        readonly PropertyView props;
        readonly TextBox raw;
        readonly CardPanel rawCard;
        int rawCount = -1;

        public DetailForm(string bssid, Action<string> openOther)
        {
            Bssid = bssid;
            Font = Theme.Ui(9.5f);
            float S;
            using (var g = CreateGraphics()) S = g.DpiX / 96f;
            var wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min((int)(820 * S), wa.Width - 40), Math.Min((int)(860 * S), wa.Height - 40));
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            Icon = MainForm.MakeIcon();

            var main = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding((int)(22 * S), (int)(16 * S), (int)(22 * S), (int)(18 * S)) };
            head = new DetailHeader { Dock = DockStyle.Top, Height = (int)(170 * S) };

            var seg = new Segmented("詳細", "生データ (Information Element)");
            seg.FitWidth();
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = (int)(48 * S), BackColor = Theme.Bg };
            seg.Margin = new Padding(0);
            bar.Controls.Add(seg);

            props = new PropertyView { MaxColumns = 2 };
            props.RowActivated += openOther;
            raw = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = Theme.Mono(9.5f),
                BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.None,
            };
            raw.HandleCreated += (s, e) => Theme.DarkScrollbars(raw);
            rawCard = new CardPanel(raw, (int)(14 * S)) { Visible = false };
            var host = new Panel { BackColor = Theme.Bg };
            props.Dock = DockStyle.Fill;
            rawCard.Dock = DockStyle.Fill;
            host.Controls.Add(props);
            host.Controls.Add(rawCard);
            seg.Changed += i => { props.Visible = i == 0; rawCard.Visible = i == 1; };

            main.Controls.Add(host);
            main.Controls.Add(bar);
            main.Controls.Add(head);
            host.Dock = DockStyle.Fill;
            host.BringToFront();
            Controls.Add(main);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitle(this);
        }

        public void UpdateFrom(Scanner sc)
        {
            var ap = sc.Aps.FirstOrDefault(a => a.Bssid == Bssid);
            bool live = ap != null;
            if (ap == null) sc.Known.TryGetValue(Bssid, out ap);
            if (ap == null) { head.Gauge.Rssi = null; return; }

            Text = ap.DisplayName + " — " + ap.Bssid.ToUpper();
            head.Ap = ap;
            head.Live = live;
            head.Connected = sc.Connection != null && sc.Connection.Bssid == Bssid;
            head.Gauge.Rssi = ap.Rssi;
            head.Invalidate();
            props.SetRows(Rows.Detail(ap, sc, live));

            var d = ap.Details;
            if (d.Raw.Count != rawCount)
            {
                rawCount = d.Raw.Count;
                var sb = new StringBuilder();
                sb.AppendLine("ビーコン / プローブ応答に含まれる Information Element (" + d.Raw.Count + " 個)");
                sb.AppendLine();
                foreach (var ie in d.Raw)
                {
                    sb.AppendLine(string.Format("[{0}] {1}  ({2} バイト)", ie.Id == 255 ? "255/" + ie.Ext : ie.Id.ToString(), ie.Name, ie.Data.Length));
                    sb.AppendLine("    " + ie.Hex(512));
                    sb.AppendLine();
                }
                raw.Text = sb.ToString();
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var f = new MainForm();
            foreach (var a in args)
            {
                int t;
                if (a.StartsWith("--tab=") && int.TryParse(a.Substring(6), out t)) f.StartTab = t;
                if (a == "--detail") f.StartDetail = true;
            }
            Application.Run(f);
        }
    }
}
