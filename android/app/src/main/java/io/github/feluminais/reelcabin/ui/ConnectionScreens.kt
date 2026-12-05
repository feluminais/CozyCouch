package io.github.feluminais.reelcabin.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.library.Frame
import io.github.feluminais.reelcabin.library.Lost
import io.github.feluminais.reelcabin.ui.connect.NoticeText
import io.github.feluminais.reelcabin.ui.connect.NoticeView
import io.github.feluminais.reelcabin.ui.theme.ReelCabinButton
import io.github.feluminais.reelcabin.ui.theme.ReelCabinMark
import io.github.feluminais.reelcabin.ui.theme.ReelCabinTextLink

/** In place of the pages while the connection waits on the viewer: what happened, and the way back to Connect. */
@Composable
internal fun CoveredScreen(
    covered: Frame.Covered,
    snackbars: SnackbarHostState,
    onRetry: () -> Unit,
    onSignOut: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Scaffold(modifier, containerColor = MaterialTheme.colorScheme.background, snackbarHost = { SnackbarHost(snackbars) }) { padding ->
        Column(
            Modifier
                .fillMaxSize()
                .padding(padding)
                .consumeWindowInsets(padding)
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 24.dp, vertical = 32.dp),
            verticalArrangement = Arrangement.spacedBy(24.dp),
        ) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                ReelCabinMark(size = 26.dp)
                Text(stringResource(R.string.app_name), style = MaterialTheme.typography.titleMedium)
            }
            NoticeView(lostText(covered.lost), isError = false)
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp, Alignment.End)) {
                if (covered.lost == Lost.SignedOut) {
                    ReelCabinButton(onClick = onSignOut) { Text(stringResource(R.string.connection_sign_in)) }
                } else {
                    ReelCabinTextLink(onClick = onSignOut) { Text(stringResource(R.string.settings_sign_out)) }
                    ReelCabinButton(onClick = onRetry, enabled = !covered.retrying) { Text(stringResource(R.string.library_retry)) }
                }
            }
        }
    }
}

@Composable
private fun lostText(lost: Lost): NoticeText = when (lost) {
    Lost.SignedOut -> NoticeText(stringResource(R.string.connection_signed_out))
    Lost.IdentityChanged -> NoticeText(
        stringResource(R.string.connect_identity_changed),
        listOf(stringResource(R.string.connect_step_new_invite)),
    )
    Lost.ServerBehind -> NoticeText(stringResource(R.string.connection_server_behind))
    Lost.PhoneBehind -> NoticeText(stringResource(R.string.connection_phone_behind))
}
