package io.github.feluminais.reelcabin.library

import androidx.lifecycle.ViewModelProvider
import io.github.feluminais.reelcabin.connect.Account
import io.github.feluminais.reelcabin.connect.ConnectionStore
import io.github.feluminais.reelcabin.connect.Joined
import io.github.feluminais.reelcabin.connect.MemoryTokenStore
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.ConnectionState
import io.github.feluminais.reelcabin.net.FakeFinder
import io.github.feluminais.reelcabin.net.Routes
import io.github.feluminais.reelcabin.net.ServerEndpoint
import io.github.feluminais.reelcabin.net.TestCertificate
import io.github.feluminais.reelcabin.net.address
import io.github.feluminais.reelcabin.net.httpsServer
import io.github.feluminais.reelcabin.net.openEvents
import io.github.feluminais.reelcabin.net.ping
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.resetMain
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.test.setMain
import okhttp3.mockwebserver.MockResponse
import org.junit.After
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.util.concurrent.TimeUnit
import kotlin.test.assertEquals
import kotlin.test.assertNull
import kotlin.test.assertTrue

// setMain and UnconfinedTestDispatcher are the test library's way to run viewModelScope; both are still marked experimental.
@OptIn(ExperimentalCoroutinesApi::class)
class LibrarySessionTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val main = UnconfinedTestDispatcher()
    private val tokens = MemoryTokenStore()
    private val connections by lazy { ConnectionStore(folder.root.resolve("connection.json")) }
    private val preferences by lazy { Preferences(folder.root.resolve("preferences.json"), main) }
    private val routes = Routes()
    private val server = httpsServer().also { it.dispatcher = routes }

    @Before
    fun setUp() {
        Dispatchers.setMain(main)
    }

    @After
    fun tearDown() {
        Dispatchers.resetMain()
        server.shutdown()
    }

    // The server ends the session as it takes the sign-out, and its events say so before its answer leaves.
    @Test
    fun SignOutFromSettings_WhileTheServerSaysSignedOut_EndsOnConnect() = runTest(main) {
        val account = Account(connections, tokens, main)
        val endpoint = ServerEndpoint("Anna's PC", listOf(server.address), TestCertificate.fingerprint)
        account.save(Joined(endpoint, TestLibrary.TOKEN, "Anna"), "Pixel 9")
        val saved = checkNotNull((account.saved() as Outcome.Ok).value)
        lateinit var session: LibrarySession
        routes.on("ping") { ping() }
            // Open at once; the event comes later, by when the sign-out is on its way.
            .on("events") { openEvents("event: signed-out\n\n").setBodyDelay(EVENT_DELAY_MS, TimeUnit.MILLISECONDS) }
            .on("sign-out") {
                runBlocking { eventually { session.monitor.state.value == ConnectionState.SignedOut } }
                MockResponse().setResponseCode(NO_CONTENT)
            }
        val progressFile = folder.root.resolve("progress.json")
        session = LibrarySession(saved, account, preferences, FakeFinder(), backgroundScope, progressFile, playing = {}) {
            error("No posters here.")
        }
        // In the session's store, as LibraryApp makes them, so closing the session ends them.
        val connection: ConnectionViewModel =
            ViewModelProvider(session, ConnectionViewModel.factory(session.monitor, session.signOut))[ConnectionViewModel::class.java]
        val settings: SettingsViewModel = ViewModelProvider(
            session,
            SettingsViewModel.factory(account, preferences, session.signOut) { emptyList() },
        )[SettingsViewModel::class.java]
        val frames = mutableListOf<Frame>()
        backgroundScope.launch { connection.frame.collect { frames += it } }
        session.monitor.state.first { it == ConnectionState.Connected }

        settings.onSignOut()
        connection.frame.first { it == Frame.Left }
        settings.state.first { !it.signingOut }

        assertTrue(frames.none { it is Frame.Covered }, "Frames: $frames")
        assertEquals(ConnectionState.SignedOut, session.monitor.state.value)
        assertNull(tokens.read())
        assertNull(connections.read())
        eventually { session.watching.isCancelled }
        assertEquals(1, routes.count("sign-out"))
        // What LibraryApp's onLeave does next.
        session.close()
    }

    private companion object {
        const val EVENT_DELAY_MS = 1500L
        const val NO_CONTENT = 204
    }
}
