package io.github.feluminais.reelcabin.player

import io.github.feluminais.reelcabin.core.Log
import io.github.feluminais.reelcabin.library.eventually
import io.github.feluminais.reelcabin.net.Api
import io.github.feluminais.reelcabin.net.ApiErrorCode
import io.github.feluminais.reelcabin.net.FakeFinder
import io.github.feluminais.reelcabin.net.PinnedClient
import io.github.feluminais.reelcabin.net.ServerEndpoint
import io.github.feluminais.reelcabin.net.ServerLocator
import io.github.feluminais.reelcabin.net.TestCertificate
import io.github.feluminais.reelcabin.net.address
import io.github.feluminais.reelcabin.net.httpsServer
import io.github.feluminais.reelcabin.net.testApi
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.withContext
import okhttp3.MediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.Response
import okhttp3.ResponseBody
import okhttp3.mockwebserver.Dispatcher
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import okhttp3.mockwebserver.RecordedRequest
import okhttp3.mockwebserver.SocketPolicy
import okio.Buffer
import okio.BufferedSource
import org.junit.After
import org.junit.Test
import java.io.IOException
import java.net.Socket
import java.net.URI
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicInteger
import kotlin.concurrent.thread
import kotlin.test.assertContentEquals
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/** The loopback proxy, between a plain HTTP client standing in for the player and a MockWebServer for the server. */
class StreamProxyTest {
    private val upstream = Upstream()
    private val server: MockWebServer = httpsServer().also { it.dispatcher = upstream }
    private val player = OkHttpClient.Builder().retryOnConnectionFailure(false).build()
    private val handedOut = mutableListOf<Pair<StreamProxy, String>>()

    private val restores = mutableListOf<() -> Unit>()

    @After
    fun tearDown() {
        restores.forEach { it() }
        handedOut.forEach { (proxy, url) -> proxy.release(url) }
        server.shutdown()
    }

    @Test
    fun UnknownPath_404() = runTest {
        val proxy = proxy()
        val url = proxy.handOut()
        val wrong = url.replace(SEGMENT, "/${"0".repeat(HEX_LENGTH)}/")

        play(wrong).use { assertEquals(NOT_FOUND, it.code) }
        play(url.substringBeforeLast('/') + "/Other.mkv").use { assertEquals(NOT_FOUND, it.code) }
        assertTrue(upstream.requests.isEmpty())
    }

    @Test
    fun ReleasedUrl_404() = runTest {
        val proxy = proxy()
        val keeper = proxy.handOut("Next.mkv")
        val url = proxy.urlFor(FILE_ID, "Heat.mkv")

        proxy.release(url)

        play(url).use { assertEquals(NOT_FOUND, it.code) }
        play(keeper).use { assertEquals(OK, it.code) }
    }

    @Test
    fun RelaysARange() = runTest {
        val proxy = proxy()

        play(proxy.handOut(), range = "bytes=100-199", ifRange = ETAG).use { response ->
            assertEquals(PARTIAL, response.code)
            assertEquals("bytes 100-199/${FILM.size}", response.header("Content-Range"))
            assertEquals("100", response.header("Content-Length"))
            assertEquals("bytes", response.header("Accept-Ranges"))
            assertEquals(ETAG, response.header("ETag"))
            assertContentEquals(FILM.copyOfRange(100, 200), response.body?.bytes())
        }
        val asked = upstream.requests.single()
        assertEquals("/api/v1/files/$FILE_ID/stream", asked.path)
        assertEquals("bytes=100-199", asked.getHeader("Range"))
        assertEquals(ETAG, asked.getHeader("If-Range"))
    }

    @Test
    fun CutMidStream_ResumesFromTheByteReached() = runTest {
        upstream.answer = { request, n ->
            if (n == 1) film(request).setSocketPolicy(SocketPolicy.DISCONNECT_DURING_RESPONSE_BODY) else film(request)
        }
        val proxy = proxy()
        val failures = failuresOf(proxy)

        play(proxy.handOut(), range = "bytes=0-").use { response ->
            assertContentEquals(FILM, response.body?.bytes())
        }

        val (first, second) = upstream.requests
        assertEquals("bytes=0-", first.getHeader("Range"))
        val reached = second.getHeader("Range")?.let { RESUMED.matchEntire(it) }?.groupValues?.get(1)?.toInt()
        assertTrue(reached != null && reached in 1 until FILM.size, "Asked again for ${second.getHeader("Range")}")
        // A file replaced meanwhile answers with all of it, which the proxy can't splice in.
        assertEquals(ETAG, second.getHeader("If-Range"))
        assertTrue(failures.isEmpty())
    }

    @Test
    fun NeverSendsTheTokenToThePlayer() = runTest {
        upstream.answer = { request, _ ->
            film(request).addHeader("X-Echo", "Bearer $TOKEN").addHeader("Set-Cookie", "device=$TOKEN")
        }
        val proxy = proxy()
        val url = proxy.handOut()

        val headers = play(url).use { it.headers.toString() }

        assertFalse(TOKEN in headers, headers)
        assertFalse("X-Echo" in headers || "Set-Cookie" in headers, headers)
        assertEquals("Bearer $TOKEN", upstream.requests.single().getHeader("Authorization"))
    }

    @Test
    fun UrlHoldsNoTokenOrFingerprint() = runTest {
        val proxy = proxy()

        val url = proxy.handOut()
        val extra = proxy.extraUrlFor(FILE_ID, 2, "Heat.en.srt").also { handedOut += proxy to it }

        assertTrue(Regex("""http://127\.0\.0\.1:\d+/[0-9a-f]{32}/Heat\.mkv""").matches(url), url)
        assertTrue(Regex("""http://127\.0\.0\.1:\d+/[0-9a-f]{32}/Heat\.en\.srt""").matches(extra), extra)
        listOf(url, extra).forEach {
            assertFalse(it.contains(TOKEN, ignoreCase = true), it)
            assertFalse(it.contains(TestCertificate.fingerprint, ignoreCase = true), it)
            assertFalse("/$FILE_ID/" in it, it)
        }
        play(extra).use { assertEquals(OK, it.code) }
        assertEquals("/api/v1/files/$FILE_ID/extras/2", upstream.requests.single().path)
    }

    @Test
    fun ServerRefusal_IsReportedWithItsCode() = runTest {
        upstream.answer = { _, _ -> MockResponse().setResponseCode(FORBIDDEN).setBody("""{"code":"StreamStopped"}""") }
        val proxy = proxy()
        val url = proxy.handOut()
        val failure = async(start = CoroutineStart.UNDISPATCHED) { proxy.failures.first() }

        play(url).use { assertEquals(BAD_GATEWAY, it.code) }

        assertEquals(url to ApiErrorCode.StreamStopped, failure.await())
    }

    // A player drops its request on every seek. The server failing that request afterwards says nothing about the
    // stream the player reads now.
    @Test
    fun ServerFailsARequestThePlayerLeft_IsNoFailure() = runTest {
        val lines = logged()
        upstream.answer = { _, _ -> lostAfter(SERVER_PAUSE_MS) }
        val proxy = proxy()
        val failures = failuresOf(proxy)
        val url = proxy.handOut()

        withContext(Dispatchers.IO) { ask(url).close() }

        eventually { lines.any { "Proxy" in it && "player had left" in it } }
        assertEquals(emptyList(), failures)
    }

    @Test
    fun ServerFailsWhileThePlayerWaits_IsUnreachable() = runTest {
        upstream.answer = { _, _ -> lostAfter(0) }
        val proxy = proxy()
        val failures = failuresOf(proxy)
        val url = proxy.handOut()

        withContext(Dispatchers.IO) {
            ask(url).use { socket ->
                eventually { failures.isNotEmpty() }
                socket.close()
            }
        }

        assertEquals(listOf(url to ApiErrorCode.Unreachable), failures.distinct())
    }

    // The service that keeps the app alive follows this, so playback outlives a locked screen and ends with the player.
    @Test
    fun ListensFromTheFirstUrlToTheLastRelease() = runTest {
        val heard = CopyOnWriteArrayList<Boolean>()
        val proxy = StreamProxy(testApi(backgroundScope, server.address, token = TOKEN), onListening = { heard += it })

        val first = proxy.urlFor(FILE_ID, "Heat.mkv")
        val second = proxy.urlFor(FILE_ID, "Heat.mkv")
        val port = java.net.URI(first).port
        proxy.release(first)
        assertEquals(listOf(true), heard)

        proxy.release(second)

        assertEquals(listOf(true, false), heard)
        // Closing a ServerSocket while accept() is blocked on another thread can take a moment to release the port on Linux.
        eventually {
            runCatching { Socket("127.0.0.1", port).close() }.exceptionOrNull() is IOException
        }
        val third = proxy.handOut()
        assertEquals(listOf(true, false, true), heard)
        play(third).use { assertEquals(OK, it.code) }
    }

    // The last release comes from the main thread as the player screen goes. Closing the server's answer there would
    // read its socket, which Android refuses on that thread, and race the relay still reading it.
    @Test
    fun ReleasedMidStream_ClosesTheServersAnswerOffTheReleasingThread() = runTest {
        upstream.answer = { request, _ -> film(request).throttleBody(THROTTLE_BYTES, THROTTLE_MS, TimeUnit.MILLISECONDS) }
        val closedOn = CopyOnWriteArrayList<String>()
        val client = PinnedClient.create(TestCertificate.fingerprint).newBuilder().addInterceptor { chain ->
            val answer = chain.proceed(chain.request())
            answer.newBuilder().body(WatchedBody(checkNotNull(answer.body)) { closedOn += Thread.currentThread().name }).build()
        }.build()
        val endpoint = ServerEndpoint("Test library", listOf(server.address), TestCertificate.fingerprint)
        val locator = ServerLocator(FakeFinder(), TestCertificate.fingerprint, backgroundScope, reached = {})
        val proxy = StreamProxy(Api(endpoint, { TOKEN }, locator, client))
        val url = proxy.urlFor(FILE_ID, "Heat.mkv")

        play(url).use { response ->
            withContext(Dispatchers.IO) { checkNotNull(response.body).source().require(THROTTLE_BYTES) }
            thread(name = RELEASING) { proxy.release(url) }.join()
            eventually { closedOn.isNotEmpty() }
        }

        assertFalse(RELEASING in closedOn, "Closed on $closedOn")
    }

    @Test
    fun FileName_IsPlainAsciiWithAVideoExtension() = runTest {
        val proxy = proxy()
        mapOf(
            "Голота.mkv" to "file.mkv",
            "Голота S01E05 [Ukr.Eng].mkv" to "S01E05Ukr.Eng.mkv",
            "Heat (1995)-remux.mp4" to "Heat1995-remux.mp4",
            "...mkv" to "file.mkv",
            "noextension" to "noextension.mkv",
            // A player handed a playlist would follow the links inside it.
            "list.m3u8" to "list.mkv",
        ).forEach { (name, safe) ->
            assertTrue(proxy.handOut(name).endsWith("/$safe"), "$name gave ${handedOut.last().second}")
        }
    }

    private fun TestScope.proxy(): StreamProxy = StreamProxy(testApi(backgroundScope, server.address, token = TOKEN))

    private fun StreamProxy.handOut(name: String = "Heat.mkv"): String = urlFor(FILE_ID, name).also { handedOut += this to it }

    /** The proxy's log lines from now on, until the test ends. */
    private fun logged(): List<String> {
        val lines = CopyOnWriteArrayList<String>()
        val logcat = Log.sink
        Log.sink = { level, tag, message -> lines += "$level $tag $message" }
        restores += { Log.sink = logcat }
        return lines
    }

    /** A player's request for the whole file, on a socket of its own, sent and left open. */
    private fun ask(url: String): Socket {
        val uri = URI(url)
        val socket = Socket(uri.host, uri.port)
        socket.getOutputStream().apply {
            write("GET ${uri.path} HTTP/1.1\r\nHost: ${uri.host}\r\nRange: bytes=0-\r\n\r\n".toByteArray(Charsets.ISO_8859_1))
            flush()
        }
        return socket
    }

    private fun TestScope.failuresOf(proxy: StreamProxy): List<Pair<String, ApiErrorCode>> {
        val heard = CopyOnWriteArrayList<Pair<String, ApiErrorCode>>()
        backgroundScope.launch(start = CoroutineStart.UNDISPATCHED) { proxy.failures.collect { heard += it } }
        return heard
    }

    private suspend fun play(url: String, range: String? = null, ifRange: String? = null): Response = withContext(Dispatchers.IO) {
        val request = Request.Builder().url(url).apply {
            range?.let { header("Range", it) }
            ifRange?.let { header("If-Range", it) }
        }.build()
        player.newCall(request).execute()
    }

    /** The server's answer as the proxy holds it, telling when it is closed. */
    private class WatchedBody(private val body: ResponseBody, private val onClose: () -> Unit) : ResponseBody() {
        override fun contentType(): MediaType? = body.contentType()

        override fun contentLength(): Long = body.contentLength()

        override fun source(): BufferedSource = body.source()

        override fun close() {
            onClose()
            body.close()
        }
    }

    /** Answers like the stream route: [answer] takes the request and which one it is, from 1. */
    private class Upstream : Dispatcher() {
        val requests: MutableList<RecordedRequest> = CopyOnWriteArrayList()
        private val count = AtomicInteger()

        @Volatile
        var answer: (RecordedRequest, Int) -> MockResponse = { request, _ -> film(request) }

        override fun dispatch(request: RecordedRequest): MockResponse {
            requests += request
            return answer(request, count.incrementAndGet())
        }
    }

    private companion object {
        const val FILE_ID = 7
        const val TOKEN = "device-token-value"
        const val ETAG = "\"186a0-8dd31d0f0c4a000\""
        const val HEX_LENGTH = 32
        const val OK = 200
        const val PARTIAL = 206
        const val NOT_FOUND = 404
        const val FORBIDDEN = 403
        const val BAD_GATEWAY = 502
        const val THROTTLE_BYTES = 1024L
        const val THROTTLE_MS = 50L
        const val RELEASING = "releasing"
        val FILM = ByteArray(100_000) { (it % 251).toByte() }
        val SEGMENT = Regex("/[0-9a-f]{32}/")
        val RESUMED = Regex("""bytes=(\d+)-${FILM.size - 1}""")
        val RANGE = Regex("""bytes=(\d+)-(\d*)""")
        const val SERVER_PAUSE_MS = 300L

        /** The server drops the connection without an answer, after [pauseMs]. */
        fun lostAfter(pauseMs: Long): MockResponse {
            Thread.sleep(pauseMs)
            return MockResponse().setSocketPolicy(SocketPolicy.DISCONNECT_AFTER_REQUEST)
        }

        /** The film, or the range of it asked for, as the server sends it. */
        fun film(request: RecordedRequest): MockResponse {
            val range = request.getHeader("Range")?.let { RANGE.matchEntire(it) }
            val response = MockResponse().setHeader("Content-Type", "video/x-matroska").setHeader("ETag", ETAG)
            if (range == null) return response.setBody(Buffer().write(FILM))
            val from = range.groupValues[1].toInt()
            val to = range.groupValues[2].toIntOrNull() ?: (FILM.size - 1)
            return response.setResponseCode(PARTIAL)
                .setHeader("Content-Range", "bytes $from-$to/${FILM.size}")
                .setBody(Buffer().write(FILM.copyOfRange(from, to + 1)))
        }
    }
}
