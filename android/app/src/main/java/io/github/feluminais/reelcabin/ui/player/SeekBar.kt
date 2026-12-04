package io.github.feluminais.reelcabin.ui.player

import androidx.compose.animation.core.animateDpAsState
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.layout
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.setProgress
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.library.timeText
import kotlin.math.roundToInt

/**
 * Where the film is, and where a finger takes it: a thin line at rest, lit in the accent up to the knob. While a finger
 * is on it the line thickens, the knob grows and the time it would land on shows above the knob; the seek goes when the
 * finger lifts. A tap seeks to where it lands.
 */
@Composable
internal fun SeekBar(positionS: Double, durationS: Double, onSeek: (Double) -> Unit, modifier: Modifier = Modifier) {
    var dragS by remember { mutableStateOf<Double?>(null) }
    val seek by rememberUpdatedState(onSeek)
    val enabled = durationS > 0
    val shownS = dragS ?: positionS.coerceIn(0.0, durationS.coerceAtLeast(0.0))
    val fraction = if (enabled) (shownS / durationS).toFloat().coerceIn(0f, 1f) else 0f
    val active = dragS != null
    val thickness by animateDpAsState(if (active) TRACK_ACTIVE else TRACK_REST, label = "seek track")
    val knob by animateDpAsState(if (active) KNOB_ACTIVE else KNOB_REST, label = "seek knob")
    val accent = MaterialTheme.colorScheme.primary
    val time = timeText(shownS)

    Box(
        modifier
            .fillMaxWidth()
            .height(TOUCH_HEIGHT)
            .semantics {
                progressBarRangeInfo = ProgressBarRangeInfo(shownS.toFloat(), 0f..durationS.toFloat().coerceAtLeast(1f))
                stateDescription = time
                if (enabled) {
                    setProgress { seconds ->
                        seek(seconds.toDouble())
                        true
                    }
                }
            }
            .pointerInput(enabled, durationS) {
                if (!enabled) return@pointerInput
                fun at(x: Float): Double = alongTrack(x, size.width, KNOB_ACTIVE.toPx() / 2) * durationS
                detectHorizontalDragGestures(
                    onDragStart = { dragS = at(it.x) },
                    onDragEnd = {
                        dragS?.let(seek)
                        dragS = null
                    },
                    onDragCancel = { dragS = null },
                    onHorizontalDrag = { change, _ ->
                        change.consume()
                        dragS = at(change.position.x)
                    },
                )
            }
            .pointerInput(enabled, durationS) {
                if (!enabled) return@pointerInput
                detectTapGestures { seek(alongTrack(it.x, size.width, KNOB_ACTIVE.toPx() / 2) * durationS) }
            },
    ) {
        Canvas(Modifier.fillMaxSize()) {
            val inset = KNOB_ACTIVE.toPx() / 2
            val y = size.height / 2
            val start = Offset(inset, y)
            val head = Offset(inset + (size.width - 2 * inset) * fraction, y)
            val stroke = thickness.toPx()
            drawLine(Color.White.copy(alpha = TRACK_ALPHA), start, Offset(size.width - inset, y), stroke, StrokeCap.Round)
            if (head.x > start.x) {
                // A soft glow under the played part, then the line itself, brighter towards the knob.
                drawLine(accent.copy(alpha = GLOW_ALPHA), start, head, stroke * GLOW_WIDTH, StrokeCap.Round)
                val fill = Brush.horizontalGradient(listOf(accent.copy(alpha = FILL_START_ALPHA), accent), start.x, head.x)
                drawLine(fill, start, head, stroke, StrokeCap.Round)
            }
            if (enabled) {
                drawCircle(accent.copy(alpha = HALO_ALPHA), radius = knob.toPx(), center = head)
                drawCircle(Color.White, radius = knob.toPx() / 2, center = head)
            }
        }
        if (active) TimeBubble(time, fraction)
    }
}

/** How far along the track, from 0 to 1, a touch at [x] is; the track runs [inset] in from each end of [width]. */
private fun alongTrack(x: Float, width: Int, inset: Float): Double = ((x - inset) / (width - 2 * inset)).coerceIn(0f, 1f).toDouble()

/** The time a drag would land on, above the knob at [fraction] of the width, kept inside the bar's ends. */
@Composable
private fun TimeBubble(time: String, fraction: Float) {
    Text(
        time,
        style = MaterialTheme.typography.labelLarge,
        color = Color.White,
        modifier = Modifier
            .layout { measurable, constraints ->
                val bubble = measurable.measure(constraints.copy(minWidth = 0, minHeight = 0))
                val inset = KNOB_ACTIVE.toPx() / 2
                val knobX = inset + (constraints.maxWidth - 2 * inset) * fraction
                val x = (knobX - bubble.width / 2f).roundToInt()
                    .coerceIn(0, (constraints.maxWidth - bubble.width).coerceAtLeast(0))
                layout(constraints.maxWidth, constraints.maxHeight) {
                    bubble.place(x, -bubble.height - BUBBLE_GAP.roundToPx())
                }
            }
            .clip(RoundedCornerShape(BUBBLE_CORNER))
            .background(Color.Black.copy(alpha = BUBBLE_SHADE))
            .padding(horizontal = 10.dp, vertical = 4.dp),
    )
}

private val TOUCH_HEIGHT = 48.dp
private val TRACK_REST = 4.dp
private val TRACK_ACTIVE = 8.dp
private val KNOB_REST = 12.dp
private val KNOB_ACTIVE = 18.dp
private val BUBBLE_GAP = 6.dp
private val BUBBLE_CORNER = 8.dp
private const val TRACK_ALPHA = 0.25f
private const val GLOW_ALPHA = 0.25f
private const val GLOW_WIDTH = 3f
private const val FILL_START_ALPHA = 0.55f
private const val HALO_ALPHA = 0.3f
private const val BUBBLE_SHADE = 0.7f
