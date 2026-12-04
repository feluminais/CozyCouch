package io.github.feluminais.reelcabin.core

import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import kotlin.test.assertEquals
import kotlin.test.assertTrue

class LogFileTest {
    @get:Rule
    val folder = TemporaryFolder()

    @Test
    fun Export_HasTheHeader_ThenEveryLineInOrder() {
        val logs = LogFile(folder.root)

        logs.append(Log.Level.Debug, "Connection", "Now Connected")
        logs.append(Log.Level.Warn, "Api", "GET continue failed after 12 ms: refused, NotFound")
        val text = checkNotNull(logs.export("ReelCabin 0.1")).readText()

        val lines = text.lines().filter { it.isNotBlank() }
        assertEquals("ReelCabin 0.1", lines[0])
        assertTrue(lines[1].endsWith(" D Connection: Now Connected"), lines[1])
        assertTrue(lines[2].endsWith(" W Api: GET continue failed after 12 ms: refused, NotFound"), lines[2])
    }

    // The older file is dropped as the newer one fills, so the log never takes more than twice the limit.
    @Test
    fun AFullFile_StartsOver_KeepingTheOneBefore() {
        val logs = LogFile(folder.root, mostBytes = 100)

        repeat(30) { logs.append(Log.Level.Debug, "Test", "line $it") }
        val text = checkNotNull(logs.export("")).readText()

        assertTrue("line 29" in text)
        assertTrue("line 0\n" !in text)
        assertTrue(folder.root.listFiles().orEmpty().filter { it.isFile }.sumOf { it.length() } < 400)
    }
}
