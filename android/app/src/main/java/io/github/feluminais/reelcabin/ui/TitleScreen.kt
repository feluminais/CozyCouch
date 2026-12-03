package io.github.feluminais.reelcabin.ui

import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyListScope
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import coil3.ImageLoader
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.library.TitleState
import io.github.feluminais.reelcabin.library.statusOf
import io.github.feluminais.reelcabin.net.TitleDetailsView
import io.github.feluminais.reelcabin.ui.library.BackButton
import io.github.feluminais.reelcabin.ui.library.PageLoading
import io.github.feluminais.reelcabin.ui.library.PageMessage
import io.github.feluminais.reelcabin.ui.title.FileRow
import io.github.feluminais.reelcabin.ui.title.SeasonChips
import io.github.feluminais.reelcabin.ui.title.TitleHeader

/**
 * One title: a show's seasons and the episodes of the one picked, or a movie's files, each with its watched mark.
 * [onPlay] adds a play button to each row that has a file, and [onOpenElsewhere] an Open in another player button; null
 * leaves it out.
 */
@OptIn(ExperimentalMaterial3Api::class) // TopAppBar is still marked experimental in Material 3 1.4.
@Composable
public fun TitleScreen(
    state: TitleState,
    images: ImageLoader,
    snackbars: SnackbarHostState,
    onSeasonPick: (Int) -> Unit,
    onWatchedChange: (fileId: Int, watched: Boolean) -> Unit,
    onRetry: () -> Unit,
    onBack: () -> Unit,
    modifier: Modifier = Modifier,
    onPlay: ((fileId: Int) -> Unit)? = null,
    onOpenElsewhere: ((fileId: Int) -> Unit)? = null,
) {
    Scaffold(
        modifier,
        topBar = {
            TopAppBar(
                navigationIcon = { BackButton(onBack) },
                title = { Text(state.title?.name.orEmpty(), maxLines = 1, overflow = TextOverflow.Ellipsis) },
            )
        },
        snackbarHost = { SnackbarHost(snackbars) },
    ) { padding ->
        val page = Modifier
            .padding(padding)
            .consumeWindowInsets(padding)
        val title = state.title
        when {
            state.gone -> PageMessage(stringResource(R.string.title_gone), page)
            state.failed -> PageMessage(stringResource(R.string.library_load_failed), page, onRetry)
            title == null -> PageLoading(page)
            else -> LazyColumn(
                Modifier
                    .fillMaxSize()
                    .consumeWindowInsets(padding),
                contentPadding = padding,
            ) {
                item(key = KEY_HEADER, contentType = TYPE_HEADER) { TitleHeader(title, images) }
                if (title.seasons.isNotEmpty()) {
                    episodes(title, state, onSeasonPick, onWatchedChange, FileActions(onPlay, onOpenElsewhere))
                } else {
                    files(title, onWatchedChange, FileActions(onPlay, onOpenElsewhere))
                }
            }
        }
    }
}

private fun LazyListScope.episodes(
    title: TitleDetailsView,
    state: TitleState,
    onSeasonPick: (Int) -> Unit,
    onWatchedChange: (fileId: Int, watched: Boolean) -> Unit,
    actions: FileActions,
) {
    item(key = KEY_SEASONS, contentType = TYPE_SEASONS) { SeasonChips(title.seasons, state.season, onSeasonPick) }
    itemsIndexed(state.episodes, key = { _, episode -> episode.episodeId }, contentType = { _, _ -> TYPE_ROW }) { index, episode ->
        if (index > 0) HorizontalDivider(Modifier.padding(start = 16.dp))
        FileRow(
            name = stringResource(R.string.title_episode, episode.number, episode.name),
            status = statusOf(episode.fileId, episode.missing, episode.watched, episode.positionS),
            fileId = episode.fileId,
            watched = episode.watched,
            onWatchedChange = onWatchedChange,
            onPlay = actions.onPlay,
            onOpenElsewhere = actions.onOpenElsewhere,
        )
    }
}

private fun LazyListScope.files(
    title: TitleDetailsView,
    onWatchedChange: (fileId: Int, watched: Boolean) -> Unit,
    actions: FileActions,
) {
    if (title.files.isEmpty()) return
    item(key = KEY_FILES, contentType = TYPE_HEADING) {
        Text(
            stringResource(R.string.title_files),
            style = MaterialTheme.typography.titleMedium,
            modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp),
        )
    }
    itemsIndexed(title.files, key = { _, file -> file.fileId }, contentType = { _, _ -> TYPE_ROW }) { index, file ->
        if (index > 0) HorizontalDivider(Modifier.padding(start = 16.dp))
        FileRow(
            name = file.name,
            status = statusOf(file.fileId, file.missing, file.watched, file.positionS),
            fileId = file.fileId,
            watched = file.watched,
            onWatchedChange = onWatchedChange,
            onPlay = actions.onPlay,
            onOpenElsewhere = actions.onOpenElsewhere,
        )
    }
}

/** What a row with a file offers besides its watched mark. */
private class FileActions(val onPlay: ((fileId: Int) -> Unit)?, val onOpenElsewhere: ((fileId: Int) -> Unit)?)

// Keys of the items that aren't rows; a row's key is its episode's or file's id, so the two can't meet.
private const val KEY_HEADER = "header"
private const val KEY_SEASONS = "seasons"
private const val KEY_FILES = "files"
private const val TYPE_HEADER = "header"
private const val TYPE_SEASONS = "seasons"
private const val TYPE_HEADING = "heading"
private const val TYPE_ROW = "row"
