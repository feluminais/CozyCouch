package io.github.feluminais.reelcabin.player

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import io.github.feluminais.reelcabin.core.AppError
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.core.ioCall
import io.github.feluminais.reelcabin.library.LibraryRepository
import io.github.feluminais.reelcabin.net.ApiErrorCode
import io.github.feluminais.reelcabin.net.ExtraKind
import io.github.feluminais.reelcabin.net.ExtraReply
import io.github.feluminais.reelcabin.net.FileReply
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlin.math.abs

/** Why the player closed, for the screen to say. */
public enum class PlayerProblem { Stopped, Gone, DriveOff, TooMany, Unreachable, NotShared, SignedOut, CantPlay, NoPlayer }

/**
 * [episode] is the episode's label, such as "S01E02", or null for a film. [ended]: the file played out. [nextFileId]:
 * the episode to offer next, once the end is reached. [problem]: the player closed, and why.
 */
public data class PlayerScreenState(
    val title: String = "",
    val episode: String? = null,
    val loading: Boolean = true,
    val problem: PlayerProblem? = null,
    val ended: Boolean = false,
    val nextFileId: Int? = null,
)

/**
 * Plays one file through the stream proxy and keeps its progress: it resumes where the viewer stopped unless the file
 * was watched, saves the place every 10 s of playing, on a pause, when the screen is left and at the end, and marks the
 * file watched at 90%. A stream that fails closes the player with its reason and never counts as the end.
 *
 * @param output where the screen hands the picture, when the player draws one.
 */
public class PlayerViewModel(
    private val library: LibraryRepository,
    private val streams: StreamUrls,
    private val outbox: ProgressOutbox,
    private val player: Player,
    private val titleId: Int,
    private val fileId: Int,
    public val output: VideoOutput? = null,
    private val io: CoroutineDispatcher = Dispatchers.IO,
) : ViewModel(), PlaybackActions {
    private val _state = MutableStateFlow(PlayerScreenState())
    public val state: StateFlow<PlayerScreenState> = _state.asStateFlow()

    /** What the player is doing, as it plays. */
    public val playback: StateFlow<PlayerState> = player.state

    private val urls = mutableListOf<String>()
    private var video: String? = null
    private var durationS = 0.0
    private var positionS: Double? = null
    private var savedAtS = 0.0
    private var marked = false

    // Once either holds, what the player says changes nothing. A failure still closes a player that ended early: a
    // stream that broke may reach the player as its end before its reason reaches this.
    private var ended = false
    private var closed = false

    init {
        viewModelScope.launch { streams.failures.collect { (url, code) -> if (url == video) close(problemOf(code)) } }
        viewModelScope.launch { start() }
    }

    override fun onPlayPause() {
        if (player.state.value.playing) player.pause() else player.play()
    }

    override fun onSeek(positionS: Double) {
        player.seek(positionS.coerceIn(0.0, durationS.coerceAtLeast(0.0)))
    }

    override fun onSkip(deltaS: Double) {
        onSeek(player.state.value.positionS + deltaS)
    }

    override fun onAudioPicked(id: Int) {
        player.selectAudio(id)
    }

    override fun onSubtitlePicked(id: Int?) {
        player.selectSubtitle(id)
    }

    /** The screen went out of sight, as when the phone is locked: playback waits for the viewer. */
    public fun onLeft() {
        if (ended || closed) return
        player.pause()
        save()
    }

    override fun onCleared() {
        if (!ended && !closed) save()
        player.close()
        urls.forEach(streams::release)
    }

    private suspend fun start() {
        val file = when (val outcome = library.file(fileId)) {
            is Outcome.Err -> return close(problemOf(outcome.error))
            is Outcome.Ok -> outcome.value ?: return close(PlayerProblem.NotShared)
        }
        // Without them the file still plays, with the subtitles inside it.
        val extras = (library.extras(fileId) as? Outcome.Ok)?.value.orEmpty()
        val subtitles = when (val handed = ioCall { withContext(io) { handOut(file, extras) } }) {
            is Outcome.Err -> return close(PlayerProblem.NoPlayer)
            is Outcome.Ok -> handed.value
        }

        durationS = file.durationS ?: 0.0
        val startS = resumeAt(file, outbox.waiting(fileId))
        savedAtS = startS
        _state.value = PlayerScreenState(title = file.title, episode = file.episodeLabel, loading = false)
        viewModelScope.launch { player.state.collect(::onPlayback) }
        player.open(checkNotNull(video), startS, paused = false, subtitleUrls = subtitles)
    }

    /** The video's URL, kept in [video], and those of its subtitle files. */
    private fun handOut(file: FileReply, extras: List<ExtraReply>): List<String> {
        video = streams.urlFor(fileId, file.fileName).also(urls::add)
        return extras.filter { it.kind == ExtraKind.Subtitle }.map { streams.extraUrlFor(fileId, it.n, it.name).also(urls::add) }
    }

    private fun onPlayback(now: PlayerState) {
        if (ended || closed) return
        if (now.failed) return close(PlayerProblem.CantPlay)
        if (now.durationS > 0) {
            durationS = now.durationS
            positionS = now.positionS
        }
        val position = positionS
        // States can come merged, so a pause is a stopped player at a new place rather than a change from playing.
        when {
            position == null -> Unit
            !marked && WatchRules.isWatched(position, durationS) -> {
                marked = true
                save()
                outbox.setWatched(fileId, true)
            }
            now.playing && abs(position - savedAtS) >= SAVE_EVERY_S -> save()
            !now.playing && !now.ended && position != savedAtS -> save()
        }
        if (now.ended) end()
    }

    private fun end() {
        ended = true
        save()
        _state.update { it.copy(ended = true) }
        if (!WatchRules.endedCountsAsWatched(positionS, durationS)) return
        if (!marked) {
            marked = true
            outbox.setWatched(fileId, true)
        }
        viewModelScope.launch {
            // Sent first: asked before the server knows this one is watched, it would answer with this one.
            outbox.flush()
            val next = (library.next(titleId) as? Outcome.Ok)?.value
            if (next != null && next != fileId) _state.update { it.copy(nextFileId = next) }
        }
    }

    private fun close(problem: PlayerProblem) {
        if (closed || marked && ended) return
        if (!ended) save()
        closed = true
        player.close()
        _state.update { it.copy(loading = false, ended = false, problem = problem) }
    }

    private fun save() {
        val position = positionS ?: return
        outbox.save(fileId, position, durationS)
        savedAtS = position
    }

    public companion object {
        private const val SAVE_EVERY_S = 10.0

        public fun factory(
            library: LibraryRepository,
            streams: StreamUrls,
            outbox: ProgressOutbox,
            titleId: Int,
            fileId: Int,
            makePlayer: () -> MpvPlayer,
        ): ViewModelProvider.Factory = viewModelFactory {
            initializer {
                val player = makePlayer()
                PlayerViewModel(library, streams, outbox, player, titleId, fileId, output = player)
            }
        }
    }
}

/** Where to start: the saved place, the newer one waiting to be sent if there is one, or the start once watched. */
internal fun resumeAt(file: FileReply, waiting: PendingProgress?): Double {
    val watched = waiting?.watched ?: file.saved?.watched ?: false
    return if (watched) 0.0 else waiting?.positionS ?: file.saved?.positionS ?: 0.0
}

internal fun problemOf(error: AppError): PlayerProblem = when (error) {
    is AppError.Api -> problemOf(error.code)
    AppError.SignedOut -> PlayerProblem.SignedOut
    is AppError.Unreachable, AppError.IdentityChanged -> PlayerProblem.Unreachable
    AppError.VersionMismatch, is AppError.Storage, is AppError.Unknown -> PlayerProblem.CantPlay
}

internal fun problemOf(code: ApiErrorCode): PlayerProblem = when (code) {
    ApiErrorCode.StreamStopped -> PlayerProblem.Stopped
    ApiErrorCode.FileMissing -> PlayerProblem.Gone
    ApiErrorCode.DriveUnavailable -> PlayerProblem.DriveOff
    ApiErrorCode.TooManyStreams -> PlayerProblem.TooMany
    ApiErrorCode.Unreachable -> PlayerProblem.Unreachable
    ApiErrorCode.NotFound -> PlayerProblem.NotShared
    ApiErrorCode.Unauthorized -> PlayerProblem.SignedOut
    else -> PlayerProblem.CantPlay
}
