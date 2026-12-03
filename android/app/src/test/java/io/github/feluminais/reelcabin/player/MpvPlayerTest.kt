package io.github.feluminais.reelcabin.player

import org.junit.Test
import kotlin.test.assertEquals

/** What MpvPlayer reads from mpv and tells it, apart from mpv itself. */
class MpvPlayerTest {
    // mpv's track-list as one JSON value: a track without a language or a title simply leaves the key out.
    @Test
    fun TrackList_IsReadFromOneValue() {
        val trackList = """
            [
              {"id":1,"type":"video","src-id":0,"albumart":false,"default":true,"external":false,"selected":true,
               "codec":"h264","demux-w":1280,"demux-h":720},
              {"id":1,"type":"audio","lang":"eng","title":"Stereo","selected":true,"codec":"aac","demux-channel-count":2},
              {"id":2,"type":"audio","selected":false,"codec":"ac3"},
              {"id":1,"type":"sub","lang":"ukr","selected":false,"codec":"subrip","external":true,
               "external-filename":"http://127.0.0.1:1/0/Heat.uk.srt"}
            ]
        """.trimIndent()

        assertEquals(
            listOf(
                Track(1, TrackKind.Video, codec = "h264", selected = true),
                Track(1, TrackKind.Audio, language = "eng", title = "Stereo", codec = "aac", selected = true),
                Track(2, TrackKind.Audio, codec = "ac3"),
                Track(1, TrackKind.Subtitle, language = "ukr", codec = "subrip"),
            ),
            tracksOf(trackList),
        )
    }

    @Test
    fun TrackList_NothingOrUnreadable_IsNoTracks() {
        assertEquals(emptyList(), tracksOf(null))
        assertEquals(emptyList(), tracksOf("[]"))
        assertEquals(emptyList(), tracksOf("not json"))
        assertEquals(emptyList(), tracksOf("""[{"id":3,"type":"data"}]"""))
    }

    // Margins are in mpv's scaled pixels, 720 to the window's height, so a strip covering a quarter of a 1080 px
    // surface puts the subtitles 180 scaled pixels higher than mpv's own 22.
    @Test
    fun SubtitleMargin_RisesAboveWhatCoversTheBottom() {
        assertEquals(22, subtitleMarginY(coveredPx = 0, heightPx = 1080))
        assertEquals(22 + 180, subtitleMarginY(coveredPx = 270, heightPx = 1080))
        assertEquals(22, subtitleMarginY(coveredPx = 270, heightPx = 0))
        assertEquals(600, subtitleMarginY(coveredPx = 1080, heightPx = 1080))
    }
}
