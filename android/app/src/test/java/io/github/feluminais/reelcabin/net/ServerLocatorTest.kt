package io.github.feluminais.reelcabin.net

import io.github.feluminais.reelcabin.connect.Account
import io.github.feluminais.reelcabin.connect.ConnectionStore
import io.github.feluminais.reelcabin.connect.Joined
import io.github.feluminais.reelcabin.connect.MemoryTokenStore
import io.github.feluminais.reelcabin.core.AppError
import io.github.feluminais.reelcabin.core.Outcome
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.test.runTest
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import kotlin.test.assertEquals
import kotlin.test.assertNull

class ServerLocatorTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val server: MockWebServer = httpsServer()
    private val tokens = MemoryTokenStore()
    private val account by lazy { Account(ConnectionStore(folder.root.resolve("connection.json")), tokens) }

    @After
    fun stop() {
        server.shutdown()
    }

    @Test
    fun FoundAddressIsRemembered() = runTest {
        val saved = deadAddress()
        account.save(Joined(endpoint(saved), "token-1", "Anna"), "Pixel 9")
        server.enqueue(MockResponse().setBody("""{"version":1}"""))
        val finder = FakeFinder(server.address)

        assertEquals(PingReply(1), api(backgroundScope, finder, saved).get<PingReply>("ping"))

        val connection = (account.saved() as Outcome.Ok).value!!
        assertEquals(listOf(server.address, saved), connection.endpoint.addresses)
        assertEquals("Bearer token-1", server.takeRequest().getHeader("Authorization"))
    }

    // A request that set out before the sign-out finds the server after it: the address isn't saved, and no request
    // from then on carries the old token.
    @Test
    fun AfterSignOut_NoTokenComesBack() = runTest {
        val saved = deadAddress()
        account.save(Joined(endpoint(saved), "token-1", "Anna"), "Pixel 9")
        val api = api(backgroundScope, FakeFinder(server.address), saved)

        account.signOut()
        server.enqueue(MockResponse().setResponseCode(401).setBody("""{"code":"Unauthorized"}"""))
        val outcome = apiCall { api.get<PingReply>("ping") }

        assertEquals(Outcome.Err(AppError.SignedOut), outcome)
        assertNull(server.takeRequest().getHeader("Authorization"))
        assertEquals(Outcome.Ok(null), account.saved())
        assertNull(tokens.read())
        assertNull(ConnectionStore(folder.root.resolve("connection.json")).read())
    }

    private fun endpoint(address: String) = ServerEndpoint("Library", listOf(address), TestCertificate.fingerprint)

    private fun api(scope: CoroutineScope, finder: FakeFinder, vararg addresses: String) = Api(
        endpoint(addresses.first()).copy(addresses = addresses.toList()),
        account::token,
        ServerLocator(finder, TestCertificate.fingerprint, scope, reached = { account.remember(TestCertificate.fingerprint, it) }),
    )
}
