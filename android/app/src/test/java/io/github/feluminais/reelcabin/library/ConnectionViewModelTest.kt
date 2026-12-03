package io.github.feluminais.reelcabin.library

import io.github.feluminais.reelcabin.net.ConnectionMonitor
import io.github.feluminais.reelcabin.net.ConnectionState
import org.junit.Test
import kotlin.test.assertEquals

class ConnectionViewModelTest {
    @Test
    fun FirstConnect_ShowsNoBanner_AndALostConnectionDoes() {
        val start = frameAfter(Frame.Pages(banner = null), ConnectionState.Connecting, serverVersion = null)
        assertEquals(Frame.Pages(banner = null), start)

        val lost = frameAfter(start, ConnectionState.Unreachable, serverVersion = null)
        assertEquals(Frame.Pages(Banner.Unreachable), lost)

        val retrying = frameAfter(lost, ConnectionState.Connecting, serverVersion = null)
        assertEquals(Frame.Pages(Banner.Connecting), retrying)

        assertEquals(Frame.Pages(banner = null), frameAfter(retrying, ConnectionState.Connected, serverVersion = 1))
    }

    // A state that waits for the viewer stays on screen through a retry, until the answer comes.
    @Test
    fun RetryFromAFinalState_KeepsItsScreen_UntilAnswered() {
        val signedOut = frameAfter(Frame.Pages(banner = null), ConnectionState.SignedOut, serverVersion = 1)
        assertEquals(Frame.Covered(Lost.SignedOut, retrying = false), signedOut)

        val retrying = frameAfter(signedOut, ConnectionState.Connecting, serverVersion = 1)
        assertEquals(Frame.Covered(Lost.SignedOut, retrying = true), retrying)

        assertEquals(Frame.Pages(banner = null), frameAfter(retrying, ConnectionState.Connected, serverVersion = 1))
    }

    // The server ends the session as it takes the sign-out, and may say so before it answers.
    @Test
    fun SigningOut_KeepsThePages_ThroughTheServersSignedOut_ThenLeaves() {
        val pages = Frame.Pages(banner = null)

        assertEquals(pages, frameAfter(pages, ConnectionState.SignedOut, serverVersion = 1, SignOutProgress.SigningOut))
        assertEquals(Frame.Left, frameAfter(pages, ConnectionState.SignedOut, serverVersion = 1, SignOutProgress.SignedOut))
        assertEquals(Frame.Left, frameAfter(Frame.Left, ConnectionState.Connecting, serverVersion = 1))
    }

    @Test
    fun VersionMismatch_SaysWhichSideIsBehind() {
        val older = ConnectionMonitor.API_VERSION - 1
        val newer = ConnectionMonitor.API_VERSION + 1

        assertEquals(Lost.ServerBehind, (frameAfter(Frame.Pages(null), ConnectionState.VersionMismatch, older) as Frame.Covered).lost)
        assertEquals(Lost.PhoneBehind, (frameAfter(Frame.Pages(null), ConnectionState.VersionMismatch, newer) as Frame.Covered).lost)
        assertEquals(Lost.IdentityChanged, (frameAfter(Frame.Pages(null), ConnectionState.IdentityChanged, newer) as Frame.Covered).lost)
    }
}
