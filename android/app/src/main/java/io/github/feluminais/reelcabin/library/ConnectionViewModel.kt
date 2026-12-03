package io.github.feluminais.reelcabin.library

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.ConnectionMonitor
import io.github.feluminais.reelcabin.net.ConnectionState
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch

/** A line over the pages while the link is down; they stay usable underneath. */
public enum class Banner { Unreachable, Connecting }

/** Why the pages are replaced, each with what the viewer can do. */
public enum class Lost { SignedOut, IdentityChanged, ServerBehind, PhoneBehind }

public sealed interface Frame {
    public data class Pages(val banner: Banner?) : Frame

    /** [retrying]: a retry is on its way, and the screen stays until it is answered. */
    public data class Covered(val lost: Lost, val retrying: Boolean) : Frame

    /** Signed out on this phone, from any screen: Connect comes next. */
    public data object Left : Frame
}

public sealed interface ConnectionEvent {
    /** App-private storage refused, so the phone is still signed in. */
    public data object SignOutFailed : ConnectionEvent
}

/** What the connection lets the library screens show, and the ways out of a connection that holds. */
public class ConnectionViewModel(private val monitor: ConnectionMonitor, private val signOut: SignOut) : ViewModel() {
    private val _frame = MutableStateFlow<Frame>(Frame.Pages(banner = null))
    public val frame: StateFlow<Frame> = _frame.asStateFlow()

    private val _events = MutableSharedFlow<ConnectionEvent>(extraBufferCapacity = 1)
    public val events: SharedFlow<ConnectionEvent> = _events.asSharedFlow()

    private var leaving = false

    init {
        viewModelScope.launch {
            combine(monitor.state, monitor.serverVersion, signOut.progress, ::Triple).collect { (state, version, progress) ->
                _frame.value = frameAfter(_frame.value, state, version, progress)
            }
        }
    }

    public fun onRetry() {
        monitor.retry()
    }

    public fun onSignOut() {
        if (leaving) return
        leaving = true
        viewModelScope.launch {
            // Success shows as Frame.Left, which outlives any screen.
            if (signOut() is Outcome.Err) _events.tryEmit(ConnectionEvent.SignOutFailed)
            leaving = false
        }
    }

    public companion object {
        public fun factory(monitor: ConnectionMonitor, signOut: SignOut): ViewModelProvider.Factory = viewModelFactory {
            initializer { ConnectionViewModel(monitor, signOut) }
        }
    }
}

/**
 * The frame for [state], given the one before. A state that waits for the viewer replaces the pages, and stays through
 * a retry until the next state arrives; a link that is down puts a banner over them.
 *
 * While this phone signs out, the frame stays as it was: the server ends the session as it takes the sign-out, and its
 * signed-out event can arrive before its answer. Once signed out, nothing else counts.
 *
 * Keep in step with ConnectionPanelViewModel.Sync in ConnectionPanelViewModel.cs: which states cover the pages, and
 * that a cover lasts through a retry.
 */
internal fun frameAfter(
    previous: Frame,
    state: ConnectionState,
    serverVersion: Int?,
    signOut: SignOutProgress = SignOutProgress.SignedIn,
): Frame = when {
    signOut == SignOutProgress.SignedOut -> Frame.Left
    signOut == SignOutProgress.SigningOut || previous == Frame.Left -> previous
    else -> frameFor(previous, state, serverVersion)
}

private fun frameFor(previous: Frame, state: ConnectionState, serverVersion: Int?): Frame = when (state) {
    ConnectionState.Connected -> Frame.Pages(banner = null)
    ConnectionState.Unreachable -> Frame.Pages(Banner.Unreachable)
    ConnectionState.Connecting -> when (previous) {
        is Frame.Covered -> previous.copy(retrying = true)
        is Frame.Pages -> Frame.Pages(if (previous.banner == null) null else Banner.Connecting)
        Frame.Left -> previous
    }
    ConnectionState.SignedOut -> Frame.Covered(Lost.SignedOut, retrying = false)
    ConnectionState.IdentityChanged -> Frame.Covered(Lost.IdentityChanged, retrying = false)
    ConnectionState.VersionMismatch -> {
        val behind = if (serverVersion != null && serverVersion < ConnectionMonitor.API_VERSION) Lost.ServerBehind else Lost.PhoneBehind
        Frame.Covered(behind, retrying = false)
    }
}
