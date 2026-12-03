package io.github.feluminais.reelcabin.library

import androidx.lifecycle.ViewModelStore
import androidx.lifecycle.ViewModelStoreOwner
import coil3.ImageLoader
import io.github.feluminais.reelcabin.connect.Account
import io.github.feluminais.reelcabin.connect.SavedConnection
import io.github.feluminais.reelcabin.connect.ServerFinder
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.Api
import io.github.feluminais.reelcabin.net.ConnectionMonitor
import io.github.feluminais.reelcabin.net.ServerLocator
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock

/**
 * Everything that talks to the joined server, for as long as the phone stays signed in to it. Its view models live in
 * its own store, so closing it ends them along with its connection.
 *
 * @param parent the app's scope; the session runs in a child of it.
 * @param images makes the poster loader for this session's [Api].
 */
public class LibrarySession(
    public val connection: SavedConnection,
    public val account: Account,
    public val preferences: Preferences,
    finder: ServerFinder,
    parent: CoroutineScope,
    images: (Api) -> ImageLoader,
) : ViewModelStoreOwner {
    private val scope = CoroutineScope(parent.coroutineContext + SupervisorJob(parent.coroutineContext[Job]))
    private val fingerprint = connection.endpoint.fingerprint

    public val api: Api = Api(
        connection.endpoint,
        account::token,
        ServerLocator(finder, fingerprint, scope, reached = { account.remember(fingerprint, it) }),
    )
    public val monitor: ConnectionMonitor = ConnectionMonitor(api)
    public val library: LibraryRepository = LibraryRepository(api, monitor, scope)
    public val signOut: SignOut = SignOut(api, monitor, account, scope)

    // Made when a poster is first shown.
    private val loader = lazy { images(api) }
    public val images: ImageLoader by loader

    override val viewModelStore: ViewModelStore = ViewModelStore()

    /** The monitor's watch, which ends once this phone has signed out here: nothing it hears can matter after. */
    internal val watching: Job = scope.launch { monitor.run() }

    init {
        scope.launch {
            signOut.progress.first { it == SignOutProgress.SignedOut }
            watching.cancel()
        }
    }

    /** On the main thread: its view models end there. */
    public fun close() {
        viewModelStore.clear()
        scope.cancel()
        if (loader.isInitialized()) loader.value.shutdown()
    }
}

/** The one open [LibrarySession], made from the saved connection when first asked for. On the main thread only. */
public class Sessions(private val account: Account, private val open: (SavedConnection) -> LibrarySession) {
    private val gate = Mutex()
    private var current: LibrarySession? = null

    // Counts closes, so a session asked for before one and read after it isn't opened.
    private var closes = 0

    /** The open session, or null when no connection is saved: the phone has signed out. */
    public suspend fun current(): LibrarySession? = gate.withLock {
        current?.let { return it }
        val asked = closes
        val saved = (account.saved() as? Outcome.Ok)?.value ?: return null
        if (asked != closes) return null
        open(saved).also { current = it }
    }

    /** Ends the open session, before Connect. */
    public fun close() {
        closes++
        current?.close()
        current = null
    }
}
