package io.github.feluminais.reelcabin.library

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.EpisodeRow
import io.github.feluminais.reelcabin.net.SeasonView
import io.github.feluminais.reelcabin.net.TitleDetailsView
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import java.util.Locale
import kotlin.math.floor

/**
 * [season] is the number of the season listed. [gone]: the title is no longer shared. [failed]: nothing could be read
 * yet.
 */
public data class TitleState(
    val title: TitleDetailsView? = null,
    val season: Int? = null,
    val loading: Boolean = true,
    val failed: Boolean = false,
    val gone: Boolean = false,
) {
    val episodes: List<EpisodeRow>
        get() = title?.seasons?.firstOrNull { it.number == season }?.episodes.orEmpty()
}

public sealed interface TitleEvent {
    /** A watched mark didn't reach the server; the page shows it as it was. */
    public data object MarkNotSaved : TitleEvent
}

/** One title: its seasons and episodes, or its files, each with whether it was watched. */
public class TitleViewModel(private val library: LibraryRepository, private val titleId: Int) : ViewModel() {
    private val _state = MutableStateFlow(TitleState())
    public val state: StateFlow<TitleState> = _state.asStateFlow()

    private val _events = MutableSharedFlow<TitleEvent>(extraBufferCapacity = 1)
    public val events: SharedFlow<TitleEvent> = _events.asSharedFlow()

    // The season the viewer picked, which a reload keeps.
    private var chosen: Int? = null
    private var loading: Job? = null

    init {
        load()
        viewModelScope.launch { library.changed.collect { load() } }
    }

    public fun onRetry() {
        load()
    }

    public fun onSeasonPicked(number: Int) {
        chosen = number
        _state.update { it.copy(season = number) }
    }

    /** Shown at once, then sent; the title is read again either way. */
    public fun onWatchedChanged(fileId: Int, watched: Boolean) {
        _state.update { it.copy(title = it.title?.marked(fileId, watched)) }
        viewModelScope.launch {
            if (library.setWatched(fileId, watched) is Outcome.Err) _events.tryEmit(TitleEvent.MarkNotSaved)
            load()
        }
    }

    private fun load() {
        loading?.cancel()
        loading = viewModelScope.launch {
            when (val outcome = library.title(titleId)) {
                is Outcome.Err -> _state.update { it.copy(loading = false, failed = it.title == null) }
                is Outcome.Ok -> {
                    val title = outcome.value
                    if (title == null) {
                        _state.value = TitleState(loading = false, gone = true)
                        return@launch
                    }
                    // With no answer, the season falls back to the first with a file.
                    val next = (library.next(titleId) as? Outcome.Ok)?.value
                    _state.value = TitleState(title, seasonToList(title.seasons, chosen, next), loading = false)
                }
            }
        }
    }

    public companion object {
        public fun factory(library: LibraryRepository, titleId: Int): ViewModelProvider.Factory = viewModelFactory {
            initializer { TitleViewModel(library, titleId) }
        }
    }
}

/**
 * The season the page lists: the one the viewer picked, else the one holding the episode to play next, else the first
 * that has a file, else the first.
 *
 * Keep in step with TitleViewModel.Select in TitleViewModel.cs, so a title opens on the same season on both.
 */
internal fun seasonToList(seasons: List<SeasonView>, chosen: Int?, nextFileId: Int?): Int? =
    (
        seasons.firstOrNull { it.number == chosen }
            ?: seasons.firstOrNull { season -> nextFileId != null && season.episodes.any { it.fileId == nextFileId } }
            ?: seasons.firstOrNull { season -> season.episodes.any { it.fileId != null } }
            ?: seasons.firstOrNull()
        )?.number

private fun TitleDetailsView.marked(fileId: Int, watched: Boolean): TitleDetailsView = copy(
    seasons = seasons.map { season ->
        season.copy(episodes = season.episodes.map { if (it.fileId == fileId) it.copy(watched = watched) else it })
    },
    files = files.map { if (it.fileId == fileId) it.copy(watched = watched) else it },
)

/** What a row says about its file. */
public sealed interface FileStatus {
    public data object NoFile : FileStatus

    public data object Missing : FileStatus

    public data object Watched : FileStatus

    public data class StoppedAt(val time: String) : FileStatus

    public data object Unwatched : FileStatus
}

/** Keep in step with LibraryEpisodeOf in TitleViewModel.cs: the order the states are checked in. */
public fun statusOf(fileId: Int?, missing: Boolean, watched: Boolean, positionS: Double): FileStatus = when {
    fileId == null -> FileStatus.NoFile
    missing -> FileStatus.Missing
    watched -> FileStatus.Watched
    positionS > 0 -> FileStatus.StoppedAt(timeText(positionS))
    else -> FileStatus.Unwatched
}

/**
 * "23:10", or "1:02:10" from an hour on. Keep in step with TimeText.Format in TitleItems.cs, including its limit,
 * ProgressStore.MaxSeconds: a position past it is one the server never keeps.
 */
public fun timeText(seconds: Double): String {
    val total = floor(seconds.coerceIn(0.0, MAX_SECONDS)).toLong()
    val hours = total / SECONDS_PER_HOUR
    val minutes = total % SECONDS_PER_HOUR / SECONDS_PER_MINUTE
    val rest = total % SECONDS_PER_MINUTE
    return if (hours >= 1) {
        String.format(Locale.ROOT, "%d:%02d:%02d", hours, minutes, rest)
    } else {
        String.format(Locale.ROOT, "%d:%02d", minutes, rest)
    }
}

private const val SECONDS_PER_MINUTE = 60L
private const val SECONDS_PER_HOUR = 3600L
private const val MAX_SECONDS = 10.0 * 24 * 60 * 60
