package io.github.feluminais.reelcabin.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.VolumeUp
import androidx.compose.material.icons.filled.BrightnessMedium
import androidx.compose.material.icons.filled.UnfoldMore
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.ui.library.progressFill

/**
 * A phone on its side, as the player shows a film: the left half swipes the brightness, the right half the volume.
 * [description] is what a screen reader says for it. Dimmed while [on] is false.
 */
@Composable
internal fun SwipeSketch(on: Boolean, description: String, modifier: Modifier = Modifier) {
    val outline = MaterialTheme.colorScheme.outline
    val accent = MaterialTheme.colorScheme.primary
    val shape = RoundedCornerShape(CORNER)
    Box(
        modifier
            .size(SKETCH_WIDTH, SKETCH_HEIGHT)
            .alpha(if (on) 1f else OFF_ALPHA)
            .clip(shape)
            .border(FRAME, outline, shape)
            .semantics { contentDescription = description },
    ) {
        Canvas(Modifier.fillMaxSize()) {
            val middle = size.width / 2
            val dash = PathEffect.dashPathEffect(floatArrayOf(DASH.toPx(), DASH.toPx()))
            drawLine(outline, Offset(middle, INSET.toPx()), Offset(middle, size.height - INSET.toPx()), FRAME.toPx(), pathEffect = dash)
            // A seek bar along the bottom, so it reads as the player.
            val y = size.height - INSET.toPx()
            val start = INSET.toPx() * 2
            drawLine(outline.copy(alpha = TRACK_ALPHA), Offset(start, y), Offset(size.width - start, y), SEEK.toPx(), StrokeCap.Round)
            val head = start + (size.width - 2 * start) * SEEK_AT
            drawLine(progressFill(accent), Offset(start, y), Offset(head, y), SEEK.toPx(), StrokeCap.Round)
        }
        Row(Modifier.fillMaxSize()) {
            Half(Icons.Filled.BrightnessMedium, Modifier.weight(1f))
            Half(Icons.AutoMirrored.Filled.VolumeUp, Modifier.weight(1f))
        }
    }
}

/** An icon with an up and down mark over it: swipe here. */
@Composable
private fun Half(icon: ImageVector, modifier: Modifier = Modifier) {
    Column(
        modifier.fillMaxHeight(),
        verticalArrangement = Arrangement.Center,
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Icon(
            Icons.Filled.UnfoldMore,
            contentDescription = null,
            tint = MaterialTheme.colorScheme.onSurfaceVariant,
            modifier = Modifier.size(16.dp),
        )
        Icon(icon, contentDescription = null, tint = MaterialTheme.colorScheme.primary, modifier = Modifier.size(24.dp))
    }
}

private val SKETCH_WIDTH = 176.dp
private val SKETCH_HEIGHT = 88.dp
private val CORNER = 14.dp
private val FRAME = 2.dp
private val INSET = 10.dp
private val DASH = 4.dp
private val SEEK = 3.dp
private const val SEEK_AT = 0.4f
private const val TRACK_ALPHA = 0.4f
private const val OFF_ALPHA = 0.38f
