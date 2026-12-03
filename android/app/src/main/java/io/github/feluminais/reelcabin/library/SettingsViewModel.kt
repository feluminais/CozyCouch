package io.github.feluminais.reelcabin.library

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import io.github.feluminais.reelcabin.connect.Account
import io.github.feluminais.reelcabin.core.Outcome
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

/** [address] is the first the phone tries. Empty text until the saved connection has been read. */
public data class SettingsState(
    val player: PlayerChoice = PlayerChoice.BuiltIn,
    val serverName: String = "",
    val address: String = "",
    val accountName: String = "",
    val signingOut: Boolean = false,
)

public sealed interface SettingsEvent {
    /** The token and the saved connection are gone: Connect comes next. */
    public data object SignedOut : SettingsEvent

    /** App-private storage refused; the phone is still signed in. */
    public data object SignOutFailed : SettingsEvent

    /** The player choice couldn't be saved. */
    public data object NotSaved : SettingsEvent
}

/** Settings: the player choice, the server and account this phone is signed in to, and Sign out. */
public class SettingsViewModel(
    private val account: Account,
    private val preferences: Preferences,
    private val signOut: SignOut,
) : ViewModel() {
    private val _state = MutableStateFlow(SettingsState())
    public val state: StateFlow<SettingsState> = _state.asStateFlow()

    private val _events = MutableSharedFlow<SettingsEvent>(extraBufferCapacity = 1)
    public val events: SharedFlow<SettingsEvent> = _events.asSharedFlow()

    init {
        viewModelScope.launch {
            val player = (preferences.player() as? Outcome.Ok)?.value ?: PlayerChoice.BuiltIn
            val saved = (account.saved() as? Outcome.Ok)?.value
            _state.update {
                it.copy(
                    player = player,
                    serverName = saved?.endpoint?.serverName.orEmpty(),
                    address = saved?.endpoint?.addresses?.firstOrNull().orEmpty(),
                    accountName = saved?.accountName.orEmpty(),
                )
            }
        }
    }

    public fun onPlayerChosen(choice: PlayerChoice) {
        _state.update { it.copy(player = choice) }
        viewModelScope.launch {
            if (preferences.setPlayer(choice) is Outcome.Err) _events.tryEmit(SettingsEvent.NotSaved)
        }
    }

    public fun onSignOut() {
        if (_state.value.signingOut) return
        _state.update { it.copy(signingOut = true) }
        viewModelScope.launch {
            val event = if (signOut() is Outcome.Ok) SettingsEvent.SignedOut else SettingsEvent.SignOutFailed
            _state.update { it.copy(signingOut = false) }
            _events.tryEmit(event)
        }
    }

    public companion object {
        public fun factory(account: Account, preferences: Preferences, signOut: SignOut): ViewModelProvider.Factory =
            viewModelFactory { initializer { SettingsViewModel(account, preferences, signOut) } }
    }
}
