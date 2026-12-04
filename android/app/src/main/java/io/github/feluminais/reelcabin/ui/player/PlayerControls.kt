package io.github.feluminais.reelcabin.ui.player

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.OpenInNew
import androidx.compose.material.icons.filled.LockOpen
import androidx.compose.material.icons.filled.Pause
import androidx.compose.material.icons.filled.PictureInPictureAlt
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.ScreenRotation
import androidx.compose.material.icons.filled.Subtitles
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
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
 * Back, the title, the tracks, the speed (not in a watch-together room), picture-in-picture and a third-party player
 * along the top; back, play or pause, and forward in the middle; Next, the seek bar between the time and the length,
 * then Lock, the picture's fit and Rotate along the bottom.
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
            TopRow(state, playback, actions, menu, onBack)
            if (!state.loading) {
                Row(
                    Modifier.align(Alignment.Center),
                    horizontalArrangement = Arrangement.spacedBy(MIDDLE_GAP),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    SkipButton(menu.skipSeconds, forward = false, onClick = { actions.onSkip(-menu.skipSeconds.toDouble()) })
                    IconButton(onClick = actions::onPlayPause, modifier = Modifier.size(PLAY_BUTTON)) {
                        Icon(
                            if (playback.playing) Icons.Filled.Pause else Icons.Filled.PlayArrow,
                            contentDescription = stringResource(if (playback.playing) R.string.player_pause else R.string.player_play),
                            modifier = Modifier.size(PLAY_ICON),
                        )
                    }
                    SkipButton(menu.skipSeconds, forward = true, onClick = { actions.onSkip(menu.skipSeconds.toDouble()) })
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
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Time(playback.positionS)
                    SeekBar(playback.positionS, playback.durationS, actions::onSeek, Modifier.weight(1f))
                    Time(playback.durationS)
                }
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    IconButton(onClick = menu.onLock) {
                        Icon(Icons.Filled.LockOpen, contentDescription = stringResource(R.string.player_lock))
                    }
                    Spacer(Modifier.weight(1f))
                    FitButton(state.fit, actions::onFitPicked)
                    IconButton(onClick = menu.onRotate) {
                        Icon(Icons.Filled.ScreenRotation, contentDescription = stringResource(R.string.player_rotate))
                    }
                }
            }
        }
    }
}

/** Back, the title, and what opens over the picture: tracks, speed, the small window, a third-party player. */
@Composable
private fun TopRow(state: PlayerScreenState, playback: PlayerState, actions: PlaybackActions, menu: PlayerMenu, onBack: () -> Unit) {
    Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        BackButton(onBack)
        Column(Modifier.weight(1f)) {
            Text(state.title, style = MaterialTheme.typography.titleMedium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            state.episode?.let { Text(it, style = MaterialTheme.typography.bodySmall) }
        }
        IconButton(onClick = menu.onTracks, enabled = playback.tracks.isNotEmpty()) {
            Icon(Icons.Filled.Subtitles, contentDescription = stringResource(R.string.player_tracks))
        }
        if (!state.inRoom) SpeedButton(state.speed, actions::onSpeedPicked)
        menu.onPictureInPicture?.let { small ->
            IconButton(onClick = small) {
                Icon(Icons.Filled.PictureInPictureAlt, contentDescription = stringResource(R.string.player_picture_in_picture))
            }
        }
        menu.onOpenElsewhere?.let { open ->
            IconButton(onClick = open, enabled = !state.loading) {
                Icon(Icons.AutoMirrored.Filled.OpenInNew, contentDescription = stringResource(R.string.external_open))
            }
        }
    }
}

/** A time beside the seek bar, in figures of one width so it doesn't shift as it counts. */
@Composable
private fun Time(seconds: Double) {
    Text(timeText(seconds), style = MaterialTheme.typography.labelMedium.copy(fontFeatureSettings = "tnum"))
}

private const val SHADE = 0.45f
private val PLAY_BUTTON = 72.dp
private val MIDDLE_GAP = 32.dp
private val PLAY_ICON = 48.dp
