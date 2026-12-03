package io.github.feluminais.reelcabin.net

import io.github.feluminais.reelcabin.core.AppError
import io.github.feluminais.reelcabin.core.Outcome
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.toList
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.After
import org.junit.Test
import java.util.concurrent.TimeUnit
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.time.Duration.Companion.seconds

class ApiTest {
    private val servers = mutableListOf<MockWebServer>()

    @After
    fun stop() {
        servers.forEach(MockWebServer::shutdown)
    }

    @Test
    fun Api_401_IsSignedOut() = runTest {
        val server = server()
        server.enqueue(MockResponse().setResponseCode(401).setBody("""{"code":"Unauthorized"}"""))
        server.enqueue(MockResponse().setResponseCode(401))
        val api = testApi(backgroundScope, server.address, token = "old-token")

        assertEquals(Outcome.Err(AppError.SignedOut), apiCall { api.get<MeReply>("me") })
        assertEquals(Outcome.Err(AppError.SignedOut), apiCall { api.get<MeReply>("me") })
    }

    @Test
    fun Api_NoRoute_IsUnreachable() = runTest {
        val api = testApi(backgroundScope, deadAddress(), deadAddress())

        assertEquals(Outcome.Err(AppError.Unreachable), apiCall { api.get<PingReply>("ping") })
    }

    @Test
    fun Api_TriesAddressesInOrder() = runTest {
        val second = server()
        val third = server()
        second.enqueue(MockResponse().setBody("""{"version":1}"""))
        val api = testApi(backgroundScope, deadAddress(), second.address, third.address)

        assertEquals(PingReply(1), api.get<PingReply>("ping"))
        assertEquals(1, second.requestCount)
        assertEquals(0, third.requestCount)
    }

    @Test
    fun Api_NeverPutsTheTokenInTheUrl() = runTest {
        val server = server()
        server.enqueue(MockResponse().setBody("""{"name":"Anna","ownerName":"Owner"}"""))
        val api = testApi(backgroundScope, server.address, token = "device-token-7f3a")

        assertEquals(MeReply("Anna", "Owner"), api.get<MeReply>("me?from=1"))

        val request = server.takeRequest()
        assertFalse("device-token-7f3a" in request.requestUrl.toString())
        assertFalse("device-token-7f3a" in request.requestLine)
        assertEquals("Bearer device-token-7f3a", request.getHeader("Authorization"))
    }

    @Test
    fun Events_NamesArrive_InOrder() = runTest {
        val server = server()
        server.enqueue(MockResponse().setBody("event: progress\ndata: {}\n\n: keep-alive\n\nevent: library\ndata: {}\n\n"))
        val api = testApi(backgroundScope, server.address, token = "device-token")

        assertEquals(listOf("progress", "library"), api.events().toList())
        assertEquals("Bearer device-token", server.takeRequest().getHeader("Authorization"))
    }

    // A quiet stream sends only keep-alive comments, which carry no event to emit; leaving must still end it at once.
    @Test
    fun Events_Left_EndAtOnce_AndOpenAgain() = runTest {
        val server = server()
        val quiet = "event: hello\n\n" + ":\n".repeat(20_000)
        server.enqueue(MockResponse().setBody(quiet).throttleBody(64, 1, TimeUnit.SECONDS))
        server.enqueue(MockResponse().setBody("event: again\n\n"))
        val api = testApi(backgroundScope, server.address)

        withContext(Dispatchers.Default) {
            withTimeout(10.seconds) {
                assertEquals("hello", api.events().first())
                assertEquals("again", api.events().first())
            }
        }
    }

    private fun server(): MockWebServer = httpsServer().also(servers::add)
}
