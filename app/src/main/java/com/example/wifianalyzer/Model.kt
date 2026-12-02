package com.example.wifianalyzer

import android.net.wifi.ScanResult
import android.os.Build
import androidx.compose.ui.graphics.Color
import kotlin.math.abs
import kotlin.math.log10
import kotlin.math.pow

enum class Band(val label: String) { B24("2.4 GHz"), B5("5 GHz"), B6("6 GHz"), OTHER("その他") }

data class AccessPoint(
    val ssid: String,
    val bssid: String,
    val rssi: Int,
    val frequency: Int,
    val channel: Int,
    val centerFrequency: Int,
    val centerChannel: Int,
    val widthMhz: Int,
    val band: Band,
    val security: String,
    val capabilities: String,
    val standard: String?,
    val wps: Boolean,
    val details: ApDetails? = null,
    val rtt: Boolean = false,
    val passpoint: Boolean = false,
    val operatorName: String? = null,
    val venueName: String? = null,
    val mldMac: String? = null,
    val mloLinkId: Int? = null,
    val securityTypes: List<String> = emptyList(),
    val timestampUs: Long = 0,
) {
    val vendor: Pair<String, Boolean>? get() = OuiDb.vendor(bssid)

    val hidden: Boolean get() = ssid.isBlank()
    val displayName: String get() = ssid.ifBlank { "(非公開 SSID)" }
    val quality: Int get() = ((rssi + 100) * 2).coerceIn(0, 100)
    val isInsecure: Boolean get() = security == "オープン" || security == "WEP"

    /** 自由空間伝搬損失モデルによるおおよその距離（障害物は考慮しない） */
    val distanceMeters: Double
        get() = 10.0.pow((27.55 - 20 * log10(frequency.toDouble()) + abs(rssi)) / 20.0)

    companion object {
        @Suppress("DEPRECATION")
        fun from(sr: ScanResult): AccessPoint {
            val width = WifiUtil.widthOf(sr.channelWidth)
            val center = if (width > 20 && sr.centerFreq0 > 0) sr.centerFreq0 else sr.frequency
            val caps = sr.capabilities ?: ""
            return AccessPoint(
                ssid = sr.SSID ?: "",
                bssid = (sr.BSSID ?: "").lowercase(),
                rssi = sr.level,
                frequency = sr.frequency,
                channel = WifiUtil.channelOf(sr.frequency),
                centerFrequency = center,
                centerChannel = WifiUtil.channelOf(center),
                widthMhz = width,
                band = WifiUtil.bandOf(sr.frequency),
                security = WifiUtil.securityOf(caps),
                capabilities = caps,
                standard = WifiUtil.standardOf(sr),
                wps = caps.contains("WPS"),
                details = IeParser.parse(sr),
                rtt = sr.is80211mcResponder,
                passpoint = sr.isPasspointNetwork,
                operatorName = sr.operatorFriendlyName?.toString()?.ifBlank { null },
                venueName = sr.venueName?.toString()?.ifBlank { null },
                mldMac = if (Build.VERSION.SDK_INT >= 33) sr.apMldMacAddress?.toString() else null,
                mloLinkId = if (Build.VERSION.SDK_INT >= 33) sr.apMloLinkId.takeIf { it >= 0 } else null,
                securityTypes = if (Build.VERSION.SDK_INT >= 33) sr.securityTypes.map { securityTypeName(it) } else emptyList(),
                timestampUs = sr.timestamp,
            )
        }
    }
}

object WifiUtil {
    fun bandOf(f: Int): Band = when (f) {
        in 2400..2500 -> Band.B24
        in 4900..5899 -> Band.B5
        in 5925..7125 -> Band.B6
        else -> Band.OTHER
    }

    fun channelOf(f: Int): Int = when {
        f == 2484 -> 14
        f in 2400..2483 -> (f - 2407) / 5
        f in 4900..5899 -> (f - 5000) / 5
        f == 5935 -> 2
        f in 5950..7125 -> (f - 5950) / 5
        else -> 0
    }

    fun widthOf(cw: Int): Int = when (cw) {
        1 -> 40
        2 -> 80
        3, 4 -> 160
        5 -> 320
        else -> 20
    }

    fun securityOf(c: String): String = when {
        c.contains("EAP") -> "エンタープライズ"
        c.contains("SAE") && c.contains("PSK") -> "WPA2/WPA3"
        c.contains("SAE") -> "WPA3"
        c.contains("OWE") -> "OWE"
        c.contains("RSN") || c.contains("WPA2") -> "WPA2"
        c.contains("WPA") -> "WPA"
        c.contains("WEP") -> "WEP"
        else -> "オープン"
    }

    fun standardOf(sr: ScanResult): String? {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.R) return null
        return standardName(sr.wifiStandard, bandOf(sr.frequency))
    }

    fun standardName(std: Int, band: Band): String? = when (std) {
        1 -> "レガシー (a/b/g)"
        4 -> "Wi-Fi 4 (n)"
        5 -> "Wi-Fi 5 (ac)"
        6 -> if (band == Band.B6) "Wi-Fi 6E (ax)" else "Wi-Fi 6 (ax)"
        7 -> "WiGig (ad)"
        8 -> "Wi-Fi 7 (be)"
        else -> null
    }

    fun signalColor(rssi: Int): Color = when {
        rssi >= -55 -> Color(0xFF16A34A)
        rssi >= -67 -> Color(0xFF65A30D)
        rssi >= -75 -> Color(0xFFD97706)
        rssi >= -85 -> Color(0xFFEA580C)
        else -> Color(0xFFDC2626)
    }

    fun signalLabel(rssi: Int): String = when {
        rssi >= -55 -> "非常に強い"
        rssi >= -67 -> "強い"
        rssi >= -75 -> "普通"
        rssi >= -85 -> "弱い"
        else -> "非常に弱い"
    }

    fun signalLevel(rssi: Int): Int = when {
        rssi >= -55 -> 4
        rssi >= -67 -> 3
        rssi >= -75 -> 2
        rssi >= -85 -> 1
        else -> 0
    }

    private val palette = listOf(
        0xFF2563EB, 0xFFDC2626, 0xFF059669, 0xFFD97706, 0xFF7C3AED, 0xFFDB2777,
        0xFF0891B2, 0xFF65A30D, 0xFFEA580C, 0xFF4F46E5, 0xFF0D9488, 0xFFB45309,
        0xFF9333EA, 0xFFE11D48, 0xFF0284C7, 0xFF16A34A,
    ).map { Color(it) }

    fun apColor(bssid: String): Color = palette[Math.floorMod(bssid.hashCode(), palette.size)]

    fun formatIp(i: Int): String =
        if (i == 0) "-" else "${i and 0xff}.${i shr 8 and 0xff}.${i shr 16 and 0xff}.${i shr 24 and 0xff}"
}
