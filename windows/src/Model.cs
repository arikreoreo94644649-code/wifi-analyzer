using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace WifiAnalyzer
{
    public enum Band { B24, B5, B6, Other }

    public static class BandExt
    {
        public static string Label(this Band b)
        {
            switch (b)
            {
                case Band.B24: return "2.4 GHz";
                case Band.B5: return "5 GHz";
                case Band.B6: return "6 GHz";
                default: return "その他";
            }
        }
    }

    public class RawIe
    {
        public int Id;
        public int Ext;
        public byte[] Data;
        public string Name { get { return IeNames.Name(Id, Ext); } }

        public string Hex(int max)
        {
            var sb = new StringBuilder();
            int n = Math.Min(max, Data.Length);
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(i % 16 == 0 ? "\r\n    " : " ");
                sb.Append(Data[i].ToString("X2"));
            }
            if (Data.Length > max) sb.Append(" …");
            return sb.ToString();
        }
    }

    public class RsnInfo
    {
        public int Version;
        public string Group;
        public string GroupMgmt;
        public List<string> Pairwise = new List<string>();
        public List<string> Akm = new List<string>();
        public List<int> AkmCodes = new List<int>();
        public bool Mfpc, Mfpr;
    }

    public class WpsInfo
    {
        public string State, Version, Manufacturer, Model, ModelNumber, DeviceName, DeviceType, ConfigMethods;
        public bool? Locked;
    }

    public class ApDetails
    {
        public List<RawIe> Raw = new List<RawIe>();
        public string CountryCode, CountryEnv;
        public List<string> CountryPower = new List<string>();
        public int? StationCount, ChannelUtil, AdmissionCapacity, DtimPeriod, PowerConstraint, TpcTxPower, DsChannel, BssColor;
        public List<string> Rates = new List<string>();
        public List<string> BasicRates = new List<string>();
        public bool H2eOnly;

        public bool Ht, Ht40, HtSgi, HtLdpc, HtStbc;
        public int HtStreams;
        public string HtSecondary;
        public bool HtOpPresent, HtStaWidth;
        public int HtPrimary, HtSecOffset;

        public bool Vht, Vht160, VhtSgi, VhtSuBf, VhtMuBf, VhtLdpc;
        public int VhtStreams;
        public bool VhtOpPresent;
        public int VhtOpWidth, VhtCcfs0, VhtCcfs1;

        public bool He, He160, HeSuBf, HeMuBf, TwtResponder, TwtRequester, HeOfdma;
        public int HeStreams;
        public bool He6Present;
        public int He6Width, He6Ccfs0, He6Ccfs1;

        public bool Eht, Eht320, Mlo;
        public bool EhtOpPresent;
        public int EhtWidth, EhtCcfs0, EhtCcfs1;

        public RsnInfo Rsn;
        public bool Wpa1;
        public List<string> Wpa1Ciphers = new List<string>();
        public WpsInfo Wps;
        public bool Wmm;

        public bool Dot11k, Dot11kNeighbor, Dot11v, Dot11r, FtOverDs, Interworking, Passpoint, Mbo, OweTransition, Rnr, FtmResponder, MultipleBssid;
        public string Mdid, AccessNetworkType;
        public bool? InternetAvailable;
        public List<string> VendorOuis = new List<string>();

        public int Streams { get { return Math.Max(1, Math.Max(HeStreams, Math.Max(VhtStreams, HtStreams))); } }
    }

    public class AccessPoint
    {
        public string Ssid = "";
        public string Bssid = "";
        public int Rssi;
        public int LinkQuality;
        public int Frequency;
        public int Channel;
        public int CenterChannel;
        public int CenterFrequency;
        public int WidthMhz = 20;
        public Band Band;
        public string Security = "";
        public string Standard;
        public int PhyType;
        public int BeaconPeriod;
        public bool Privacy;
        public ApDetails Details;
        public double AgeSec = -1;
        public long HostTs;

        public bool Hidden { get { return string.IsNullOrEmpty(Ssid) || Ssid.All(c => c == '\0'); } }
        public string DisplayName { get { return Hidden ? "(非公開 SSID)" : Ssid; } }
        public int Quality { get { return Math.Max(0, Math.Min(100, (Rssi + 100) * 2)); } }
        public bool IsInsecure { get { return Security == "オープン" || Security == "WEP"; } }

        /// <summary>自由空間伝搬損失モデルによるおおよその距離（障害物なし）</summary>
        public double DistanceMeters
        {
            get { return Math.Pow(10.0, (27.55 - 20 * Math.Log10(Frequency) + Math.Abs(Rssi)) / 20.0); }
        }

        public string VendorText
        {
            get
            {
                bool guess;
                string v = OuiDb.Vendor(Bssid, out guess);
                if (v == null) return OuiDb.IsLocal(Bssid) ? "(ローカル管理)" : "";
                return guess ? v + " (推定)" : v;
            }
        }
    }

    public static class Util
    {
        public static Band BandOf(int f)
        {
            if (f >= 2400 && f <= 2500) return Band.B24;
            if (f >= 4900 && f <= 5899) return Band.B5;
            if (f >= 5925 && f <= 7125) return Band.B6;
            return Band.Other;
        }

        public static int ChannelOf(int f)
        {
            if (f == 2484) return 14;
            if (f >= 2400 && f <= 2483) return (f - 2407) / 5;
            if (f >= 4900 && f <= 5899) return (f - 5000) / 5;
            if (f == 5935) return 2;
            if (f >= 5950 && f <= 7125) return (f - 5950) / 5;
            return 0;
        }

        public static int FreqOf(Band b, int ch)
        {
            switch (b)
            {
                case Band.B24: return ch == 14 ? 2484 : 2407 + 5 * ch;
                case Band.B5: return 5000 + 5 * ch;
                case Band.B6: return 5950 + 5 * ch;
                default: return 0;
            }
        }

        public static Color SignalColor(int rssi)
        {
            if (rssi >= -55) return Color.FromArgb(0x34, 0xD3, 0x99);
            if (rssi >= -67) return Color.FromArgb(0xA3, 0xE6, 0x35);
            if (rssi >= -75) return Color.FromArgb(0xFB, 0xBF, 0x24);
            if (rssi >= -85) return Color.FromArgb(0xFB, 0x92, 0x3C);
            return Color.FromArgb(0xF8, 0x71, 0x71);
        }

        public static string SignalLabel(int rssi)
        {
            if (rssi >= -55) return "非常に強い";
            if (rssi >= -67) return "強い";
            if (rssi >= -75) return "普通";
            if (rssi >= -85) return "弱い";
            return "非常に弱い";
        }

        static readonly int[] palette = {
            0x60A5FA, 0xF87171, 0x34D399, 0xFBBF24, 0xA78BFA, 0xF472B6,
            0x22D3EE, 0xA3E635, 0xFB923C, 0x818CF8, 0x2DD4BF, 0xFCD34D,
            0xC084FC, 0xFB7185, 0x38BDF8, 0x4ADE80,
        };

        public static Color ApColor(string bssid)
        {
            int h = 0;
            foreach (char c in bssid) h = unchecked(h * 31 + c);
            int i = ((h % palette.Length) + palette.Length) % palette.Length;
            return Color.FromArgb(255, Color.FromArgb(palette[i]));
        }

        public static string PhyName(int phy)
        {
            switch (phy)
            {
                case 1: return "FHSS";
                case 2: return "DSSS";
                case 3: return "IR";
                case 4: return "802.11a";
                case 5: return "802.11b";
                case 6: return "802.11g";
                case 7: return "802.11n (Wi-Fi 4)";
                case 8: return "802.11ac (Wi-Fi 5)";
                case 9: return "802.11ad (WiGig)";
                case 10: return "802.11ax (Wi-Fi 6)";
                case 11: return "802.11be (Wi-Fi 7)";
                default: return "不明 (" + phy + ")";
            }
        }

        public static string AuthName(int a)
        {
            switch (a)
            {
                case 1: return "オープン";
                case 2: return "共有キー (WEP)";
                case 3: return "WPA-エンタープライズ";
                case 4: return "WPA-パーソナル";
                case 5: return "WPA-None";
                case 6: return "WPA2-エンタープライズ";
                case 7: return "WPA2-パーソナル";
                case 8: return "WPA3-エンタープライズ 192bit";
                case 9: return "WPA3-パーソナル (SAE)";
                case 10: return "OWE (拡張オープン)";
                case 11: return "WPA3-エンタープライズ";
                default: return "不明 (" + a + ")";
            }
        }

        public static string CipherName(int c)
        {
            switch (c)
            {
                case 0: return "なし";
                case 1: return "WEP-40";
                case 2: return "TKIP";
                case 4: return "CCMP (AES)";
                case 5: return "WEP-104";
                case 6: return "BIP";
                case 8: return "GCMP";
                case 9: return "GCMP-256";
                case 10: return "CCMP-256";
                case 0x100: return "グループ暗号を使用";
                case 0x101: return "WEP";
                default: return "不明 (" + c + ")";
            }
        }

        public static string FormatMac(byte[] m)
        {
            return string.Join(":", m.Select(b => b.ToString("x2")).ToArray());
        }
    }

    public static class IeParser
    {
        static int U16(byte[] a, int i) { return a[i] | (a[i + 1] << 8); }
        static int Be16(byte[] a, int i) { return (a[i] << 8) | a[i + 1]; }
        static uint U32(byte[] a, int i) { return (uint)(U16(a, i) | (U16(a, i + 2) << 16)); }
        static bool Bit(byte[] a, int n) { return n / 8 < a.Length && ((a[n / 8] >> (n % 8)) & 1) == 1; }
        static string Oui(byte[] a, int i) { return a[i].ToString("X2") + a[i + 1].ToString("X2") + a[i + 2].ToString("X2"); }

        static int Nss(int map)
        {
            int c = 0;
            for (int k = 0; k < 8; k++) if (((map >> (k * 2)) & 3) != 3) c++;
            return c;
        }

        static string Rate(int b)
        {
            double r = (b & 0x7f) / 2.0;
            return r % 1.0 == 0 ? ((int)r).ToString() : r.ToString("0.0");
        }

        public static ApDetails Parse(byte[] blob)
        {
            var d = new ApDetails();
            int i = 0;
            while (i + 2 <= blob.Length)
            {
                int id = blob[i], len = blob[i + 1];
                if (i + 2 + len > blob.Length) break;
                int start = i + 2, dlen = len, ext = 0;
                if (id == 255 && len >= 1) { ext = blob[start]; start++; dlen--; }
                var data = new byte[dlen];
                Array.Copy(blob, start, data, 0, dlen);
                var ie = new RawIe { Id = id, Ext = ext, Data = data };
                d.Raw.Add(ie);
                try { Handle(d, ie); } catch (Exception) { /* 壊れた IE は無視 */ }
                i += 2 + len;
            }
            return d;
        }

        static void Handle(ApDetails d, RawIe ie)
        {
            byte[] a = ie.Data;
            switch (ie.Id)
            {
                case 1:
                case 50:
                    foreach (byte b in a)
                    {
                        int r = b & 0x7f;
                        if ((b & 0x80) != 0 && r >= 120) { if (r == 123) d.H2eOnly = true; continue; }
                        d.Rates.Add(Rate(b));
                        if ((b & 0x80) != 0) d.BasicRates.Add(Rate(b));
                    }
                    break;
                case 3: if (a.Length >= 1) d.DsChannel = a[0]; break;
                case 5: if (a.Length >= 2) d.DtimPeriod = a[1]; break;
                case 7:
                    if (a.Length >= 2)
                    {
                        string cc = new string(Encoding.ASCII.GetString(a, 0, 2).Where(char.IsLetter).ToArray());
                        d.CountryCode = cc.Length > 0 ? cc : null;
                        if (a.Length >= 3)
                        {
                            char e = (char)a[2];
                            d.CountryEnv = e == 'I' ? "屋内のみ" : e == 'O' ? "屋外のみ" : e == ' ' ? "屋内外" : null;
                        }
                        for (int i = 3; i + 2 < a.Length; i += 3)
                        {
                            int first = a[i], n = a[i + 1], p = (sbyte)a[i + 2];
                            if (first >= 1 && first <= 200 && n > 0 && p > 0 && p <= 40)
                            {
                                string range = n == 1 ? "CH " + first : "CH " + first + "–" + (first + (n - 1) * (first > 14 ? 4 : 1));
                                d.CountryPower.Add(range + ": 最大 " + p + " dBm");
                            }
                        }
                    }
                    break;
                case 11:
                    if (a.Length >= 5)
                    {
                        d.StationCount = U16(a, 0);
                        d.ChannelUtil = a[2] * 100 / 255;
                        d.AdmissionCapacity = U16(a, 3);
                    }
                    break;
                case 32: if (a.Length >= 1) d.PowerConstraint = a[0]; break;
                case 35: if (a.Length >= 1) d.TpcTxPower = (sbyte)a[0]; break;
                case 45:
                    if (a.Length >= 2)
                    {
                        d.Ht = true;
                        int cap = U16(a, 0);
                        d.HtLdpc = (cap & 0x1) != 0;
                        d.Ht40 = (cap & 0x2) != 0;
                        d.HtSgi = (cap & 0x60) != 0;
                        d.HtStbc = (cap & 0x80) != 0;
                        if (a.Length >= 7) d.HtStreams = Enumerable.Range(0, 4).Count(k => a[3 + k] != 0);
                    }
                    break;
                case 61:
                    if (a.Length >= 2)
                    {
                        d.HtOpPresent = true;
                        d.HtPrimary = a[0];
                        d.HtSecOffset = a[1] & 3;
                        d.HtStaWidth = (a[1] & 4) != 0;
                        d.HtSecondary = d.HtSecOffset == 1 ? "上側 (+1)" : d.HtSecOffset == 3 ? "下側 (-1)" : "なし";
                    }
                    break;
                case 48: d.Rsn = ParseRsn(a); break;
                case 54:
                    d.Dot11r = true;
                    if (a.Length >= 2) d.Mdid = U16(a, 0).ToString("X4");
                    if (a.Length >= 3) d.FtOverDs = (a[2] & 1) != 0;
                    break;
                case 70:
                    d.Dot11k = true;
                    d.Dot11kNeighbor = Bit(a, 1);
                    break;
                case 71: d.MultipleBssid = true; break;
                case 107:
                    d.Interworking = true;
                    if (a.Length >= 1)
                    {
                        switch (a[0] & 0x0f)
                        {
                            case 0: d.AccessNetworkType = "プライベート"; break;
                            case 1: d.AccessNetworkType = "ゲスト付きプライベート"; break;
                            case 2: d.AccessNetworkType = "有料公衆"; break;
                            case 3: d.AccessNetworkType = "無料公衆"; break;
                            case 4: d.AccessNetworkType = "個人デバイス"; break;
                            case 5: d.AccessNetworkType = "緊急サービス専用"; break;
                        }
                        d.InternetAvailable = (a[0] & 0x10) != 0;
                    }
                    break;
                case 127:
                    d.Dot11v = d.Dot11v || Bit(a, 19);
                    d.Interworking = d.Interworking || Bit(a, 31);
                    d.FtmResponder = Bit(a, 70);
                    d.TwtRequester = d.TwtRequester || Bit(a, 77);
                    d.TwtResponder = d.TwtResponder || Bit(a, 78);
                    break;
                case 191:
                    if (a.Length >= 4)
                    {
                        d.Vht = true;
                        uint cap = U32(a, 0);
                        d.Vht160 = ((cap >> 2) & 3) != 0;
                        d.VhtLdpc = (cap & 0x10) != 0;
                        d.VhtSgi = (cap & 0x60) != 0;
                        d.VhtSuBf = ((cap >> 11) & 1) != 0;
                        d.VhtMuBf = ((cap >> 19) & 1) != 0;
                        if (a.Length >= 6) d.VhtStreams = Nss(U16(a, 4));
                    }
                    break;
                case 192:
                    if (a.Length >= 3)
                    {
                        d.VhtOpPresent = true;
                        d.VhtOpWidth = a[0];
                        d.VhtCcfs0 = a[1];
                        d.VhtCcfs1 = a[2];
                    }
                    break;
                case 201: d.Rnr = true; break;
                case 221: if (a.Length >= 4) HandleVendor(d, a); break;
                case 255: HandleExt(d, ie.Ext, a); break;
            }
        }

        static void HandleExt(ApDetails d, int ext, byte[] a)
        {
            switch (ext)
            {
                case 35: // HE Capabilities
                    if (a.Length >= 17)
                    {
                        d.He = true;
                        d.TwtRequester = d.TwtRequester || (a[0] & 0x02) != 0;
                        d.TwtResponder = d.TwtResponder || (a[0] & 0x04) != 0;
                        d.He160 = (a[6] & 0x18) != 0;
                        d.HeSuBf = (a[9] & 0x80) != 0;
                        d.HeMuBf = (a[10] & 0x02) != 0;
                        d.HeOfdma = true;
                        if (a.Length >= 19) d.HeStreams = Nss(U16(a, 17));
                    }
                    break;
                case 36: // HE Operation
                    if (a.Length >= 6)
                    {
                        d.He = true;
                        if ((a[3] & 0x80) == 0) d.BssColor = a[3] & 0x3f;
                        bool vhtInfo = (a[1] & 0x40) != 0;
                        bool cohosted = (a[1] & 0x80) != 0;
                        bool six = (a[2] & 0x02) != 0;
                        int p = 6 + (vhtInfo ? 3 : 0) + (cohosted ? 1 : 0);
                        if (six && a.Length >= p + 4)
                        {
                            d.He6Present = true;
                            int w = a[p + 1] & 3;
                            d.He6Width = w == 0 ? 20 : w == 1 ? 40 : w == 2 ? 80 : 160;
                            d.He6Ccfs0 = a[p + 2];
                            d.He6Ccfs1 = a[p + 3];
                        }
                    }
                    break;
                case 106: // EHT Operation
                    d.Eht = true;
                    if (a.Length >= 8 && (a[0] & 1) != 0)
                    {
                        d.EhtOpPresent = true;
                        int w = a[5] & 7;
                        d.EhtWidth = w == 0 ? 20 : w == 1 ? 40 : w == 2 ? 80 : w == 3 ? 160 : 320;
                        d.EhtCcfs0 = a[6];
                        d.EhtCcfs1 = a[7];
                    }
                    break;
                case 107: d.Mlo = true; break;
                case 108:
                    d.Eht = true;
                    if (a.Length >= 3) d.Eht320 = (a[2] & 0x02) != 0;
                    break;
            }
        }

        static void HandleVendor(ApDetails d, byte[] a)
        {
            string o = Oui(a, 0);
            int type = a[3];
            if (o == "0050F2" && type == 1)
            {
                d.Wpa1 = true;
                if (a.Length >= 14)
                {
                    int n = U16(a, 10);
                    for (int k = 0; k < n; k++) if (12 + k * 4 + 4 <= a.Length) d.Wpa1Ciphers.Add(Cipher(a, 12 + k * 4));
                }
            }
            else if (o == "0050F2" && type == 2) d.Wmm = true;
            else if (o == "0050F2" && type == 4) d.Wps = ParseWps(a);
            else if (o == "506F9A" && type == 0x10) d.Passpoint = true;
            else if (o == "506F9A" && type == 0x16) d.Mbo = true;
            else if (o == "506F9A" && type == 0x1C) d.OweTransition = true;
            else if (o == "0050F2" || o == "506F9A") { }
            else if (!d.VendorOuis.Contains(o)) d.VendorOuis.Add(o);
        }

        static string Cipher(byte[] a, int i)
        {
            string o = Oui(a, i);
            int t = a[i + 3];
            if (o != "000FAC" && o != "0050F2") return o + ":" + t;
            switch (t)
            {
                case 0: return "グループ暗号を使用";
                case 1: return "WEP-40";
                case 2: return "TKIP";
                case 4: return "CCMP-128 (AES)";
                case 5: return "WEP-104";
                case 6: return "BIP-CMAC-128";
                case 7: return "グループ通信不可";
                case 8: return "GCMP-128";
                case 9: return "GCMP-256";
                case 10: return "CCMP-256";
                case 11: return "BIP-GMAC-128";
                case 12: return "BIP-GMAC-256";
                case 13: return "BIP-CMAC-256";
                default: return "不明 (" + t + ")";
            }
        }

        static string Akm(byte[] a, int i)
        {
            string o = Oui(a, i);
            int t = a[i + 3];
            if (o == "506F9A" && t == 2) return "DPP";
            if (o != "000FAC") return o + ":" + t;
            switch (t)
            {
                case 1: return "802.1X (エンタープライズ)";
                case 2: return "PSK (事前共有キー)";
                case 3: return "FT-802.1X";
                case 4: return "FT-PSK";
                case 5: return "802.1X-SHA256";
                case 6: return "PSK-SHA256";
                case 8: return "SAE (WPA3)";
                case 9: return "FT-SAE";
                case 11: return "Suite-B";
                case 12: return "Suite-B 192bit";
                case 13: return "FT-802.1X-SHA384";
                case 14: return "FILS-SHA256";
                case 15: return "FILS-SHA384";
                case 18: return "OWE";
                case 19: return "FT-PSK-SHA384";
                case 20: return "PSK-SHA384";
                case 24: return "SAE-EXT-KEY (WPA3)";
                case 25: return "FT-SAE-EXT-KEY";
                default: return "不明 (" + t + ")";
            }
        }

        static RsnInfo ParseRsn(byte[] a)
        {
            if (a.Length < 2) return null;
            var r = new RsnInfo { Version = U16(a, 0) };
            int i = 2;
            if (i + 4 <= a.Length) { r.Group = Cipher(a, i); i += 4; }
            if (i + 2 <= a.Length)
            {
                int n = U16(a, i); i += 2;
                for (int k = 0; k < n && i + 4 <= a.Length; k++) { r.Pairwise.Add(Cipher(a, i)); i += 4; }
            }
            if (i + 2 <= a.Length)
            {
                int n = U16(a, i); i += 2;
                for (int k = 0; k < n && i + 4 <= a.Length; k++)
                {
                    r.Akm.Add(Akm(a, i));
                    r.AkmCodes.Add(Oui(a, i) == "000FAC" ? a[i + 3] : -1);
                    i += 4;
                }
            }
            if (i + 2 <= a.Length)
            {
                int caps = U16(a, i); i += 2;
                r.Mfpr = (caps & 0x40) != 0;
                r.Mfpc = (caps & 0x80) != 0;
            }
            if (i + 2 <= a.Length) { int n = U16(a, i); i += 2 + n * 16; }
            if (i + 4 <= a.Length) r.GroupMgmt = Cipher(a, i);
            return r;
        }

        static WpsInfo ParseWps(byte[] a)
        {
            var w = new WpsInfo();
            int i = 4;
            Func<int, int, string> str = (v, l) =>
            {
                string s = new string(Encoding.UTF8.GetString(a, v, l).Where(c => !char.IsControl(c)).ToArray()).Trim();
                return s.Length == 0 ? null : s;
            };
            while (i + 4 <= a.Length)
            {
                int t = Be16(a, i), l = Be16(a, i + 2), v = i + 4;
                if (v + l > a.Length) break;
                switch (t)
                {
                    case 0x1044: if (l >= 1) w.State = a[v] == 1 ? "未設定" : a[v] == 2 ? "設定済み" : null; break;
                    case 0x1057: if (l >= 1) w.Locked = a[v] != 0; break;
                    case 0x104A: if (l >= 1 && w.Version == null) w.Version = (a[v] >> 4) + "." + (a[v] & 0xf); break;
                    case 0x1049:
                        if (l >= 6 && Oui(a, v) == "00372A" && a[v + 3] == 0) w.Version = (a[v + 5] >> 4) + "." + (a[v + 5] & 0xf);
                        break;
                    case 0x1021: w.Manufacturer = str(v, l); break;
                    case 0x1023: w.Model = str(v, l); break;
                    case 0x1024: w.ModelNumber = str(v, l); break;
                    case 0x1011: w.DeviceName = str(v, l); break;
                    case 0x1054:
                        if (l >= 2)
                        {
                            string[] types = { null, "コンピューター", "入力機器", "プリンター/スキャナー", "カメラ", "ストレージ",
                                "ネットワーク機器", "ディスプレイ", "マルチメディア", "ゲーム機", "電話", "オーディオ" };
                            int c = Be16(a, v);
                            w.DeviceType = c > 0 && c < types.Length ? types[c] : null;
                        }
                        break;
                    case 0x1008:
                    case 0x1053:
                        if (l >= 2)
                        {
                            int m = Be16(a, v);
                            var list = new List<string>();
                            if ((m & 0x0080) != 0) list.Add("プッシュボタン");
                            if ((m & 0x000C) != 0) list.Add("PIN");
                            if ((m & 0x0100) != 0) list.Add("キーパッド");
                            if ((m & 0x0002) != 0) list.Add("NFC");
                            if (list.Count > 0) w.ConfigMethods = string.Join("・", list.ToArray());
                        }
                        break;
                }
                i = v + l;
            }
            return w;
        }

        /// <summary>IE から実際の運用チャンネル幅と中心チャンネルを求める</summary>
        public static void OperatingWidth(ApDetails d, Band band, int primary, out int width, out int center)
        {
            width = 20;
            center = primary;
            if (d == null) return;
            if (d.HtOpPresent && d.HtStaWidth && (d.HtSecOffset == 1 || d.HtSecOffset == 3))
            {
                width = 40;
                center = primary + (d.HtSecOffset == 1 ? 2 : -2);
            }
            if (band == Band.B5 && d.VhtOpPresent && d.VhtOpWidth >= 1)
            {
                if (d.VhtCcfs1 == 0) { width = 80; center = d.VhtCcfs0; }
                else if (Math.Abs(d.VhtCcfs1 - d.VhtCcfs0) == 8) { width = 160; center = d.VhtCcfs1; }
                else { width = 160; center = d.VhtCcfs0; }
                if (d.VhtOpWidth == 2) { width = 160; center = d.VhtCcfs0; }
            }
            if (band == Band.B6 && d.He6Present)
            {
                width = d.He6Width;
                center = width == 160 && d.He6Ccfs1 != 0 ? d.He6Ccfs1 : d.He6Ccfs0;
            }
            if (d.EhtOpPresent && d.EhtWidth > width)
            {
                width = d.EhtWidth;
                center = width >= 160 && d.EhtCcfs1 != 0 ? d.EhtCcfs1 : d.EhtCcfs0;
            }
            if (center <= 0) center = primary;
        }

        public static string SecurityOf(ApDetails d, bool privacy)
        {
            if (d != null && d.Rsn != null && d.Rsn.AkmCodes.Count > 0)
            {
                var k = d.Rsn.AkmCodes;
                bool sae = k.Contains(8) || k.Contains(9) || k.Contains(24) || k.Contains(25);
                bool psk = k.Contains(2) || k.Contains(4) || k.Contains(6);
                bool eap = k.Contains(1) || k.Contains(3) || k.Contains(5) || k.Contains(11) || k.Contains(12) || k.Contains(13);
                if (eap) return "エンタープライズ";
                if (sae && psk) return "WPA2/WPA3";
                if (sae) return "WPA3";
                if (k.Contains(18)) return "OWE";
                if (psk) return d.Wpa1 ? "WPA/WPA2" : "WPA2";
                return "WPA2";
            }
            if (d != null && d.Wpa1) return "WPA";
            if (privacy) return "WEP";
            return "オープン";
        }

        public static string StandardOf(ApDetails d, int phy, Band band)
        {
            if ((d != null && d.Eht) || phy == 11) return "Wi-Fi 7 (be)";
            if ((d != null && d.He) || phy == 10) return band == Band.B6 ? "Wi-Fi 6E (ax)" : "Wi-Fi 6 (ax)";
            if ((d != null && d.Vht && band != Band.B24) || phy == 8) return "Wi-Fi 5 (ac)";
            if ((d != null && d.Ht) || phy == 7) return "Wi-Fi 4 (n)";
            if (phy == 9) return "WiGig (ad)";
            return "レガシー (a/b/g)";
        }
    }

    public static class IeNames
    {
        public static string Name(int id, int ext)
        {
            if (id == 255)
            {
                switch (ext)
                {
                    case 35: return "HE Capabilities (Wi-Fi 6)";
                    case 36: return "HE Operation (Wi-Fi 6)";
                    case 37: return "UORA Parameter Set";
                    case 38: return "MU EDCA Parameter Set";
                    case 39: return "Spatial Reuse Parameter Set";
                    case 59: return "HE 6GHz Band Capabilities";
                    case 106: return "EHT Operation (Wi-Fi 7)";
                    case 107: return "Multi-Link (Wi-Fi 7 MLO)";
                    case 108: return "EHT Capabilities (Wi-Fi 7)";
                    default: return "Extension " + ext;
                }
            }
            switch (id)
            {
                case 0: return "SSID";
                case 1: return "Supported Rates";
                case 3: return "DS Parameter Set";
                case 5: return "TIM";
                case 7: return "Country";
                case 11: return "BSS Load";
                case 32: return "Power Constraint";
                case 35: return "TPC Report";
                case 42: return "ERP Information";
                case 45: return "HT Capabilities (Wi-Fi 4)";
                case 48: return "RSN (WPA2/WPA3)";
                case 50: return "Extended Supported Rates";
                case 54: return "Mobility Domain (802.11r)";
                case 59: return "Supported Operating Classes";
                case 61: return "HT Operation (Wi-Fi 4)";
                case 70: return "RM Enabled Capabilities (802.11k)";
                case 71: return "Multiple BSSID";
                case 74: return "Overlapping BSS Scan Params";
                case 107: return "Interworking";
                case 108: return "Advertisement Protocol";
                case 111: return "Roaming Consortium";
                case 127: return "Extended Capabilities";
                case 191: return "VHT Capabilities (Wi-Fi 5)";
                case 192: return "VHT Operation (Wi-Fi 5)";
                case 195: return "VHT Transmit Power Envelope";
                case 201: return "Reduced Neighbor Report";
                case 221: return "Vendor Specific";
                default: return "Element " + id;
            }
        }
    }

    /// <summary>MAC アドレス先頭 3 バイト (OUI) → メーカー名</summary>
    public static class OuiDb
    {
        static Dictionary<string, string> map = new Dictionary<string, string>();

        public static void Init()
        {
            var d = new Dictionary<string, string>();
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("oui.txt"))
                using (var r = new StreamReader(s, Encoding.UTF8))
                {
                    string l;
                    while ((l = r.ReadLine()) != null)
                    {
                        int t = l.IndexOf('\t');
                        if (t == 6) d[l.Substring(0, 6)] = l.Substring(7);
                    }
                }
            }
            catch (Exception) { }
            map = d;
        }

        public static string LookupOui(string oui)
        {
            string v;
            return map.TryGetValue(oui.ToUpperInvariant(), out v) ? v : null;
        }

        public static bool IsLocal(string mac)
        {
            if (mac == null || mac.Length < 2) return false;
            int b;
            return int.TryParse(mac.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, null, out b) && (b & 2) != 0;
        }

        public static string Vendor(string mac, out bool guess)
        {
            guess = false;
            string hex = mac.Replace(":", "").Replace("-", "").ToUpperInvariant();
            if (hex.Length < 6) return null;
            string v;
            if (map.TryGetValue(hex.Substring(0, 6), out v)) return v;
            if (IsLocal(mac))
            {
                int first = Convert.ToInt32(hex.Substring(0, 2), 16) & ~2;
                if (map.TryGetValue(first.ToString("X2") + hex.Substring(2, 4), out v)) { guess = true; return v; }
            }
            return null;
        }
    }

    public static class PhyRate
    {
        static readonly Dictionary<int, double> ht = new Dictionary<int, double> { { 20, 72.2 }, { 40, 150.0 } };
        static readonly Dictionary<int, double> vht = new Dictionary<int, double> { { 20, 86.7 }, { 40, 200.0 }, { 80, 433.3 }, { 160, 866.7 } };
        static readonly Dictionary<int, double> he = new Dictionary<int, double> { { 20, 143.4 }, { 40, 286.8 }, { 80, 600.5 }, { 160, 1201.0 } };
        static readonly Dictionary<int, double> eht = new Dictionary<int, double> { { 20, 172.1 }, { 40, 344.1 }, { 80, 720.6 }, { 160, 1441.2 }, { 320, 2882.4 } };

        public static double Max(AccessPoint ap, out string desc)
        {
            var d = ap.Details;
            string std = ap.Standard ?? "";
            Dictionary<int, double> table;
            string name;
            if ((d != null && d.Eht) || std.Contains("Wi-Fi 7")) { table = eht; name = "Wi-Fi 7"; }
            else if ((d != null && d.He) || std.Contains("Wi-Fi 6")) { table = he; name = "Wi-Fi 6"; }
            else if ((d != null && d.Vht && ap.Band != Band.B24) || std.Contains("Wi-Fi 5")) { table = vht; name = "Wi-Fi 5"; }
            else if ((d != null && d.Ht) || std.Contains("Wi-Fi 4")) { table = ht; name = "Wi-Fi 4"; }
            else { desc = "802.11a/g"; return 54; }
            int w = ap.WidthMhz;
            double per;
            if (!table.TryGetValue(w, out per))
            {
                var fit = table.Where(kv => kv.Key <= w).OrderByDescending(kv => kv.Key).ToList();
                per = fit.Count > 0 ? fit[0].Value : table.Values.First();
            }
            int n = d != null ? d.Streams : 1;
            desc = name + " · " + w + "MHz · " + n + "ストリーム";
            return per * n;
        }
    }

    public class Sample
    {
        public DateTime Time;
        public int Rssi;
    }

    public class SignalStats
    {
        public double Avg, Sd;
        public int Min, Max, N;

        public static SignalStats Of(List<Sample> s)
        {
            if (s == null || s.Count == 0) return null;
            double avg = s.Average(x => x.Rssi);
            double sd = Math.Sqrt(s.Sum(x => (x.Rssi - avg) * (x.Rssi - avg)) / s.Count);
            return new SignalStats { Avg = avg, Sd = sd, Min = s.Min(x => x.Rssi), Max = s.Max(x => x.Rssi), N = s.Count };
        }
    }

    public class ChannelScore
    {
        public int Channel, Count, Stars;
        public double? PowerDbm;
        public string Group = "";

        static int StarsFor(double? p)
        {
            if (p == null || p < -85) return 5;
            if (p < -75) return 4;
            if (p < -65) return 3;
            if (p < -55) return 2;
            return 1;
        }

        static double? ToDbm(double mw) { return mw > 0 ? (double?)(10 * Math.Log10(mw)) : null; }

        public string StarText { get { return new string('★', Stars) + new string('☆', 5 - Stars); } }

        public static readonly int[] W52 = { 36, 40, 44, 48 };
        public static readonly int[] W53 = { 52, 56, 60, 64 };
        public static readonly int[] W56 = Enumerable.Range(0, 12).Select(i => 100 + i * 4).ToArray();

        public static List<ChannelScore> Score24(List<AccessPoint> aps)
        {
            var res = new List<ChannelScore>();
            for (int ch = 1; ch <= 13; ch++)
            {
                double mw = 0;
                int n = 0;
                foreach (var ap in aps)
                {
                    double reach = ap.WidthMhz / 10.0 + 2;
                    double d = Math.Abs(ap.CenterChannel - ch);
                    if (d < reach) { n++; mw += Math.Pow(10, ap.Rssi / 10.0) * (1 - d / reach); }
                }
                var p = ToDbm(mw);
                res.Add(new ChannelScore { Channel = ch, Count = n, PowerDbm = p, Stars = StarsFor(p) });
            }
            return res;
        }

        public static List<ChannelScore> Score5(List<AccessPoint> aps)
        {
            var covered = new Dictionary<int, List<AccessPoint>>();
            foreach (var ap in aps)
            {
                int half = ap.WidthMhz / 10;
                for (int c = ap.CenterChannel - half + 2; c <= ap.CenterChannel + half - 2; c += 4)
                {
                    if (!covered.ContainsKey(c)) covered[c] = new List<AccessPoint>();
                    covered[c].Add(ap);
                }
            }
            var chans = W52.Concat(W53).Concat(W56).Concat(covered.Keys).Distinct().OrderBy(x => x).ToList();
            var res = new List<ChannelScore>();
            foreach (int ch in chans)
            {
                List<AccessPoint> list;
                if (!covered.TryGetValue(ch, out list)) list = new List<AccessPoint>();
                var p = ToDbm(list.Sum(a => Math.Pow(10, a.Rssi / 10.0)));
                string g = W52.Contains(ch) ? "W52" : W53.Contains(ch) ? "W53 (DFS)" : W56.Contains(ch) ? "W56 (DFS)" : "その他";
                res.Add(new ChannelScore { Channel = ch, Count = list.Count, PowerDbm = p, Stars = StarsFor(p), Group = g });
            }
            return res;
        }

        /// <summary>干渉が小さいほど良い。同点なら台数が少ない方</summary>
        public static ChannelScore Best(IEnumerable<ChannelScore> s)
        {
            return s.OrderBy(x => x.PowerDbm ?? -200.0).ThenBy(x => x.Count).FirstOrDefault();
        }
    }
}
