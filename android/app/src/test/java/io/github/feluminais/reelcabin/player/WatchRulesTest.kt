package io.github.feluminais.reelcabin.player

import org.junit.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

// The cases of WatchRulesTests.cs, so both ends call the same file watched.
class WatchRulesTest {
    @Test
    fun IsWatched_NinetyPercent() {
        listOf(
            Triple(5400.0, 6000.0, true),
            Triple(5399.0, 6000.0, false),
            Triple(6000.0, 6000.0, true),
            Triple(0.0, 6000.0, false),
            // Unknown duration.
            Triple(100.0, 0.0, false),
        ).forEach { (position, duration, expected) ->
            assertEquals(expected, WatchRules.isWatched(position, duration), "$position of $duration")
        }
    }

    @Test
    fun EndedCountsAsWatched_OnlyNearTheEnd() {
        listOf(
            // 10% + 15 s from the end.
            Triple(5385.0, 6000.0, true),
            Triple(5384.0, 6000.0, false),
            // Stopped early.
            Triple(600.0, 6000.0, false),
            // A clip: 10% + 15 s is 21 s of its 60.
            Triple(40.0, 60.0, true),
            Triple(30.0, 60.0, false),
            // No duration known.
            Triple(100.0, 0.0, true),
        ).forEach { (position, duration, expected) ->
            assertEquals(expected, WatchRules.endedCountsAsWatched(position, duration), "$position of $duration")
        }
    }

    @Test
    fun EndedCountsAsWatched_NoPositionKnown() {
        assertTrue(WatchRules.endedCountsAsWatched(null, 6000.0))
    }
}
