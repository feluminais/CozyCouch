package io.github.feluminais.reelcabin.library

import io.github.feluminais.reelcabin.net.EpisodeRow
import io.github.feluminais.reelcabin.net.NextReply
import io.github.feluminais.reelcabin.net.SeasonView
import io.github.feluminais.reelcabin.net.TitleDetailsView
import io.github.feluminais.reelcabin.net.TitleKind
import io.github.feluminais.reelcabin.net.notFound
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.resetMain
import kotlinx.coroutines.test.runTest
import kotlinx.coroutines.test.setMain
import okhttp3.mockwebserver.MockResponse
import org.junit.After
import org.junit.Before
import org.junit.Test
import kotlin.test.assertEquals
import kotlin.test.assertTrue

// setMain and UnconfinedTestDispatcher are the test library's way to run viewModelScope; both are still marked experimental.
@OptIn(ExperimentalCoroutinesApi::class)
class TitleViewModelTest {
    private val main = UnconfinedTestDispatcher()
    private val libraries = mutableListOf<TestLibrary>()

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
    fun Title_PicksTheSeasonOfTheNextEpisode() = runTest(main) {
        val test = TestLibrary(this).also(libraries::add)
        val title = show(
            season(1, episode(1, 1, fileId = 11)),
            season(2, episode(2, 1, fileId = 21), episode(2, 2, fileId = 22)),
        )
        test.routes.on("titles/7") { json(title) }
            .on("titles/7/next") { json(NextReply(22)) }

        val vm = TitleViewModel(test.library, 7)
        val state = vm.state.first { !it.loading }

        assertEquals(2, state.season)
        assertEquals(listOf(21, 22), state.episodes.map { it.fileId })

        vm.onSeasonPicked(1)
        assertEquals(listOf(11), vm.state.value.episodes.map { it.fileId })
    }

    // The season the page lists with no next episode: the first that has a file, else the first.
    @Test
    fun Title_WithNoNextEpisode_PicksTheFirstSeasonWithAFile() = runTest(main) {
        val test = TestLibrary(this).also(libraries::add)
        test.routes.on("titles/7") { json(show(season(0, episode(0, 1, fileId = null)), season(1, episode(1, 1, fileId = 11)))) }
            .on("titles/7/next") { json(NextReply(null)) }

        assertEquals(1, TitleViewModel(test.library, 7).state.first { !it.loading }.season)
    }

    @Test
    fun Watched_IsSent_AndShownAtOnce() = runTest(main) {
        val test = TestLibrary(this).also(libraries::add)
        test.routes.on("titles/7") { json(show(season(1, episode(1, 1, fileId = 11)))) }
            .on("titles/7/next") { json(NextReply(11)) }
            .on("files/11/watched") { MockResponse().setResponseCode(204) }
        val vm = TitleViewModel(test.library, 7)
        vm.state.first { !it.loading }

        vm.onWatchedChanged(11, watched = true)

        assertTrue(vm.state.value.episodes.single().watched)
        eventually { test.routes.count("files/11/watched") == 1 }
        assertEquals("""{"watched":true}""", test.routes.last("files/11/watched").body.readUtf8())
    }

    @Test
    fun TitleThatIsGone_SaysSo() = runTest(main) {
        val test = TestLibrary(this).also(libraries::add)
        test.routes.on("titles/7") { notFound() }

        assertTrue(TitleViewModel(test.library, 7).state.first { !it.loading }.gone)
    }

    @Test
    fun Status_ReadsEachState() {
        assertEquals(FileStatus.NoFile, statusOf(fileId = null, missing = false, watched = false, positionS = 0.0))
        assertEquals(FileStatus.Missing, statusOf(fileId = 1, missing = true, watched = true, positionS = 10.0))
        assertEquals(FileStatus.Watched, statusOf(fileId = 1, missing = false, watched = true, positionS = 10.0))
        assertEquals(FileStatus.StoppedAt("23:10"), statusOf(fileId = 1, missing = false, watched = false, positionS = 1390.9))
        assertEquals(FileStatus.Unwatched, statusOf(fileId = 1, missing = false, watched = false, positionS = 0.0))
    }

    @Test
    fun Time_IsMinutesThenHours() {
        assertEquals("0:00", timeText(0.0))
        assertEquals("0:00", timeText(-5.0))
        assertEquals("23:10", timeText(1390.9))
        assertEquals("1:02:10", timeText(3730.0))
        assertEquals("240:00:00", timeText(1e12))
    }

    private fun show(vararg seasons: SeasonView) = TitleDetailsView(
        titleId = 7,
        kind = TitleKind.Show,
        name = "The Wire",
        offline = false,
        hidden = false,
        missing = false,
        seasons = seasons.toList(),
        files = emptyList(),
    )

    private fun season(number: Int, vararg episodes: EpisodeRow) =
        SeasonView(id = 7000 + number, number = number, name = "Season $number", hidden = false, episodes = episodes.toList())

    private fun episode(season: Int, number: Int, fileId: Int?) = EpisodeRow(
        episodeId = season * 100 + number,
        season = season,
        number = number,
        name = "Episode $number",
        hidden = false,
        fileId = fileId,
        watched = false,
        positionS = 0.0,
        durationS = 3600.0,
        missing = false,
    )
}
