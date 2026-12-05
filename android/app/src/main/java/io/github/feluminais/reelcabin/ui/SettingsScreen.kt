package io.github.feluminais.reelcabin.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.FilterChip
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Switch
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
import io.github.feluminais.reelcabin.library.Gestures
import io.github.feluminais.reelcabin.library.PlaybackSettingsActions
import io.github.feluminais.reelcabin.library.PlayerChoice
import io.github.feluminais.reelcabin.library.SettingsState
import io.github.feluminais.reelcabin.ui.library.ConnectionStatus
import io.github.feluminais.reelcabin.ui.library.TabBar
import java.text.DecimalFormat

/**
 * Settings: the player choice, the player's gestures, the server and account this phone is signed in to, Sign out,
 * and Share log. Another player names the app it uses, picked from [SettingsState.picking].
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
    playback: PlaybackSettingsActions = PlaybackSettingsActions(),
    onShareLog: () -> Unit = {},
    status: ConnectionStatus? = null,
) {
    var confirming by rememberSaveable { mutableStateOf(false) }

    Scaffold(
        modifier,
        topBar = { TabBar(stringResource(R.string.tab_settings), status = status) },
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
                        detail = when (choice) {
                            PlayerChoice.BuiltIn -> stringResource(R.string.settings_player_built_in_detail)
                            PlayerChoice.AnotherPlayer -> state.anotherPlayer
                            PlayerChoice.Ask -> null
                        },
                        onClick = { onPlayerChange(choice) },
                    )
                }
            }
            Rule()
            if (state.player != PlayerChoice.AnotherPlayer) {
                Heading(stringResource(R.string.settings_track_defaults))
                TrackDefaults(state.tracks, playback)
                Rule()
            }
            PlaybackSection(state.gestures, playback)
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
            Rule()
            Heading(stringResource(R.string.settings_log))
            ActionRow(stringResource(R.string.settings_share_log), stringResource(R.string.settings_share_log_detail), onShareLog)
        }

        state.picking?.let { players ->
            PlayerPicker(players, builtIn = false, onPick = { it?.let(onAnotherPlayerPick) }, onDismiss = onPickerDismiss)
        }

        if (confirming) {
            SignOutDialog(
                state,
                onConfirm = {
                    confirming = false
                    onSignOut()
                },
                onDismiss = { confirming = false },
            )
        }
    }
}

/** Asks before signing out; with downloads on the phone, the question says they go too. */
@Composable
private fun SignOutDialog(state: SettingsState, onConfirm: () -> Unit, onDismiss: () -> Unit) {
    val question = if (state.hasDownloads) {
        stringResource(R.string.settings_sign_out_downloads_question)
    } else {
        stringResource(R.string.settings_sign_out_question, state.serverName)
    }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(question) },
        confirmButton = {
            TextButton(onClick = onConfirm) {
                Text(stringResource(if (state.hasDownloads) R.string.settings_sign_out_downloads else R.string.settings_sign_out))
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text(stringResource(R.string.settings_cancel)) }
        },
    )
}

/** [detail], under the choice: why to pick it, or the name of the app it uses. */
@Composable
private fun PlayerOption(choice: PlayerChoice, selected: Boolean, detail: String?, onClick: () -> Unit, modifier: Modifier = Modifier) {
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
            detail?.let { Text(it, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant) }
        }
    }
}

@Composable
private fun PlaybackSection(gestures: Gestures, actions: PlaybackSettingsActions, modifier: Modifier = Modifier) {
    Column(modifier) {
        Heading(stringResource(R.string.settings_playback))
        SkipChoice(gestures.skipSeconds, actions.onSkipChange)
        HoldSpeedChoice(gestures.holdSpeed, actions.onHoldSpeedChange)
        SwitchRow(stringResource(R.string.settings_swipes), checked = gestures.swipes, onChange = actions.onSwipesChange) {
            SwipeSketch(on = gestures.swipes, description = stringResource(R.string.settings_swipes_detail))
        }
        SwitchRow(
            stringResource(R.string.settings_horizontal_seek),
            checked = gestures.horizontalSeek,
            onChange = actions.onHorizontalSeekChange,
        ) {
            Text(
                stringResource(R.string.settings_horizontal_seek_detail),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
        SwitchRow(
            stringResource(R.string.settings_chapters),
            checked = gestures.chapters,
            onChange = actions.onChaptersChange,
        ) {
            Text(
                stringResource(R.string.settings_chapters_detail),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
        SwitchRow(
            stringResource(R.string.settings_volume_boost),
            checked = gestures.volumeBoost,
            onChange = actions.onVolumeBoostChange,
        ) {
            Text(
                stringResource(R.string.settings_volume_boost_detail),
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

/** "Double-tap skip" over one chip per length. */
@Composable
private fun SkipChoice(seconds: Int, onChange: (Int) -> Unit, modifier: Modifier = Modifier) {
    Column(modifier.padding(horizontal = 16.dp, vertical = 4.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text(stringResource(R.string.settings_skip), style = MaterialTheme.typography.bodyLarge)
        Row(Modifier.selectableGroup(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Gestures.SKIP_CHOICES.forEach { choice ->
                FilterChip(
                    selected = choice == seconds,
                    onClick = { onChange(choice) },
                    label = { Text(stringResource(R.string.settings_skip_seconds, choice)) },
                )
            }
        }
    }
}

/** "Hold-to-speed" over one chip per speed. */
@Composable
private fun HoldSpeedChoice(speed: Double, onChange: (Double) -> Unit, modifier: Modifier = Modifier) {
    val format = DecimalFormat("0.##")
    Column(modifier.padding(horizontal = 16.dp, vertical = 4.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Text(stringResource(R.string.settings_hold_speed), style = MaterialTheme.typography.bodyLarge)
        FlowRow(Modifier.selectableGroup(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Gestures.HOLD_SPEED_CHOICES.forEach { choice ->
                FilterChip(
                    selected = choice == speed,
                    onClick = { onChange(choice) },
                    label = { Text(stringResource(R.string.player_speed_value, format.format(choice))) },
                )
            }
        }
    }
}

/** A switch named by [title], with [content] under the name and the switch centred beside it. */
@Composable
private fun SwitchRow(
    title: String,
    checked: Boolean,
    onChange: (Boolean) -> Unit,
    modifier: Modifier = Modifier,
    content: @Composable () -> Unit = {},
) {
    Column(
        modifier
            .fillMaxWidth()
            .toggleable(value = checked, role = Role.Switch, onValueChange = onChange)
            .padding(horizontal = 16.dp, vertical = 12.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Text(title, style = MaterialTheme.typography.bodyLarge)
        Row(horizontalArrangement = Arrangement.spacedBy(16.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.weight(1f)) { content() }
            Switch(checked = checked, onCheckedChange = null)
        }
    }
}

/** A row that does [onClick], named by [title] with [detail] under it. */
@Composable
internal fun ActionRow(title: String, detail: String, onClick: () -> Unit, modifier: Modifier = Modifier) {
    TwoLines(
        title,
        detail,
        modifier
            .fillMaxWidth()
            .clickable(onClick = onClick)
            .padding(horizontal = 16.dp, vertical = 12.dp),
    )
}

@Composable
private fun TwoLines(title: String, detail: String, modifier: Modifier = Modifier) {
    Column(modifier) {
        Text(title, style = MaterialTheme.typography.bodyLarge)
        Text(detail, style = MaterialTheme.typography.bodyMedium, color = MaterialTheme.colorScheme.onSurfaceVariant)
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
