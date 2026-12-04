package io.github.feluminais.reelcabin.library

import io.github.feluminais.reelcabin.core.AppError
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.downloads.KeptPlaces
import io.github.feluminais.reelcabin.net.Api
import io.github.feluminais.reelcabin.net.ApiErrorCode
import io.github.feluminais.reelcabin.net.ConnectionMonitor
import io.github.feluminais.reelcabin.net.ConnectionState
import io.github.feluminais.reelcabin.net.ContinueItem
import io.github.feluminais.reelcabin.net.ExtraReply
import io.github.feluminais.reelcabin.net.FileReply
import io.github.feluminais.reelcabin.net.NextReply
import io.github.feluminais.reelcabin.net.TitleCard
import io.github.feluminais.reelcabin.net.TitleDetailsView
import io.github.feluminais.reelcabin.net.TitleKind
import io.github.feluminais.reelcabin.net.WatchedRequest
import io.github.feluminais.reelcabin.net.apiCall
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.launch
import java.net.URLEncoder

/** The two lists of the library. */
public enum class MediaKind(public val wire: TitleKind) {
    Movie(TitleKind.Movie),
    Show(TitleKind.Show),
}

/** A title the search found in the library. */
public data class SearchHit(
    val titleId: Int,
    val kind: TitleKind,
    val name: String,
    val year: Int?,
    val posterPath: String?,
)

/**
 * The library of the server this phone joined. Every call goes over the network; a failure comes back as an
 * [Outcome.Err] and is told to the [monitor], which shows the states that hold.
 *
 * A read that finds the server out of reach gives the last answer it had, so the pages a viewer has opened stay usable
 * while the connection is down. Each place the server gives or takes is told to [places], so a downloaded file starts
 * there offline too.
 *
 * Keep in step with RemoteLibrary.cs: the routes and what a missing title reads as.
 *
 * @param scope listens to the [monitor] for as long as the session lasts.
 */
public class LibraryRepository(
    private val api: Api,
    private val monitor: ConnectionMonitor,
    scope: CoroutineScope,
    private val places: KeptPlaces = KeptPlaces.None,
) {
    // Only that something changed matters, and one signal covers any number of changes.
    private val _changed = MutableSharedFlow<Unit>(extraBufferCapacity = 1, onBufferOverflow = BufferOverflow.DROP_OLDEST)

    /** The library changed on the server, or the connection came back after missing whatever changed meanwhile. */
    public val changed: SharedFlow<Unit> = _changed.asSharedFlow()

    private val lastContinue = LastAnswers<Unit, List<ContinueItem>>(1)
    private val lastRecent = LastAnswers<Unit, List<TitleCard>>(1)
    private val lastTitles = LastAnswers<MediaKind, List<TitleCard>>(MediaKind.entries.size)
    private val lastTitle = LastAnswers<Int, TitleDetailsView>(KEPT_TITLES)

    init {
        scope.launch {
            monitor.events.collect { if (it == LIBRARY_CHANGED) _changed.tryEmit(Unit) }
        }
        scope.launch {
            var down = false
            var connected = false
            monitor.state.collect { state ->
                when {
                    state == ConnectionState.Connected -> {
                        if (down) _changed.tryEmit(Unit)
                        down = false
                        connected = true
                    }
                    // A first try passes through Connecting, which says nothing about what was missed; a dropped
                    // connection that tries again at once goes back to it, and whatever changed meanwhile was missed.
                    state != ConnectionState.Connecting || connected -> {
                        down = true
                        connected = false
                    }
                }
            }
        }
    }

    /** The server answered last time it was asked; a call now likely gets through. */
    public val connected: Boolean
        get() = monitor.state.value == ConnectionState.Connected

    public suspend fun continueWatching(): Outcome<List<ContinueItem>> =
        kept(lastContinue, Unit) { api.get<List<ContinueItem>>("continue?limit=$ROW_LIMIT") }

    public suspend fun recent(): Outcome<List<TitleCard>> =
        kept(lastRecent, Unit) { api.get<List<TitleCard>>("recent?limit=$ROW_LIMIT") }

    /** In the server's order, by name. */
    public suspend fun titles(kind: MediaKind): Outcome<List<TitleCard>> =
        kept(lastTitles, kind) { api.get<List<TitleCard>>("titles?kind=${kind.wire.name}") }

    /** Null when the title is no longer shared with this account. */
    public suspend fun title(id: Int): Outcome<TitleDetailsView?> {
        val outcome = kept(lastTitle, id) { api.get<TitleDetailsView>("titles/$id").also { places.rememberTitle(it) } }
        if (!outcome.isNotFound()) return outcome
        lastTitle.forget(id)
        return Outcome.Ok(null)
    }

    /** Titles in the library whose name matches [text]; blank text matches nothing and asks nothing. */
    public suspend fun search(text: String): Outcome<List<SearchHit>> {
        val query = text.trim()
        if (query.isEmpty()) return Outcome.Ok(emptyList())
        val route = "search/local?q=${URLEncoder.encode(query, Charsets.UTF_8.name())}&limit=$SEARCH_LIMIT"
        return told(apiCall { api.get<List<TitleCard>>(route) }.map { cards -> cards.map(::hitOf) })
    }

    /** The file of the episode to play next, or null when there is none or the title is gone. */
    public suspend fun next(titleId: Int): Outcome<Int?> {
        val outcome = told(apiCall { api.get<NextReply>("titles/$titleId/next") })
        return if (outcome.isNotFound()) Outcome.Ok(null) else outcome.map { it.fileId }
    }

    /** A file's name, length and saved progress; null when it is no longer shared with this account. */
    public suspend fun file(fileId: Int): Outcome<FileReply?> {
        val outcome = told(apiCall { api.get<FileReply>("files/$fileId") })
        val saved = (outcome as? Outcome.Ok)?.value?.saved
        if (saved != null) places.rememberPlace(fileId, saved.positionS, saved.durationS, saved.watched)
        return if (outcome.isNotFound()) Outcome.Ok(null) else outcome
    }

    /** The subtitle and audio files beside a video, by their number on the server. */
    public suspend fun extras(fileId: Int): Outcome<List<ExtraReply>> =
        told(apiCall { api.get<List<ExtraReply>>("files/$fileId/extras") })

    /** No [changed] follows: the page that marks reads the title again itself. */
    public suspend fun setWatched(fileId: Int, watched: Boolean): Outcome<Unit> {
        val outcome = told(apiCall { api.send<Unit>("PUT", "files/$fileId/watched", WatchedRequest(watched)) })
        if (outcome is Outcome.Ok) places.rememberPlace(fileId, null, 0.0, watched)
        return outcome
    }

    private suspend fun <K, T> kept(answers: LastAnswers<K, T>, key: K, call: suspend () -> T): Outcome<T> =
        when (val outcome = told(apiCall { call() })) {
            is Outcome.Ok -> outcome.also { answers.keep(key, it.value) }
            is Outcome.Err -> answers.get(key)?.takeIf { outcome.error is AppError.Unreachable }?.let { Outcome.Ok(it) } ?: outcome
        }

    private fun <T> told(outcome: Outcome<T>): Outcome<T> {
        if (outcome is Outcome.Err) monitor.report(outcome.error)
        return outcome
    }

    private companion object {
        const val LIBRARY_CHANGED = "library-changed"

        // As many as a row on Home shows. Keep in step with RowLimit in PageViewModels.cs, so both ends show the same rows.
        const val ROW_LIMIT = 20
        const val SEARCH_LIMIT = 50

        // Title pages a viewer may go back to while the server is away.
        const val KEPT_TITLES = 32
    }
}

private fun Outcome<*>.isNotFound(): Boolean = ((this as? Outcome.Err)?.error as? AppError.Api)?.code == ApiErrorCode.NotFound

private fun <T, R> Outcome<T>.map(transform: (T) -> R): Outcome<R> = when (this) {
    is Outcome.Ok -> Outcome.Ok(transform(value))
    is Outcome.Err -> this
}

private fun hitOf(card: TitleCard): SearchHit = SearchHit(card.titleId, card.kind, card.name, card.year, card.posterPath)

/** The newest answers to a few questions, the least recently given dropped first. */
private class LastAnswers<K, V>(private val most: Int) {
    private val answers = LinkedHashMap<K, V>(most, LOAD_FACTOR, true)

    @Synchronized
    fun keep(key: K, value: V) {
        answers[key] = value
        if (answers.size > most) answers.remove(answers.keys.first())
    }

    @Synchronized
    fun get(key: K): V? = answers[key]

    @Synchronized
    fun forget(key: K) {
        answers.remove(key)
    }

    private companion object {
        const val LOAD_FACTOR = 0.75f
    }
}
