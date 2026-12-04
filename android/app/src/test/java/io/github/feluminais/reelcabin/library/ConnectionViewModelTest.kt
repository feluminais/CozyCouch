package io.github.feluminais.reelcabin.library

import io.github.feluminais.reelcabin.net.ConnectionMonitor
import io.github.feluminais.reelcabin.net.ConnectionState
import org.junit.Test
import kotlin.test.assertEquals

class ConnectionViewModelTest {
    @Test
    fun ALostConnection_KeepsThePages_AndTheLinkSaysSo() {
        val lost = frameAfter(Frame.Pages, ConnectionState.Unreachable, serverVersion = null)
        assertEquals(Frame.Pages, lost)
        assertEquals(Frame.Pages, frameAfter(lost, ConnectionState.Connecting, serverVersion = null))

        assertEquals(Link.Unreachable, linkOf(ConnectionState.Unreachable))
        assertEquals(Link.Connecting, linkOf(ConnectionState.Connecting))
        assertEquals(Link.Connected, linkOf(ConnectionState.Connected))
        assertEquals(Link.Unreachable, linkOf(ConnectionState.SignedOut))
    }

    // A state that waits for the viewer stays on screen through a retry, until the answer comes.
    @Test
    fun RetryFromAFinalState_KeepsItsScreen_UntilAnswered() {
        val signedOut = frameAfter(Frame.Pages, ConnectionState.SignedOut, serverVersion = 1)
        assertEquals(Frame.Covered(Lost.SignedOut, retrying = false), signedOut)

        val retrying = frameAfter(signedOut, ConnectionState.Connecting, serverVersion = 1)
        assertEquals(Frame.Covered(Lost.SignedOut, retrying = true), retrying)

        assertEquals(Frame.Pages, frameAfter(retrying, ConnectionState.Connected, serverVersion = 1))
    }

    // The server ends the session as it takes the sign-out, and may say so before it answers.
    @Test
    fun SigningOut_KeepsThePages_ThroughTheServersSignedOut_ThenLeaves() {
        val pages = Frame.Pages

        assertEquals(pages, frameAfter(pages, ConnectionState.SignedOut, serverVersion = 1, SignOutProgress.SigningOut))
        assertEquals(Frame.Left, frameAfter(pages, ConnectionState.SignedOut, serverVersion = 1, SignOutProgress.SignedOut))
        assertEquals(Frame.Left, frameAfter(Frame.Left, ConnectionState.Connecting, serverVersion = 1))
    }

    @Test
    fun VersionMismatch_SaysWhichSideIsBehind() {
        val older = ConnectionMonitor.API_VERSION - 1
        val newer = ConnectionMonitor.API_VERSION + 1

        assertEquals(Lost.ServerBehind, (frameAfter(Frame.Pages, ConnectionState.VersionMismatch, older) as Frame.Covered).lost)
        assertEquals(Lost.PhoneBehind, (frameAfter(Frame.Pages, ConnectionState.VersionMismatch, newer) as Frame.Covered).lost)
        assertEquals(Lost.IdentityChanged, (frameAfter(Frame.Pages, ConnectionState.IdentityChanged, newer) as Frame.Covered).lost)
    }
}
