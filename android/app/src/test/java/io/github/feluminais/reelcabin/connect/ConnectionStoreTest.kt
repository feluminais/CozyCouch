package io.github.feluminais.reelcabin.connect

import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.ServerEndpoint
import kotlinx.coroutines.test.runTest
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull

class ConnectionStoreTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val file by lazy { folder.root.resolve("connection.json") }
    private val store by lazy { ConnectionStore(file) }

    @Test
    fun Connection_RoundTrips() {
        store.write(connection())

        assertEquals(connection(), ConnectionStore(file).read())
    }

    @Test
    fun Remember_PutsTheAddressFirst_KeepsEight_AndTouchesNothingElse() {
        store.write(connection(addresses = (1..8).map { "10.0.0.$it:47880" }))

        store.remember(PRINT.uppercase(), "192.168.1.30:47880")
        store.remember(PRINT, "10.0.0.5:47880")

        val saved = store.read()!!
        assertEquals(8, saved.endpoint.addresses.size)
        assertEquals(listOf("10.0.0.5:47880", "192.168.1.30:47880", "10.0.0.1:47880"), saved.endpoint.addresses.take(3))
        assertEquals(connection().copy(endpoint = saved.endpoint), saved)
    }

    @Test
    fun Remember_AnotherServersAddress_IsIgnored() {
        store.remember(PRINT, "192.168.1.30:47880")
        assertNull(store.read())
        assertFalse(file.exists())

        store.write(connection())
        store.remember("b".repeat(64), "192.168.1.30:47880")

        assertEquals(connection(), store.read())
    }

    @Test
    fun DamagedFile_ReadsAsNothingSaved() {
        file.writeText("{\"endpoint\":")

        assertNull(store.read())
    }

    @Test
    fun Clear_ForgetsTheConnection() {
        store.write(connection())

        store.clear()
        store.clear()

        assertNull(store.read())
    }

    @Test
    fun Account_IsSavedOnlyWhole() = runTest {
        val tokens = MemoryTokenStore()
        val account = Account(store, tokens)

        assertEquals(Outcome.Ok(Unit), account.save(Joined(connection().endpoint, "token-1", "Anna"), "Pixel 9"))
        assertEquals(Outcome.Ok(connection()), account.saved())
        assertEquals("token-1", account.token())

        // A connection without its token is no use: it reads as nothing saved.
        tokens.write(null)
        assertEquals(Outcome.Ok(null), account.saved())
    }

    private fun connection(addresses: List<String> = listOf("192.168.1.20:47880")) =
        SavedConnection(ServerEndpoint("Library", addresses, PRINT), "Anna", "Pixel 9")

    private companion object {
        const val PRINT = "ab12cd34ab12cd34ab12cd34ab12cd34ab12cd34ab12cd34ab12cd34ab12cd34"
    }
}

/** Keeps the token in memory, as the Keystore-backed store does after its first read. */
internal class MemoryTokenStore(private var token: String? = null) : TokenStore {
    override fun read(): String? = token

    override fun write(token: String?) {
        this.token = token
    }
}
