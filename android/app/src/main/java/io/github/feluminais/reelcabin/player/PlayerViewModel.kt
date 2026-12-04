package io.github.feluminais.reelcabin.player

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import io.github.feluminais.reelcabin.core.AppError
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.core.ioCall
import io.github.feluminais.reelcabin.downloads.LocalDownloads
import io.github.feluminais.reelcabin.downloads.LocalVideo
import io.github.feluminais.reelcabin.library.LibraryRepository
import io.github.feluminais.reelcabin.net.ApiErrorCode
import io.github.feluminais.reelcabin.net.ExtraKind
import io.github.feluminais.reelcabin.net.ExtraReply
import io.github.feluminais.reelcabin.net.FileReply
import io.github.feluminais.reelcabin.party.PartySeat
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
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
    val speed: Double = 1.0,
    val fit: VideoFit = VideoFit.Fit,
    val inRoom: Boolean = false,
)

/**
 * Plays one file, from the phone when it was downloaded and through the stream proxy when not, and keeps its progress: it resumes where the viewer stopped unless the file
 * was watched, saves the place every 10 s of playing, on a pause, when the screen is left and at the end, and marks the
 * file watched at 90%. A stream that fails closes the player with its reason and never counts as the end.
 *
 * A downloaded file plays with no connection. Its place then goes to the outbox, which sends it when the server is back.
 *
 * In a watch-together session on this file the player takes its seat in [party]: it opens where the room is, the room
 * offers the next episode, and it plays on out of sight until the session lets it go.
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
    private val downloads: LocalDownloads,
    public val output: VideoOutput? = null,
    private val io: CoroutineDispatcher = Dispatchers.IO,
    private val party: PartySeat? = null,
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

    // The screen is out of sight while the session drives the player.
    private var hidden = false

    private val followed: Boolean get() = party?.followed?.value === player

    init {
        party?.attach(fileId, player)
        viewModelScope.launch { streams.failures.collect { (url, code) -> if (url == video) close(problemOf(code)) } }
        viewModelScope.launch { start() }
        party?.let { seat ->
            viewModelScope.launch { followParty(seat) }
            // An end the room reaches later, as after a person's skip, is this player's end from then on.
            viewModelScope.launch { seat.endedWithRoom.collect { if (it === player) onPlayback(player.state.value) } }
        }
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

    override fun onSpeedPicked(speed: Double) {
        if (followed) return
        player.setSpeed(speed)
        _state.update { it.copy(speed = speed) }
    }

    override fun onFitPicked(fit: VideoFit) {
        player.setFit(fit)
        _state.update { it.copy(fit = fit) }
    }

    /**
     * The screen went out of sight, as when the phone is locked: playback waits for the viewer. In a session it plays on
     * with the room, and waits once the session lets it go.
     */
    public fun onLeft() {
        if (ended || closed) return
        if (followed) {
            hidden = true
        } else {
            player.pause()
        }
        save()
    }

    /** The screen is in sight again. */
    public fun onShown() {
        hidden = false
    }

    override fun onCleared() {
        if (!ended && !closed) save()
        party?.detach(player)
        player.close()
        urls.forEach(streams::release)
    }

    // A session that lets the player go while it is out of sight leaves it waiting for the viewer.
    private suspend fun followParty(seat: PartySeat) {
        var wasFollowed = false
        seat.followed.collect { now ->
            val isFollowed = now === player
            if (wasFollowed && !isFollowed && hidden) onLeft()
            // The room plays at one speed.
            if (isFollowed && _state.value.speed != 1.0) player.setSpeed(1.0)
            _state.update { it.copy(inRoom = isFollowed, speed = if (isFollowed) 1.0 else it.speed) }
            wasFollowed = isFollowed
        }
    }

    private suspend fun start() {
        val local = (ioCall { withContext(io) { downloads.local(fileId) } } as? Outcome.Ok)?.value
        if (local != null) return startLocal(local)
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

        play(file, checkNotNull(video), subtitles)
    }

    // The server's saved place is asked for only while it can answer. With no connection, the outbox's place, or else the
    // one saved with the download.
    private suspend fun startLocal(local: LocalVideo) {
        val file = if (library.connected) (library.file(fileId) as? Outcome.Ok)?.value else null
        video = local.file.path
        val startS = if (file != null) resumeAt(file, outbox.waiting(fileId)) else resumeAt(local, outbox.waiting(fileId))
        val subtitles = local.subtitles.map(File::getPath)
        play(local.title, local.episodeLabel, file?.durationS ?: local.durationS, startS, local.file.path, subtitles)
    }

    private fun play(file: FileReply, url: String, subtitles: List<String>) =
        play(file.title, file.episodeLabel, file.durationS ?: 0.0, resumeAt(file, outbox.waiting(fileId)), url, subtitles)

    // In a session the room says where, and whether to wait for Start.
    private fun play(title: String, episode: String?, durationS: Double, startS: Double, url: String, subtitles: List<String>) {
        val room = party?.startFor(player)
        val at = room?.startS ?: startS
        this.durationS = durationS
        savedAtS = at
        // A new file starts clean; the viewer's speed and fit, and the room, carry over.
        _state.update { PlayerScreenState(title, episode, loading = false, speed = it.speed, fit = it.fit, inRoom = it.inRoom) }
        viewModelScope.launch { player.state.collect(::onPlayback) }
        player.open(url, at, paused = room?.paused ?: false, subtitleUrls = subtitles)
    }

    /** The video's URL, kept in [video], and those of its subtitle files. */
    private fun handOut(file: FileReply, extras: List<ExtraReply>): List<String> {
        video = streams.urlFor(fileId, file.fileName).also(urls::add)
        return extras.filter { it.kind == ExtraKind.Subtitle }.map { streams.extraUrlFor(fileId, it.n, it.name).also(urls::add) }
    }

    private fun onPlayback(now: PlayerState) {
        // The room can send an ended player back into the file: it plays and keeps its place again from there.
        if (ended && !now.ended && followed && !closed) {
            ended = false
            _state.update { it.copy(ended = false, nextFileId = null) }
        }
        if (ended || closed || isFalseEnd(now)) return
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

    // In a session, an end the room is nowhere near, as from a stream cut short, is the session's to undo: neither its
    // place nor a watched mark is kept. A person's skip counts once the room is there too.
    private fun isFalseEnd(now: PlayerState): Boolean {
        val seat = party ?: return false
        return now.ended && followed && !seat.isRoomsEnd(now.durationS) && seat.endedWithRoom.value !== player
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
        // The room moves everyone on with the host's Next episode.
        if (followed) return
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

        // One per part of the library session the player uses, as the constructor takes them.
        @Suppress("LongParameterList")
        public fun factory(
            library: LibraryRepository,
            streams: StreamUrls,
            outbox: ProgressOutbox,
            titleId: Int,
            fileId: Int,
            downloads: LocalDownloads,
            party: PartySeat,
            makePlayer: () -> MpvPlayer,
        ): ViewModelProvider.Factory = viewModelFactory {
            initializer {
                val player = makePlayer()
                PlayerViewModel(library, streams, outbox, player, titleId, fileId, downloads, output = player, party = party)
            }
        }
    }
}

/** Where to start: the saved place, the newer one waiting to be sent if there is one, or the start once watched. */
internal fun resumeAt(file: FileReply, waiting: PendingProgress?): Double =
    resumeAt(file.saved?.positionS, file.saved?.watched, waiting)

/** The same for a downloaded file with no connection: the place saved with the download stands for the server's. */
internal fun resumeAt(local: LocalVideo, waiting: PendingProgress?): Double = resumeAt(local.positionS, local.watched, waiting)

private fun resumeAt(savedS: Double?, savedWatched: Boolean?, waiting: PendingProgress?): Double {
    val watched = waiting?.watched ?: savedWatched ?: false
    return if (watched) 0.0 else waiting?.positionS ?: savedS ?: 0.0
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
