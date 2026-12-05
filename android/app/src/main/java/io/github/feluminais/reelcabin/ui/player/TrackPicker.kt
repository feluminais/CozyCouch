package io.github.feluminais.reelcabin.ui.player

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.selectable
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Remove
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Slider
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.player.DEFAULT_SUBTITLE_POS
import io.github.feluminais.reelcabin.player.MAX_VOLUME
import io.github.feluminais.reelcabin.player.NORMAL_VOLUME
import io.github.feluminais.reelcabin.player.PlaybackTuningActions
import io.github.feluminais.reelcabin.player.PlayerScreenState
import io.github.feluminais.reelcabin.player.Track
import io.github.feluminais.reelcabin.player.TrackKind
import java.util.Locale
import kotlin.math.abs
import kotlin.math.roundToInt

/**
 * Bottom sheet for audio & subtitle tracks, sync delay steppers, subtitle size/position, and volume boost.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun TrackPicker(
    tracks: List<Track>,
    screen: PlayerScreenState,
    onAudioPick: (Int) -> Unit,
    onSubtitlePick: (Int?) -> Unit,
    tuning: PlaybackTuningActions,
    onDismiss: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val audio = tracks.filter { it.kind == TrackKind.Audio }
    val subtitles = tracks.filter { it.kind == TrackKind.Subtitle }
    ModalBottomSheet(onDismissRequest = onDismiss, modifier = modifier) {
        LazyColumn(
            Modifier
                .fillMaxWidth()
                .navigationBarsPadding()
                .padding(horizontal = 20.dp),
        ) {
            item(key = KEY_TITLE) {
                Text(
                    stringResource(R.string.player_tracks),
                    style = MaterialTheme.typography.titleMedium,
                    modifier = Modifier.padding(bottom = 8.dp),
                )
            }
            if (audio.isNotEmpty()) {
                heading(R.string.player_audio, KEY_AUDIO)
                items(audio, key = { "audio-${it.id}" }) { TrackRow(labelOf(it), it.selected, onPick = { onAudioPick(it.id) }) }
            }
            item(key = KEY_AUDIO_TUNING) {
                AudioTuningSection(screen, tuning)
            }
            item(key = KEY_DIVIDER) {
                HorizontalDivider(Modifier.padding(vertical = 8.dp))
            }
            heading(R.string.player_subtitles, KEY_SUBTITLES)
            item(key = KEY_OFF) {
                TrackRow(
                    stringResource(R.string.player_subtitles_off),
                    subtitles.none(Track::selected),
                    onPick = { onSubtitlePick(null) },
                )
            }
            items(subtitles, key = { "subtitle-${it.id}" }) { TrackRow(labelOf(it), it.selected, onPick = { onSubtitlePick(it.id) }) }
            item(key = KEY_SUB_TUNING) {
                SubtitleTuningSection(screen, tuning)
                Spacer(Modifier.height(16.dp))
            }
        }
    }
}

@Composable
private fun AudioTuningSection(screen: PlayerScreenState, tuning: PlaybackTuningActions) {
    Column(Modifier.fillMaxWidth().padding(vertical = 4.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        DelayStepperRow(
            label = stringResource(R.string.player_audio_delay),
            seconds = screen.audioDelayS,
            onChange = tuning::onAudioDelayChange,
        )
        VolumeBoostRow(
            percent = screen.volumeBoost,
            onChange = tuning::onVolumeBoostChange,
        )
    }
}

@Composable
private fun SubtitleTuningSection(screen: PlayerScreenState, tuning: PlaybackTuningActions) {
    Column(Modifier.fillMaxWidth().padding(vertical = 4.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        DelayStepperRow(
            label = stringResource(R.string.player_subtitle_delay),
            seconds = screen.subtitleDelayS,
            onChange = tuning::onSubtitleDelayChange,
        )
        ScaleRow(
            label = stringResource(R.string.player_subtitle_size),
            value = screen.subtitleScale,
            defaultValue = 1.0,
            range = MIN_SUB_SCALE..MAX_SUB_SCALE,
            display = stringResource(R.string.player_boost_percent, (screen.subtitleScale * PERCENT).roundToInt()),
            onChange = tuning::onSubtitleScaleChange,
        )
        IntSliderRow(
            label = stringResource(R.string.player_subtitle_position),
            value = screen.subtitlePos,
            defaultValue = DEFAULT_SUBTITLE_POS,
            range = 0..DEFAULT_SUBTITLE_POS,
            display = stringResource(R.string.player_boost_percent, screen.subtitlePos),
            onChange = tuning::onSubtitlePosChange,
        )
    }
}

@Composable
private fun DelayStepperRow(label: String, seconds: Double, onChange: (Double) -> Unit) {
    val formatted = formatDelay(seconds)
    Row(
        Modifier
            .fillMaxWidth()
            .heightIn(min = 48.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(label, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
        if (abs(seconds) >= DELAY_EPSILON) {
            TextButton(onClick = { onChange(0.0) }) { Text(stringResource(R.string.player_reset)) }
        }
        IconButton(onClick = { onChange(seconds - DELAY_STEP_S) }) {
            Icon(Icons.Rounded.Remove, contentDescription = null)
        }
        Text(
            stringResource(R.string.player_delay_seconds, formatted),
            style = MaterialTheme.typography.labelLarge,
        )
        IconButton(onClick = { onChange(seconds + DELAY_STEP_S) }) {
            Icon(Icons.Rounded.Add, contentDescription = null)
        }
    }
}

@Composable
private fun VolumeBoostRow(percent: Int, onChange: (Int) -> Unit) {
    IntSliderRow(
        label = stringResource(R.string.player_volume_boost),
        value = percent,
        defaultValue = NORMAL_VOLUME,
        range = NORMAL_VOLUME..MAX_VOLUME,
        display = stringResource(R.string.player_boost_percent, percent),
        onChange = onChange,
    )
}

@Composable
private fun ScaleRow(
    label: String,
    value: Double,
    defaultValue: Double,
    range: ClosedFloatingPointRange<Float>,
    display: String,
    onChange: (Double) -> Unit,
) {
    Column(Modifier.fillMaxWidth()) {
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            Text(label, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
            if (abs(value - defaultValue) >= SCALE_EPSILON) {
                TextButton(onClick = { onChange(defaultValue) }) { Text(stringResource(R.string.player_reset)) }
            }
            Text(display, style = MaterialTheme.typography.labelLarge)
        }
        Slider(
            value = value.toFloat().coerceIn(range.start, range.endInclusive),
            onValueChange = { onChange(it.toDouble()) },
            valueRange = range,
        )
    }
}

@Composable
private fun IntSliderRow(
    label: String,
    value: Int,
    defaultValue: Int,
    range: IntRange,
    display: String,
    onChange: (Int) -> Unit,
) {
    Column(Modifier.fillMaxWidth()) {
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            Text(label, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
            if (value != defaultValue) {
                TextButton(onClick = { onChange(defaultValue) }) { Text(stringResource(R.string.player_reset)) }
            }
            Text(display, style = MaterialTheme.typography.labelLarge)
        }
        Slider(
            value = value.toFloat().coerceIn(range.first.toFloat(), range.last.toFloat()),
            onValueChange = { onChange(it.roundToInt()) },
            valueRange = range.first.toFloat()..range.last.toFloat(),
        )
    }
}

private fun formatDelay(seconds: Double): String {
    val clean = if (abs(seconds) < DELAY_EPSILON) 0.0 else seconds
    val sign = if (clean > 0.0) "+" else ""
    return "$sign${String.format(Locale.ROOT, "%.1f", clean)}"
}

private fun LazyListScope.heading(text: Int, key: String) {
    item(key = key) {
        Text(
            stringResource(text),
            style = MaterialTheme.typography.titleSmall,
            color = MaterialTheme.colorScheme.primary,
            modifier = Modifier.padding(top = 12.dp, bottom = 4.dp),
        )
    }
}

@Composable
private fun TrackRow(label: String, selected: Boolean, onPick: () -> Unit, modifier: Modifier = Modifier) {
    Row(
        modifier
            .fillMaxWidth()
            .heightIn(min = 48.dp)
            .selectable(selected = selected, role = Role.RadioButton, onClick = onPick),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        RadioButton(selected = selected, onClick = null)
        Text(label, style = MaterialTheme.typography.bodyLarge, modifier = Modifier.padding(start = 12.dp))
    }
}

/** The track's own title and its language, as the file names them, or its number when it names neither. */
@Composable
private fun labelOf(track: Track): String =
    listOfNotNull(track.title, track.language?.uppercase(Locale.ROOT)).joinToString(" · ").ifEmpty {
        stringResource(R.string.player_track, track.id)
    }

private const val KEY_TITLE = "title"
private const val KEY_AUDIO = "audio"
private const val KEY_AUDIO_TUNING = "audio-tuning"
private const val KEY_DIVIDER = "divider"
private const val KEY_SUBTITLES = "subtitles"
private const val KEY_OFF = "off"
private const val KEY_SUB_TUNING = "sub-tuning"
private const val DELAY_STEP_S = 0.1
private const val DELAY_EPSILON = 0.01
private const val SCALE_EPSILON = 0.02
private const val MIN_SUB_SCALE = 0.5f
private const val MAX_SUB_SCALE = 2.0f
private const val PERCENT = 100
