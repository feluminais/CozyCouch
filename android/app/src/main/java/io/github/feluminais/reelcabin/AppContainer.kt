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
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import java.io.File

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

    public fun connectViewModels(): ViewModelProvider.Factory =
        ConnectViewModel.factory(account, ServerJoiner(finder, scope), finder, AndroidLocalNetwork(app), Build.MODEL)
}
