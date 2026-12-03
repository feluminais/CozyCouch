package io.github.feluminais.reelcabin.downloads

import io.github.feluminais.reelcabin.library.TestLibrary
import io.github.feluminais.reelcabin.library.json
import io.github.feluminais.reelcabin.net.MeReply
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.runTest
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.SocketPolicy
import okio.Buffer
import org.junit.After
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import kotlin.test.assertEquals
import kotlin.test.assertNull

class DownloadsRepositoryTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val libraries = mutableListOf<TestLibrary>()
    private val dir by lazy { folder.newFolder("downloads") }
    private var free = 1L shl 40
    private var starts = 0
    private var tick = 0L

    @After
    fun tearDown() {
        libraries.forEach(TestLibrary::close)
    }

    // Refused before anything is queued or asked for, while the free space is under what all of it needs.
    @Test
    fun ShortOfSpace_IsRefusedUpFront() = runTest {
        val test = library()
        test.routes.on("files/11") { json(fileReply(fileId = 11, sizeBytes = 1000)) }
            .on("files/12") { json(fileReply(fileId = 12, sizeBytes = 2000)) }
        // 500 bytes of this one are still to come.
        val db = FakeDownloadDb(download(fileId = 7, sizeBytes = 1000, doneBytes = 500))
        val downloads = repository(db)
        val needed = 500L + 1000 + 2000 + DownloadsRepository.MARGIN_BYTES

        free = 0
        assertEquals(DownloadProblem.NoSpace, downloads.enqueue(source(test.api), TITLE_ID, listOf(11, 12)))
        free = needed - 1
        assertEquals(DownloadProblem.NoSpace, downloads.enqueue(source(test.api), TITLE_ID, listOf(11, 12)))

        assertEquals(listOf(7), db.now.map { it.fileId })
        assertEquals(0, starts)
        assertEquals(0, test.routes.count("files/11/download"))

        free = needed
        assertNull(downloads.enqueue(source(test.api), TITLE_ID, listOf(11, 12)))

        assertEquals(listOf(7, 11, 12), db.now.map { it.fileId })
        assertEquals(1, starts)
    }

    @Test
    fun DownloadsOff_IsRefused_WithTheReason() = runTest {
        val test = library(canDownload = false)
        test.routes.on("files/11") { json(fileReply(fileId = 11)) }
        val db = FakeDownloadDb()

        val refused = repository(db).enqueue(source(test.api), TITLE_ID, listOf(11))

        assertEquals(DownloadProblem.DownloadsOff, refused)
        assertEquals(emptyList(), db.now)
        assertEquals(0, starts)
    }

    // The owner turns downloads off while one is under way: the cut connection is tried again, and the answer says why.
    @Test
    fun `403MidDownload_FailsWithTheReason`() = runTest {
        val content = bytes(SIZE)
        val test = library()
        test.routes.on("files/11") { json(fileReply(fileId = 11, sizeBytes = SIZE.toLong())) }
            .on("files/11/download") {
                MockResponse().setBody(Buffer().write(content)).setSocketPolicy(SocketPolicy.DISCONNECT_DURING_RESPONSE_BODY)
            }
            .on("files/11/download") { MockResponse().setResponseCode(FORBIDDEN).setBody("""{"code":"DownloadsOff"}""") }
        val db = FakeDownloadDb()
        val downloads = repository(db)
        assertNull(downloads.enqueue(source(test.api), TITLE_ID, listOf(11)))

        downloads.runQueue(source(test.api))

        val failed = db.now.single()
        assertEquals(DownloadState.Failed, failed.state)
        assertEquals(DownloadProblem.DownloadsOff, failed.reason)
        assertEquals(2, test.routes.count("files/11/download"))
        assertNull(downloads.localFile(11))
    }

    @Test
    fun Season_QueuesEveryEpisodeOnce() = runTest {
        val test = library()
        (11..14).forEach { id -> test.routes.on("files/$id") { json(fileReply(fileId = id, episodeLabel = "S01E${id - 10}")) } }
        val db = FakeDownloadDb()
        val downloads = repository(db)

        assertNull(downloads.enqueue(source(test.api), TITLE_ID, listOf(11, 12, 13)))
        assertNull(downloads.enqueue(source(test.api), TITLE_ID, listOf(12, 13, 14, 14)))

        assertEquals(listOf(11, 12, 13, 14), db.now.map { it.fileId })
        assertEquals(listOf("S01E1", "S01E2", "S01E3", "S01E4"), db.now.map { it.episodeLabel })
        assertEquals(setOf(DownloadState.Queued), db.now.map { it.state }.toSet())
        assertEquals(setOf(TITLE_ID), db.now.map { it.titleId }.toSet())
        assertEquals(setOf(ANNA.account), db.now.map { it.account }.toSet())
        // A file already queued isn't asked about again.
        assertEquals(1, test.routes.count("files/12"))
        assertEquals(1, test.routes.count("files/14"))
    }

    private fun TestScope.library(canDownload: Boolean = true): TestLibrary {
        val test = TestLibrary(this).also(libraries::add)
        test.routes.on("me") { json(MeReply("Anna", "Owner", canDownload)) }
        return test
    }

    private fun TestScope.repository(db: DownloadDb) =
        DownloadsRepository(db, dir, freeBytes = { free }, start = { starts++ }, scope = backgroundScope, clock = { ++tick })

    private companion object {
        const val TITLE_ID = 3
        const val SIZE = 100_000
        const val FORBIDDEN = 403
    }
}
