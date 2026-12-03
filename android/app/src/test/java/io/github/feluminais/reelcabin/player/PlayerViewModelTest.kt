package io.github.feluminais.reelcabin.player

import io.github.feluminais.reelcabin.library.TestLibrary
import io.github.feluminais.reelcabin.library.eventually
import io.github.feluminais.reelcabin.library.json
import io.github.feluminais.reelcabin.net.ApiErrorCode
import io.github.feluminais.reelcabin.net.ApiJson
import io.github.feluminais.reelcabin.net.FileReply
import io.github.feluminais.reelcabin.net.NextReply
import io.github.feluminais.reelcabin.net.Progress
import io.github.feluminais.reelcabin.net.ProgressEntry
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.test.TestScope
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
import java.time.Instant
import kotlin.test.assertEquals
import kotlin.test.assertNotEquals
import kotlin.test.assertTrue

// setMain and UnconfinedTestDispatcher are the test library's way to run viewModelScope; both are still marked experimental.
@OptIn(ExperimentalCoroutinesApi::class)
class PlayerViewModelTest {
    @get:Rule
    val folder = TemporaryFolder()

    private val main = UnconfinedTestDispatcher()
    private val libraries = mutableListOf<TestLibrary>()
    private val player = FakePlayer()
    private val streams = FakeStreams()

    @Before
    fun setUp() {
        Dispatchers.setMain(main)
    }

    @After
    fun tearDown() {
        Dispatchers.resetMain()
        libraries.forEach(TestLibrary::close)
    }

    @Test
    fun ResumesAtTheSavedPosition() = runTest(main) {
        val world = world(saved = progress(600.0, watched = false))

        world.viewModel()
        val opened = player.opened.filterNotNull().first()

        assertEquals(600.0, opened.startS)
        assertEquals(streams.handedOut.single(), opened.url)
        assertEquals(false, opened.paused)
    }

    @Test
    fun WatchedFile_StartsAtZero() = runTest(main) {
        val world = world(saved = progress(5900.0, watched = true))

        world.viewModel()

        assertEquals(0.0, player.opened.filterNotNull().first().startS)
    }

    @Test
    fun At90Percent_MarksWatched() = runTest(main) {
        val world = world(saved = null)
        world.viewModel()
        player.opened.filterNotNull().first()

        player.emit(PlayerState(playing = true, positionS = 3000.0, durationS = DURATION))
        eventually { world.outbox.waiting(FILE_ID)?.positionS == 3000.0 }
        assertEquals(null, world.outbox.waiting(FILE_ID)?.watched)

        player.emit(PlayerState(playing = true, positionS = DURATION * 0.9, durationS = DURATION))

        eventually { world.outbox.waiting(FILE_ID)?.watched == true }
        assertEquals(DURATION * 0.9, world.outbox.waiting(FILE_ID)?.positionS)
    }

    @Test
    fun Pause_SavesThePosition() = runTest(main) {
        val world = world(saved = null)
        world.viewModel()
        player.opened.filterNotNull().first()

        player.emit(PlayerState(playing = true, positionS = 1234.0, durationS = DURATION))
        player.emit(PlayerState(playing = false, positionS = 1236.5, durationS = DURATION))

        eventually { world.outbox.waiting(FILE_ID)?.positionS == 1236.5 }
    }

    @Test
    fun End_OffersTheNextEpisode() = runTest(main) {
        val world = world(saved = null)
        world.test.routes.on("titles/$TITLE_ID/next") { json(NextReply(NEXT_FILE)) }
        val vm = world.viewModel()
        player.opened.filterNotNull().first()

        player.emit(PlayerState(playing = true, positionS = 6110.0, durationS = DURATION))
        player.emit(PlayerState(playing = false, positionS = 6120.0, durationS = DURATION, ended = true))

        val state = vm.state.first { it.nextFileId != null }
        assertEquals(NEXT_FILE, state.nextFileId)
        assertTrue(state.ended)
        // Sent before the server was asked what comes next, so it doesn't answer with this one.
        val sent = ApiJson.decodeFromString<ProgressEntry>(world.test.routes.last(PROGRESS).body.readUtf8())
        assertEquals(true, sent.watched)
        assertEquals(6120.0, sent.positionS)
    }

    @Test
    fun StreamFailure_ClosesWithTheReason_AndDoesNotMarkWatched() = runTest(main) {
        val world = world(saved = null)
        world.test.routes.on("titles/$TITLE_ID/next") { json(NextReply(NEXT_FILE)) }
        val vm = world.viewModel()
        val opened = player.opened.filterNotNull().first()
        player.emit(PlayerState(playing = true, positionS = 3000.0, durationS = DURATION))
        eventually { world.outbox.waiting(FILE_ID)?.positionS == 3000.0 }

        // The proxy raises the failure before it drops the player's connection.
        streams.fail(opened.url, ApiErrorCode.StreamStopped)
        assertEquals(PlayerProblem.Stopped, vm.state.first { it.problem != null }.problem)
        // What a player does with a stream that broke: it reads the end of what it got as the end of the file.
        player.emit(PlayerState(playing = false, positionS = 3010.0, durationS = DURATION, ended = true))

        assertTrue(player.closed)
        assertEquals(false, vm.state.value.ended)
        assertEquals(3000.0, world.outbox.waiting(FILE_ID)?.positionS)
        assertNotEquals(true, world.outbox.waiting(FILE_ID)?.watched)
        assertEquals(0, world.test.routes.count("titles/$TITLE_ID/next"))
        assertEquals(null, vm.state.value.nextFileId)
    }

    private fun TestScope.world(saved: Progress?): World {
        val test = TestLibrary(this).also(libraries::add)
        test.routes.on("files/$FILE_ID") { json(file(saved)) }
            .on("files/$FILE_ID/extras") { json("[]") }
            .on(PROGRESS) { MockResponse().setResponseCode(NO_CONTENT) }
            .on("files/$FILE_ID/watched") { MockResponse().setResponseCode(NO_CONTENT) }
        return World(test, ProgressOutbox(test.api, folder.root.resolve("progress.json")) { NOW })
    }

    private inner class World(val test: TestLibrary, val outbox: ProgressOutbox) {
        fun viewModel() = PlayerViewModel(test.library, streams, outbox, player, TITLE_ID, FILE_ID, io = main)
    }

    private fun file(saved: Progress?) = FileReply(
        fileId = FILE_ID,
        fileName = "The Wire S01E02.mkv",
        title = "The Wire",
        episodeLabel = "S01E02",
        durationS = DURATION,
        saved = saved,
        missing = false,
        sizeBytes = 1_000_000,
        version = "f4240-8dd31d0f0c4a000",
    )

    private fun progress(positionS: Double, watched: Boolean) =
        Progress(FILE_ID, positionS, DURATION, watched, lastPlayed = "2026-12-02T18:30:00Z")

    private class FakePlayer : Player {
        private val _state = MutableStateFlow(PlayerState())
        override val state: StateFlow<PlayerState> = _state.asStateFlow()
        val opened = MutableStateFlow<Opened?>(null)
        var closed = false

        fun emit(next: PlayerState) {
            _state.value = next
        }

        override fun open(url: String, startS: Double, paused: Boolean, subtitleUrls: List<String>) {
            opened.value = Opened(url, startS, paused, subtitleUrls)
        }

        override fun play() = Unit

        override fun pause() = Unit

        override fun seek(positionS: Double) = Unit

        override fun selectAudio(id: Int) = Unit

        override fun selectSubtitle(id: Int?) = Unit

        override fun close() {
            closed = true
        }
    }

    private data class Opened(val url: String, val startS: Double, val paused: Boolean, val subtitleUrls: List<String>)

    private class FakeStreams : StreamUrls {
        private val _failures = MutableSharedFlow<Pair<String, ApiErrorCode>>(extraBufferCapacity = 8)
        override val failures: SharedFlow<Pair<String, ApiErrorCode>> = _failures
        val handedOut = mutableListOf<String>()
        val released = mutableListOf<String>()

        fun fail(url: String, code: ApiErrorCode) {
            _failures.tryEmit(url to code)
        }

        override fun urlFor(fileId: Int, fileName: String): String =
            "http://127.0.0.1:1/${handedOut.size}/$fileName".also { handedOut += it }

        override fun extraUrlFor(fileId: Int, n: Int, name: String): String =
            "http://127.0.0.1:1/${handedOut.size}/$name".also { handedOut += it }

        override fun release(url: String) {
            released += url
        }
    }

    private companion object {
        const val TITLE_ID = 3
        const val FILE_ID = 7
        const val NEXT_FILE = 8
        const val DURATION = 6120.0
        const val PROGRESS = "files/$FILE_ID/progress"
        const val NO_CONTENT = 204
        val NOW: Instant = Instant.parse("2026-12-03T18:30:00Z")
    }
}
