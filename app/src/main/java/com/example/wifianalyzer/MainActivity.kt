@file:OptIn(ExperimentalMaterial3Api::class)

package com.example.wifianalyzer

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.location.LocationManager
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import androidx.core.location.LocationManagerCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.repeatOnLifecycle
import kotlinx.coroutines.delay
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class MainActivity : ComponentActivity() {
    private lateinit var scanner: WifiScanner

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        scanner = WifiScanner(applicationContext)
        Thread { OuiDb.init(applicationContext) }.start()
        setContent { WifiAnalyzerTheme { AppRoot(scanner) } }
    }

    override fun onStart() {
        super.onStart()
        scanner.register()
    }

    override fun onStop() {
        scanner.unregister()
        super.onStop()
    }
}

@Composable
fun WifiAnalyzerTheme(content: @Composable () -> Unit) {
    val dark = isSystemInDarkTheme()
    val ctx = LocalContext.current
    val scheme = when {
        Build.VERSION.SDK_INT >= Build.VERSION_CODES.S ->
            if (dark) dynamicDarkColorScheme(ctx) else dynamicLightColorScheme(ctx)
        dark -> darkColorScheme()
        else -> lightColorScheme()
    }
    MaterialTheme(colorScheme = scheme, content = content)
}

private fun requiredPermissions(): Array<String> = buildList {
    add(Manifest.permission.ACCESS_FINE_LOCATION)
    add(Manifest.permission.ACCESS_COARSE_LOCATION)
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) add(Manifest.permission.NEARBY_WIFI_DEVICES)
}.toTypedArray()

private fun hasPermission(ctx: Context) =
    ContextCompat.checkSelfPermission(ctx, Manifest.permission.ACCESS_FINE_LOCATION) ==
        PackageManager.PERMISSION_GRANTED

private data class TabDef(val label: String, val icon: ImageVector)

private val tabs = listOf(
    TabDef("一覧", Icons.Default.List),
    TabDef("チャンネル", Icons.Default.Search),
    TabDef("推移", Icons.Default.DateRange),
    TabDef("評価", Icons.Default.Star),
    TabDef("接続", Icons.Default.Info),
)

@Composable
fun AppRoot(scanner: WifiScanner) {
    val ctx = LocalContext.current
    var granted by remember { mutableStateOf(hasPermission(ctx)) }
    val launcher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions()
    ) { granted = hasPermission(ctx) }

    LaunchedEffect(Unit) { if (!granted) launcher.launch(requiredPermissions()) }

    if (!granted) {
        PermissionScreen(
            onRequest = { launcher.launch(requiredPermissions()) },
            onOpenSettings = {
                ctx.startActivity(
                    Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS)
                        .setData(android.net.Uri.fromParts("package", ctx.packageName, null))
                )
            },
        )
        return
    }

    var paused by rememberSaveable { mutableStateOf(false) }
    var tab by rememberSaveable { mutableIntStateOf(0) }
    var detail by rememberSaveable { mutableStateOf<String?>(null) }
    var wifiOn by remember { mutableStateOf(true) }
    var locationOn by remember { mutableStateOf(true) }
    val activity = ctx as ComponentActivity

    LaunchedEffect(paused) {
        if (paused) return@LaunchedEffect
        activity.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (true) {
                wifiOn = scanner.isWifiEnabled
                locationOn = LocationManagerCompat.isLocationEnabled(
                    ctx.getSystemService(LocationManager::class.java)
                )
                scanner.scan()
                delay(SCAN_INTERVAL_MS)
            }
        }
    }

    val time = remember(scanner.lastUpdate) {
        if (scanner.lastUpdate == 0L) "--:--:--"
        else SimpleDateFormat("HH:mm:ss", Locale.JAPAN).format(Date(scanner.lastUpdate))
    }
    val status = buildString {
        append("${scanner.accessPoints.size} 件 · 更新 $time")
        if (paused) append(" · 一時停止中")
        else if (scanner.throttled) append(" · スキャン制限中")
    }

    detail?.let { b ->
        ApDetailScreen(scanner, b, onBack = { detail = null }, onOpen = { detail = it })
        return
    }
    val open: (String) -> Unit = { detail = it }

    Scaffold(
        topBar = {
            TopAppBar(
                title = {
                    Column {
                        Text("Wi-Fi アナライザー", fontWeight = FontWeight.SemiBold)
                        Text(
                            status,
                            style = MaterialTheme.typography.labelMedium,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                        )
                    }
                },
                actions = {
                    TextButton(onClick = { paused = !paused }) { Text(if (paused) "再開" else "一時停止") }
                    IconButton(onClick = { scanner.scan() }) {
                        Icon(Icons.Default.Refresh, contentDescription = "今すぐスキャン")
                    }
                },
            )
        },
        bottomBar = {
            NavigationBar {
                tabs.forEachIndexed { i, t ->
                    NavigationBarItem(
                        selected = tab == i,
                        onClick = { tab = i },
                        icon = { Icon(t.icon, contentDescription = null) },
                        label = { Text(t.label) },
                    )
                }
            }
        },
    ) { pad ->
        Column(
            Modifier
                .padding(pad)
                .fillMaxSize()
        ) {
            if (!wifiOn) {
                Banner("Wi-Fi がオフになっています。") {
                    ctx.startActivity(Intent(Settings.ACTION_WIFI_SETTINGS))
                }
            }
            if (!locationOn) {
                Banner("位置情報がオフのため、周囲の Wi-Fi を取得できません。") {
                    ctx.startActivity(Intent(Settings.ACTION_LOCATION_SOURCE_SETTINGS))
                }
            }
            when (tab) {
                0 -> ApListScreen(scanner, open)
                1 -> ChannelScreen(scanner, open)
                2 -> HistoryScreen(scanner)
                3 -> RatingScreen(scanner)
                else -> ConnectionScreen(scanner, open)
            }
        }
    }
}

@Composable
private fun Banner(message: String, onOpen: () -> Unit) {
    Surface(color = MaterialTheme.colorScheme.errorContainer, modifier = Modifier.fillMaxWidth()) {
        Row(
            Modifier.padding(start = 16.dp, end = 8.dp, top = 6.dp, bottom = 6.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Icon(
                Icons.Default.Warning, contentDescription = null,
                tint = MaterialTheme.colorScheme.onErrorContainer,
            )
            Spacer(Modifier.width(10.dp))
            Text(
                message, Modifier.weight(1f),
                color = MaterialTheme.colorScheme.onErrorContainer,
                style = MaterialTheme.typography.bodyMedium,
            )
            TextButton(onClick = onOpen) { Text("設定を開く") }
        }
    }
}

@Composable
private fun PermissionScreen(onRequest: () -> Unit, onOpenSettings: () -> Unit) {
    Surface(Modifier.fillMaxSize()) {
        Column(
            Modifier
                .fillMaxSize()
                .padding(32.dp),
            verticalArrangement = Arrangement.Center,
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            Icon(
                Icons.Default.LocationOn, contentDescription = null,
                modifier = Modifier.size(56.dp), tint = MaterialTheme.colorScheme.primary,
            )
            Spacer(Modifier.height(16.dp))
            Text("権限が必要です", style = MaterialTheme.typography.headlineSmall)
            Spacer(Modifier.height(12.dp))
            Text(
                "Android では、周囲の Wi-Fi をスキャンするために「位置情報」と「付近のデバイス」の権限が必要です。" +
                    "位置情報を保存・送信することはありません。",
                textAlign = TextAlign.Center,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
            Spacer(Modifier.height(24.dp))
            Button(onClick = onRequest) { Text("権限を許可する") }
            TextButton(onClick = onOpenSettings) { Text("アプリ設定を開く") }
        }
    }
}
