package com.example.wifianalyzer

import android.content.Context
import android.content.pm.PackageManager
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.net.wifi.ScanResult
import android.net.wifi.WifiManager
import android.os.Build
import java.net.Inet4Address
import java.net.Inet6Address

typealias Rows = List<Pair<String, String>>

private fun yn(b: Boolean) = if (b) "✓ 対応" else "✗ 非対応"

/** 接続中 Wi-Fi のネットワーク層の詳細 */
@Suppress("DEPRECATION")
fun networkDetails(ctx: Context): Rows {
    val cm = ctx.getSystemService(ConnectivityManager::class.java) ?: return emptyList()
    val net = cm.allNetworks.firstOrNull {
        cm.getNetworkCapabilities(it)?.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) == true
    } ?: return emptyList()
    val lp = cm.getLinkProperties(net)
    val nc = cm.getNetworkCapabilities(net)
    val rows = mutableListOf<Pair<String, String>>()

    lp?.let { p ->
        p.interfaceName?.let { rows += "インターフェース" to it }
        p.linkAddresses.filter { it.address is Inet4Address }.forEach {
            rows += "IPv4" to "${it.address.hostAddress}/${it.prefixLength}"
        }
        p.linkAddresses.filter { it.address is Inet6Address }.forEach {
            val a = it.address as Inet6Address
            val kind = when {
                a.isLinkLocalAddress -> "リンクローカル"
                a.hostAddress?.startsWith("fd") == true || a.hostAddress?.startsWith("fc") == true -> "ULA"
                else -> "グローバル"
            }
            rows += "IPv6 ($kind)" to "${a.hostAddress?.substringBefore('%')}/${it.prefixLength}"
        }
        p.routes.filter { it.isDefaultRoute && it.gateway != null }.forEach {
            rows += "デフォルトルート" to (it.gateway?.hostAddress?.substringBefore('%') ?: "-")
        }
        if (p.dnsServers.isNotEmpty()) {
            rows += "DNS サーバー" to p.dnsServers.joinToString("\n") { it.hostAddress?.substringBefore('%') ?: "" }
        }
        p.domains?.takeIf { it.isNotBlank() }?.let { rows += "検索ドメイン" to it }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q && p.mtu > 0) rows += "MTU" to "${p.mtu}"
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            rows += "プライベート DNS" to when {
                p.privateDnsServerName != null -> "有効 (${p.privateDnsServerName})"
                p.isPrivateDnsActive -> "有効 (自動)"
                else -> "無効"
            }
        }
        p.httpProxy?.let { rows += "プロキシ" to "${it.host}:${it.port}" }
    }
    nc?.let { c ->
        rows += "推定帯域 (下り)" to "%.1f Mbps".format(c.linkDownstreamBandwidthKbps / 1000.0)
        rows += "推定帯域 (上り)" to "%.1f Mbps".format(c.linkUpstreamBandwidthKbps / 1000.0)
        rows += "インターネット疎通" to
            if (c.hasCapability(NetworkCapabilities.NET_CAPABILITY_VALIDATED)) "✓ 確認済み" else "✗ 未確認"
        if (c.hasCapability(NetworkCapabilities.NET_CAPABILITY_CAPTIVE_PORTAL)) {
            rows += "ログインページ" to "必要 (キャプティブポータル)"
        }
        rows += "従量制" to
            if (c.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED)) "いいえ" else "はい"
    }
    return rows
}

/** 接続中 AP との無線リンクの追加情報 */
@Suppress("DEPRECATION")
fun wifiLinkDetails(wm: WifiManager): Rows {
    val info = try {
        wm.connectionInfo
    } catch (_: SecurityException) {
        null
    } ?: return emptyList()
    val rows = mutableListOf<Pair<String, String>>()
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
        rows += "最大対応速度" to "送信 ${info.maxSupportedTxLinkSpeedMbps} / 受信 ${info.maxSupportedRxLinkSpeedMbps} Mbps"
    }
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
        val t = info.currentSecurityType
        if (t >= 0) rows += "接続方式" to securityTypeName(t)
    }
    rows += "非公開 SSID" to if (info.hiddenSSID) "はい" else "いいえ"
    if (info.networkId >= 0) rows += "ネットワーク ID" to "${info.networkId}"
    val mac = info.macAddress
    rows += "この端末の MAC" to when {
        mac == null || mac == "02:00:00:00:00:00" -> "取得不可 (プライバシー保護)"
        OuiDb.isLocal(mac) -> "${mac.uppercase()} (ランダム化)"
        else -> "${mac.uppercase()} (端末固有)"
    }
    if (Build.VERSION.SDK_INT >= 33) {
        info.apMldMacAddress?.let { rows += "AP の MLD MAC" to it.toString().uppercase() }
        val links = info.associatedMloLinks
        if (links.isNotEmpty()) {
            rows += "MLO リンク" to links.joinToString("\n") {
                "リンク${it.linkId}: ${it.band.let { b -> when (b) { 1 -> "2.4GHz"; 2 -> "5GHz"; 8 -> "6GHz"; else -> "帯域$b" } }} CH${it.channel}"
            }
        }
    }
    return rows
}

/** この端末自体の Wi-Fi 対応機能 */
fun deviceCapabilities(ctx: Context, wm: WifiManager): Rows {
    val pm = ctx.packageManager
    val rows = mutableListOf<Pair<String, String>>()
    rows += "5 GHz" to yn(wm.is5GHzBandSupported)
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) rows += "6 GHz" to yn(wm.is6GHzBandSupported)
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) rows += "60 GHz (WiGig)" to yn(wm.is60GHzBandSupported)
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
        rows += "Wi-Fi 5 (ac)" to yn(wm.isWifiStandardSupported(ScanResult.WIFI_STANDARD_11AC))
        rows += "Wi-Fi 6 (ax)" to yn(wm.isWifiStandardSupported(ScanResult.WIFI_STANDARD_11AX))
    }
    if (Build.VERSION.SDK_INT >= 33) {
        rows += "Wi-Fi 7 (be)" to yn(wm.isWifiStandardSupported(ScanResult.WIFI_STANDARD_11BE))
    }
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
        rows += "WPA3-SAE" to yn(wm.isWpa3SaeSupported)
        rows += "WPA3 192bit" to yn(wm.isWpa3SuiteBSupported)
        rows += "OWE (拡張オープン)" to yn(wm.isEnhancedOpenSupported)
    }
    rows += "Wi-Fi Direct" to yn(wm.isP2pSupported)
    rows += "Wi-Fi Aware" to yn(pm.hasSystemFeature(PackageManager.FEATURE_WIFI_AWARE))
    rows += "Passpoint" to yn(pm.hasSystemFeature(PackageManager.FEATURE_WIFI_PASSPOINT))
    rows += "測距 (RTT/11mc)" to yn(pm.hasSystemFeature(PackageManager.FEATURE_WIFI_RTT))
    rows += "TDLS" to yn(wm.isTdlsSupported)
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
        rows += "STA+AP 同時動作" to yn(wm.isStaApConcurrencySupported)
    }
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
        rows += "デュアルバンド AP" to yn(wm.isBridgedApConcurrencySupported)
        rows += "Make-before-break" to yn(wm.isMakeBeforeBreakWifiSwitchingSupported)
    }
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) rows += "信号レベル段階" to "${wm.maxSignalLevel + 1} 段階"
    return rows
}
