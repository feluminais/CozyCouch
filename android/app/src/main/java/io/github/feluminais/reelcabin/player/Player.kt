package io.github.feluminais.reelcabin.player

import kotlinx.coroutines.flow.StateFlow

public enum class TrackKind { Video, Audio, Subtitle }

/** A track of the open file. [id] is the player's number for it within its [kind]. */
public data class Track(
    val id: Int,
    val kind: TrackKind,
    val language: String? = null,
    val title: String? = null,
    val codec: String? = null,
    val selected: Boolean = false,
)

/**
 * What the player is doing. [ended]: it reached the end of the file and holds the last frame. [failed]: the file
 * couldn't be opened or played at all, before any of it was shown.
 */
public data class PlayerState(
    val playing: Boolean = false,
    val positionS: Double = 0.0,
    val durationS: Double = 0.0,
    val buffering: Boolean = false,
    val ended: Boolean = false,
    val failed: Boolean = false,
    val tracks: List<Track> = emptyList(),
)

/** Plays one file at a time from a URL. Kept as an interface so everything that drives it is tested on the JVM. */
public interface Player {
    public val state: StateFlow<PlayerState>

    /** Opens [url] at [startS] seconds, with [subtitleUrls] offered as extra subtitle tracks. */
    public fun open(url: String, startS: Double, paused: Boolean, subtitleUrls: List<String>)

    public fun play()

    public fun pause()

    public fun seek(positionS: Double)

    public fun selectAudio(id: Int)

    /** Null turns subtitles off. */
    public fun selectSubtitle(id: Int?)

    /** Ends playback for good. Calling it again does nothing. */
    public fun close()
}

/** What the player screen's controls ask of playback. */
public interface PlaybackActions {
    public fun onPlayPause()

    /** Goes to [positionS] seconds, kept within the file. */
    public fun onSeek(positionS: Double)

    /** Back or forward from where the player is now, as a double tap asks. */
    public fun onSkip(deltaS: Double)

    public fun onAudioPicked(id: Int)

    /** Null turns subtitles off. */
    public fun onSubtitlePicked(id: Int?)
}
