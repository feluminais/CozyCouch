package io.github.feluminais.reelcabin.external

import org.junit.Test
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertTrue

/** What each player is started with, as the plain values the intent is built from. */
class ExternalPlayersTest {
    @Test
    fun Vlc_GetsPositionInMs_AndSubtitles() {
        val launch = launch(VLC, startS = 600.5, subtitles = listOf(SUB_EN, SUB_DE))

        assertEquals(VIDEO, launch.uri)
        assertEquals("video/*", launch.type)
        assertEquals(VLC.packageName, launch.packageName)
        // VLC takes one subtitle file.
        assertEquals(mapOf("title" to TITLE, "position" to 600_500L, "subtitles_location" to SUB_EN), launch.extras)
    }

    // With no position VLC would open where its own history says.
    @Test
    fun Vlc_AtTheStart_IsToldToStartThere() {
        val launch = launch(VLC, startS = 0.0)

        assertEquals(mapOf("title" to TITLE, "from_start" to true), launch.extras)
    }

    @Test
    fun Mpv_GetsPositionInMs_AndSubs() {
        val launch = launch(MPV, startS = 61.25, subtitles = listOf(SUB_EN, SUB_DE))

        assertEquals(mapOf("title" to TITLE, "position" to 61_250, "subs" to listOf(SUB_EN, SUB_DE)), launch.extras)
    }

    @Test
    fun MxPlayer_AndThoseThatShareItsApi_GetPosition_Subs_AndAskForTheResult() {
        listOf("com.mxtech.videoplayer.ad", "com.mxtech.videoplayer.pro", "com.brouken.player", "dev.anilbeesetti.nextplayer")
            .forEach { name ->
                val launch = launch(ExternalPlayer(name, "Player"), startS = 2.0, subtitles = listOf(SUB_EN))

                assertEquals(
                    mapOf("title" to TITLE, "position" to 2_000, "subs" to listOf(SUB_EN), "return_result" to true),
                    launch.extras,
                    name,
                )
            }
    }

    @Test
    fun Other_GetsOnlyTheUrl() {
        val launch = launch(ExternalPlayer("com.example.player", "Example"), startS = 600.0, subtitles = listOf(SUB_EN))

        assertEquals(VIDEO, launch.uri)
        assertEquals("video/*", launch.type)
        assertEquals("com.example.player", launch.packageName)
        assertEquals(emptyMap(), launch.extras)
        assertFalse(launch.grantsRead)
    }

    @Test
    fun DownloadedFile_GrantsReadForThisLaunchOnly() {
        val file = "content://io.github.feluminais.reelcabin.files/downloads/7.mkv"

        assertTrue(externalLaunch(MPV, file, TITLE, 0.0, emptyList()).grantsRead)
        assertFalse(launch(MPV, startS = 0.0).grantsRead)
    }

    private fun launch(player: ExternalPlayer, startS: Double, subtitles: List<String> = emptyList()) =
        externalLaunch(player, VIDEO, TITLE, startS, subtitles)

    private companion object {
        const val VIDEO = "http://127.0.0.1:40001/0123456789abcdef0123456789abcdef/Heat.mkv"
        const val SUB_EN = "http://127.0.0.1:40001/fedcba9876543210fedcba9876543210/Heat.en.srt"
        const val SUB_DE = "http://127.0.0.1:40001/00112233445566778899aabbccddeeff/Heat.de.srt"
        const val TITLE = "Heat"
        val VLC = ExternalPlayer("org.videolan.vlc", "VLC")
        val MPV = ExternalPlayer("is.xyz.mpv", "mpv")
    }
}
