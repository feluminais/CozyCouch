package io.github.feluminais.reelcabin.library

import kotlinx.coroutines.test.runTest
import okhttp3.mockwebserver.MockResponse
import okio.Buffer
import org.junit.After
import org.junit.Test
import kotlin.test.assertContentEquals
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull

class PosterTest {
    private val libraries = mutableListOf<TestLibrary>()

    @After
    fun stop() {
        libraries.forEach(TestLibrary::close)
    }

    @Test
    fun Poster_ComesThroughThePinnedApi_WithTheTokenOnlyInTheHeader() = runTest {
        val test = TestLibrary(this).also(libraries::add)
        val bytes = byteArrayOf(1, 2, 3, 4)
        test.routes.on("images/342/heat.jpg") { MockResponse().setBody(Buffer().write(bytes)) }

        assertContentEquals(bytes, test.api.posterBytes(checkNotNull(Poster.of("/heat.jpg"))))

        val request = test.routes.last("images/342/heat.jpg")
        assertEquals("Bearer ${TestLibrary.TOKEN}", request.getHeader("Authorization"))
        assertFalse(TestLibrary.TOKEN in request.requestLine)
    }

    // The path comes from the server and becomes part of a route and a cache key: only a plain TMDB file name passes.
    @Test
    fun Poster_TakesOnlyAPlainFileName() {
        assertEquals("images/342/abc123.jpg", Poster.of("/abc123.jpg")?.route)
        assertEquals("images/342/A9.png", Poster.of("/A9.png")?.route)
        listOf(null, "", "/", "abc.jpg", "/../token.jpg", "/a/b.jpg", "/abc.gif", "/abc.jpg?x=1", "/" + "a".repeat(121) + ".jpg")
            .forEach { assertNull(Poster.of(it), it) }
        assertEquals("/" + "a".repeat(120) + ".jpg", "/" + Poster.of("/" + "a".repeat(120) + ".jpg")?.name)
    }
}
