package io.github.feluminais.reelcabin.external

import android.app.Activity
import android.content.Intent

/** What another player said about where the viewer stopped when it closed. */
public sealed interface ExternalResult {
    /** It stopped at [positionS]; [durationS] is null when the player didn't say. */
    public data class Position(val positionS: Double, val durationS: Double?) : ExternalResult

    /** It played the file to the end. */
    public data object Finished : ExternalResult

    /** It closed before playback started, or Android stopped it opening: nothing played. */
    public data object NotStarted : ExternalResult

    /** It said nothing that can be trusted: the viewer is asked. */
    public data object Unknown : ExternalResult
}

/** A result's extras by name, each read as the type its player writes it. */
internal interface ResultExtras {
    fun long(name: String): Long?

    fun int(name: String): Int?

    fun text(name: String): String?
}

/**
 * Reads a player's answer by what that player is known to send: VLC, mpv-android, and MX Player with the players that
 * copy its API (Just Player, Next Player). Any other player's answer is [ExternalResult.Unknown]: for VLC and the rest,
 * RESULT_CANCELED is also how a viewer backs out of a film they played.
 */
public object ExternalResults {
    public fun read(packageName: String, resultCode: Int, data: Intent?): ExternalResult =
        fromExtras(packageName, resultCode, data?.let(::IntentExtras))

    internal fun fromExtras(packageName: String, resultCode: Int, extras: ResultExtras?): ExternalResult = when (kindOf(packageName)) {
        // VLC always sends a time; it falls back on its own saved place when it lost the playing one, so zero says nothing.
        PlayerKind.Vlc -> extras?.long(VLC_POSITION)?.takeIf { it > 0 }
            ?.let { ExternalResult.Position(seconds(it), extras.long(VLC_DURATION)?.let(::durationOf)) }
            ?: ExternalResult.Unknown
        // RESULT_CANCELED is playback that never started, and also Android stopping the launch; no position after
        // RESULT_OK is a normal finish.
        PlayerKind.Mpv -> when {
            resultCode == Activity.RESULT_CANCELED -> ExternalResult.NotStarted
            else -> positionOf(extras) ?: if (resultCode == Activity.RESULT_OK) ExternalResult.Finished else ExternalResult.Unknown
        }
        PlayerKind.MxFamily -> when {
            resultCode == Activity.RESULT_CANCELED -> ExternalResult.NotStarted
            extras?.text(END_BY) == END_BY_COMPLETION -> ExternalResult.Finished
            else -> positionOf(extras) ?: ExternalResult.Unknown
        }
        PlayerKind.Other -> ExternalResult.Unknown
    }

    private fun positionOf(extras: ResultExtras?): ExternalResult.Position? = extras?.int(POSITION)?.takeIf { it >= 0 }?.let {
        ExternalResult.Position(seconds(it.toLong()), extras.int(DURATION)?.toLong()?.let(::durationOf))
    }

    private fun durationOf(ms: Long): Double? = ms.takeIf { it > 0 }?.let(::seconds)

    private fun seconds(ms: Long): Double = ms / MS_PER_SECOND

    private const val VLC_POSITION = "extra_position"
    private const val VLC_DURATION = "extra_duration"
    private const val POSITION = "position"
    private const val DURATION = "duration"
    private const val END_BY = "end_by"
    private const val END_BY_COMPLETION = "playback_completion"
    private const val MS_PER_SECOND = 1000.0
}

private class IntentExtras(private val data: Intent) : ResultExtras {
    override fun long(name: String): Long? = if (data.hasExtra(name)) data.getLongExtra(name, 0L) else null

    override fun int(name: String): Int? = if (data.hasExtra(name)) data.getIntExtra(name, 0) else null

    override fun text(name: String): String? = data.getStringExtra(name)
}
