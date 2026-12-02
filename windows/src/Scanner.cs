using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WifiAnalyzer
{
    static class Native
    {
        [DllImport("wlanapi.dll")]
        public static extern int WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

        [DllImport("wlanapi.dll")]
        public static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        public static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);

        [DllImport("wlanapi.dll")]
        public static extern int WlanScan(IntPtr handle, ref Guid iface, IntPtr ssid, IntPtr ieData, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        public static extern int WlanGetNetworkBssList(IntPtr handle, ref Guid iface, IntPtr ssid, int bssType,
            bool securityEnabled, IntPtr reserved, out IntPtr list);

        [DllImport("wlanapi.dll")]
        public static extern int WlanQueryInterface(IntPtr handle, ref Guid iface, int opcode, IntPtr reserved,
            out int dataSize, out IntPtr data, out int valueType);

        [DllImport("wlanapi.dll")]
        public static extern int WlanGetInterfaceCapability(IntPtr handle, ref Guid iface, IntPtr reserved, out IntPtr cap);

        [DllImport("wlanapi.dll")]
        public static extern void WlanFreeMemory(IntPtr p);

        public const int ERROR_ACCESS_DENIED = 5;
        public const int OPCODE_CURRENT_CONNECTION = 7;
        public const int OPCODE_CHANNEL_NUMBER = 8;
        public const int OPCODE_AUTH_CIPHER_PAIRS = 9;
        public const int OPCODE_MFP_CAPABLE = 16;
        public const int OPCODE_RSSI = 0x10000102;
        public const int BSS_ENTRY_SIZE = 360;
    }

    public class ConnectionInfo
    {
        public string Profile, Ssid, Bssid, Mode;
        public int PhyType, SignalQuality, RxKbps, TxKbps, Auth, Cipher, Channel;
        public int? Rssi;
        public bool SecurityEnabled, OneX;
    }

    public class Scanner : IDisposable
    {
        IntPtr handle = IntPtr.Zero;
        Guid iface;
        public string AdapterName = "";
        public string Error;
        public bool AccessDenied;

        public List<AccessPoint> Aps = new List<AccessPoint>();
        public Dictionary<string, List<Sample>> History = new Dictionary<string, List<Sample>>();
        public Dictionary<string, AccessPoint> Known = new Dictionary<string, AccessPoint>();
        public Dictionary<string, DateTime> FirstSeen = new Dictionary<string, DateTime>();
        readonly Dictionary<string, long> lastTs = new Dictionary<string, long>();
        public ConnectionInfo Connection;
        public DateTime LastUpdate = DateTime.MinValue;

        public static readonly TimeSpan HistoryWindow = TimeSpan.FromMinutes(3);

        public Guid InterfaceGuid { get { return iface; } }
        public bool Ready { get { return handle != IntPtr.Zero; } }

        public bool Init()
        {
            uint ver;
            int r = Native.WlanOpenHandle(2, IntPtr.Zero, out ver, out handle);
            if (r != 0) { Error = "WLAN サービスを開けませんでした (エラー " + r + ")"; handle = IntPtr.Zero; return false; }
            IntPtr list;
            r = Native.WlanEnumInterfaces(handle, IntPtr.Zero, out list);
            if (r != 0) { Error = "Wi-Fi アダプターを取得できませんでした (エラー " + r + ")"; return false; }
            try
            {
                int n = Marshal.ReadInt32(list, 0);
                if (n == 0) { Error = "Wi-Fi アダプターが見つかりません"; return false; }
                // 接続中のアダプターを優先
                int pick = 0;
                for (int i = 0; i < n; i++)
                {
                    IntPtr item = IntPtr.Add(list, 8 + i * 532);
                    if (Marshal.ReadInt32(item, 528) == 1) { pick = i; break; }
                }
                IntPtr it = IntPtr.Add(list, 8 + pick * 532);
                iface = (Guid)Marshal.PtrToStructure(it, typeof(Guid));
                AdapterName = Marshal.PtrToStringUni(IntPtr.Add(it, 16));
            }
            finally { Native.WlanFreeMemory(list); }
            return true;
        }

        public void TriggerScan()
        {
            if (!Ready) return;
            Native.WlanScan(handle, ref iface, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }

        static string DecodeSsid(byte[] b)
        {
            if (b.Length == 0 || b.All(x => x == 0)) return "";
            try
            {
                return new UTF8Encoding(false, true).GetString(b);
            }
            catch (Exception)
            {
                return Encoding.GetEncoding(932).GetString(b);
            }
        }

        public void Refresh()
        {
            if (!Ready) return;
            IntPtr list;
            int r = Native.WlanGetNetworkBssList(handle, ref iface, IntPtr.Zero, 3, false, IntPtr.Zero, out list);
            if (r == Native.ERROR_ACCESS_DENIED)
            {
                AccessDenied = true;
                Error = "位置情報へのアクセスが許可されていないため、周囲の Wi-Fi を取得できません。";
                return;
            }
            if (r != 0) { Error = "スキャン結果の取得に失敗しました (エラー " + r + ")"; return; }
            AccessDenied = false;
            Error = null;

            var now = DateTime.Now;
            var nowUtc = DateTime.UtcNow;
            var result = new List<AccessPoint>();
            try
            {
                int n = Marshal.ReadInt32(list, 4);
                for (int i = 0; i < n; i++)
                {
                    IntPtr e = IntPtr.Add(list, 8 + i * Native.BSS_ENTRY_SIZE);
                    int ssidLen = Math.Min(32, Marshal.ReadInt32(e, 0));
                    var ssid = new byte[Math.Max(0, ssidLen)];
                    if (ssidLen > 0) Marshal.Copy(IntPtr.Add(e, 4), ssid, 0, ssidLen);
                    var mac = new byte[6];
                    Marshal.Copy(IntPtr.Add(e, 40), mac, 0, 6);
                    int phy = Marshal.ReadInt32(e, 52);
                    int rssi = Marshal.ReadInt32(e, 56);
                    int lq = Marshal.ReadInt32(e, 60);
                    int beacon = Marshal.ReadInt16(e, 66) & 0xffff;
                    long hostTs = Marshal.ReadInt64(e, 80);
                    int cap = Marshal.ReadInt16(e, 88) & 0xffff;
                    int freq = Marshal.ReadInt32(e, 92) / 1000;
                    int ieOff = Marshal.ReadInt32(e, 352);
                    int ieSize = Marshal.ReadInt32(e, 356);
                    var ies = new byte[Math.Max(0, ieSize)];
                    if (ieSize > 0) Marshal.Copy(IntPtr.Add(e, ieOff), ies, 0, ieSize);

                    var d = IeParser.Parse(ies);
                    var band = Util.BandOf(freq);
                    int ch = Util.ChannelOf(freq);
                    int width, center;
                    IeParser.OperatingWidth(d, band, ch, out width, out center);

                    double age = -1;
                    try
                    {
                        var seen = DateTime.FromFileTimeUtc(hostTs);
                        double s = (nowUtc - seen).TotalSeconds;
                        if (s >= -5 && s < 86400) age = Math.Max(0, s);
                    }
                    catch (Exception) { }
                    if (age > 90) continue; // 古いキャッシュは除外

                    result.Add(new AccessPoint
                    {
                        Ssid = DecodeSsid(ssid),
                        Bssid = Util.FormatMac(mac),
                        Rssi = rssi,
                        LinkQuality = lq,
                        Frequency = freq,
                        Channel = ch,
                        CenterChannel = center,
                        CenterFrequency = Util.FreqOf(band, center),
                        WidthMhz = width,
                        Band = band,
                        PhyType = phy,
                        BeaconPeriod = beacon,
                        Privacy = (cap & 0x10) != 0,
                        Details = d,
                        Security = IeParser.SecurityOf(d, (cap & 0x10) != 0),
                        Standard = IeParser.StandardOf(d, phy, band),
                        AgeSec = age,
                        HostTs = hostTs,
                    });
                }
            }
            finally { Native.WlanFreeMemory(list); }

            Aps = result.OrderByDescending(a => a.Rssi).GroupBy(a => a.Bssid).Select(g => g.First()).ToList();
            LastUpdate = now;

            foreach (var ap in Aps)
            {
                if (!FirstSeen.ContainsKey(ap.Bssid)) FirstSeen[ap.Bssid] = now;
                List<Sample> h;
                if (!History.TryGetValue(ap.Bssid, out h)) { h = new List<Sample>(); History[ap.Bssid] = h; }
                // 同じビーコン (受信時刻が同じ) を重複して記録しない
                long prevTs;
                bool fresh = ap.HostTs == 0 || !lastTs.TryGetValue(ap.Bssid, out prevTs) || prevTs != ap.HostTs;
                lastTs[ap.Bssid] = ap.HostTs;
                if (fresh) h.Add(new Sample { Time = now, Rssi = ap.Rssi });
                Known[ap.Bssid] = ap;
            }
            foreach (var key in History.Keys.ToList())
            {
                var h = History[key];
                h.RemoveAll(s => now - s.Time > HistoryWindow);
                if (h.Count == 0) { History.Remove(key); Known.Remove(key); lastTs.Remove(key); }
            }

            RefreshConnection();
        }

        public void RefreshConnection()
        {
            Connection = null;
            int size, vt;
            IntPtr p;
            if (Native.WlanQueryInterface(handle, ref iface, Native.OPCODE_CURRENT_CONNECTION, IntPtr.Zero, out size, out p, out vt) != 0) return;
            try
            {
                if (Marshal.ReadInt32(p, 0) != 1) return; // wlan_interface_state_connected
                var c = new ConnectionInfo();
                int mode = Marshal.ReadInt32(p, 4);
                c.Mode = mode == 0 ? "プロファイル" : mode == 1 ? "一時プロファイル" : mode == 2 ? "自動 (安全)" : mode == 3 ? "自動 (非安全)" : "不明";
                c.Profile = Marshal.PtrToStringUni(IntPtr.Add(p, 8));
                int ssidLen = Math.Min(32, Marshal.ReadInt32(p, 520));
                var ssid = new byte[Math.Max(0, ssidLen)];
                if (ssidLen > 0) Marshal.Copy(IntPtr.Add(p, 524), ssid, 0, ssidLen);
                c.Ssid = DecodeSsid(ssid);
                var mac = new byte[6];
                Marshal.Copy(IntPtr.Add(p, 560), mac, 0, 6);
                c.Bssid = Util.FormatMac(mac);
                c.PhyType = Marshal.ReadInt32(p, 568);
                c.SignalQuality = Marshal.ReadInt32(p, 576);
                c.RxKbps = Marshal.ReadInt32(p, 580);
                c.TxKbps = Marshal.ReadInt32(p, 584);
                c.SecurityEnabled = Marshal.ReadInt32(p, 588) != 0;
                c.OneX = Marshal.ReadInt32(p, 592) != 0;
                c.Auth = Marshal.ReadInt32(p, 596);
                c.Cipher = Marshal.ReadInt32(p, 600);
                Connection = c;
            }
            finally { Native.WlanFreeMemory(p); }

            int? rssi = QueryInt(Native.OPCODE_RSSI);
            Connection.Rssi = rssi;
            int? ch = QueryInt(Native.OPCODE_CHANNEL_NUMBER);
            Connection.Channel = ch ?? 0;
        }

        int? QueryInt(int opcode)
        {
            int size, vt;
            IntPtr p;
            if (Native.WlanQueryInterface(handle, ref iface, opcode, IntPtr.Zero, out size, out p, out vt) != 0) return null;
            try { return size >= 4 ? (int?)Marshal.ReadInt32(p) : null; }
            finally { Native.WlanFreeMemory(p); }
        }

        /// <summary>アダプターが対応する PHY (規格) の一覧</summary>
        public List<int> SupportedPhys()
        {
            var res = new List<int>();
            if (!Ready) return res;
            IntPtr p;
            if (Native.WlanGetInterfaceCapability(handle, ref iface, IntPtr.Zero, out p) != 0) return res;
            try
            {
                int n = Math.Min(64, Marshal.ReadInt32(p, 16));
                for (int i = 0; i < n; i++) res.Add(Marshal.ReadInt32(p, 20 + i * 4));
            }
            finally { Native.WlanFreeMemory(p); }
            return res.Distinct().ToList();
        }

        /// <summary>アダプターが対応する認証方式</summary>
        public List<int> SupportedAuth()
        {
            var res = new List<int>();
            if (!Ready) return res;
            int size, vt;
            IntPtr p;
            if (Native.WlanQueryInterface(handle, ref iface, Native.OPCODE_AUTH_CIPHER_PAIRS, IntPtr.Zero, out size, out p, out vt) != 0) return res;
            try
            {
                int n = Marshal.ReadInt32(p, 0);
                for (int i = 0; i < n && 4 + i * 8 + 8 <= size; i++) res.Add(Marshal.ReadInt32(p, 4 + i * 8));
            }
            finally { Native.WlanFreeMemory(p); }
            return res.Distinct().ToList();
        }

        public bool? MfpCapable()
        {
            int? v = QueryInt(Native.OPCODE_MFP_CAPABLE);
            return v.HasValue ? (bool?)(v.Value != 0) : null;
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero) { Native.WlanCloseHandle(handle, IntPtr.Zero); handle = IntPtr.Zero; }
        }
    }
}
