package io.github.feluminais.reelcabin.downloads

import io.github.feluminais.reelcabin.library.TestLibrary
import io.github.feluminais.reelcabin.library.json
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.runTest
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.SocketPolicy
import okio.Buffer
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import kotlin.test.assertContentEquals
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNull
import kotlin.test.assertTrue

class DownloaderTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val libraries = mutableListOf<TestLibrary>()
    private val dir by lazy { folder.newFolder("downloads") }
    private val progress = mutableListOf<Long>()

    @After
    fun tearDown() {
        libraries.forEach(TestLibrary::close)
    }

    @Test
    fun Resumes_FromTheBytesOnDisk() = runTest {
        val content = bytes(SIZE)
        kept(content.copyOf(KEPT), version = V1)
        val test = library(fileReply(sizeBytes = SIZE.toLong(), version = V1))
        test.routes.on(DOWNLOAD) { partial(content, from = KEPT, version = V1) }

        val end = downloader(test).run(FILE_ID) { progress += it }

        assertEquals(DownloadState.Done, end.state)
        val asked = test.routes.last(DOWNLOAD)
        assertEquals("bytes=$KEPT-", asked.getHeader("Range"))
        assertEquals("\"$V1\"", asked.getHeader("If-Range"))
        assertContentEquals(content, dir.resolve(VIDEO).readBytes())
        assertEquals(dir.resolve(VIDEO), end.file)
        assertEquals(SIZE.toLong(), progress.last())
        assertFalse(dir.resolve(PART).exists())
    }

    // Bytes kept from one version are never joined to another's.
    @Test
    fun VersionChanged_RestartsFromZero() = runTest {
        kept(bytes(SIZE).copyOf(KEPT), version = V1)
        val newer = bytes(NEWER_SIZE, seed = 7)
        val test = library(fileReply(sizeBytes = NEWER_SIZE.toLong(), version = V2))
        test.routes.on(DOWNLOAD) { whole(newer, version = V2) }

        val end = downloader(test).run(FILE_ID) { progress += it }

        assertEquals(DownloadState.Done, end.state)
        val asked = test.routes.last(DOWNLOAD)
        assertNull(asked.getHeader("Range"))
        assertNull(asked.getHeader("If-Range"))
        assertContentEquals(newer, dir.resolve(VIDEO).readBytes())
    }

    // The file changed between the details and the bytes, and the server sends the new one whole.
    @Test
    fun A200ToARangeRequest_RestartsFromZero() = runTest {
        kept(bytes(SIZE).copyOf(KEPT), version = V1)
        val newer = bytes(SIZE, seed = 7)
        val test = library(fileReply(sizeBytes = SIZE.toLong(), version = V1))
        test.routes.on(DOWNLOAD) { whole(newer, version = V2) }

        val end = downloader(test).run(FILE_ID) { progress += it }

        assertEquals(DownloadState.Done, end.state)
        assertEquals("bytes=$KEPT-", test.routes.last(DOWNLOAD).getHeader("Range"))
        assertContentEquals(newer, dir.resolve(VIDEO).readBytes())
        assertFalse(dir.resolve(PART).exists())
    }

    @Test
    fun RenamedOnlyWhenComplete() = runTest {
        val content = bytes(SIZE)
        val test = library(fileReply(sizeBytes = SIZE.toLong(), version = V1))
        test.routes.on(DOWNLOAD) { whole(content, version = V1).setSocketPolicy(SocketPolicy.DISCONNECT_DURING_RESPONSE_BODY) }
            .on(DOWNLOAD) { whole(content, version = V1) }

        val cut = downloader(test).run(FILE_ID) { progress += it }

        assertEquals(DownloadState.Paused, cut.state)
        assertNull(cut.file)
        assertTrue(dir.resolve(PART).length() in 1 until SIZE)
        assertFalse(dir.resolve(VIDEO).exists())

        val end = downloader(test).run(FILE_ID) { progress += it }

        assertEquals(DownloadState.Done, end.state)
        assertContentEquals(content, dir.resolve(VIDEO).readBytes())
        assertFalse(dir.resolve(PART).exists())
    }

    // A full disk refuses the new version's stamp: the run fails with the reason and the app goes on.
    @Test
    fun StampNotWritten_FailsWithStorage() = runTest {
        kept(bytes(SIZE).copyOf(KEPT), version = V1)
        val stamp = dir.resolve("$FILE_ID.version")
        val test = library(fileReply(sizeBytes = SIZE.toLong(), version = V1))
        test.routes.on(DOWNLOAD) { whole(bytes(SIZE, seed = 7), version = V2) }
        stamp.setReadOnly()

        val end = try {
            downloader(test).run(FILE_ID) { progress += it }
        } finally {
            stamp.setWritable(true)
        }

        assertEquals(DownloadEnd(DownloadState.Failed, DownloadProblem.Storage), end)
        assertFalse(dir.resolve(VIDEO).exists())
    }

    // The file left the PC's disk after it was queued: the reply has no size, and the reason is the missing file.
    @Test
    fun FileGoneFromThePc_FailsAsMissing() = runTest {
        val test = library(fileReply().copy(missing = true, sizeBytes = null, version = null))

        val end = downloader(test).run(FILE_ID) { progress += it }

        assertEquals(DownloadEnd(DownloadState.Failed, DownloadProblem.Missing), end)
    }

    private fun TestScope.library(file: io.github.feluminais.reelcabin.net.FileReply): TestLibrary {
        val test = TestLibrary(this).also(libraries::add)
        test.routes.on("files/$FILE_ID") { json(file) }
        return test
    }

    private fun downloader(test: TestLibrary) = Downloader(test.api, dir, freeBytes = { FREE })

    private fun kept(bytes: ByteArray, version: String) {
        dir.resolve(PART).writeBytes(bytes)
        dir.resolve("$FILE_ID.version").writeText(version)
    }

    private fun whole(content: ByteArray, version: String): MockResponse =
        MockResponse().setHeader("ETag", "\"$version\"").setBody(Buffer().write(content))

    private fun partial(content: ByteArray, from: Int, version: String): MockResponse =
        MockResponse()
            .setResponseCode(PARTIAL)
            .setHeader("ETag", "\"$version\"")
            .setHeader("Content-Range", "bytes $from-${content.size - 1}/${content.size}")
            .setBody(Buffer().write(content, from, content.size - from))

    private companion object {
        const val FILE_ID = 7
        const val SIZE = 100_000
        const val NEWER_SIZE = 120_000
        const val KEPT = 40_000
        const val V1 = "186a0-1"
        const val V2 = "1d4c0-2"
        const val PARTIAL = 206
        const val FREE = 1L shl 40
        const val DOWNLOAD = "files/$FILE_ID/download"
        const val PART = "$FILE_ID.part"
        const val VIDEO = "$FILE_ID.mkv"
    }
}
