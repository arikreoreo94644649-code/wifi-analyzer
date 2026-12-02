@file:OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)

package com.example.wifianalyzer

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.ArrowBack
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

private fun ok(b: Boolean) = if (b) "✓ 対応" else "✗ 非対応"

@Composable
fun DetailCard(title: String, content: @Composable ColumnScope.() -> Unit) {
    ElevatedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(16.dp)) {
            Text(
                title, style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.SemiBold, color = MaterialTheme.colorScheme.primary,
            )
            Spacer(Modifier.height(6.dp))
            content()
        }
    }
}

@Composable
private fun Note(text: String, warn: Boolean = false) {
    Text(
        text,
        style = MaterialTheme.typography.bodySmall,
        color = if (warn) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.onSurfaceVariant,
        modifier = Modifier.padding(top = 4.dp),
    )
}

@Composable
fun ApDetailScreen(scanner: WifiScanner, bssid: String, onBack: () -> Unit, onOpen: (String) -> Unit) {
    BackHandler(onBack = onBack)
    val live = scanner.accessPoints.firstOrNull { it.bssid == bssid }
    val ap = live ?: scanner.known[bssid]
    val samples = scanner.history[bssid].orEmpty()
    val connected = scanner.connection?.bssid == bssid
    val fmt = remember { SimpleDateFormat("HH:mm:ss", Locale.JAPAN) }

    Scaffold(
        topBar = {
            TopAppBar(
                title = {
                    Text(ap?.displayName ?: bssid, maxLines = 1, overflow = TextOverflow.Ellipsis)
                },
                navigationIcon = {
                    IconButton(onClick = onBack) {
                        @Suppress("DEPRECATION")
                        Icon(Icons.Filled.ArrowBack, contentDescription = "戻る")
                    }
                },
            )
        },
    ) { pad ->
        if (ap == null) {
            Box(Modifier.padding(pad)) { EmptyState("このアクセスポイントは見つからなくなりました。") }
            return@Scaffold
        }
        val d = ap.details
        Column(
            Modifier
                .padding(pad)
                .fillMaxSize()
                .verticalScroll(rememberScrollState())
                .padding(12.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            // ── 概要 ──
            ElevatedCard(Modifier.fillMaxWidth()) {
                Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically) {
                    SignalGauge(ap.rssi, Modifier.size(140.dp))
                    Spacer(Modifier.width(12.dp))
                    Column(Modifier.weight(1f)) {
                        Text(ap.displayName, style = MaterialTheme.typography.titleLarge, fontWeight = FontWeight.Bold)
                        if (connected) Text("接続中", color = MaterialTheme.colorScheme.primary, fontWeight = FontWeight.Bold)
                        if (live == null) Note("現在は検出されていません（最後の値を表示）", warn = true)
                        Spacer(Modifier.height(4.dp))
                        FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                            Tag(ap.band.label)
                            Tag("CH ${ap.channel}")
                            Tag("${ap.widthMhz} MHz")
                            Tag(ap.security, warn = ap.isInsecure)
                            ap.standard?.let { Tag(it) }
                        }
                    }
                }
            }

            DetailCard("基本情報") {
                InfoRow("SSID", if (ap.hidden) "(非公開)" else ap.ssid)
                InfoRow("BSSID", ap.bssid.uppercase(), mono = true)
                val v = ap.vendor
                InfoRow(
                    "メーカー",
                    when {
                        v == null && OuiDb.isLocal(ap.bssid) -> "不明（ローカル管理アドレス）"
                        v == null -> "不明"
                        v.second -> "${v.first}（推定）"
                        else -> v.first
                    },
                )
                if (OuiDb.isLocal(ap.bssid)) Note("ローカル管理アドレス：1 台のルーターが複数の SSID を出している（ゲスト用・メッシュなど）可能性があります。")
                InfoRow("周波数", "${ap.frequency} MHz")
                InfoRow("チャンネル", "${ap.channel}" + (d?.htSecondary?.let { " / 副チャンネル $it" } ?: ""))
                if (ap.widthMhz > 20) InfoRow("中心周波数", "${ap.centerFrequency} MHz (CH ${ap.centerChannel})")
                InfoRow("チャンネル幅", "${ap.widthMhz} MHz")
                d?.countryCode?.let { InfoRow("国コード", it + (d.countryEnv?.let { e -> " ($e)" } ?: "")) }
                scanner.firstSeen(bssid)?.let { InfoRow("初回検出", fmt.format(Date(it))) }
                if (ap.timestampUs > 0) {
                    val ago = (android.os.SystemClock.elapsedRealtime() * 1000 - ap.timestampUs) / 1_000_000
                    InfoRow("最終受信", "${ago.coerceAtLeast(0)} 秒前")
                }
                ap.operatorName?.let { InfoRow("事業者名", it) }
                ap.venueName?.let { InfoRow("設置場所", it) }
            }

            DetailCard("電波") {
                InfoRow("現在の強さ", "${ap.rssi} dBm (${WifiUtil.signalLabel(ap.rssi)}・${ap.quality}%)")
                signalStats(samples)?.let { s ->
                    InfoRow("平均", String.format(Locale.JAPAN, "%.1f dBm", s.avg))
                    InfoRow("最小 / 最大", "${s.min} / ${s.max} dBm")
                    InfoRow("ばらつき", String.format(Locale.JAPAN, "±%.1f dB (標準偏差)", s.sd))
                    InfoRow("測定回数", "${s.n} 回 (過去 3 分)")
                    if (s.sd >= 5) Note("信号の変動が大きく、通信が不安定になりやすい状態です。", warn = true)
                }
                InfoRow("推定距離", String.format(Locale.JAPAN, "約 %.1f m（障害物なしの目安）", ap.distanceMeters))
                d?.powerConstraint?.let { InfoRow("送信電力制限", "$it dB") }
                d?.tpcTxPower?.let { InfoRow("AP 送信電力", "$it dBm") }
                if (!d?.countryPower.isNullOrEmpty()) {
                    InfoRow("国の上限電力", d!!.countryPower.joinToString("\n"))
                }
            }

            DetailCard("速度・性能") {
                val (rate, desc) = PhyRate.max(ap)
                InfoRow("理論最大速度", String.format(Locale.JAPAN, "%.0f Mbps", rate))
                Note("$desc の理論値です。実効速度は通常この 30〜60% 程度です。")
                if (d != null) {
                    InfoRow("空間ストリーム", "${d.streams} (${d.streams}x${d.streams} MIMO)")
                    InfoRow(
                        "対応規格",
                        listOfNotNull(
                            "a/b/g",
                            if (d.ht) "n (Wi-Fi 4)" else null,
                            if (d.vht) "ac (Wi-Fi 5)" else null,
                            if (d.he) "ax (Wi-Fi 6)" else null,
                            if (d.eht) "be (Wi-Fi 7)" else null,
                        ).joinToString(" / "),
                    )
                    if (d.vht || d.he) InfoRow("160 MHz", ok(d.vht160 || d.he160))
                    if (d.eht) InfoRow("320 MHz", ok(d.eht320))
                    InfoRow("ビームフォーミング", when {
                        d.heMuBf || d.vhtMuBf -> "✓ MU-MIMO 対応"
                        d.heSuBf || d.vhtSuBf -> "✓ SU のみ"
                        else -> "✗ 非対応"
                    })
                    if (d.ht) InfoRow("ショート GI", ok(d.htSgi || d.vhtSgi))
                    if (d.ht) InfoRow("LDPC / STBC", "${if (d.htLdpc || d.vhtLdpc) "✓" else "✗"} / ${if (d.htStbc) "✓" else "✗"}")
                    if (d.he) {
                        InfoRow("OFDMA", ok(d.heOfdmaRu))
                        InfoRow("TWT (省電力)", ok(d.twtResponder))
                        InfoRow("BSS カラー", d.bssColor?.toString() ?: "無効")
                    }
                    if (d.mlo || ap.mldMac != null) {
                        InfoRow("MLO (Wi-Fi 7)", "✓ 対応" + (ap.mloLinkId?.let { " · リンク ID $it" } ?: ""))
                        ap.mldMac?.let { InfoRow("MLD MAC", it.uppercase(), mono = true) }
                    }
                    d.dtimPeriod?.let { InfoRow("DTIM 間隔", "$it") }
                    if (d.rates.isNotEmpty()) InfoRow("対応レート", d.rates.joinToString(", ") + " Mbps")
                    if (d.basicRates.isNotEmpty()) InfoRow("必須レート", d.basicRates.joinToString(", ") + " Mbps")
                    if (d.basicRates.any { it == "1" || it == "2" }) {
                        Note("古い 802.11b 速度が必須になっており、2.4GHz の効率が落ちています。", warn = true)
                    }
                }
            }

            if (d?.stationCount != null) {
                DetailCard("混雑度 (BSS Load)") {
                    InfoRow("接続端末数", "${d.stationCount} 台")
                    InfoRow("チャンネル使用率", "${d.channelUtil}%")
                    LinearProgressIndicator(
                        progress = { (d.channelUtil ?: 0) / 100f },
                        color = when {
                            (d.channelUtil ?: 0) >= 70 -> WifiUtil.signalColor(-90)
                            (d.channelUtil ?: 0) >= 40 -> WifiUtil.signalColor(-72)
                            else -> WifiUtil.signalColor(-50)
                        },
                        strokeCap = StrokeCap.Round,
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(vertical = 6.dp),
                    )
                    d.admissionCapacity?.let { InfoRow("空き容量", "${it * 32 / 1000} ms/秒") }
                    Note("AP 自身が報告している値です。使用率 50% 以上は混雑気味です。")
                }
            }

            DetailCard("セキュリティ") {
                InfoRow("方式", ap.security)
                if (ap.securityTypes.isNotEmpty()) InfoRow("Android 判定", ap.securityTypes.joinToString("\n"))
                d?.rsn?.let { r ->
                    InfoRow("認証方式", r.akm.joinToString("\n").ifBlank { "-" })
                    InfoRow("暗号 (個別)", r.pairwise.joinToString("\n").ifBlank { "-" })
                    InfoRow("暗号 (グループ)", r.group ?: "-")
                    r.groupMgmt?.let { InfoRow("管理フレーム暗号", it) }
                    InfoRow(
                        "PMF (管理フレーム保護)",
                        when {
                            r.mfpr -> "✓ 必須"
                            r.mfpc -> "△ 任意"
                            else -> "✗ なし"
                        },
                    )
                    if (d?.h2eOnly == true) InfoRow("SAE H2E", "✓ 必須")
                    if ((r.pairwise + listOfNotNull(r.group)).any { it == "TKIP" } || d?.wpa1Ciphers?.contains("TKIP") == true) {
                        Note("旧方式の TKIP が含まれています（AES のみの設定が推奨されています）。")
                    }
                }
                if (d?.wpa1 == true) Note("旧方式の WPA (WPA1) も併用されています。")
                if (ap.security == "オープン") Note("暗号化されていないネットワークです。")
                if (ap.security == "WEP") Note("WEP は古い方式です。WPA2 以降の利用が推奨されています。")
                d?.wps?.let { w ->
                    InfoRow("WPS", (w.state ?: "有効") + (w.version?.let { " · v$it" } ?: ""))
                    w.configMethods?.let { InfoRow("WPS 方式", it) }
                    w.locked?.let { InfoRow("WPS ロック", if (it) "ロック中" else "解除") }
                    
                } ?: run { if (ap.wps) InfoRow("WPS", "有効") }
            }

            if (d != null) {
                DetailCard("ローミング・拡張機能") {
                    InfoRow("802.11k (近隣報告)", ok(d.dot11k))
                    InfoRow("802.11v (BSS 遷移)", ok(d.dot11v))
                    InfoRow("802.11r (高速ローミング)", ok(d.dot11r) + (d.mdid?.let { " · MDID $it" } ?: ""))
                    InfoRow("WMM (QoS)", ok(d.wmm))
                    InfoRow("MBO / Agile", ok(d.mbo))
                    InfoRow("測距 (11mc FTM)", ok(ap.rtt || d.ftmResponder))
                    InfoRow("Passpoint", ok(ap.passpoint || d.passpoint))
                    if (d.interworking) {
                        InfoRow("Interworking", d.accessNetworkType ?: "対応")
                        d.internetAvailable?.let { InfoRow("インターネット", if (it) "利用可と申告" else "不明") }
                    }
                    if (d.oweTransition) InfoRow("OWE 移行モード", "✓")
                    if (d.rnr) InfoRow("近隣 AP 情報 (RNR)", "✓ あり（6GHz 等の同居 AP を案内）")
                    if (d.multipleBssid) InfoRow("Multiple BSSID", "✓")
                    if (d.dot11k && d.dot11v && d.dot11r) Note("k/v/r すべて対応：メッシュや複数 AP 間の移動がスムーズです。")
                }
            }

            d?.wps?.takeIf { it.manufacturer != null || it.model != null || it.deviceName != null }?.let { w ->
                DetailCard("機器情報 (WPS より)") {
                    w.manufacturer?.let { InfoRow("製造元", it) }
                    w.model?.let { InfoRow("モデル名", it) }
                    w.modelNumber?.let { InfoRow("型番", it) }
                    w.deviceName?.let { InfoRow("機器名", it) }
                    w.deviceType?.let { InfoRow("機器種別", it) }
                }
            }

            val siblings = scanner.accessPoints.filter { it.bssid != bssid && sameDevice(it.bssid, bssid, it.mldMac, ap.mldMac) }
            if (siblings.isNotEmpty()) {
                DetailCard("同じ機器と思われる電波 (${siblings.size})") {
                    siblings.forEach { s ->
                        Row(
                            Modifier
                                .fillMaxWidth()
                                .clickable { onOpen(s.bssid) }
                                .padding(vertical = 6.dp),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            Dot(WifiUtil.apColor(s.bssid))
                            Spacer(Modifier.width(8.dp))
                            Column(Modifier.weight(1f)) {
                                Text(s.displayName, style = MaterialTheme.typography.bodyMedium)
                                Text(
                                    "${s.band.label} · CH ${s.channel} · ${s.bssid.uppercase()}",
                                    style = MaterialTheme.typography.bodySmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                )
                            }
                            Text("${s.rssi} dBm", color = WifiUtil.signalColor(s.rssi))
                        }
                    }
                    Note("BSSID の並びが近い電波です（同じルーターの別バンドやゲスト SSID など）。")
                }
            }

            if (d != null && d.vendorOuis.isNotEmpty()) {
                DetailCard("ベンダー固有情報") {
                    d.vendorOuis.forEach { o ->
                        InfoRow(o.chunked(2).joinToString(":"), OuiDb.lookupOui(o) ?: "不明", mono = false)
                    }
                    Note("ビーコンに含まれる独自拡張です。無線チップのメーカー（Broadcom、Qualcomm、MediaTek など）の手がかりになります。")
                }
            }

            if (d == null) {
                OutlinedCard(Modifier.fillMaxWidth()) {
                    Text(
                        "ビーコンの詳細解析（暗号の内訳、接続台数、MIMO 数など）は Android 11 以降で利用できます。",
                        Modifier.padding(16.dp), style = MaterialTheme.typography.bodyMedium,
                    )
                }
            } else {
                RawIeCard(d.raw)
            }
            Spacer(Modifier.height(8.dp))
        }
    }
}

@Composable
private fun RawIeCard(raw: List<RawIe>) {
    var open by remember { mutableStateOf(false) }
    ElevatedCard(Modifier.fillMaxWidth()) {
        Column(Modifier.padding(16.dp)) {
            Row(
                Modifier
                    .fillMaxWidth()
                    .clickable { open = !open },
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Text(
                    "生データ (Information Element ${raw.size} 個)",
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold, color = MaterialTheme.colorScheme.primary,
                    modifier = Modifier.weight(1f),
                )
                Text(if (open) "閉じる" else "開く", color = MaterialTheme.colorScheme.primary)
            }
            if (open) {
                raw.forEach { ie ->
                    HorizontalDivider(Modifier.padding(vertical = 6.dp))
                    Text(
                        "${if (ie.id == 255) "255/${ie.ext}" else ie.id.toString()}  ${ie.name}  (${ie.data.size} バイト)",
                        style = MaterialTheme.typography.labelLarge,
                    )
                    Text(
                        ie.hex(), style = MaterialTheme.typography.bodySmall,
                        fontFamily = FontFamily.Monospace,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                    )
                }
            }
        }
    }
}

/** 同じ物理機器の別 BSSID らしいか（中央 4 バイトが一致、または MLD MAC が一致） */
fun sameDevice(a: String, b: String, mldA: String?, mldB: String?): Boolean {
    if (mldA != null && mldA.equals(mldB, ignoreCase = true)) return true
    val pa = a.split(":")
    val pb = b.split(":")
    if (pa.size != 6 || pb.size != 6) return false
    if (pa.subList(1, 5) == pb.subList(1, 5)) return true
    // 末尾バイトだけ違う（よくある連番割り当て）
    return pa.subList(0, 5) == pb.subList(0, 5)
}
