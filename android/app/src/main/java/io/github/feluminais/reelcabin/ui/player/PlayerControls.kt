package io.github.feluminais.reelcabin.ui.player

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.OpenInNew
import androidx.compose.material.icons.filled.Pause
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.Subtitles
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.layout.findRootCoordinates
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.layout.positionInRoot
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.library.timeText
import io.github.feluminais.reelcabin.player.PlaybackActions
import io.github.feluminais.reelcabin.player.PlayerScreenState
import io.github.feluminais.reelcabin.player.PlayerState
import io.github.feluminais.reelcabin.ui.library.BackButton
import kotlin.math.roundToInt

/**
 * Back, the title and the [menu] along the top; play or pause in the middle; the time and Next along the bottom.
 * [onBottomCover] gets how far the bottom strip reaches up from the bottom edge, in pixels.
 */
@Composable
internal fun PlayerControls(
    state: PlayerScreenState,
    playback: PlayerState,
    actions: PlaybackActions,
    menu: PlayerMenu,
    onPlayNext: (Int) -> Unit,
    onBack: () -> Unit,
    onBottomCover: (Int) -> Unit,
    modifier: Modifier = Modifier,
) {
    CompositionLocalProvider(LocalContentColor provides MaterialTheme.colorScheme.onSurface) {
        Box(
            modifier
                .background(MaterialTheme.colorScheme.scrim.copy(alpha = SHADE))
                .safeDrawingPadding(),
        ) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                BackButton(onBack)
                Column(Modifier.weight(1f)) {
                    Text(state.title, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    state.episode?.let { Text(it, style = MaterialTheme.typography.bodySmall) }
                }
                IconButton(onClick = menu.onTracks, enabled = playback.tracks.isNotEmpty()) {
                    Icon(Icons.Filled.Subtitles, contentDescription = stringResource(R.string.player_tracks))
                }
                menu.onOpenElsewhere?.let { open ->
                    IconButton(onClick = open, enabled = !state.loading) {
                        Icon(Icons.AutoMirrored.Filled.OpenInNew, contentDescription = stringResource(R.string.external_open))
                    }
                }
            }
            if (!state.loading) {
                IconButton(onClick = actions::onPlayPause, modifier = Modifier.align(Alignment.Center).size(PLAY_BUTTON)) {
                    Icon(
                        if (playback.playing) Icons.Filled.Pause else Icons.Filled.PlayArrow,
                        contentDescription = stringResource(if (playback.playing) R.string.player_pause else R.string.player_play),
                        modifier = Modifier.size(PLAY_ICON),
                    )
                }
            }
            Column(
                Modifier
                    .align(Alignment.BottomCenter)
                    .fillMaxWidth()
                    .onGloballyPositioned { strip ->
                        val bottom = strip.findRootCoordinates().size.height
                        onBottomCover((bottom - strip.positionInRoot().y).roundToInt().coerceAtLeast(0))
                    }
                    .padding(horizontal = 16.dp, vertical = 8.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                val next = state.nextFileId
                if (next != null) {
                    Button(onClick = { onPlayNext(next) }, modifier = Modifier.align(Alignment.End)) {
                        Text(stringResource(R.string.player_next))
                    }
                }
                SeekBar(playback.positionS, playback.durationS, actions::onSeek)
            }
        }
    }
}

/** Follows the player, and a drag shows where it will land; the seek goes once the finger lifts. */
@Composable
private fun SeekBar(positionS: Double, durationS: Double, onSeek: (Double) -> Unit, modifier: Modifier = Modifier) {
    var dragging by remember { mutableStateOf(false) }
    var dragS by remember { mutableFloatStateOf(0f) }
    val end = durationS.toFloat().coerceAtLeast(1f)
    val shownS = if (dragging) dragS else positionS.toFloat().coerceIn(0f, end)
    Column(modifier) {
        Slider(
            value = shownS,
            onValueChange = {
                dragging = true
                dragS = it
            },
            onValueChangeFinished = {
                if (dragging) onSeek(dragS.toDouble())
                dragging = false
            },
            valueRange = 0f..end,
            enabled = durationS > 0,
        )
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Text(timeText(shownS.toDouble()), style = MaterialTheme.typography.labelMedium)
            Text(timeText(durationS), style = MaterialTheme.typography.labelMedium)
        }
    }
}

private const val SHADE = 0.45f
private val PLAY_BUTTON = 72.dp
private val PLAY_ICON = 48.dp
