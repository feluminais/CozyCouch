package io.github.feluminais.reelcabin.ui.player

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.player.PlayerProblem
import io.github.feluminais.reelcabin.ui.theme.ReelCabinMark
import io.github.feluminais.reelcabin.ui.theme.ReelCabinSecondaryButton

/** Why the player closed, what to do about it when anything helps, and the way back. */
@Composable
internal fun PlayerProblemPage(problem: PlayerProblem, onBack: () -> Unit, modifier: Modifier = Modifier) {
    val (title, step) = problemText(problem)
    Surface(modifier.fillMaxSize(), color = MaterialTheme.colorScheme.background) {
        Column(
            Modifier
                .safeDrawingPadding()
                .padding(24.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp, Alignment.CenterVertically),
            horizontalAlignment = Alignment.CenterHorizontally,
        ) {
            ReelCabinMark(size = 32.dp)
            Text(stringResource(title), style = MaterialTheme.typography.titleMedium, textAlign = TextAlign.Center)
            if (step != null) {
                Text(
                    stringResource(step),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    textAlign = TextAlign.Center,
                )
            }
            ReelCabinSecondaryButton(onClick = onBack) { Text(stringResource(R.string.library_back)) }
        }
    }
}

/** The title and, when one helps, the step. */
internal fun problemText(problem: PlayerProblem): Pair<Int, Int?> = when (problem) {
    PlayerProblem.Stopped -> R.string.player_stopped to R.string.player_stopped_step
    PlayerProblem.Gone -> R.string.player_gone to null
    PlayerProblem.DriveOff -> R.string.player_drive_off to R.string.player_drive_off_step
    PlayerProblem.TooMany -> R.string.player_too_many to R.string.player_too_many_step
    PlayerProblem.Unreachable -> R.string.player_unreachable to R.string.player_unreachable_step
    PlayerProblem.NotShared -> R.string.player_not_shared to null
    PlayerProblem.SignedOut -> R.string.connection_signed_out to null
    PlayerProblem.CantPlay -> R.string.player_cant_play to R.string.player_cant_play_step
    PlayerProblem.NoPlayer -> R.string.player_no_player to R.string.player_no_player_step
}
