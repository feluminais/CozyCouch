package io.github.feluminais.reelcabin.player

/**
 * When a file counts as watched.
 *
 * Keep in step with WatchRules.cs: both ends must call the same file watched, or a film finished on the phone shows as
 * unfinished on the PC.
 */
public object WatchRules {
    /** A position at or past 90% of the duration. An unknown duration (0 or less) is never watched. */
    public fun isWatched(positionS: Double, durationS: Double): Boolean = durationS > 0 && positionS * 10 >= durationS * 9

    /**
     * Whether the player reaching the end means the viewer saw the file out: the last known position is unknown, the
     * duration is unknown, or the position is within 10% of the duration plus 15 s of the end. A player that stops early
     * does not count.
     */
    public fun endedCountsAsWatched(lastPositionS: Double?, durationS: Double): Boolean {
        if (lastPositionS == null || durationS <= 0) return true
        return durationS - lastPositionS <= durationS * END_SHARE + END_GRACE_S
    }

    private const val END_SHARE = 0.1
    private const val END_GRACE_S = 15.0
}
