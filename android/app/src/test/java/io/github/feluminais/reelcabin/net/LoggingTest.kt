package io.github.feluminais.reelcabin.net

import io.github.feluminais.reelcabin.core.AppError
import io.github.feluminais.reelcabin.core.Log
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.core.ioCall
import kotlinx.coroutines.test.runTest
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import org.junit.After
import org.junit.Before
import org.junit.Test
import java.io.IOException
import kotlin.test.assertEquals
import kotlin.test.assertTrue

/** What reaches the log when a call fails: what kind of failure, never what a reply or a message held. */
class LoggingTest {
    private val lines = mutableListOf<String>()
    private val logcat = Log.sink
    private val server: MockWebServer = httpsServer()

    @Before
    fun capture() {
        Log.sink = { level, tag, message -> synchronized(lines) { lines += "$level $tag $message" } }
    }

    @After
    fun restore() {
        Log.sink = logcat
        server.shutdown()
    }

    // The decoder quotes the JSON it failed on in its message.
    @Test
    fun ReplyThatFailsToDecode_KeepsTheTokenOutOfTheLog() = runTest {
        server.enqueue(MockResponse().setBody("""{"token":"$MARKER","name":null}"""))
        val api = testApi(backgroundScope, server.address)

        val outcome = apiCall { api.send<SessionReply>("POST", "invites/redeem", RedeemRequest("code", null, "Pixel 9")) }

        assertEquals(Outcome.Err(AppError.Unreachable()), outcome)
        assertLoggedWithout(MARKER)
    }

    @Test
    fun FailureMessages_StayOutOfTheLog() = runTest {
        apiCall { error("token $MARKER") }
        apiCall { throw ServerUnreachableException(IllegalStateException("invite $MARKER")) }
        ioCall { throw IOException("file /data/$MARKER") }
        ioCall { throw SecurityException("file /data/$MARKER") }
        ioCall { error("token $MARKER") }

        assertLoggedWithout(MARKER)
        // The kind of failure is still there to read.
        assertTrue(lines.any { "IllegalStateException" in it }, lines.joinToString("\n"))
    }

    private fun assertLoggedWithout(secret: String) {
        val logged = synchronized(lines) { lines.toList() }
        assertTrue(logged.isNotEmpty())
        assertTrue(logged.none { secret in it }, logged.joinToString("\n"))
    }

    private companion object {
        const val MARKER = "marker-in-the-reply"
    }
}
