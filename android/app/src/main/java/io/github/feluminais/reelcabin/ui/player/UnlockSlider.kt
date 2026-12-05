package io.github.feluminais.reelcabin.ui.player

import androidx.compose.animation.core.Animatable
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import kotlinx.coroutines.launch
import kotlin.math.roundToInt

/**
 * "Slide to unlock": a knob with a lock that a finger drags to the far end to call [onUnlock]. Let go before the end,
 * it slides back. A screen reader unlocks it with a click.
 */
@Composable
internal fun UnlockSlider(onUnlock: () -> Unit, modifier: Modifier = Modifier) {
    val unlock = rememberUpdatedState(onUnlock)
    val label = stringResource(R.string.player_unlock)
    val scope = rememberCoroutineScope()
    val dragged = remember { Animatable(0f) }
    BoxWithConstraints(
        modifier
            .width(SLIDER_WIDTH)
            .clip(CircleShape)
            .background(Color.Black.copy(alpha = SHADE))
            .border(1.dp, Color.White.copy(alpha = RING_ALPHA), CircleShape)
            .padding(KNOB_GAP)
            .semantics {
                onClick(label) {
                    unlock.value()
                    true
                }
            },
    ) {
        val travel = with(LocalDensity.current) { (maxWidth - KNOB).toPx() }
        val done = (dragged.value / travel).coerceIn(0f, 1f)
        Text(
            stringResource(R.string.player_slide_to_unlock),
            style = MaterialTheme.typography.labelLarge,
            color = Color.White,
            modifier = Modifier
                .align(Alignment.Center)
                .padding(start = KNOB)
                .graphicsLayer { alpha = 1f - done },
        )
        Box(
            Modifier
                .offset { IntOffset(dragged.value.roundToInt(), 0) }
                .size(KNOB)
                .clip(CircleShape)
                .background(MaterialTheme.colorScheme.primary)
                .pointerInput(travel) {
                    detectHorizontalDragGestures(
                        onDragEnd = {
                            if (dragged.value >= travel * UNLOCK_AT) {
                                unlock.value()
                            } else {
                                scope.launch { dragged.animateTo(0f) }
                            }
                        },
                        onDragCancel = { scope.launch { dragged.animateTo(0f) } },
                        onHorizontalDrag = { change, dx ->
                            change.consume()
                            scope.launch { dragged.snapTo((dragged.value + dx).coerceIn(0f, travel)) }
                        },
                    )
                },
            contentAlignment = Alignment.Center,
        ) {
            Icon(Icons.Filled.Lock, contentDescription = null, tint = MaterialTheme.colorScheme.onPrimary, modifier = Modifier.size(20.dp))
        }
    }
}

private val SLIDER_WIDTH = 248.dp
private val KNOB = 48.dp
private val KNOB_GAP = 4.dp
private const val SHADE = 0.65f
private const val RING_ALPHA = 0.18f
private const val UNLOCK_AT = 0.85f
