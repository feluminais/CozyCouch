package io.github.feluminais.reelcabin.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.external.ExternalPlayer
import io.github.feluminais.reelcabin.library.PlayerChoice
import io.github.feluminais.reelcabin.library.SettingsState
import io.github.feluminais.reelcabin.ui.library.TabBar

/**
 * Settings: the player choice, the server and account this phone is signed in to, and Sign out. Another player names the
 * app it uses, picked from [SettingsState.picking].
 */
@Composable
public fun SettingsScreen(
    state: SettingsState,
    snackbars: SnackbarHostState,
    onPlayerChange: (PlayerChoice) -> Unit,
    onAnotherPlayerPick: (ExternalPlayer) -> Unit,
    onPickerDismiss: () -> Unit,
    onSignOut: () -> Unit,
    modifier: Modifier = Modifier,
) {
    var confirming by rememberSaveable { mutableStateOf(false) }

    Scaffold(
        modifier,
        topBar = { TabBar(stringResource(R.string.tab_settings)) },
        snackbarHost = { SnackbarHost(snackbars) },
    ) { padding ->
        Column(
            Modifier
                .fillMaxSize()
                .padding(padding)
                .consumeWindowInsets(padding)
                .verticalScroll(rememberScrollState())
                .padding(vertical = 8.dp),
        ) {
            Heading(stringResource(R.string.settings_player))
            Column(Modifier.selectableGroup()) {
                PlayerChoice.entries.forEach { choice ->
                    PlayerOption(
                        choice,
                        selected = choice == state.player,
                        app = state.anotherPlayer.takeIf { choice == PlayerChoice.AnotherPlayer },
                        onClick = { onPlayerChange(choice) },
                    )
                }
            }
            Rule()
            Heading(stringResource(R.string.settings_server))
            Line(state.serverName)
            Line(state.address, secondary = true)
            Rule()
            Heading(stringResource(R.string.settings_account))
            Line(state.accountName)
            Button(
                onClick = { confirming = true },
                enabled = !state.signingOut,
                modifier = Modifier.padding(horizontal = 16.dp, vertical = 12.dp),
            ) {
                Text(stringResource(R.string.settings_sign_out))
            }
        }

        state.picking?.let { players ->
            PlayerPicker(players, builtIn = false, onPick = { it?.let(onAnotherPlayerPick) }, onDismiss = onPickerDismiss)
        }

        if (confirming) {
            // With downloads on the phone, the question says they go too.
            val question = if (state.hasDownloads) {
                stringResource(R.string.settings_sign_out_downloads_question)
            } else {
                stringResource(R.string.settings_sign_out_question, state.serverName)
            }
            AlertDialog(
                onDismissRequest = { confirming = false },
                title = { Text(question) },
                confirmButton = {
                    TextButton(
                        onClick = {
                            confirming = false
                            onSignOut()
                        },
                    ) {
                        Text(stringResource(if (state.hasDownloads) R.string.settings_sign_out_downloads else R.string.settings_sign_out))
                    }
                },
                dismissButton = {
                    TextButton(onClick = { confirming = false }) { Text(stringResource(R.string.settings_cancel)) }
                },
            )
        }
    }
}

/** [app]: the name of the app the choice uses, shown under it. */
@Composable
private fun PlayerOption(choice: PlayerChoice, selected: Boolean, app: String?, onClick: () -> Unit, modifier: Modifier = Modifier) {
    val label = when (choice) {
        PlayerChoice.BuiltIn -> R.string.settings_player_built_in
        PlayerChoice.AnotherPlayer -> R.string.settings_player_another
        PlayerChoice.Ask -> R.string.settings_player_ask
    }
    Row(
        modifier
            .fillMaxWidth()
            .selectable(selected = selected, role = Role.RadioButton, onClick = onClick)
            .padding(horizontal = 16.dp, vertical = 4.dp),
        horizontalArrangement = Arrangement.spacedBy(16.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        RadioButton(selected = selected, onClick = null)
        Column {
            Text(stringResource(label), style = MaterialTheme.typography.bodyLarge)
            app?.let { Text(it, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant) }
        }
    }
}

@Composable
private fun Heading(text: String, modifier: Modifier = Modifier) {
    Text(
        text,
        style = MaterialTheme.typography.titleSmall,
        color = MaterialTheme.colorScheme.primary,
        modifier = modifier.padding(start = 16.dp, end = 16.dp, top = 16.dp, bottom = 8.dp),
    )
}

@Composable
private fun Line(text: String, modifier: Modifier = Modifier, secondary: Boolean = false) {
    Text(
        text,
        style = if (secondary) MaterialTheme.typography.bodyMedium else MaterialTheme.typography.bodyLarge,
        color = if (secondary) MaterialTheme.colorScheme.onSurfaceVariant else MaterialTheme.colorScheme.onSurface,
        modifier = modifier.padding(horizontal = 16.dp, vertical = 2.dp),
    )
}

@Composable
private fun Rule(modifier: Modifier = Modifier) {
    HorizontalDivider(modifier.padding(top = 16.dp))
}
