package io.github.feluminais.reelcabin.player

import android.content.Context
import android.view.Surface
import dev.jdtech.mpv.MPVLib
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import java.util.Locale

/** Where a player draws its picture. The screen hands over its surface as it comes and goes. */
public interface VideoOutput {
    public fun attach(surface: Surface)

    public fun resize(width: Int, height: Int)

    public fun detach()
}

/**
 * [Player] over libmpv, which brings FFmpeg and libass: DTS, TrueHD and styled subtitles play with no help from the
 * phone's own decoders. Commands come from the main thread; mpv tells what happens on its own thread, which lands in
 * [state]. Files come from the loopback proxy only.
 *
 * Hardware decoding is auto-safe: mpv picks a MediaCodec decoder it trusts and falls back to software on its own.
 */
public class MpvPlayer(context: Context) : Player, VideoOutput {
    private val gate = Any()
    private val _state = MutableStateFlow(PlayerState())
    override val state: StateFlow<PlayerState> = _state.asStateFlow()

    // Added once the file has loaded: mpv adds a subtitle to the file it is playing.
    @Volatile
    private var subtitles: List<String> = emptyList()

    @Volatile
    private var loaded = false

    private val events = object : MPVLib.EventObserver {
        override fun eventProperty(property: String) {
            if (property in TRACK_PROPERTIES) readTracks()
        }

        override fun eventProperty(property: String, value: Long) = Unit

        override fun eventProperty(property: String, value: Double) {
            when (property) {
                TIME_POS -> _state.update { it.copy(positionS = value) }
                DURATION -> _state.update { it.copy(durationS = value) }
            }
        }

        override fun eventProperty(property: String, value: Boolean) {
            when (property) {
                PAUSE -> _state.update { it.copy(playing = !value) }
                PAUSED_FOR_CACHE -> _state.update { it.copy(buffering = value) }
                EOF_REACHED -> _state.update { it.copy(ended = value) }
            }
        }

        override fun eventProperty(property: String, value: String) = Unit

        override fun event(eventId: Int) {
            when (eventId) {
                MPVLib.MpvEvent.MPV_EVENT_START_FILE -> loaded = false
                MPVLib.MpvEvent.MPV_EVENT_FILE_LOADED -> {
                    loaded = true
                    addSubtitles()
                }
                // A file that ends before it loaded never played.
                MPVLib.MpvEvent.MPV_EVENT_END_FILE -> if (!loaded) _state.update { it.copy(failed = true) }
            }
        }
    }

    // Null once closed, or when libmpv couldn't start on this phone.
    private var mpv: MPVLib? = MPVLib.create(context.applicationContext)?.also(::setUp)

    override fun open(url: String, startS: Double, paused: Boolean, subtitleUrls: List<String>) {
        val lib = mpv
        if (lib == null) {
            _state.update { it.copy(failed = true) }
            return
        }
        subtitles = subtitleUrls
        lib.setOptionString("start", seconds(startS))
        lib.setPropertyBoolean(PAUSE, paused)
        lib.command(arrayOf("loadfile", url))
    }

    override fun play() {
        mpv?.setPropertyBoolean(PAUSE, false)
    }

    override fun pause() {
        mpv?.setPropertyBoolean(PAUSE, true)
    }

    override fun seek(positionS: Double) {
        mpv?.command(arrayOf("seek", seconds(positionS), "absolute"))
    }

    override fun selectAudio(id: Int) {
        mpv?.setPropertyInt("aid", id)
    }

    override fun selectSubtitle(id: Int?) {
        if (id == null) mpv?.setPropertyString("sid", "no") else mpv?.setPropertyInt("sid", id)
    }

    override fun close() {
        val lib = synchronized(gate) { mpv.also { mpv = null } } ?: return
        lib.removeObserver(events)
        lib.destroy()
    }

    override fun attach(surface: Surface) {
        val lib = mpv ?: return
        lib.attachSurface(surface)
        lib.setOptionString("force-window", "yes")
        lib.setPropertyString("vo", VIDEO_OUTPUT)
    }

    override fun resize(width: Int, height: Int) {
        mpv?.setPropertyString("android-surface-size", "${width}x$height")
    }

    // mpv keeps the file open with no surface, so the picture comes back where it was when the screen returns.
    override fun detach() {
        val lib = mpv ?: return
        lib.setPropertyString("vo", "null")
        lib.setOptionString("force-window", "no")
        lib.detachSurface()
    }

    private fun setUp(lib: MPVLib) {
        OPTIONS.forEach { (name, value) -> lib.setOptionString(name, value) }
        lib.init()
        lib.addObserver(events)
        OBSERVED.forEach { (name, format) -> lib.observeProperty(name, format) }
    }

    // On mpv's thread. Under the gate, so a close can't destroy mpv while it is asked.
    private fun addSubtitles() {
        synchronized(gate) {
            val lib = mpv ?: return
            subtitles.forEach { lib.command(arrayOf("sub-add", it, "auto")) }
        }
    }

    private fun readTracks() {
        val tracks = synchronized(gate) {
            val lib = mpv ?: return
            (0 until (lib.getPropertyInt("track-list/count") ?: 0)).mapNotNull { trackOf(lib, it) }
        }
        _state.update { it.copy(tracks = tracks) }
    }

    private fun trackOf(lib: MPVLib, index: Int): Track? {
        val kind = when (lib.getPropertyString("track-list/$index/type")) {
            "video" -> TrackKind.Video
            "audio" -> TrackKind.Audio
            "sub" -> TrackKind.Subtitle
            else -> return null
        }
        val id = lib.getPropertyInt("track-list/$index/id") ?: return null
        return Track(
            id = id,
            kind = kind,
            language = lib.getPropertyString("track-list/$index/lang"),
            title = lib.getPropertyString("track-list/$index/title"),
            codec = lib.getPropertyString("track-list/$index/codec"),
            selected = lib.getPropertyBoolean("track-list/$index/selected") == true,
        )
    }

    private companion object {
        const val VIDEO_OUTPUT = "gpu"
        const val TIME_POS = "time-pos"
        const val DURATION = "duration"
        const val PAUSE = "pause"
        const val PAUSED_FOR_CACHE = "paused-for-cache"
        const val EOF_REACHED = "eof-reached"
        val TRACK_PROPERTIES = setOf("track-list", "aid", "sid")

        val OPTIONS = listOf(
            // No config files, no terminal: everything mpv does is set here.
            "config" to "no",
            "terminal" to "no",
            "vo" to VIDEO_OUTPUT,
            "gpu-context" to "android",
            "opengl-es" to "yes",
            "ao" to "audiotrack",
            "hwdec" to "auto-safe",
            // Without it a file that fails to open spends seconds trying to start yt-dlp.
            "ytdl" to "no",
            // Holds the last frame at the end, so the end is a state the screen can show and offer the next episode from.
            "keep-open" to "yes",
            "idle" to "yes",
            "force-window" to "no",
            // A phone's memory, rather than mpv's desktop defaults of 150 and 50 MiB.
            "demuxer-max-bytes" to "64MiB",
            "demuxer-max-back-bytes" to "32MiB",
        )

        val OBSERVED = listOf(
            TIME_POS to MPVLib.MpvFormat.MPV_FORMAT_DOUBLE,
            DURATION to MPVLib.MpvFormat.MPV_FORMAT_DOUBLE,
            PAUSE to MPVLib.MpvFormat.MPV_FORMAT_FLAG,
            PAUSED_FOR_CACHE to MPVLib.MpvFormat.MPV_FORMAT_FLAG,
            EOF_REACHED to MPVLib.MpvFormat.MPV_FORMAT_FLAG,
            "track-list" to MPVLib.MpvFormat.MPV_FORMAT_NONE,
            "aid" to MPVLib.MpvFormat.MPV_FORMAT_NONE,
            "sid" to MPVLib.MpvFormat.MPV_FORMAT_NONE,
        )

        fun seconds(value: Double): String = String.format(Locale.ROOT, "%.3f", value.coerceAtLeast(0.0))
    }
}
