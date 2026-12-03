package io.github.feluminais.reelcabin.net

import io.github.feluminais.reelcabin.core.AppError
import io.github.feluminais.reelcabin.core.Outcome
import kotlinx.coroutines.test.runTest
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.After
import org.junit.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse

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

    private fun server(): MockWebServer = httpsServer().also(servers::add)
}
