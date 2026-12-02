package com.example.wifianalyzer

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.net.wifi.SupplicantState
import android.net.wifi.WifiManager
import android.os.Build
import android.os.SystemClock
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.ContextCompat

data class Sample(val time: Long, val rssi: Int)

data class ConnectionInfo(
    val ssid: String,
    val bssid: String?,
    val rssi: Int,
    val linkSpeed: Int,
    val txSpeed: Int?,
    val rxSpeed: Int?,
    val frequency: Int,
    val ip: String,
    val gateway: String,
    val dns: String,
    val standard: String?,
)

const val SCAN_INTERVAL_MS = 5_000L
const val HISTORY_MS = 3 * 60_000L
private const val MAX_RESULT_AGE_US = 90_000_000L

class WifiScanner(private val ctx: Context) {
    val wm = ctx.applicationContext.getSystemService(Context.WIFI_SERVICE) as WifiManager

    var accessPoints by mutableStateOf<List<AccessPoint>>(emptyList()); private set
    var history by mutableStateOf<Map<String, List<Sample>>>(emptyMap()); private set
    /** 履歴に残っている AP の最新情報（現在見えなくなった AP も含む） */
    var known by mutableStateOf<Map<String, AccessPoint>>(emptyMap()); private set
    var lastUpdate by mutableLongStateOf(0L); private set
    var throttled by mutableStateOf(false); private set
    var connection by mutableStateOf<ConnectionInfo?>(null); private set

    private var registered = false
    private val firstSeenMap = HashMap<String, Long>()
    private val lastTs = HashMap<String, Long>()

    fun firstSeen(bssid: String): Long? = firstSeenMap[bssid]

    val isWifiEnabled: Boolean get() = wm.isWifiEnabled

    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = readResults()
    }

    fun register() {
        if (registered) return
        ContextCompat.registerReceiver(
            ctx, receiver, IntentFilter(WifiManager.SCAN_RESULTS_AVAILABLE_ACTION),
            ContextCompat.RECEIVER_NOT_EXPORTED,
        )
        registered = true
    }

    fun unregister() {
        if (!registered) return
        ctx.unregisterReceiver(receiver)
        registered = false
    }

    @Suppress("DEPRECATION")
    fun scan() {
        val ok = try {
            wm.startScan()
        } catch (_: SecurityException) {
            false
        }
        throttled = !ok && wm.isWifiEnabled
        readResults()
    }

    fun readResults() {
        val results = try {
            wm.scanResults
        } catch (_: SecurityException) {
            return
        } ?: return

        val now = System.currentTimeMillis()
        val nowUs = SystemClock.elapsedRealtime() * 1000
        val list = results
            .filter { nowUs - it.timestamp < MAX_RESULT_AGE_US }
            .map { AccessPoint.from(it) }
            .sortedByDescending { it.rssi }
            .distinctBy { it.bssid }
        accessPoints = list
        lastUpdate = now
        for (ap in list) firstSeenMap.getOrPut(ap.bssid) { now }

        val hist = history.toMutableMap()
        for (ap in list) {
            val prev = hist[ap.bssid].orEmpty()
            // 同じスキャン結果 (タイムスタンプが同じ) を重複して記録しない
            val fresh = ap.timestampUs == 0L || lastTs[ap.bssid] != ap.timestampUs
            lastTs[ap.bssid] = ap.timestampUs
            hist[ap.bssid] = (if (fresh) prev + Sample(now, ap.rssi) else prev).filter { now - it.time <= HISTORY_MS }
        }
        hist.entries.removeAll { it.value.isEmpty() || now - it.value.last().time > HISTORY_MS }
        history = hist
        known = (known + list.associateBy { it.bssid }).filterKeys { it in hist }

        refreshConnection()
    }

    @Suppress("DEPRECATION")
    fun refreshConnection() {
        val info = try {
            wm.connectionInfo
        } catch (_: SecurityException) {
            null
        }
        if (info == null || info.supplicantState != SupplicantState.COMPLETED) {
            connection = null
            return
        }
        val dhcp = wm.dhcpInfo
        val bssid = info.bssid?.lowercase()?.takeIf { it != "02:00:00:00:00:00" }
        connection = ConnectionInfo(
            ssid = info.ssid?.removeSurrounding("\"")?.takeIf { it != "<unknown ssid>" } ?: "(不明)",
            bssid = bssid,
            rssi = info.rssi,
            linkSpeed = info.linkSpeed,
            txSpeed = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) info.txLinkSpeedMbps else null,
            rxSpeed = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) info.rxLinkSpeedMbps else null,
            frequency = info.frequency,
            ip = WifiUtil.formatIp(info.ipAddress),
            gateway = WifiUtil.formatIp(dhcp?.gateway ?: 0),
            dns = WifiUtil.formatIp(dhcp?.dns1 ?: 0),
            standard = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R)
                WifiUtil.standardName(info.wifiStandard, WifiUtil.bandOf(info.frequency)) else null,
        )
    }
}
