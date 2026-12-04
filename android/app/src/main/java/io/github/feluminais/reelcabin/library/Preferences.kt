package io.github.feluminais.reelcabin.library

import io.github.feluminais.reelcabin.connect.writeAtomically
import io.github.feluminais.reelcabin.core.Log
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.core.ioCall
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException
import kotlinx.serialization.json.Json
import java.io.File

/** What plays a file the viewer starts. */
@Serializable
public enum class PlayerChoice { BuiltIn, AnotherPlayer, Ask }

/**
 * How the built-in player answers gestures: a double tap on a side skips [skipSeconds], and with [swipes] a vertical
 * swipe on the left half sets the brightness and on the right half the volume.
 */
public data class Gestures(val skipSeconds: Int = DEFAULT_SKIP_S, val swipes: Boolean = true) {
    public companion object {
        public const val DEFAULT_SKIP_S: Int = 10

        /** The lengths Settings offers. */
        public val SKIP_CHOICES: List<Int> = listOf(5, 10, 15, 30)
    }
}

/** This phone's own settings, as a JSON file in app-private storage. They outlive a sign-out. */
public class Preferences(private val file: File, private val io: CoroutineDispatcher = Dispatchers.IO) {
    private val gate = Any()

    public suspend fun player(): Outcome<PlayerChoice> = ioCall { withContext(io) { synchronized(gate) { load().player } } }

    public suspend fun setPlayer(choice: PlayerChoice): Outcome<Unit> = change { it.copy(player = choice) }

    /** The package of the other player that plays a file when the choice is [PlayerChoice.AnotherPlayer], or null. */
    public suspend fun anotherPlayer(): Outcome<String?> = ioCall { withContext(io) { synchronized(gate) { load().anotherPlayer } } }

    /** Plays files in the app [packageName] from now on. */
    public suspend fun setAnotherPlayer(packageName: String): Outcome<Unit> =
        change { it.copy(player = PlayerChoice.AnotherPlayer, anotherPlayer = packageName) }

    public suspend fun gestures(): Outcome<Gestures> = ioCall {
        withContext(io) {
            synchronized(gate) {
                val saved = load()
                Gestures(saved.skipSeconds.takeIf { it > 0 } ?: Gestures.DEFAULT_SKIP_S, saved.swipes)
            }
        }
    }

    public suspend fun setSkipSeconds(seconds: Int): Outcome<Unit> = change { it.copy(skipSeconds = seconds) }

    public suspend fun setSwipes(on: Boolean): Outcome<Unit> = change { it.copy(swipes = on) }

    private suspend fun change(edit: (Saved) -> Saved): Outcome<Unit> = ioCall {
        withContext(io) {
            synchronized(gate) { file.writeAtomically(JSON.encodeToString(edit(load())).encodeToByteArray()) }
        }
    }

    private fun load(): Saved {
        if (!file.exists()) return Saved()
        return try {
            JSON.decodeFromString<Saved>(file.readText())
        } catch (e: SerializationException) {
            // Damaged, or written by a version with a choice this one lacks: the defaults stand in.
            Log.w(TAG, "The settings can't be read: ${e.javaClass.simpleName}")
            Saved()
        } catch (e: IllegalArgumentException) {
            Log.w(TAG, "The settings can't be read: ${e.javaClass.simpleName}")
            Saved()
        }
    }

    @Serializable
    private data class Saved(
        val player: PlayerChoice = PlayerChoice.BuiltIn,
        val anotherPlayer: String? = null,
        val skipSeconds: Int = Gestures.DEFAULT_SKIP_S,
        val swipes: Boolean = true,
    )

    private companion object {
        const val TAG = "Settings"
        val JSON = Json { ignoreUnknownKeys = true }
    }
}
