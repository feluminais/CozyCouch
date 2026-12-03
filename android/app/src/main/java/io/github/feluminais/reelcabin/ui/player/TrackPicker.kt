package io.github.feluminais.reelcabin.ui.player

import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.selectable
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.player.Track
import io.github.feluminais.reelcabin.player.TrackKind
import java.util.Locale

/** The file's audio tracks and subtitles, the ones playing marked. A pick applies at once. */
@Composable
internal fun TrackPicker(
    tracks: List<Track>,
    onAudioPick: (Int) -> Unit,
    onSubtitlePick: (Int?) -> Unit,
    onDismiss: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val audio = tracks.filter { it.kind == TrackKind.Audio }
    val subtitles = tracks.filter { it.kind == TrackKind.Subtitle }
    AlertDialog(
        onDismissRequest = onDismiss,
        confirmButton = { TextButton(onClick = onDismiss) { Text(stringResource(R.string.player_done)) } },
        title = { Text(stringResource(R.string.player_tracks)) },
        text = {
            LazyColumn {
                if (audio.isNotEmpty()) {
                    heading(R.string.player_audio, KEY_AUDIO)
                    items(audio, key = { "audio-${it.id}" }) { TrackRow(labelOf(it), it.selected, onPick = { onAudioPick(it.id) }) }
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
            }
        },
        modifier = modifier,
    )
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

private const val KEY_AUDIO = "audio"
private const val KEY_SUBTITLES = "subtitles"
private const val KEY_OFF = "off"
