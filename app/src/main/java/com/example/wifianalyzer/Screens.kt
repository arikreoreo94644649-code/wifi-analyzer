@file:OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)

package com.example.wifianalyzer

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.util.Locale
import kotlin.math.abs
import kotlin.math.log10
import kotlin.math.pow

// ───────────────────────── 共通部品 ─────────────────────────

@Composable
fun BandChips(selected: Band?, includeAll: Boolean, aps: List<AccessPoint>, onSelect: (Band?) -> Unit) {
    val counts = aps.groupingBy { it.band }.eachCount()
    Row(
        Modifier
            .horizontalScroll(rememberScrollState())
            .padding(horizontal = 12.dp, vertical = 4.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        if (includeAll) {
            FilterChip(selected == null, { onSelect(null) }, label = { Text("すべて (${aps.size})") })
        }
        listOf(Band.B24, Band.B5, Band.B6).forEach { b ->
            FilterChip(selected == b, { onSelect(b) }, label = { Text("${b.label} (${counts[b] ?: 0})") })
        }
    }
}

@Composable
fun SignalBars(rssi: Int, modifier: Modifier = Modifier) {
    val level = WifiUtil.signalLevel(rssi)
    val on = WifiUtil.signalColor(rssi)
    val off = MaterialTheme.colorScheme.outlineVariant
    Canvas(modifier.size(22.dp, 16.dp)) {
        val bw = size.width / 5.6f
        for (i in 0 until 4) {
            val h = size.height * (i + 1) / 4f
            drawRoundRect(
                color = if (i < level) on else off,
                topLeft = Offset(i * bw * 1.45f, size.height - h),
                size = Size(bw, h),
                cornerRadius = CornerRadius(1.5.dp.toPx()),
            )
        }
    }
}

@Composable
fun Dot(color: Color, size: Int = 10) {
    Box(
        Modifier
            .size(size.dp)
            .clip(CircleShape)
            .background(color)
    )
}

@Composable
fun Tag(text: String, warn: Boolean = false) {
    val bg = if (warn) MaterialTheme.colorScheme.errorContainer else MaterialTheme.colorScheme.secondaryContainer
    val fg = if (warn) MaterialTheme.colorScheme.onErrorContainer else MaterialTheme.colorScheme.onSecondaryContainer
    Surface(color = bg, shape = RoundedCornerShape(6.dp)) {
        Text(
            text, color = fg, style = MaterialTheme.typography.labelMedium,
            modifier = Modifier.padding(horizontal = 7.dp, vertical = 2.dp),
        )
    }
}

@Composable
fun InfoRow(label: String, value: String, mono: Boolean = false) {
    Row(Modifier.padding(vertical = 3.dp)) {
        Text(
            label, Modifier.width(110.dp),
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            style = MaterialTheme.typography.bodyMedium,
        )
        Text(
            value, Modifier.weight(1f),
            style = MaterialTheme.typography.bodyMedium,
            fontFamily = if (mono) FontFamily.Monospace else FontFamily.Default,
        )
    }
}

@Composable
fun SectionTitle(text: String) {
    Text(
        text, style = MaterialTheme.typography.titleSmall,
        color = MaterialTheme.colorScheme.primary,
        modifier = Modifier.padding(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 4.dp),
    )
}

@Composable
fun EmptyState(text: String = "アクセスポイントが見つかりません。\nスキャン結果を待っています…") {
    Box(
        Modifier
            .fillMaxWidth()
            .padding(48.dp), contentAlignment = Alignment.Center
    ) {
        Text(text, color = MaterialTheme.colorScheme.onSurfaceVariant, style = MaterialTheme.typography.bodyMedium)
    }
}

// ───────────────────────── 一覧 ─────────────────────────

enum class SortMode(val label: String) { SIGNAL("信号強度"), NAME("名前"), CHANNEL("チャンネル") }

@Composable
fun ApListScreen(scanner: WifiScanner, onOpen: (String) -> Unit) {
    var band by rememberSaveable { mutableStateOf<Band?>(null) }
    var sort by rememberSaveable { mutableStateOf(SortMode.SIGNAL) }
    val connected = scanner.connection?.bssid
    val all = scanner.accessPoints
    val list = remember(all, band, sort) {
        val f = all.filter { band == null || it.band == band }
        when (sort) {
            SortMode.SIGNAL -> f.sortedByDescending { it.rssi }
            SortMode.NAME -> f.sortedWith(compareBy<AccessPoint> { it.hidden }.thenBy { it.ssid.lowercase() })
            SortMode.CHANNEL -> f.sortedWith(compareBy<AccessPoint> { it.frequency }.thenByDescending { it.rssi })
        }
    }

    Column(Modifier.fillMaxSize()) {
        BandChips(band, includeAll = true, aps = all) { band = it }
        Row(
            Modifier.padding(horizontal = 12.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Text("並び替え", style = MaterialTheme.typography.labelMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
            SortMode.entries.forEach { m ->
                FilterChip(sort == m, { sort = m }, label = { Text(m.label) })
            }
        }
        LazyColumn(
            contentPadding = PaddingValues(12.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            if (list.isEmpty()) item { EmptyState() }
            items(list, key = { it.bssid }) { ap ->
                ApCard(ap, connected = ap.bssid == connected) { onOpen(ap.bssid) }
            }
        }
    }
}

@Composable
fun ApCard(ap: AccessPoint, connected: Boolean, onClick: () -> Unit) {
    ElevatedCard(onClick = onClick, modifier = Modifier.fillMaxWidth()) {
        Column(Modifier.padding(14.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Dot(WifiUtil.apColor(ap.bssid))
                Spacer(Modifier.width(8.dp))
                Text(
                    ap.displayName,
                    modifier = Modifier.weight(1f, fill = false),
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                    fontStyle = if (ap.hidden) FontStyle.Italic else FontStyle.Normal,
                    maxLines = 1, overflow = TextOverflow.Ellipsis,
                )
                if (connected) {
                    Spacer(Modifier.width(6.dp))
                    Surface(color = MaterialTheme.colorScheme.primary, shape = RoundedCornerShape(50)) {
                        Text(
                            "接続中", color = MaterialTheme.colorScheme.onPrimary,
                            style = MaterialTheme.typography.labelSmall,
                            modifier = Modifier.padding(horizontal = 8.dp, vertical = 2.dp),
                        )
                    }
                }
                Spacer(Modifier.weight(0.001f).widthIn(min = 8.dp))
                SignalBars(ap.rssi)
                Spacer(Modifier.width(6.dp))
                Text(
                    "${ap.rssi} dBm", color = WifiUtil.signalColor(ap.rssi),
                    fontWeight = FontWeight.Bold, style = MaterialTheme.typography.bodyMedium,
                )
            }
            Spacer(Modifier.height(6.dp))
            Text(
                "CH ${ap.channel} · ${ap.band.label} · ${ap.widthMhz} MHz 幅",
                style = MaterialTheme.typography.bodyMedium,
            )
            Spacer(Modifier.height(6.dp))
            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Tag(ap.security, warn = ap.isInsecure)
                ap.standard?.let { Tag(it) }
                if (ap.wps) Tag("WPS")
            }
            Spacer(Modifier.height(4.dp))
            Text(
                ap.bssid.uppercase() + (ap.vendor?.let { "  ·  " + it.first + if (it.second) "?" else "" } ?: ""),
                style = MaterialTheme.typography.bodySmall,
                fontFamily = FontFamily.Monospace, color = MaterialTheme.colorScheme.onSurfaceVariant,
                maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
            ap.details?.let { d ->
                val parts = buildList {
                    add("${d.streams}x${d.streams}")
                    add(String.format(Locale.JAPAN, "最大 %.0f Mbps", PhyRate.max(ap).first))
                    d.stationCount?.let { add("${it} 台接続") }
                    d.channelUtil?.let { add("使用率 ${it}%") }
                    if (d.dot11k || d.dot11v || d.dot11r) add("11" + listOfNotNull(
                        if (d.dot11k) "k" else null, if (d.dot11v) "v" else null, if (d.dot11r) "r" else null,
                    ).joinToString("/"))
                }
                Text(
                    parts.joinToString(" · "), style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            LinearProgressIndicator(
                progress = { ap.quality / 100f },
                color = WifiUtil.signalColor(ap.rssi),
                trackColor = MaterialTheme.colorScheme.surfaceVariant,
                strokeCap = StrokeCap.Round,
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(top = 8.dp),
            )
        }
    }
}

// ───────────────────────── チャンネルグラフ ─────────────────────────

@Composable
fun ChannelScreen(scanner: WifiScanner, onOpen: (String) -> Unit) {
    var band by rememberSaveable { mutableStateOf(Band.B24) }
    val all = scanner.accessPoints
    val aps = all.filter { it.band == band }
    val connected = scanner.connection?.bssid

    Column(
        Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
    ) {
        BandChips(band, includeAll = false, aps = all) { if (it != null) band = it }
        if (band != Band.B24) {
            Text(
                "← 横にスクロールできます →",
                style = MaterialTheme.typography.labelSmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.padding(horizontal = 16.dp),
            )
        }
        ChannelGraph(
            aps, band, connected,
            Modifier
                .fillMaxWidth()
                .height(360.dp)
                .padding(end = 8.dp)
        )
        SectionTitle("凡例（${aps.size} 件）")
        if (aps.isEmpty()) EmptyState("この帯域のアクセスポイントはありません。")
        FlowRow(
            Modifier.padding(horizontal = 16.dp, vertical = 4.dp),
            horizontalArrangement = Arrangement.spacedBy(14.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp),
        ) {
            aps.sortedByDescending { it.rssi }.forEach { ap ->
                Row(Modifier.clickable { onOpen(ap.bssid) }, verticalAlignment = Alignment.CenterVertically) {
                    Dot(WifiUtil.apColor(ap.bssid), 9)
                    Spacer(Modifier.width(5.dp))
                    Text(
                        "${ap.displayName}  CH${ap.centerChannel} · ${ap.rssi}",
                        style = MaterialTheme.typography.bodySmall,
                        fontWeight = if (ap.bssid == connected) FontWeight.Bold else FontWeight.Normal,
                    )
                }
            }
        }
        Spacer(Modifier.height(16.dp))
    }
}

// ───────────────────────── 信号推移 ─────────────────────────

@Composable
fun HistoryScreen(scanner: WifiScanner) {
    var band by rememberSaveable { mutableStateOf<Band?>(null) }
    var hidden by remember { mutableStateOf(setOf<String>()) }
    val known = scanner.known
    val ordered = scanner.history.entries
        .filter { band == null || known[it.key]?.band == band }
        .sortedByDescending { it.value.lastOrNull()?.rssi ?: -127 }
    val visible = ordered.filter { it.key !in hidden }.associate { it.key to it.value }

    Column(
        Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
    ) {
        BandChips(band, includeAll = true, aps = known.values.toList()) { band = it }
        Text(
            "過去 3 分間の信号強度。下の一覧をタップすると表示を切り替えます。",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier.padding(horizontal = 16.dp, vertical = 4.dp),
        )
        TimeGraph(
            visible, now = scanner.lastUpdate,
            modifier = Modifier
                .fillMaxWidth()
                .height(300.dp)
                .padding(end = 12.dp)
        )
        Row(Modifier.padding(horizontal = 8.dp)) {
            TextButton(onClick = { hidden = emptySet() }) { Text("すべて表示") }
            TextButton(onClick = { hidden = ordered.drop(5).map { it.key }.toSet() }) { Text("上位 5 件のみ") }
            TextButton(onClick = { hidden = ordered.map { it.key }.toSet() }) { Text("すべて非表示") }
        }
        if (ordered.isEmpty()) EmptyState()
        ordered.forEach { (bssid, samples) ->
            val ap = known[bssid]
            val shown = bssid !in hidden
            Row(
                Modifier
                    .fillMaxWidth()
                    .clickable { hidden = if (shown) hidden + bssid else hidden - bssid }
                    .padding(horizontal = 16.dp, vertical = 8.dp)
                    .alpha(if (shown) 1f else 0.4f),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Dot(WifiUtil.apColor(bssid), 12)
                Spacer(Modifier.width(10.dp))
                Column(Modifier.weight(1f)) {
                    Text(ap?.displayName ?: bssid, style = MaterialTheme.typography.bodyMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    Text(
                        "CH ${ap?.channel ?: "-"} · ${ap?.band?.label ?: ""} · 最小 ${samples.minOf { it.rssi }} / 最大 ${samples.maxOf { it.rssi }}",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
                val last = samples.last().rssi
                Text("$last dBm", color = WifiUtil.signalColor(last), fontWeight = FontWeight.Bold)
            }
        }
        Spacer(Modifier.height(16.dp))
    }
}

// ───────────────────────── チャンネル評価 ─────────────────────────

data class ChannelScore(val channel: Int, val count: Int, val powerDbm: Double?, val stars: Int, val group: String = "")

private fun starsFor(p: Double?): Int = when {
    p == null || p < -85 -> 5
    p < -75 -> 4
    p < -65 -> 3
    p < -55 -> 2
    else -> 1
}

private fun toDbm(mw: Double): Double? = if (mw > 0) 10 * log10(mw) else null

fun score24(aps: List<AccessPoint>): List<ChannelScore> = (1..13).map { ch ->
    var mw = 0.0
    var n = 0
    for (ap in aps) {
        val reach = ap.widthMhz / 10f + 2f
        val d = abs(ap.centerChannel - ch).toFloat()
        if (d < reach) {
            n++
            mw += 10.0.pow(ap.rssi / 10.0) * (1 - d / reach)
        }
    }
    val p = toDbm(mw)
    ChannelScore(ch, n, p, starsFor(p))
}

private val w52 = listOf(36, 40, 44, 48)
private val w53 = listOf(52, 56, 60, 64)
private val w56 = (100..144 step 4).toList()

fun score5(aps: List<AccessPoint>): List<ChannelScore> {
    val covered = mutableMapOf<Int, MutableList<AccessPoint>>()
    for (ap in aps) {
        val half = ap.widthMhz / 10
        var c = ap.centerChannel - half + 2
        while (c <= ap.centerChannel + half - 2) {
            covered.getOrPut(c) { mutableListOf() }.add(ap)
            c += 4
        }
        if (ap.widthMhz <= 20) covered.getOrPut(ap.channel) { mutableListOf() }
    }
    val channels = (w52 + w53 + w56 + covered.keys).distinct().sorted()
    return channels.map { ch ->
        val list = covered[ch].orEmpty()
        val p = toDbm(list.sumOf { 10.0.pow(it.rssi / 10.0) })
        val group = when (ch) {
            in w52 -> "W52"
            in w53 -> "W53 (DFS)"
            in w56 -> "W56 (DFS)"
            else -> "その他"
        }
        ChannelScore(ch, list.size, p, starsFor(p), group)
    }
}

@Composable
fun RatingScreen(scanner: WifiScanner) {
    var band by rememberSaveable { mutableStateOf(Band.B24) }
    val all = scanner.accessPoints
    val aps = all.filter { it.band == band }
    val currentCh = scanner.connection?.let { c ->
        if (WifiUtil.bandOf(c.frequency) == band) WifiUtil.channelOf(c.frequency) else null
    }
    val scores = remember(aps, band) { if (band == Band.B24) score24(aps) else score5(aps) }
    fun better(a: ChannelScore, b: ChannelScore) =
        compareValuesBy(a, b, { -(it.powerDbm ?: -200.0) }, { -it.count }) >= 0

    Column(
        Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
    ) {
        BandChips(band, includeAll = false, aps = all.filter { it.band != Band.B6 }) {
            if (it != null && it != Band.B6) band = it
        }
        val recommend: List<Pair<String, ChannelScore?>> = if (band == Band.B24) {
            listOf(
                "おすすめ（重ならない 1/6/11 から）" to scores.filter { it.channel in listOf(1, 6, 11) }
                    .maxWithOrNull { a, b -> if (better(a, b)) 1 else -1 },
                "最も空いているチャンネル" to scores.maxWithOrNull { a, b -> if (better(a, b)) 1 else -1 },
            )
        } else {
            listOf(
                "おすすめ（W52：DFS なしで安定）" to scores.filter { it.channel in w52 }
                    .maxWithOrNull { a, b -> if (better(a, b)) 1 else -1 },
                "最も空いているチャンネル" to scores.filter { it.group != "その他" }
                    .maxWithOrNull { a, b -> if (better(a, b)) 1 else -1 },
            )
        }

        Card(
            Modifier
                .fillMaxWidth()
                .padding(12.dp),
            colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.primaryContainer),
        ) {
            Column(Modifier.padding(16.dp)) {
                recommend.forEach { (label, s) ->
                    Text(label, style = MaterialTheme.typography.labelLarge, color = MaterialTheme.colorScheme.onPrimaryContainer)
                    Text(
                        if (s == null) "-" else "CH ${s.channel}  ${"★".repeat(s.stars)}${"☆".repeat(5 - s.stars)}",
                        style = MaterialTheme.typography.headlineSmall,
                        fontWeight = FontWeight.Bold,
                        color = MaterialTheme.colorScheme.onPrimaryContainer,
                    )
                    Spacer(Modifier.height(8.dp))
                }
                currentCh?.let {
                    Text(
                        "現在の接続: CH $it",
                        style = MaterialTheme.typography.bodyMedium,
                        color = MaterialTheme.colorScheme.onPrimaryContainer,
                    )
                }
            }
        }

        Text(
            "干渉の強さ = 重なっているアクセスポイントの電波の合計。★が多いほど空いています。",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier.padding(horizontal = 16.dp),
        )

        var lastGroup = ""
        scores.forEach { s ->
            if (band == Band.B5 && s.group != lastGroup) {
                SectionTitle(s.group)
                lastGroup = s.group
            }
            ScoreRow(s, isCurrent = s.channel == currentCh)
        }
        Spacer(Modifier.height(16.dp))
    }
}

@Composable
private fun ScoreRow(s: ChannelScore, isCurrent: Boolean) {
    val starColor = when (s.stars) {
        5, 4 -> Color(0xFF16A34A)
        3 -> Color(0xFFD97706)
        else -> Color(0xFFDC2626)
    }
    Row(
        Modifier
            .fillMaxWidth()
            .background(if (isCurrent) MaterialTheme.colorScheme.secondaryContainer else Color.Transparent)
            .padding(horizontal = 16.dp, vertical = 7.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(
            "CH ${s.channel}", Modifier.width(64.dp),
            fontWeight = if (isCurrent) FontWeight.Bold else FontWeight.Medium,
        )
        Text("★".repeat(s.stars) + "☆".repeat(5 - s.stars), color = starColor, modifier = Modifier.width(84.dp), fontSize = 15.sp)
        Column(Modifier.weight(1f)) {
            val frac = s.powerDbm?.let { ((it + 100) / 70).toFloat().coerceIn(0.02f, 1f) } ?: 0f
            LinearProgressIndicator(
                progress = { frac }, color = starColor,
                trackColor = MaterialTheme.colorScheme.surfaceVariant,
                strokeCap = StrokeCap.Round,
                modifier = Modifier.fillMaxWidth(),
            )
            Text(
                "${s.count} 台" + (s.powerDbm?.let { String.format(Locale.JAPAN, " · %.0f dBm", it) } ?: "") +
                    if (isCurrent) " · 現在" else "",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

// ───────────────────────── 接続情報 ─────────────────────────

@Composable
fun ConnectionScreen(scanner: WifiScanner, onOpen: (String) -> Unit) {
    val ctx = androidx.compose.ui.platform.LocalContext.current
    val c = scanner.connection
    val aps = scanner.accessPoints
    val match = c?.bssid?.let { b -> aps.firstOrNull { it.bssid == b } }

    Column(
        Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(12.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        ElevatedCard(Modifier.fillMaxWidth()) {
            if (c == null) {
                EmptyState("Wi-Fi に接続されていません。")
            } else {
                Column(Modifier.padding(16.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                    Text(c.ssid, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
                    Spacer(Modifier.height(8.dp))
                    SignalGauge(c.rssi, Modifier.size(180.dp))
                    Spacer(Modifier.height(8.dp))
                    Column(Modifier.fillMaxWidth()) {
                        InfoRow("BSSID", c.bssid?.uppercase() ?: "-", mono = true)
                        InfoRow(
                            "周波数", "${c.frequency} MHz · CH ${WifiUtil.channelOf(c.frequency)} · " +
                                WifiUtil.bandOf(c.frequency).label
                        )
                        match?.let { InfoRow("チャンネル幅", "${it.widthMhz} MHz") }
                        InfoRow("規格", c.standard ?: match?.standard ?: "-")
                        match?.let { InfoRow("セキュリティ", it.security) }
                        InfoRow("リンク速度", "${c.linkSpeed} Mbps")
                        if (c.txSpeed != null && c.rxSpeed != null && c.txSpeed > 0) {
                            InfoRow("送信 / 受信", "${c.txSpeed} / ${c.rxSpeed} Mbps")
                        }
                        InfoRow("IP アドレス", c.ip, mono = true)
                        InfoRow("ゲートウェイ", c.gateway, mono = true)
                        InfoRow("DNS", c.dns, mono = true)
                        match?.let {
                            InfoRow("推定距離", String.format(Locale.JAPAN, "約 %.1f m（目安）", it.distanceMeters))
                            it.vendor?.let { v -> InfoRow("AP メーカー", v.first + if (v.second) "（推定）" else "") }
                        }
                        wifiLinkDetails(scanner.wm).forEach { (k, v) -> InfoRow(k, v) }
                    }
                    match?.let {
                        TextButton(onClick = { onOpen(it.bssid) }) { Text("この AP の詳細を見る →") }
                    }
                }
            }
        }

        val net = remember(scanner.lastUpdate) { networkDetails(ctx) }
        if (net.isNotEmpty()) {
            DetailCard("ネットワーク (IP 層)") { net.forEach { (k, v) -> InfoRow(k, v, mono = k.startsWith("IP") || k.startsWith("DNS") || k.startsWith("デフォルト")) } }
        }
        val caps = remember { deviceCapabilities(ctx, scanner.wm) }
        DetailCard("この端末の Wi-Fi 機能") { caps.forEach { (k, v) -> InfoRow(k, v) } }

        ElevatedCard(Modifier.fillMaxWidth()) {
            Column(Modifier.padding(16.dp)) {
                Text("周辺の状況", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                Spacer(Modifier.height(6.dp))
                InfoRow("検出数", "${aps.size} 件")
                Band.entries.filter { it != Band.OTHER }.forEach { b ->
                    InfoRow(b.label, "${aps.count { it.band == b }} 件")
                }
                InfoRow("非公開 SSID", "${aps.count { it.hidden }} 件")
                val insecure = aps.count { it.isInsecure }
                InfoRow("暗号化なし/WEP", "$insecure 件")
                if (insecure > 0) {
                    Spacer(Modifier.height(4.dp))
                    Text(
                        "暗号化されていないネットワーク（オープン / WEP）の数です。",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
        }

        OutlinedCard(Modifier.fillMaxWidth()) {
            Column(Modifier.padding(16.dp)) {
                Text("スキャン間隔について", style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold)
                Spacer(Modifier.height(4.dp))
                Text(
                    "Android 9 以降は、アプリのスキャン回数が「2 分間に 4 回」に制限されています。" +
                        "更新が遅いと感じる場合は、[設定] → [開発者向けオプション] → " +
                        "[Wi-Fi スキャン調整（スロットリング）] をオフにすると約 5 秒ごとに更新されます。",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
        }
    }
}
