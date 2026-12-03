package io.github.feluminais.reelcabin.downloads

import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.Api
import java.io.File

/** Whose downloads they are: one account on the server with this certificate's [fingerprint]. */
public data class Owner(val account: String, val fingerprint: String) {
    public fun same(other: Owner): Boolean = account == other.account && fingerprint.equals(other.fingerprint, ignoreCase = true)

    internal fun owns(row: Download): Boolean = same(Owner(row.account, row.fingerprint))
}

/** The server a download comes from, and who asks for it. */
public class DownloadSource(public val api: Api, public val owner: Owner)

/**
 * A downloaded video that may play, with the subtitle files kept beside it. [positionS], [durationS] and [watched] are
 * the place saved with the download, from the title's details as they were last kept.
 */
public data class LocalVideo(
    val file: File,
    val title: String,
    val episodeLabel: String?,
    val subtitles: List<File>,
    val positionS: Double = 0.0,
    val durationS: Double = 0.0,
    val watched: Boolean = false,
)

/** Finds a file on the phone, so it plays from there with no connection. */
public fun interface LocalDownloads {
    /** Reads the disk. */
    public fun local(fileId: Int): LocalVideo?
}

/** What signing out and in again does to the downloads kept for an account. */
public interface StoredDownloads {
    /** Whose the kept downloads are, or null when there are none. */
    public suspend fun owner(): Owner?

    /** Stops any download and deletes every file and row. */
    public suspend fun removeAll(): Outcome<Unit>

    /** The server signed this phone out: every download stops and waits, kept, for the same account. */
    public suspend fun lock()

    /** [owner] signed in again: what was kept plays, and what was on its way goes on once the server is back. */
    public suspend fun unlock(owner: Owner)
}
