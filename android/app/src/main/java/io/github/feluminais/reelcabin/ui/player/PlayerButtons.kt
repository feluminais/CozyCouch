package io.github.feluminais.reelcabin.ui.player

import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AspectRatio
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Crop
import androidx.compose.material.icons.filled.Forward10
import androidx.compose.material.icons.filled.Forward30
import androidx.compose.material.icons.filled.Forward5
import androidx.compose.material.icons.filled.Fullscreen
import androidx.compose.material.icons.filled.Replay
import androidx.compose.material.icons.filled.Replay10
import androidx.compose.material.icons.filled.Replay30
import androidx.compose.material.icons.filled.Replay5
import androidx.compose.material.icons.filled.Speed
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.player.VideoFit
import java.text.DecimalFormat

/** Back or forward [seconds], with the number in a circular arrow. */
@Composable
internal fun SkipButton(seconds: Int, forward: Boolean, onClick: () -> Unit, modifier: Modifier = Modifier) {
    val description = pluralStringResource(
        if (forward) R.plurals.player_forward_seconds else R.plurals.player_back_seconds,
        seconds,
        seconds,
    )
    IconButton(onClick = onClick, modifier = modifier.size(SKIP_BUTTON)) {
        val drawn = drawnIcon(seconds, forward)
        if (drawn != null) {
            Icon(drawn, contentDescription = description, modifier = Modifier.size(SKIP_ICON))
        } else {
            // Material has the numbered arrows for 5, 10 and 30 only: the others draw the number into a plain one.
            Box(Modifier.semantics { contentDescription = description }, contentAlignment = Alignment.Center) {
                Icon(
                    Icons.Filled.Replay,
                    contentDescription = null,
                    modifier = Modifier
                        .size(SKIP_ICON)
                        .graphicsLayer { scaleX = if (forward) -1f else 1f },
                )
                Text(
                    seconds.toString(),
                    style = MaterialTheme.typography.labelSmall.copy(fontWeight = FontWeight.Bold),
                    modifier = Modifier.padding(top = NUMBER_DROP),
                )
            }
        }
    }
}

private fun drawnIcon(seconds: Int, forward: Boolean): ImageVector? = when (seconds) {
    FIVE -> if (forward) Icons.Filled.Forward5 else Icons.Filled.Replay5
    TEN -> if (forward) Icons.Filled.Forward10 else Icons.Filled.Replay10
    THIRTY -> if (forward) Icons.Filled.Forward30 else Icons.Filled.Replay30
    else -> null
}

/** The speed now, as "1.5×", or a gauge at normal speed; a tap lists the speeds. */
@Composable
internal fun SpeedButton(speed: Double, onPick: (Double) -> Unit, modifier: Modifier = Modifier) {
    var open by remember { mutableStateOf(false) }
    val label = stringResource(R.string.player_speed)
    Box(modifier) {
        if (speed == 1.0) {
            IconButton(onClick = { open = true }) { Icon(Icons.Filled.Speed, contentDescription = label) }
        } else {
            TextButton(
                onClick = { open = true },
                colors = ButtonDefaults.textButtonColors(contentColor = LocalContentColor.current),
            ) {
                Text(speedText(speed), style = MaterialTheme.typography.labelLarge)
            }
        }
        DropdownMenu(expanded = open, onDismissRequest = { open = false }) {
            SPEEDS.forEach { choice ->
                DropdownMenuItem(
                    text = { Text(speedText(choice)) },
                    onClick = {
                        open = false
                        onPick(choice)
                    },
                    trailingIcon = if (choice == speed) {
                        { Icon(Icons.Filled.Check, contentDescription = null) }
                    } else {
                        null
                    },
                )
            }
        }
    }
}

/** "1×", "1.25×". */
@Composable
private fun speedText(speed: Double): String = stringResource(R.string.player_speed_value, DecimalFormat("0.##").format(speed))

/** The picture's fit, named; a tap goes on to the next: Fit, Crop, Stretch. */
@Composable
internal fun FitButton(fit: VideoFit, onPick: (VideoFit) -> Unit, modifier: Modifier = Modifier) {
    val (icon, label) = when (fit) {
        VideoFit.Fit -> Icons.Filled.AspectRatio to R.string.player_fit
        VideoFit.Crop -> Icons.Filled.Crop to R.string.player_crop
        VideoFit.Stretch -> Icons.Filled.Fullscreen to R.string.player_stretch
    }
    TextButton(
        onClick = { onPick(VideoFit.entries[(fit.ordinal + 1) % VideoFit.entries.size]) },
        modifier = modifier,
        colors = ButtonDefaults.textButtonColors(contentColor = LocalContentColor.current),
    ) {
        Icon(icon, contentDescription = null, modifier = Modifier.size(20.dp))
        Text(stringResource(label), style = MaterialTheme.typography.labelLarge, modifier = Modifier.padding(start = 8.dp))
    }
}

private val SPEEDS = listOf(0.5, 0.75, 1.0, 1.25, 1.5, 2.0)
private val SKIP_BUTTON = 56.dp
private val SKIP_ICON = 36.dp
private val NUMBER_DROP = 3.dp
private const val FIVE = 5
private const val TEN = 10
private const val THIRTY = 30
