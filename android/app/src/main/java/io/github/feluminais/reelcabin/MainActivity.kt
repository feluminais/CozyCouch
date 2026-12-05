package io.github.feluminais.reelcabin

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.runtime.getValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.compose.viewModel
import io.github.feluminais.reelcabin.connect.ConnectStep
import io.github.feluminais.reelcabin.connect.ConnectViewModel
import io.github.feluminais.reelcabin.core.Log
import io.github.feluminais.reelcabin.ui.ConnectScreen
import io.github.feluminais.reelcabin.ui.DownloadAccess
import io.github.feluminais.reelcabin.ui.LibraryApp
import io.github.feluminais.reelcabin.ui.theme.ReelCabinTheme

public class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        // The tab bar draws to the bottom edge itself, so the system adds no scrim over it.
        window.isNavigationBarContrastEnforced = false
        val container = (application as ReelCabinApp).container
        setContent {
            val theme by container.theme.collectAsStateWithLifecycle()
            ReelCabinTheme(theme = theme) {
                val connect: ConnectViewModel = viewModel(factory = container.connectViewModels())
                val step by connect.step.collectAsStateWithLifecycle()
                if (step == ConnectStep.Connected) {
                    LibraryApp(
                        container.sessions,
                        DownloadAccess(container.notifications, container::contentUri),
                        shareLog = container::logShare,
                        onLeave = {
                            container.sessions.close()
                            connect.onLeft()
                        },
                    )
                } else {
                    ConnectScreen(connect)
                }
            }
        }
    }

    // In the log, so a connection lost while the phone was locked lines up with when it was.
    override fun onStart() {
        super.onStart()
        Log.d(TAG, "In front")
    }

    override fun onStop() {
        Log.d(TAG, "Behind")
        super.onStop()
    }

    private companion object {
        const val TAG = "App"
    }
}
