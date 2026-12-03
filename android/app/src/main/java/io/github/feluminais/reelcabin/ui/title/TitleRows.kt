package io.github.feluminais.reelcabin.ui.title

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.OpenInNew
import androidx.compose.material.icons.filled.Groups
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material3.Checkbox
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import coil3.ImageLoader
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.downloads.Download
import io.github.feluminais.reelcabin.library.FileStatus
import io.github.feluminais.reelcabin.net.SeasonView
import io.github.feluminais.reelcabin.net.TitleDetailsView
import io.github.feluminais.reelcabin.ui.downloads.DownloadButton
import io.github.feluminais.reelcabin.ui.downloads.downloadText
import io.github.feluminais.reelcabin.ui.library.PosterImage
import io.github.feluminais.reelcabin.ui.library.statusText
import io.github.feluminais.reelcabin.ui.library.yearsText

/** The poster beside the years and the overview. */
@Composable
internal fun TitleHeader(title: TitleDetailsView, images: ImageLoader, modifier: Modifier = Modifier) {
    Row(modifier.padding(16.dp), horizontalArrangement = Arrangement.spacedBy(16.dp)) {
        PosterImage(title.posterPath, images, Modifier.width(112.dp))
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text(title.name, style = MaterialTheme.typography.titleLarge)
            yearsText(title.year, title.endYear)?.let {
                Text(it, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
            title.overview?.takeIf { it.isNotBlank() }?.let {
                Text(it, style = MaterialTheme.typography.bodyMedium, maxLines = OVERVIEW_LINES, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

/** One chip per season; [picked] is the season listed. */
@Composable
internal fun SeasonChips(seasons: List<SeasonView>, picked: Int?, onPick: (Int) -> Unit, modifier: Modifier = Modifier) {
    LazyRow(
        modifier,
        contentPadding = PaddingValues(horizontal = 16.dp, vertical = 8.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        items(seasons, key = { it.number }, contentType = { SEASON }) { season ->
            FilterChip(
                selected = season.number == picked,
                onClick = { onPick(season.number) },
                label = { Text(season.name) },
            )
        }
    }
}

/**
 * An episode or a file: its name, what it says about the file, and its watched mark when there is a file to mark.
 * [onPlay] adds a play button, [onWatchTogether] a Watch together button, [onOpenElsewhere] an Open in another player
 * button and [onDownload] a download button that shows how [download] goes; null leaves it out.
 */
@Composable
internal fun FileRow(
    name: String,
    status: FileStatus,
    fileId: Int?,
    watched: Boolean,
    onWatchedChange: (fileId: Int, watched: Boolean) -> Unit,
    modifier: Modifier = Modifier,
    onPlay: ((fileId: Int) -> Unit)? = null,
    onOpenElsewhere: ((fileId: Int) -> Unit)? = null,
    onWatchTogether: ((fileId: Int) -> Unit)? = null,
    download: Download? = null,
    onDownload: ((fileId: Int) -> Unit)? = null,
) {
    Row(
        modifier
            .fillMaxWidth()
            .heightIn(min = 56.dp)
            .padding(start = 16.dp, end = 4.dp, top = 4.dp, bottom = 4.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Text(name, style = MaterialTheme.typography.bodyLarge, maxLines = 2, overflow = TextOverflow.Ellipsis)
            statusText(status)?.let {
                Text(it, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
            download?.let {
                Text(downloadText(it), style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
        }
        if (fileId != null) {
            val label = stringResource(R.string.title_watched)
            Checkbox(
                checked = watched,
                onCheckedChange = { onWatchedChange(fileId, it) },
                modifier = Modifier.semantics { contentDescription = label },
            )
            if (onDownload != null && status != FileStatus.Missing) DownloadButton(download, onDownload = { onDownload(fileId) })
            if (onOpenElsewhere != null && status != FileStatus.Missing) {
                IconButton(onClick = { onOpenElsewhere(fileId) }) {
                    Icon(Icons.AutoMirrored.Filled.OpenInNew, contentDescription = stringResource(R.string.external_open))
                }
            }
            if (onWatchTogether != null && status != FileStatus.Missing) {
                IconButton(onClick = { onWatchTogether(fileId) }) {
                    Icon(Icons.Filled.Groups, contentDescription = stringResource(R.string.party_watch_together))
                }
            }
            if (onPlay != null && status != FileStatus.Missing) {
                IconButton(onClick = { onPlay(fileId) }) {
                    Icon(Icons.Filled.PlayArrow, contentDescription = stringResource(R.string.title_play))
                }
            }
        }
    }
}

private const val OVERVIEW_LINES = 8
private const val SEASON = "season"
