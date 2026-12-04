package io.github.feluminais.reelcabin.party

import io.github.feluminais.reelcabin.net.MemberState
import io.github.feluminais.reelcabin.net.PartyControl
import io.github.feluminais.reelcabin.net.PartyMember
import io.github.feluminais.reelcabin.net.PartyState
import org.junit.Test
import kotlin.math.abs
import kotlin.test.assertEquals
import kotlin.test.assertNotNull
import kotlin.test.assertTrue

/**
 * A player that says it ended, and one left behind while buffering. The scenario files can't say that a player ended, so
 * these are the same cases as the ones of the same names in PartyReconcilerTests.cs.
 */
class PartyReconcilerEndTest {
    @Test
    fun PlayerEnded_WhileTheRoomPlaysOn_IsBroughtBackIntoStep() {
        val reconciler = PartyReconciler()
        reconciler.step(room(), PlayerSnapshot(true, 100.0), T0)

        reconciler.playerEnded()
        val wait = PartyRules.endConfirmAfter.inWholeMilliseconds
        var t = TICK
        while (t < wait + TICK) {
            assertEquals(emptyList(), reconciler.step(room(), PlayerSnapshot(false, 100.5), T0 + t))
            assertEquals(MemberState.Ended, reconciler.reported)
            t += TICK
        }

        val late = wait + 2 * TICK
        val actions = reconciler.step(room(), PlayerSnapshot(false, 100.5), T0 + late)
        assertEquals(2, actions.size, actions.toString())
        val seek = actions[0] as PartyAction.Seek
        assertTrue(abs(seek.positionS - (100 + late / 1000.0)) < 1e-9, seek.toString())
        assertEquals(PartyAction.Play, actions[1])
        assertEquals(MemberState.Ready, reconciler.reported)
    }

    @Test
    fun PlayerEnded_WhileTheRoomPlaysOn_WithNoSnapshot_LoadsAgain() {
        val reconciler = PartyReconciler()
        reconciler.step(room(), PlayerSnapshot(true, 100.0), T0)

        reconciler.playerEnded()
        assertEquals(emptyList(), reconciler.step(room(), null, T0 + TICK))
        assertEquals(MemberState.Ended, reconciler.reported)

        assertEquals(emptyList(), reconciler.step(room(), null, T0 + TICK + PartyRules.endConfirmAfter.inWholeMilliseconds))
        assertEquals(MemberState.Loading, reconciler.reported)
    }

    @Test
    fun PlayerEnded_TheRoomEndingToo_StaysEnded() {
        val reconciler = PartyReconciler()
        reconciler.step(room(positionS = 7_190.0), PlayerSnapshot(true, 7_190.0), T0)

        reconciler.playerEnded()
        assertEquals(emptyList(), reconciler.step(room(positionS = 7_190.0), PlayerSnapshot(false, 7_190.5), T0 + TICK))
        val ended = room(playing = false, positionS = 7_191.0, ended = true)
        val later = T0 + TICK + PartyRules.endConfirmAfter.inWholeMilliseconds * 3
        assertEquals(emptyList(), reconciler.step(ended, PlayerSnapshot(false, 7_190.5), later))
        assertEquals(MemberState.Ended, reconciler.reported)
    }

    @Test
    fun StalledPlayer_TheRoomPlayingOnWithoutIt_IsSeekedToTheRoom() {
        val reconciler = PartyReconciler()
        var bufferingFrom: Long? = null
        var seekedAt: Long? = null

        var t = 0L
        while (t <= 12_000 && seekedAt == null) {
            val actions = reconciler.step(room(), PlayerSnapshot(true, 100.0), T0 + t)
            if (reconciler.reported == MemberState.Buffering && bufferingFrom == null) bufferingFrom = t
            if (actions.any { it is PartyAction.Seek }) seekedAt = t
            t += TICK
        }

        val wait = (PartyRules.stallAfter + PartyRules.statusEvery).inWholeMilliseconds
        assertNotNull(bufferingFrom)
        val after = checkNotNull(seekedAt) - bufferingFrom
        assertTrue(after in wait..wait + TICK, "seeked $after ms into the stall")
    }

    // The room as the host sees it: started and playing from 100 s at T0.
    private fun room(playing: Boolean = true, positionS: Double = 100.0, ended: Boolean = false) = PartyState(
        id = "r1", fileId = 10, titleId = 20, title = "The Film", control = PartyControl.Anyone, started = true,
        playing = playing, positionS = positionS, atMs = T0, seq = SEQ, ended = ended,
        members = listOf(
            PartyMember(HOST, "Sam", MemberState.Playing, isHost = true),
            PartyMember(GUEST, "Anna", MemberState.Playing, isHost = false),
        ),
        you = HOST, nowMs = T0,
    )

    private companion object {
        val TICK = PartyRules.tickEvery.inWholeMilliseconds
        const val HOST = 0
        const val GUEST = 7
        const val SEQ = 42L
    }
}
