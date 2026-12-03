package io.github.feluminais.reelcabin.net

import io.github.feluminais.reelcabin.core.AppError
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.toList
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.withContext
import okhttp3.mockwebserver.MockWebServer
import org.junit.After
import org.junit.Test
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull

class ConnectionMonitorTest {
    private val servers = mutableListOf<MockWebServer>()
    private val routes = Routes()

    @After
    fun stop() {
        servers.forEach(MockWebServer::shutdown)
    }

    @Test
    fun EventsStreamEnds_IsUnreachable_ThenRetries() = runTest {
        val again = CountDownLatch(1)
        routes.on("ping") { ping() }
            .on("events") { openEvents().setBody("event: hello\n\n") }
            .on("events") {
                again.await(TIMEOUT_S, TimeUnit.SECONDS)
                openEvents()
            }
        val monitor = running()

        monitor.state.first { it == ConnectionState.Unreachable }
        again.countDown()

        monitor.state.first { it == ConnectionState.Connected }
        assertEquals(2, routes.count("events"))
        assertEquals(2, routes.count("ping"))
    }

    @Test
    fun `401_IsSignedOut_AndFinal`() = runTest {
        routes.on("ping") { ping() }.on("events") { unauthorized() }
        val monitor = running()

        monitor.state.first { it == ConnectionState.SignedOut }
        // Time passing on its own brings nothing back: only a retry does.
        realWait()
        assertEquals(1, routes.count("events"))
        assertEquals(ConnectionState.SignedOut, monitor.state.value)

        monitor.retry()

        assertEquals(ConnectionState.Connecting, monitor.state.value)
        monitor.state.first { it == ConnectionState.SignedOut }
        assertEquals(2, routes.count("events"))
    }

    @Test
    fun SignedOutEvent_IsSignedOut() = runTest {
        routes.on("ping") { ping() }.on("events") { openEvents("event: library-changed\ndata: \n\nevent: signed-out\ndata: \n\n") }
        val monitor = running()
        val heard = mutableListOf<String>()
        backgroundScope.launch { monitor.events.toList(heard) }

        monitor.state.first { it == ConnectionState.SignedOut }
        realWait()

        assertEquals(ConnectionState.SignedOut, monitor.state.value)
        assertEquals(1, routes.count("events"))
        assertFalse("signed-out" in heard)
    }

    @Test
    fun PingWithAnotherVersion_IsVersionMismatch() = runTest {
        routes.on("ping") { ping(version = 2) }.on("events") { openEvents() }
        val monitor = running()

        monitor.state.first { it == ConnectionState.VersionMismatch }
        realWait()

        assertEquals(2, monitor.serverVersion.value)
        assertEquals(ConnectionState.VersionMismatch, monitor.state.value)
        assertEquals(1, routes.count("ping"))
        assertEquals(0, routes.count("events"))
    }

    @Test
    fun ReportedSignOut_EndsTheConnection_AndALaterFailureLeavesIt() = runTest {
        routes.on("ping") { ping() }.on("events") { openEvents() }
        val monitor = running()
        monitor.state.first { it == ConnectionState.Connected }

        monitor.report(AppError.SignedOut)
        monitor.report(AppError.Unreachable(nothingListens = true))

        assertEquals(ConnectionState.SignedOut, monitor.state.value)
        realWait()
        assertEquals(1, routes.count("events"))
    }

    // The events may not have noticed yet; the next try shows whether the server is back.
    @Test
    fun RequestFindingNothingListening_IsUnreachable_ThenRetries() = runTest {
        routes.on("ping") { ping() }.on("events") { openEvents() }
        val monitor = running()
        monitor.state.first { it == ConnectionState.Connected }

        monitor.report(AppError.Unreachable(nothingListens = true))

        assertEquals(ConnectionState.Unreachable, monitor.state.value)
        monitor.state.first { it == ConnectionState.Connected }
        assertEquals(2, routes.count("events"))
    }

    @Test
    fun RequestThatTimedOut_LeavesTheConnection() = runTest {
        routes.on("ping") { ping() }.on("events") { openEvents() }
        val monitor = running()
        monitor.state.first { it == ConnectionState.Connected }

        monitor.report(AppError.Unreachable(nothingListens = false))
        realWait()

        assertEquals(ConnectionState.Connected, monitor.state.value)
        assertEquals(1, routes.count("events"))
    }

    @Test
    fun NothingAnswers_IsUnreachable_WithNoVersion() = runTest {
        val monitor = ConnectionMonitor(testApi(backgroundScope, deadAddress()), testScheduler.timeSource)
        backgroundScope.launch { monitor.run() }

        monitor.state.first { it == ConnectionState.Unreachable }

        assertNull(monitor.serverVersion.value)
    }

    /** A monitor on a server that answers by [routes], running until the test ends. */
    private fun TestScope.running(): ConnectionMonitor {
        val server = httpsServer().also(servers::add)
        server.dispatcher = routes
        val monitor = ConnectionMonitor(testApi(backgroundScope, server.address, token = "device-token"), testScheduler.timeSource)
        backgroundScope.launch { monitor.run() }
        return monitor
    }

    // Real time, during which the test clock runs ahead through any wait the monitor has set.
    private suspend fun realWait() {
        withContext(Dispatchers.Default) { delay(REAL_WAIT_MS) }
    }

    private companion object {
        const val TIMEOUT_S = 10L
        const val REAL_WAIT_MS = 300L
    }
}
