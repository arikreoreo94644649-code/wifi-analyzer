package com.example.wifianalyzer

import android.graphics.Paint
import android.graphics.Typeface
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

private const val DB_TOP = -20
private const val DB_BOTTOM = -100

private fun DrawScope.label(
    s: String, x: Float, y: Float, color: Color, sizeSp: Float = 10f,
    align: Paint.Align = Paint.Align.CENTER, bold: Boolean = false,
) {
    val p = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        this.color = color.toArgb()
        textSize = sizeSp.sp.toPx()
        textAlign = align
        typeface = if (bold) Typeface.DEFAULT_BOLD else Typeface.DEFAULT
    }
    drawContext.canvas.nativeCanvas.drawText(s, x, y, p)
}

private class Axis(val min: Float, val max: Float, val ticks: List<Int>, val unit: Dp?)

private fun axisFor(band: Band): Axis = when (band) {
    Band.B24 -> Axis(-1f, 16f, (1..14).toList(), null)
    Band.B5 -> Axis(
        28f, 181f,
        (36..64 step 4).toList() + (100..144 step 4).toList() + (149..177 step 4).toList(),
        7.dp,
    )
    else -> Axis(-5f, 239f, (1..233 step 16).toList(), 4.5.dp)
}

/** 縦軸 (dBm) の共通計算 */
private class YScale(val top: Float, val bottom: Float) {
    fun y(db: Int): Float = top + (DB_TOP - db.coerceIn(DB_BOTTOM, DB_TOP)).toFloat() / (DB_TOP - DB_BOTTOM) * (bottom - top)
}

@Composable
fun ChannelGraph(aps: List<AccessPoint>, band: Band, connected: String?, modifier: Modifier = Modifier) {
    val axis = remember(band) { axisFor(band) }
    val scheme = MaterialTheme.colorScheme
    val grid = scheme.outlineVariant
    val textColor = scheme.onSurfaceVariant
    val dfs = scheme.tertiary
    val scroll = rememberScrollState()

    BoxWithConstraints(modifier) {
        val yAxisW = 40.dp
        val avail = maxWidth - yAxisW
        val plotW = axis.unit?.let { maxOf(it * (axis.max - axis.min), avail) } ?: avail

        Row(Modifier.fillMaxSize()) {
            Canvas(
                Modifier
                    .width(yAxisW)
                    .fillMaxHeight()
            ) {
                val ys = YScale(24.dp.toPx(), size.height - 28.dp.toPx())
                for (db in DB_BOTTOM..DB_TOP step 10) {
                    label("$db", size.width - 6.dp.toPx(), ys.y(db) + 4.dp.toPx(), textColor, align = Paint.Align.RIGHT)
                }
                label("dBm", size.width - 6.dp.toPx(), 12.dp.toPx(), textColor, 9f, Paint.Align.RIGHT)
            }
            Box(
                Modifier
                    .weight(1f)
                    .fillMaxHeight()
                    .horizontalScroll(scroll)
            ) {
                Canvas(
                    Modifier
                        .width(plotW)
                        .fillMaxHeight()
                ) {
                    val ys = YScale(24.dp.toPx(), size.height - 28.dp.toPx())
                    val bottom = ys.bottom
                    fun x(ch: Float) = (ch - axis.min) / (axis.max - axis.min) * size.width

                    if (band == Band.B5) {
                        val l = x(50f)
                        val r = x(146f)
                        drawRect(dfs.copy(alpha = 0.07f), Offset(l, ys.top), Size(r - l, bottom - ys.top))
                        label("DFS 帯 (W53/W56)", (l + r) / 2, bottom - 6.dp.toPx(), dfs, 10f)
                    }
                    for (db in DB_BOTTOM..DB_TOP step 10) {
                        drawLine(grid.copy(alpha = 0.6f), Offset(0f, ys.y(db)), Offset(size.width, ys.y(db)), 1f)
                    }
                    for (ch in axis.ticks) {
                        val px = x(ch.toFloat())
                        drawLine(grid.copy(alpha = 0.35f), Offset(px, ys.top), Offset(px, bottom), 1f)
                        label("$ch", px, bottom + 16.dp.toPx(), textColor)
                    }
                    drawLine(grid, Offset(0f, bottom), Offset(size.width, bottom), 2f)

                    // 弱い AP から描き、強い AP を手前にする
                    for (ap in aps.sortedBy { it.rssi }) {
                        val c = WifiUtil.apColor(ap.bssid)
                        val isConn = ap.bssid == connected
                        val half = ap.widthMhz / 10f
                        val l = x(ap.centerChannel - half)
                        val r = x(ap.centerChannel + half)
                        val t = ys.y(ap.rssi)
                        val w = r - l
                        val path = Path().apply {
                            moveTo(l, bottom)
                            quadraticTo(l, t, l + w * 0.2f, t)
                            lineTo(r - w * 0.2f, t)
                            quadraticTo(r, t, r, bottom)
                        }
                        drawPath(path, c.copy(alpha = if (isConn) 0.30f else 0.15f))
                        drawPath(
                            path, c,
                            style = Stroke(width = (if (isConn) 3f else 1.8f).dp.toPx(), join = StrokeJoin.Round),
                        )
                        label(ap.displayName, (l + r) / 2, t - 5.dp.toPx(), c, 10f, bold = isConn)
                    }
                }
            }
        }
    }
}

@Composable
fun TimeGraph(series: Map<String, List<Sample>>, now: Long, modifier: Modifier = Modifier) {
    val scheme = MaterialTheme.colorScheme
    val grid = scheme.outlineVariant
    val textColor = scheme.onSurfaceVariant

    Canvas(modifier) {
        val left = 40.dp.toPx()
        val ys = YScale(12.dp.toPx(), size.height - 26.dp.toPx())
        val w = size.width - left
        val start = now - HISTORY_MS
        fun x(t: Long) = left + (t - start).toFloat() / HISTORY_MS * w

        for (db in DB_BOTTOM..DB_TOP step 10) {
            drawLine(grid.copy(alpha = 0.6f), Offset(left, ys.y(db)), Offset(size.width, ys.y(db)), 1f)
            label("$db", left - 6.dp.toPx(), ys.y(db) + 4.dp.toPx(), textColor, align = Paint.Align.RIGHT)
        }
        val stepSec = 30
        for (s in 0..(HISTORY_MS / 1000).toInt() step stepSec) {
            val px = x(now - s * 1000L)
            drawLine(grid.copy(alpha = 0.35f), Offset(px, ys.top), Offset(px, ys.bottom), 1f)
            val txt = if (s == 0) "現在" else "${s}秒前"
            val align = when (s) {
                0 -> Paint.Align.RIGHT
                (HISTORY_MS / 1000).toInt() -> Paint.Align.LEFT
                else -> Paint.Align.CENTER
            }
            label(txt, px, ys.bottom + 16.dp.toPx(), textColor, 9f, align)
        }
        if (now == 0L) return@Canvas

        for ((bssid, samples) in series) {
            if (samples.isEmpty()) continue
            val c = WifiUtil.apColor(bssid)
            val path = Path()
            var prev: Sample? = null
            for (s in samples) {
                val px = x(s.time)
                val py = ys.y(s.rssi)
                if (prev == null || s.time - prev.time > 20_000) path.moveTo(px, py) else path.lineTo(px, py)
                prev = s
            }
            drawPath(path, c, style = Stroke(width = 2.dp.toPx(), cap = StrokeCap.Round, join = StrokeJoin.Round))
            val last = samples.last()
            drawCircle(c, 3.5.dp.toPx(), Offset(x(last.time), ys.y(last.rssi)))
        }
    }
}

@Composable
fun SignalGauge(rssi: Int, modifier: Modifier = Modifier) {
    val track = MaterialTheme.colorScheme.surfaceVariant
    val color = WifiUtil.signalColor(rssi)
    val onSurface = MaterialTheme.colorScheme.onSurface
    val sub = MaterialTheme.colorScheme.onSurfaceVariant
    val quality = ((rssi + 100) * 2).coerceIn(0, 100)

    Canvas(modifier) {
        val stroke = 14.dp.toPx()
        val d = size.minDimension - stroke
        val tl = Offset((size.width - d) / 2, (size.height - d) / 2)
        drawArc(track, 135f, 270f, false, tl, Size(d, d), style = Stroke(stroke, cap = StrokeCap.Round))
        drawArc(color, 135f, 270f * quality / 100f, false, tl, Size(d, d), style = Stroke(stroke, cap = StrokeCap.Round))
        val cx = size.width / 2
        val cy = size.height / 2
        label("$rssi", cx, cy + 8.dp.toPx(), onSurface, 34f, bold = true)
        label("dBm", cx, cy + 28.dp.toPx(), sub, 12f)
        label("${WifiUtil.signalLabel(rssi)} · $quality%", cx, cy + 62.dp.toPx(), color, 12f, bold = true)
    }
}
