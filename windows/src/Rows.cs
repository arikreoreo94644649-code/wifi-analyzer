using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace WifiAnalyzer
{
    public static class Rows
    {
        public const string PingTag = "__ping__";

        static string Ok(bool b) { return b ? "✓ 対応" : "✗ 非対応"; }

        public static bool SameDevice(string a, string b)
        {
            var pa = a.Split(':');
            var pb = b.Split(':');
            if (pa.Length != 6 || pb.Length != 6) return false;
            bool mid = true, head = true;
            for (int i = 1; i < 5; i++) if (pa[i] != pb[i]) mid = false;
            for (int i = 0; i < 5; i++) if (pa[i] != pb[i]) head = false;
            return mid || head;
        }

        public static List<PropRow> Detail(AccessPoint ap, Scanner sc, bool live)
        {
            var rows = new List<PropRow>();
            var d = ap.Details;
            Action<string, string, string> add = (g, k, v) => rows.Add(new PropRow(g, k, v));
            Action<string, string, string> warn = (g, k, v) => rows.Add(new PropRow(g, k, v, true));

            string G = "基本情報";
            if (!live) warn(G, "状態", "現在は検出されていません（最後の値）");
            add(G, "SSID", ap.Hidden ? "(非公開)" : ap.Ssid);
            add(G, "BSSID", ap.Bssid.ToUpper());
            bool guess;
            string vendor = OuiDb.Vendor(ap.Bssid, out guess);
            add(G, "メーカー", vendor == null ? (OuiDb.IsLocal(ap.Bssid) ? "不明（ローカル管理アドレス）" : "不明") : guess ? vendor + "（推定）" : vendor);
            if (OuiDb.IsLocal(ap.Bssid)) add(G, "補足", "ローカル管理アドレス：ゲスト SSID やメッシュなど 1 台で複数の電波を出している可能性");
            add(G, "周波数", ap.Frequency + " MHz (" + ap.Band.Label() + ")");
            add(G, "チャンネル", ap.Channel + (d.HtSecondary != null && ap.Band != Band.B6 ? " / 副チャンネル " + d.HtSecondary : ""));
            if (ap.WidthMhz > 20) add(G, "中心チャンネル", "CH " + ap.CenterChannel + " (" + ap.CenterFrequency + " MHz)");
            add(G, "チャンネル幅", ap.WidthMhz + " MHz");
            if (d.CountryCode != null) add(G, "国コード", d.CountryCode + (d.CountryEnv != null ? " (" + d.CountryEnv + ")" : ""));
            add(G, "ビーコン間隔", ap.BeaconPeriod + " TU (" + (ap.BeaconPeriod * 1.024).ToString("0.#") + " ms)");
            DateTime fs;
            if (sc.FirstSeen.TryGetValue(ap.Bssid, out fs)) add(G, "初回検出", fs.ToString("HH:mm:ss"));
            if (ap.AgeSec >= 0) add(G, "最終受信", ap.AgeSec.ToString("0") + " 秒前");

            G = "電波";
            add(G, "現在の強さ", ap.Rssi + " dBm (" + Util.SignalLabel(ap.Rssi) + "・" + ap.Quality + "%)");
            add(G, "Windows のリンク品質", ap.LinkQuality + "%");
            List<Sample> hist;
            sc.History.TryGetValue(ap.Bssid, out hist);
            var st = SignalStats.Of(hist);
            if (st != null)
            {
                add(G, "平均", st.Avg.ToString("0.0") + " dBm");
                add(G, "最小 / 最大", st.Min + " / " + st.Max + " dBm");
                if (st.Sd >= 5) warn(G, "ばらつき", "±" + st.Sd.ToString("0.0") + " dB（変動が大きく不安定）");
                else add(G, "ばらつき", "±" + st.Sd.ToString("0.0") + " dB (標準偏差)");
                add(G, "測定回数", st.N + " 回 (過去 3 分)");
            }
            add(G, "推定距離", "約 " + ap.DistanceMeters.ToString("0.0") + " m（障害物なしの目安）");
            if (d.PowerConstraint.HasValue) add(G, "送信電力制限", d.PowerConstraint + " dB");
            if (d.TpcTxPower.HasValue) add(G, "AP 送信電力", d.TpcTxPower + " dBm");
            foreach (var p in d.CountryPower) add(G, "国の上限電力", p);

            G = "速度・性能";
            string desc;
            double rate = PhyRate.Max(ap, out desc);
            add(G, "理論最大速度", rate.ToString("0") + " Mbps (" + desc + ")");
            add(G, "実効速度の目安", (rate * 0.3).ToString("0") + "〜" + (rate * 0.6).ToString("0") + " Mbps");
            add(G, "規格", ap.Standard + " / 検出 PHY: " + Util.PhyName(ap.PhyType));
            add(G, "空間ストリーム", d.Streams + " (" + d.Streams + "x" + d.Streams + " MIMO)");
            var stds = new List<string> { "a/b/g" };
            if (d.Ht) stds.Add("n");
            if (d.Vht) stds.Add("ac");
            if (d.He) stds.Add("ax");
            if (d.Eht) stds.Add("be");
            add(G, "対応規格", string.Join(" / ", stds.ToArray()));
            if (d.Vht || d.He) add(G, "160 MHz", Ok(d.Vht160 || d.He160));
            if (d.Eht) add(G, "320 MHz", Ok(d.Eht320));
            add(G, "ビームフォーミング", d.HeMuBf || d.VhtMuBf ? "✓ MU-MIMO 対応" : d.HeSuBf || d.VhtSuBf ? "✓ SU のみ" : "✗ 非対応");
            if (d.Ht)
            {
                add(G, "ショート GI", Ok(d.HtSgi || d.VhtSgi));
                add(G, "LDPC / STBC", (d.HtLdpc || d.VhtLdpc ? "✓" : "✗") + " / " + (d.HtStbc ? "✓" : "✗"));
            }
            if (d.He)
            {
                add(G, "OFDMA", Ok(d.HeOfdma));
                add(G, "TWT (省電力)", Ok(d.TwtResponder));
                add(G, "BSS カラー", d.BssColor.HasValue ? d.BssColor.ToString() : "無効");
            }
            if (d.Mlo) add(G, "MLO (Wi-Fi 7)", "✓ 対応");
            if (d.DtimPeriod.HasValue) add(G, "DTIM 間隔", d.DtimPeriod.ToString());
            if (d.Rates.Count > 0) add(G, "対応レート", string.Join(", ", d.Rates.ToArray()) + " Mbps");
            if (d.BasicRates.Count > 0) add(G, "必須レート", string.Join(", ", d.BasicRates.ToArray()) + " Mbps");
            if (d.BasicRates.Contains("1") || d.BasicRates.Contains("2"))
                warn(G, "注意", "古い 802.11b 速度が必須になっており 2.4GHz の効率が落ちています");

            if (d.StationCount.HasValue)
            {
                G = "混雑度 (BSS Load)";
                add(G, "接続端末数", d.StationCount + " 台");
                int u = d.ChannelUtil ?? 0;
                rows.Add(new PropRow(G, "チャンネル使用率", u + "%  " + new string('■', u / 10) + new string('□', 10 - u / 10), u >= 50));
                if (d.AdmissionCapacity.HasValue) add(G, "空き容量", (d.AdmissionCapacity.Value * 32 / 1000) + " ms/秒");
            }

            G = "セキュリティ";
            add(G, "方式", ap.Security);
            if (d.Rsn != null)
            {
                var r = d.Rsn;
                add(G, "認証方式", r.Akm.Count > 0 ? string.Join(", ", r.Akm.ToArray()) : "-");
                add(G, "暗号 (個別)", r.Pairwise.Count > 0 ? string.Join(", ", r.Pairwise.ToArray()) : "-");
                add(G, "暗号 (グループ)", r.Group ?? "-");
                if (r.GroupMgmt != null) add(G, "管理フレーム暗号", r.GroupMgmt);
                add(G, "PMF (管理フレーム保護)", r.Mfpr ? "✓ 必須" : r.Mfpc ? "△ 任意" : "✗ なし");
                if (d.H2eOnly) add(G, "SAE H2E", "✓ 必須");
                if (r.Pairwise.Contains("TKIP") || r.Group == "TKIP" || d.Wpa1Ciphers.Contains("TKIP"))
                    add(G, "補足", "旧方式の TKIP が含まれています（AES のみの設定が推奨されています）");
            }
            if (d.Wpa1) add(G, "補足", "旧方式の WPA (WPA1) も併用されています");
            if (ap.Security == "オープン") add(G, "補足", "暗号化されていないネットワークです");
            if (ap.Security == "WEP") add(G, "補足", "WEP は古い方式です。WPA2 以降の利用が推奨されています");
            if (d.Wps != null)
            {
                var w = d.Wps;
                add(G, "WPS", (w.State ?? "有効") + (w.Version != null ? " · v" + w.Version : ""));
                if (w.ConfigMethods != null) add(G, "WPS 方式", w.ConfigMethods);
                if (w.Locked.HasValue) add(G, "WPS ロック", w.Locked.Value ? "ロック中" : "解除");
            }

            G = "ローミング・拡張機能";
            add(G, "802.11k (近隣報告)", Ok(d.Dot11k));
            add(G, "802.11v (BSS 遷移)", Ok(d.Dot11v));
            add(G, "802.11r (高速ローミング)", Ok(d.Dot11r) + (d.Mdid != null ? " · MDID " + d.Mdid : ""));
            add(G, "WMM (QoS)", Ok(d.Wmm));
            add(G, "MBO / Agile", Ok(d.Mbo));
            add(G, "測距 (11mc FTM)", Ok(d.FtmResponder));
            add(G, "Passpoint", Ok(d.Passpoint));
            if (d.Interworking)
            {
                add(G, "Interworking", d.AccessNetworkType ?? "対応");
                if (d.InternetAvailable.HasValue) add(G, "インターネット", d.InternetAvailable.Value ? "利用可と申告" : "不明");
            }
            if (d.OweTransition) add(G, "OWE 移行モード", "✓");
            if (d.Rnr) add(G, "近隣 AP 情報 (RNR)", "✓ あり（6GHz 等の同居 AP を案内）");
            if (d.MultipleBssid) add(G, "Multiple BSSID", "✓");

            if (d.Wps != null && (d.Wps.Manufacturer != null || d.Wps.Model != null || d.Wps.DeviceName != null))
            {
                G = "機器情報 (WPS より)";
                if (d.Wps.Manufacturer != null) add(G, "製造元", d.Wps.Manufacturer);
                if (d.Wps.Model != null) add(G, "モデル名", d.Wps.Model);
                if (d.Wps.ModelNumber != null) add(G, "型番", d.Wps.ModelNumber);
                if (d.Wps.DeviceName != null) add(G, "機器名", d.Wps.DeviceName);
                if (d.Wps.DeviceType != null) add(G, "機器種別", d.Wps.DeviceType);
            }

            var sib = sc.Aps.Where(a => a.Bssid != ap.Bssid && SameDevice(a.Bssid, ap.Bssid)).ToList();
            if (sib.Count > 0)
            {
                G = "同じ機器と思われる電波 (クリックで開く)";
                foreach (var s in sib)
                    rows.Add(new PropRow(G, s.DisplayName, s.Band.Label() + " · CH " + s.Channel + " · " + s.Rssi + " dBm · " + s.Bssid.ToUpper()) { Tag = s.Bssid });
            }

            if (d.VendorOuis.Count > 0)
            {
                G = "ベンダー固有情報 (無線チップの手がかり)";
                foreach (var o in d.VendorOuis)
                    add(G, string.Join(":", Enumerable.Range(0, 3).Select(i => o.Substring(i * 2, 2)).ToArray()), OuiDb.LookupOui(o) ?? "不明");
            }
            return rows;
        }

        public static NetworkInterface WifiInterface(Guid g)
        {
            string id = g.ToString("B");
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .FirstOrDefault(n => string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception) { return null; }
        }

        public static List<PropRow> Connection(Scanner sc, string pingText)
        {
            var rows = new List<PropRow>();
            Action<string, string, string> add = (g, k, v) => rows.Add(new PropRow(g, k, v));
            var c = sc.Connection;
            AccessPoint ap = null;
            string G = "接続";
            if (c == null) add(G, "状態", "Wi-Fi に接続されていません");
            else
            {
                ap = sc.Aps.FirstOrDefault(a => a.Bssid == c.Bssid);
                add(G, "SSID", c.Ssid);
                add(G, "プロファイル", c.Profile);
                rows.Add(new PropRow(G, "BSSID", c.Bssid.ToUpper() + "  (クリックで AP 詳細)") { Tag = ap != null ? ap.Bssid : null });
                bool guess;
                string v = OuiDb.Vendor(c.Bssid, out guess);
                if (v != null) add(G, "AP メーカー", v + (guess ? "（推定）" : ""));
                if (c.Rssi.HasValue) add(G, "信号", c.Rssi + " dBm (" + Util.SignalLabel(c.Rssi.Value) + ")");
                add(G, "信号品質 (Windows)", c.SignalQuality + "%");
                add(G, "物理層", Util.PhyName(c.PhyType));
                if (ap != null)
                {
                    add(G, "周波数", ap.Frequency + " MHz · CH " + ap.Channel + " · " + ap.Band.Label() + " · " + ap.WidthMhz + " MHz 幅");
                    string desc;
                    add(G, "AP の理論最大", PhyRate.Max(ap, out desc).ToString("0") + " Mbps (" + desc + ")");
                }
                else if (c.Channel > 0) add(G, "チャンネル", c.Channel.ToString());
                add(G, "受信リンク速度", (c.RxKbps / 1000.0).ToString("0.#") + " Mbps");
                add(G, "送信リンク速度", (c.TxKbps / 1000.0).ToString("0.#") + " Mbps");
                add(G, "認証", Util.AuthName(c.Auth));
                add(G, "暗号", Util.CipherName(c.Cipher));
                add(G, "802.1X", c.OneX ? "有効" : "無効");
                add(G, "接続モード", c.Mode);
                if (ap != null) add(G, "推定距離", "約 " + ap.DistanceMeters.ToString("0.0") + " m");
            }

            var ni = WifiInterface(sc.InterfaceGuid);
            if (ni != null)
            {
                G = "ネットワーク (IP)";
                try
                {
                    var ip = ni.GetIPProperties();
                    foreach (var u in ip.UnicastAddresses)
                    {
                        if (u.Address.AddressFamily == AddressFamily.InterNetwork)
                            add(G, "IPv4", u.Address + "/" + u.PrefixLength);
                    }
                    foreach (var u in ip.UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetworkV6) continue;
                        string a = u.Address.ToString().Split('%')[0];
                        string kind = u.Address.IsIPv6LinkLocal ? "リンクローカル" :
                            a.StartsWith("fd") || a.StartsWith("fc") ? "ULA" :
                            u.SuffixOrigin == SuffixOrigin.Random ? "一時 (プライバシー)" : "グローバル";
                        add(G, "IPv6 (" + kind + ")", a + "/" + u.PrefixLength);
                    }
                    foreach (var gw in ip.GatewayAddresses) add(G, "ゲートウェイ", gw.Address.ToString().Split('%')[0]);
                    rows.Add(new PropRow(G, "ゲートウェイ応答", (pingText ?? "未測定") + "  (クリックで測定)") { Tag = PingTag });
                    if (ip.DnsAddresses.Count > 0)
                        add(G, "DNS サーバー", string.Join(", ", ip.DnsAddresses.Select(a => a.ToString().Split('%')[0]).ToArray()));
                    if (!string.IsNullOrEmpty(ip.DnsSuffix)) add(G, "DNS サフィックス", ip.DnsSuffix);
                    try
                    {
                        var v4 = ip.GetIPv4Properties();
                        if (v4 != null)
                        {
                            add(G, "DHCP", v4.IsDhcpEnabled ? "有効" : "無効 (固定 IP)");
                            add(G, "MTU", v4.Mtu.ToString());
                        }
                    }
                    catch (Exception) { }
                    if (ip.DhcpServerAddresses.Count > 0)
                        add(G, "DHCP サーバー", string.Join(", ", ip.DhcpServerAddresses.Select(a => a.ToString()).ToArray()));
                    var stat = ni.GetIPStatistics();
                    add(G, "受信量 / 送信量", Bytes(stat.BytesReceived) + " / " + Bytes(stat.BytesSent));
                }
                catch (Exception) { }

                G = "アダプター";
                add(G, "名前", ni.Name + " — " + ni.Description);
                var mac = ni.GetPhysicalAddress().GetAddressBytes();
                if (mac.Length == 6)
                {
                    string m = Util.FormatMac(mac).ToUpper();
                    add(G, "MAC アドレス", m + ((mac[0] & 2) != 0 ? " (ランダム化)" : " (固有)"));
                }
                add(G, "状態", ni.OperationalStatus == OperationalStatus.Up ? "接続中" : ni.OperationalStatus == OperationalStatus.Down ? "切断" : ni.OperationalStatus.ToString());
            }
            else add("アダプター", "名前", sc.AdapterName);

            var phys = sc.SupportedPhys();
            if (phys.Count > 0)
            {
                G = "アダプター";
                add(G, "対応規格", string.Join(", ", phys.OrderBy(p => p).Select(Util.PhyName).ToArray()));
                add(G, "5 GHz", Ok(phys.Contains(4) || phys.Contains(8) || phys.Contains(10) || phys.Contains(11)));
                add(G, "Wi-Fi 6 (ax)", Ok(phys.Contains(10)));
                add(G, "Wi-Fi 7 (be)", Ok(phys.Contains(11)));
            }
            var auth = sc.SupportedAuth().Where(a => a > 0 && a < 0x80000000L).ToList();
            if (auth.Count > 0)
            {
                add("アダプター", "対応認証方式", string.Join(", ", auth.OrderBy(a => a).Select(Util.AuthName).ToArray()));
                add("アダプター", "WPA3 (SAE)", Ok(auth.Contains(9)));
                add("アダプター", "OWE", Ok(auth.Contains(10)));
            }
            var mfp = sc.MfpCapable();
            if (mfp.HasValue) add("アダプター", "PMF (802.11w)", Ok(mfp.Value));

            G = "周辺の状況";
            var aps = sc.Aps;
            add(G, "検出数", aps.Count + " 件");
            add(G, "2.4 / 5 / 6 GHz", aps.Count(a => a.Band == Band.B24) + " / " + aps.Count(a => a.Band == Band.B5) + " / " + aps.Count(a => a.Band == Band.B6) + " 件");
            add(G, "非公開 SSID", aps.Count(a => a.Hidden) + " 件");
            int insecure = aps.Count(a => a.IsInsecure);
            add(G, "暗号化なし / WEP", insecure + " 件");
            add(G, "Wi-Fi 6 以上", aps.Count(a => a.Standard != null && (a.Standard.Contains("Wi-Fi 6") || a.Standard.Contains("Wi-Fi 7"))) + " 件");
            return rows;
        }

        static string Bytes(long b)
        {
            if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("0.00") + " GB";
            if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("0.0") + " MB";
            return (b / 1024.0).ToString("0") + " KB";
        }
    }
}
