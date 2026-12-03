package io.github.feluminais.reelcabin

import android.content.Context
import android.os.Build
import androidx.lifecycle.ViewModelProvider
import io.github.feluminais.reelcabin.connect.Account
import io.github.feluminais.reelcabin.connect.AndroidLocalNetwork
import io.github.feluminais.reelcabin.connect.ConnectViewModel
import io.github.feluminais.reelcabin.connect.ConnectionStore
import io.github.feluminais.reelcabin.connect.KeystoreTokenStore
import io.github.feluminais.reelcabin.connect.ServerJoiner
import io.github.feluminais.reelcabin.connect.UdpServerFinder
import io.github.feluminais.reelcabin.library.LibrarySession
import io.github.feluminais.reelcabin.library.Preferences
import io.github.feluminais.reelcabin.library.Sessions
import io.github.feluminais.reelcabin.library.posterDiskCache
import io.github.feluminais.reelcabin.library.posterLoader
import io.github.feluminais.reelcabin.player.PlaybackService
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import java.io.File
import java.util.Locale

/** Builds what the app is made of, once, and hands each screen what it needs. */
public class AppContainer(context: Context) {
    private val app = context.applicationContext

    // For work that outlives a screen, such as a network search several requests wait on.
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Default)

    private val finder = UdpServerFinder()

    public val account: Account = Account(
        ConnectionStore(File(app.filesDir, "connection.json")),
        KeystoreTokenStore(File(app.noBackupFilesDir, "token")),
    )

    private val preferences = Preferences(File(app.filesDir, "preferences.json"))

    // One for every session's loader: two caches on one folder would corrupt it.
    private val posters by lazy { posterDiskCache(app) }

    public val sessions: Sessions = Sessions(account) { saved ->
        // One outbox per server, so progress kept for a library left behind never goes to another.
        val progress = File(app.filesDir, "progress/${saved.endpoint.fingerprint.lowercase(Locale.ROOT)}.json")
        LibrarySession(saved, account, preferences, finder, scope, progress, playing = { PlaybackService.hold(app, it) }) { api ->
            posterLoader(app, api, posters)
        }
    }

    public fun connectViewModels(): ViewModelProvider.Factory =
        ConnectViewModel.factory(account, ServerJoiner(finder, scope), finder, AndroidLocalNetwork(app), Build.MODEL)
}
