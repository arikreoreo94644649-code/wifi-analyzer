package com.example.wifianalyzer

import android.content.Context
import android.net.wifi.ScanResult
import android.os.Build
import kotlin.math.sqrt

/** ScanResult に含まれる Information Element (ビーコン/プローブ応答の中身) */
class RawIe(val id: Int, val ext: Int, val data: ByteArray) {
    val name: String get() = IeNames.name(id, ext)
    fun hex(max: Int = 64): String {
        val s = data.take(max).joinToString(" ") { "%02X".format(it.toInt() and 0xff) }
        return if (data.size > max) "$s …" else s
    }
}

data class RsnInfo(
    val version: Int,
    val group: String?,
    val pairwise: List<String>,
    val akm: List<String>,
    val groupMgmt: String?,
    val mfpc: Boolean,
    val mfpr: Boolean,
)

class WpsInfo {
    var state: String? = null
    var locked: Boolean? = null
    var version: String? = null
    var manufacturer: String? = null
    var model: String? = null
    var modelNumber: String? = null
    var deviceName: String? = null
    var deviceType: String? = null
    var configMethods: String? = null
}

/** IE を解析した結果 */
class ApDetails(val raw: List<RawIe>) {
    var countryCode: String? = null
    var countryEnv: String? = null
    val countryPower = mutableListOf<String>()
    var stationCount: Int? = null
    var channelUtil: Int? = null
    var admissionCapacity: Int? = null
    var dtimPeriod: Int? = null
    var powerConstraint: Int? = null
    var tpcTxPower: Int? = null
    val rates = mutableListOf<String>()
    val basicRates = mutableListOf<String>()
    var h2eOnly = false
    var dsChannel: Int? = null

    var ht = false
    var htStreams = 0
    var ht40 = false
    var htSgi = false
    var htGreenfield = false
    var htLdpc = false
    var htStbc = false
    var htSecondary: String? = null

    var vht = false
    var vhtStreams = 0
    var vht160 = false
    var vhtSgi = false
    var vhtSuBf = false
    var vhtMuBf = false
    var vhtLdpc = false

    var he = false
    var heStreams = 0
    var he160 = false
    var heSuBf = false
    var heMuBf = false
    var twtResponder = false
    var twtRequester = false
    var bssColor: Int? = null
    var heOfdmaRu = false

    var eht = false
    var eht320 = false
    var mlo = false

    var rsn: RsnInfo? = null
    var wpa1 = false
    var wpa1Ciphers = mutableListOf<String>()
    var wps: WpsInfo? = null
    var wmm = false

    var dot11k = false
    var dot11kNeighbor = false
    var dot11v = false
    var dot11r = false
    var mdid: String? = null
    var ftOverDs = false
    var interworking = false
    var accessNetworkType: String? = null
    var internetAvailable: Boolean? = null
    var passpoint = false
    var mbo = false
    var oweTransition = false
    var rnr = false
    var ftmResponder = false
    var opModeNotify = false
    var multipleBssid = false
    val vendorOuis = linkedSetOf<String>()

    /** 最大空間ストリーム数 (MIMO) */
    val streams: Int get() = maxOf(heStreams, vhtStreams, htStreams, 1)
}

object IeParser {
    fun parse(sr: ScanResult): ApDetails? {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.R) return null
        val raw = try {
            sr.informationElements.map { ie ->
                val bb = ie.bytes.duplicate()
                val a = ByteArray(bb.remaining())
                bb.get(a)
                RawIe(ie.id, ie.idExt, a)
            }
        } catch (_: Exception) {
            return null
        }
        val d = ApDetails(raw)
        for (ie in raw) {
            try {
                handle(d, ie)
            } catch (_: Exception) {
                // 壊れた IE は無視
            }
        }
        return d
    }

    private fun u8(a: ByteArray, i: Int) = a[i].toInt() and 0xff
    private fun u16(a: ByteArray, i: Int) = u8(a, i) or (u8(a, i + 1) shl 8)
    private fun be16(a: ByteArray, i: Int) = (u8(a, i) shl 8) or u8(a, i + 1)
    private fun u32(a: ByteArray, i: Int) = u16(a, i) or (u16(a, i + 2) shl 16)
    private fun bit(a: ByteArray, n: Int): Boolean =
        n / 8 < a.size && (u8(a, n / 8) shr (n % 8)) and 1 == 1
    private fun oui(a: ByteArray, i: Int) = "%02X%02X%02X".format(u8(a, i), u8(a, i + 1), u8(a, i + 2))

    /** 2 ビット × 8 の MCS マップから対応ストリーム数を数える */
    private fun nssFromMap(map: Int): Int = (0 until 8).count { (map shr (it * 2)) and 3 != 3 }

    private fun rate(b: Int): String {
        val r = (b and 0x7f) / 2.0
        return if (r % 1.0 == 0.0) r.toInt().toString() else r.toString()
    }

    private fun handle(d: ApDetails, ie: RawIe) {
        val a = ie.data
        when (ie.id) {
            1, 50 -> for (b in a) {
                val v = b.toInt() and 0xff
                val r = v and 0x7f
                if (v and 0x80 != 0 && r >= 120) {
                    if (r == 123) d.h2eOnly = true
                    continue
                }
                d.rates += rate(v)
                if (v and 0x80 != 0) d.basicRates += rate(v)
            }
            3 -> if (a.isNotEmpty()) d.dsChannel = u8(a, 0)
            5 -> if (a.size >= 2) d.dtimPeriod = u8(a, 1)
            7 -> if (a.size >= 2) {
                d.countryCode = String(a, 0, 2, Charsets.US_ASCII).filter { it.isLetter() }.ifBlank { null }
                if (a.size >= 3) d.countryEnv = when (a[2].toInt().toChar()) {
                    'I' -> "屋内のみ"
                    'O' -> "屋外のみ"
                    ' ' -> "屋内外"
                    else -> null
                }
                var i = 3
                while (i + 2 < a.size) {
                    val first = u8(a, i)
                    val n = u8(a, i + 1)
                    val p = a[i + 2].toInt()
                    if (first in 1..200 && n > 0 && p in 1..40) {
                        val range = if (n == 1) "CH $first" else "CH $first–${first + (n - 1) * (if (first > 14) 4 else 1)}"
                        d.countryPower += "$range: 最大 $p dBm"
                    }
                    i += 3
                }
            }
            11 -> if (a.size >= 5) {
                d.stationCount = u16(a, 0)
                d.channelUtil = u8(a, 2) * 100 / 255
                d.admissionCapacity = u16(a, 3)
            }
            32 -> if (a.isNotEmpty()) d.powerConstraint = u8(a, 0)
            35 -> if (a.isNotEmpty()) d.tpcTxPower = a[0].toInt()
            45 -> if (a.size >= 2) {
                d.ht = true
                val cap = u16(a, 0)
                d.htLdpc = cap and 0x1 != 0
                d.ht40 = cap and 0x2 != 0
                d.htGreenfield = cap and 0x10 != 0
                d.htSgi = cap and 0x60 != 0
                d.htStbc = cap and 0x80 != 0
                if (a.size >= 7) d.htStreams = (0 until 4).count { u8(a, 3 + it) != 0 }
            }
            61 -> if (a.size >= 2) d.htSecondary = when (u8(a, 1) and 3) {
                1 -> "上側 (+1)"
                3 -> "下側 (-1)"
                else -> "なし"
            }
            48 -> d.rsn = parseRsn(a)
            54 -> {
                d.dot11r = true
                if (a.size >= 2) d.mdid = "%04X".format(u16(a, 0))
                if (a.size >= 3) d.ftOverDs = u8(a, 2) and 1 != 0
            }
            70 -> {
                d.dot11k = true
                d.dot11kNeighbor = bit(a, 1)
            }
            71 -> d.multipleBssid = true
            107 -> {
                d.interworking = true
                if (a.isNotEmpty()) {
                    d.accessNetworkType = when (u8(a, 0) and 0x0f) {
                        0 -> "プライベート"
                        1 -> "ゲスト付きプライベート"
                        2 -> "有料公衆"
                        3 -> "無料公衆"
                        4 -> "個人デバイス"
                        5 -> "緊急サービス専用"
                        14 -> "テスト"
                        15 -> "ワイルドカード"
                        else -> null
                    }
                    d.internetAvailable = u8(a, 0) and 0x10 != 0
                }
            }
            127 -> {
                d.dot11v = d.dot11v || bit(a, 19)
                d.interworking = d.interworking || bit(a, 31)
                d.opModeNotify = bit(a, 62)
                d.ftmResponder = bit(a, 70)
                d.twtRequester = d.twtRequester || bit(a, 77)
                d.twtResponder = d.twtResponder || bit(a, 78)
            }
            191 -> if (a.size >= 4) {
                d.vht = true
                val cap = u32(a, 0)
                d.vht160 = (cap shr 2) and 3 != 0
                d.vhtLdpc = cap and 0x10 != 0
                d.vhtSgi = cap and 0x60 != 0
                d.vhtSuBf = (cap shr 11) and 1 != 0
                d.vhtMuBf = (cap shr 19) and 1 != 0
                if (a.size >= 6) d.vhtStreams = nssFromMap(u16(a, 4))
            }
            201 -> d.rnr = true
            221 -> if (a.size >= 4) handleVendor(d, a)
            255 -> handleExt(d, ie.ext, a)
        }
    }

    private fun handleExt(d: ApDetails, ext: Int, a: ByteArray) {
        when (ext) {
            35 -> if (a.size >= 17) { // HE Capabilities
                d.he = true
                d.twtRequester = d.twtRequester || u8(a, 0) and 0x02 != 0
                d.twtResponder = d.twtResponder || u8(a, 0) and 0x04 != 0
                val phy0 = u8(a, 6)
                d.he160 = phy0 and 0x18 != 0
                d.heSuBf = u8(a, 9) and 0x80 != 0
                d.heMuBf = u8(a, 10) and 0x02 != 0
                d.heOfdmaRu = true
                if (a.size >= 19) d.heStreams = nssFromMap(u16(a, 17))
            }
            36 -> if (a.size >= 4) { // HE Operation
                d.he = true
                val c = u8(a, 3)
                if (c and 0x80 == 0) d.bssColor = c and 0x3f
            }
            106 -> d.eht = true // EHT Operation
            107 -> d.mlo = true // Multi-Link
            108 -> { // EHT Capabilities
                d.eht = true
                if (a.size >= 3) d.eht320 = u8(a, 2) and 0x02 != 0
            }
        }
    }

    private fun handleVendor(d: ApDetails, a: ByteArray) {
        val o = oui(a, 0)
        val type = u8(a, 3)
        when {
            o == "0050F2" && type == 1 -> {
                d.wpa1 = true
                // version(2) + group(4) + count(2) + pairwise...
                if (a.size >= 14) {
                    val n = u16(a, 10)
                    for (k in 0 until n) if (12 + k * 4 + 4 <= a.size) d.wpa1Ciphers += cipherName(a, 12 + k * 4)
                }
            }
            o == "0050F2" && type == 2 -> d.wmm = true
            o == "0050F2" && type == 4 -> d.wps = parseWps(a)
            o == "506F9A" && type == 0x10 -> d.passpoint = true
            o == "506F9A" && type == 0x16 -> d.mbo = true
            o == "506F9A" && type == 0x1C -> d.oweTransition = true
            o == "0050F2" || o == "506F9A" -> {}
            else -> d.vendorOuis += o
        }
    }

    private fun cipherName(a: ByteArray, i: Int): String {
        val o = oui(a, i)
        val t = u8(a, i + 3)
        if (o != "000FAC" && o != "0050F2") return "$o:$t"
        return when (t) {
            0 -> "グループ暗号を使用"
            1 -> "WEP-40"
            2 -> "TKIP"
            4 -> "CCMP-128 (AES)"
            5 -> "WEP-104"
            6 -> "BIP-CMAC-128"
            7 -> "グループ通信不可"
            8 -> "GCMP-128"
            9 -> "GCMP-256"
            10 -> "CCMP-256"
            11 -> "BIP-GMAC-128"
            12 -> "BIP-GMAC-256"
            13 -> "BIP-CMAC-256"
            else -> "不明 ($t)"
        }
    }

    private fun akmName(a: ByteArray, i: Int): String {
        val o = oui(a, i)
        val t = u8(a, i + 3)
        if (o == "506F9A" && t == 2) return "DPP"
        if (o != "000FAC") return "$o:$t"
        return when (t) {
            1 -> "802.1X (エンタープライズ)"
            2 -> "PSK (事前共有キー)"
            3 -> "FT-802.1X"
            4 -> "FT-PSK"
            5 -> "802.1X-SHA256"
            6 -> "PSK-SHA256"
            7 -> "TDLS"
            8 -> "SAE (WPA3)"
            9 -> "FT-SAE"
            11 -> "Suite-B"
            12 -> "Suite-B 192bit"
            13 -> "FT-802.1X-SHA384"
            14 -> "FILS-SHA256"
            15 -> "FILS-SHA384"
            18 -> "OWE"
            19 -> "FT-PSK-SHA384"
            20 -> "PSK-SHA384"
            24 -> "SAE-EXT-KEY (WPA3)"
            25 -> "FT-SAE-EXT-KEY"
            else -> "不明 ($t)"
        }
    }

    private fun parseRsn(a: ByteArray): RsnInfo? {
        if (a.size < 2) return null
        val ver = u16(a, 0)
        var i = 2
        var group: String? = null
        val pw = mutableListOf<String>()
        val akm = mutableListOf<String>()
        var mfpc = false
        var mfpr = false
        var gm: String? = null
        if (i + 4 <= a.size) { group = cipherName(a, i); i += 4 }
        if (i + 2 <= a.size) {
            val n = u16(a, i); i += 2
            repeat(n) { if (i + 4 <= a.size) { pw += cipherName(a, i); i += 4 } }
        }
        if (i + 2 <= a.size) {
            val n = u16(a, i); i += 2
            repeat(n) { if (i + 4 <= a.size) { akm += akmName(a, i); i += 4 } }
        }
        if (i + 2 <= a.size) {
            val caps = u16(a, i); i += 2
            mfpr = caps and 0x40 != 0
            mfpc = caps and 0x80 != 0
        }
        if (i + 2 <= a.size) { // PMKID count
            val n = u16(a, i); i += 2 + n * 16
        }
        if (i + 4 <= a.size) gm = cipherName(a, i)
        return RsnInfo(ver, group, pw, akm, gm, mfpc, mfpr)
    }

    private fun parseWps(a: ByteArray): WpsInfo {
        val w = WpsInfo()
        var i = 4
        fun str(v: Int, l: Int) = String(a, v, l, Charsets.UTF_8)
            .filter { !it.isISOControl() }.trim().ifBlank { null }
        while (i + 4 <= a.size) {
            val t = be16(a, i)
            val l = be16(a, i + 2)
            val v = i + 4
            if (v + l > a.size) break
            when (t) {
                0x1044 -> if (l >= 1) w.state = when (u8(a, v)) { 1 -> "未設定"; 2 -> "設定済み"; else -> null }
                0x1057 -> if (l >= 1) w.locked = u8(a, v) != 0
                0x104A -> if (l >= 1 && w.version == null) w.version = "${u8(a, v) shr 4}.${u8(a, v) and 0xf}"
                0x1049 -> if (l >= 6 && oui(a, v) == "00372A" && u8(a, v + 3) == 0) {
                    w.version = "${u8(a, v + 5) shr 4}.${u8(a, v + 5) and 0xf}"
                }
                0x1021 -> w.manufacturer = str(v, l)
                0x1023 -> w.model = str(v, l)
                0x1024 -> w.modelNumber = str(v, l)
                0x1011 -> w.deviceName = str(v, l)
                0x1054 -> if (l >= 2) w.deviceType = when (be16(a, v)) {
                    1 -> "コンピューター"; 2 -> "入力機器"; 3 -> "プリンター/スキャナー"
                    4 -> "カメラ"; 5 -> "ストレージ"; 6 -> "ネットワーク機器"
                    7 -> "ディスプレイ"; 8 -> "マルチメディア"; 9 -> "ゲーム機"
                    10 -> "電話"; 11 -> "オーディオ"; else -> null
                }
                0x1008, 0x1053 -> if (l >= 2) {
                    val m = be16(a, v)
                    val list = buildList {
                        if (m and 0x0080 != 0) add("プッシュボタン")
                        if (m and 0x0008 != 0 || m and 0x0004 != 0) add("PIN")
                        if (m and 0x0100 != 0) add("キーパッド")
                        if (m and 0x0002 != 0) add("NFC")
                    }
                    if (list.isNotEmpty()) w.configMethods = list.joinToString("・")
                }
            }
            i = v + l
        }
        return w
    }
}

object IeNames {
    fun name(id: Int, ext: Int): String = if (id == 255) when (ext) {
        35 -> "HE Capabilities (Wi-Fi 6)"
        36 -> "HE Operation (Wi-Fi 6)"
        37 -> "UORA Parameter Set"
        38 -> "MU EDCA Parameter Set"
        39 -> "Spatial Reuse Parameter Set"
        59 -> "HE 6GHz Band Capabilities"
        106 -> "EHT Operation (Wi-Fi 7)"
        107 -> "Multi-Link (Wi-Fi 7 MLO)"
        108 -> "EHT Capabilities (Wi-Fi 7)"
        else -> "Extension $ext"
    } else when (id) {
        0 -> "SSID"
        1 -> "Supported Rates"
        3 -> "DS Parameter Set"
        5 -> "TIM"
        7 -> "Country"
        11 -> "BSS Load"
        32 -> "Power Constraint"
        35 -> "TPC Report"
        42 -> "ERP Information"
        45 -> "HT Capabilities (Wi-Fi 4)"
        48 -> "RSN (WPA2/WPA3)"
        50 -> "Extended Supported Rates"
        54 -> "Mobility Domain (802.11r)"
        59 -> "Supported Operating Classes"
        61 -> "HT Operation (Wi-Fi 4)"
        70 -> "RM Enabled Capabilities (802.11k)"
        71 -> "Multiple BSSID"
        74 -> "Overlapping BSS Scan Params"
        107 -> "Interworking"
        108 -> "Advertisement Protocol"
        111 -> "Roaming Consortium"
        127 -> "Extended Capabilities"
        191 -> "VHT Capabilities (Wi-Fi 5)"
        192 -> "VHT Operation (Wi-Fi 5)"
        195 -> "VHT Transmit Power Envelope"
        201 -> "Reduced Neighbor Report"
        221 -> "Vendor Specific"
        else -> "Element $id"
    }
}

/** MAC アドレス先頭 3 バイト (OUI) → メーカー名 */
object OuiDb {
    @Volatile
    private var map: Map<String, String> = emptyMap()

    fun init(ctx: Context) {
        if (map.isNotEmpty()) return
        map = try {
            ctx.assets.open("oui.txt").bufferedReader().useLines { lines ->
                lines.mapNotNull { l ->
                    val t = l.indexOf('\t')
                    if (t == 6) l.substring(0, 6) to l.substring(7) else null
                }.toMap()
            }
        } catch (_: Exception) {
            emptyMap()
        }
    }

    fun lookupOui(oui: String): String? = map[oui.uppercase()]

    fun isLocal(mac: String): Boolean =
        mac.take(2).toIntOrNull(16)?.let { it and 0x02 != 0 } ?: false

    /** 戻り値: (メーカー名, 推定かどうか) */
    fun vendor(mac: String): Pair<String, Boolean>? {
        val hex = mac.replace(":", "").uppercase()
        if (hex.length < 6) return null
        map[hex.substring(0, 6)]?.let { return it to false }
        if (isLocal(mac)) {
            // 仮想 AP はローカル管理ビットを立てただけのことが多いので、外して推定する
            val first = hex.substring(0, 2).toInt(16) and 0x02.inv()
            map["%02X".format(first) + hex.substring(2, 6)]?.let { return it to true }
        }
        return null
    }
}

// ───────────────────────── 理論速度・統計 ─────────────────────────

object PhyRate {
    // 1 ストリームあたりの最大 PHY レート (Mbps)
    private val ht = mapOf(20 to 72.2, 40 to 150.0)
    private val vht = mapOf(20 to 86.7, 40 to 200.0, 80 to 433.3, 160 to 866.7)
    private val he = mapOf(20 to 143.4, 40 to 286.8, 80 to 600.5, 160 to 1201.0)
    private val eht = mapOf(20 to 172.1, 40 to 344.1, 80 to 720.6, 160 to 1441.2, 320 to 2882.4)

    /** (Mbps, 説明) */
    fun max(ap: AccessPoint): Pair<Double, String> {
        val d = ap.details
        val std = ap.standard ?: ""
        val w = ap.widthMhz
        val (table, name) = when {
            d?.eht == true || std.contains("Wi-Fi 7") -> eht to "Wi-Fi 7"
            d?.he == true || std.contains("Wi-Fi 6") -> he to "Wi-Fi 6"
            d?.vht == true || std.contains("Wi-Fi 5") -> vht to "Wi-Fi 5"
            d?.ht == true || std.contains("Wi-Fi 4") -> ht to "Wi-Fi 4"
            else -> return 54.0 to "802.11a/g"
        }
        val perStream = table[w] ?: table.entries.filter { it.key <= w }.maxByOrNull { it.key }?.value ?: table.values.first()
        val n = d?.streams ?: 1
        return perStream * n to "$name · ${w}MHz · ${n}ストリーム"
    }
}

data class SignalStats(val avg: Double, val min: Int, val max: Int, val sd: Double, val n: Int)

fun signalStats(samples: List<Sample>): SignalStats? {
    if (samples.isEmpty()) return null
    val v = samples.map { it.rssi }
    val avg = v.average()
    val sd = sqrt(v.sumOf { (it - avg) * (it - avg) } / v.size)
    return SignalStats(avg, v.min(), v.max(), sd, v.size)
}

fun securityTypeName(t: Int): String = when (t) {
    0 -> "オープン"
    1 -> "WEP"
    2 -> "WPA/WPA2-PSK"
    3 -> "WPA/WPA2-エンタープライズ"
    4 -> "WPA3-SAE"
    5 -> "WPA3-エンタープライズ 192bit"
    6 -> "OWE (拡張オープン)"
    7 -> "WAPI-PSK"
    8 -> "WAPI-証明書"
    9 -> "WPA3-エンタープライズ"
    10 -> "OSEN"
    11 -> "Passpoint R1/R2"
    12 -> "Passpoint R3"
    13 -> "DPP (Easy Connect)"
    else -> "不明 ($t)"
}
