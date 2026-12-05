package io.github.feluminais.reelcabin.ui

import android.content.ActivityNotFoundException
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.DialogProperties
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.external.ExternalEvent
import io.github.feluminais.reelcabin.external.ExternalPlaybackViewModel
import io.github.feluminais.reelcabin.external.ExternalPlayer
import io.github.feluminais.reelcabin.external.ExternalPlayers
import io.github.feluminais.reelcabin.ui.player.problemText
import io.github.feluminais.reelcabin.ui.theme.ReelCabinTextLink
import kotlinx.coroutines.launch

/**
 * Hands files to other players for the whole library: starts the player the view model names and gives it the
 * answer, and shows the picker, "Did you finish?" and what went wrong. It stays composed while any page shows, so an
 * answer that comes after the activity was made anew still finds it.
 *
 * @param onPlayHere the built-in player was chosen.
 * @param onHandedOver another player is about to start: the built-in one, if it is open, closes.
 */
@Composable
internal fun ExternalPlayback(
    external: ExternalPlaybackViewModel,
    players: ExternalPlayers,
    snackbars: SnackbarHostState,
    onPlayHere: (titleId: Int, fileId: Int) -> Unit,
    onHandedOver: () -> Unit,
) {
    val state by external.state.collectAsStateWithLifecycle()
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        external.onReturned(it.resultCode, it.data)
    }
    val resources = LocalResources.current
    val playHere by rememberUpdatedState(onPlayHere)
    val handedOver by rememberUpdatedState(onHandedOver)
    LaunchedEffect(external) {
        external.events.collect { event ->
            when (event) {
                is ExternalEvent.PlayHere -> playHere(event.titleId, event.fileId)
                is ExternalEvent.Start -> {
                    handedOver()
                    try {
                        launcher.launch(players.intentFor(event.player, event.url, event.title, event.startS, event.subtitleUrls))
                    } catch (_: ActivityNotFoundException) {
                        external.onNotOpened()
                    } catch (_: SecurityException) {
                        // The player's activity isn't exported, or needs a permission this app lacks.
                        external.onNotOpened()
                    }
                }
                is ExternalEvent.Problem -> {
                    val text = resources.getString(problemText(event.problem).first)
                    launch { snackbars.showSnackbar(text) }
                }
                is ExternalEvent.NotOpened -> {
                    val text = resources.getString(R.string.external_not_opened, event.label)
                    launch { snackbars.showSnackbar(text) }
                }
            }
        }
    }

    state.picker?.let { pick ->
        PlayerPicker(pick.players, pick.builtIn, onPick = external::onPicked, onDismiss = external::onPickerDismissed)
    }
    state.asking?.let { name -> FinishedQuestion(name, onAnswer = external::onFinishedAnswered) }
}

/**
 * The players to choose from, the built-in one first when [builtIn] is set ([onPick] gets null for it). With nothing to
 * list, it says to install a player.
 */
@Composable
internal fun PlayerPicker(
    players: List<ExternalPlayer>,
    builtIn: Boolean,
    onPick: (ExternalPlayer?) -> Unit,
    onDismiss: () -> Unit,
    modifier: Modifier = Modifier,
) {
    if (players.isEmpty() && !builtIn) {
        AlertDialog(
            onDismissRequest = onDismiss,
            modifier = modifier,
            shape = MaterialTheme.shapes.large,
            containerColor = MaterialTheme.colorScheme.surfaceContainer,
            title = { Text(stringResource(R.string.external_none_title), style = MaterialTheme.typography.titleMedium) },
            text = { Text(stringResource(R.string.external_none_step)) },
            confirmButton = { ReelCabinTextLink(onClick = onDismiss) { Text(stringResource(R.string.external_close)) } },
        )
        return
    }
    AlertDialog(
        onDismissRequest = onDismiss,
        modifier = modifier,
        shape = MaterialTheme.shapes.large,
        containerColor = MaterialTheme.colorScheme.surfaceContainer,
        title = { Text(stringResource(R.string.external_pick_title), style = MaterialTheme.typography.titleMedium) },
        text = {
            Column(Modifier.verticalScroll(rememberScrollState())) {
                if (builtIn) PickerRow(stringResource(R.string.external_built_in), onClick = { onPick(null) })
                players.forEach { player -> PickerRow(player.label, onClick = { onPick(player) }) }
            }
        },
        confirmButton = {},
        dismissButton = { ReelCabinTextLink(onClick = onDismiss) { Text(stringResource(R.string.external_cancel)) } },
    )
}

@Composable
private fun PickerRow(label: String, onClick: () -> Unit, modifier: Modifier = Modifier) {
    Text(
        label,
        style = MaterialTheme.typography.bodyLarge,
        modifier = modifier
            .fillMaxWidth()
            .clickable(role = Role.Button, onClick = onClick)
            .padding(vertical = 14.dp),
    )
}

/**
 * Asked when [playerName] closed without saying where the viewer stopped. Only Yes or No closes it: a Back or a tap
 * beside it, such as one left over from closing the other player, would answer for the viewer.
 */
@Composable
private fun FinishedQuestion(playerName: String, onAnswer: (Boolean) -> Unit, modifier: Modifier = Modifier) {
    AlertDialog(
        onDismissRequest = {},
        modifier = modifier,
        shape = MaterialTheme.shapes.large,
        containerColor = MaterialTheme.colorScheme.surfaceContainer,
        properties = DialogProperties(dismissOnBackPress = false, dismissOnClickOutside = false),
        title = { Text(stringResource(R.string.external_finished_title), style = MaterialTheme.typography.titleMedium) },
        text = { Text(stringResource(R.string.external_finished_text, playerName)) },
        confirmButton = { ReelCabinTextLink(onClick = { onAnswer(true) }) { Text(stringResource(R.string.external_yes)) } },
        dismissButton = { ReelCabinTextLink(onClick = { onAnswer(false) }) { Text(stringResource(R.string.external_no)) } },
    )
}
