package io.github.feluminais.reelcabin.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.library.Banner
import io.github.feluminais.reelcabin.library.Frame
import io.github.feluminais.reelcabin.library.Lost
import io.github.feluminais.reelcabin.ui.connect.NoticeText
import io.github.feluminais.reelcabin.ui.connect.NoticeView

/**
 * The line over the pages while [serverName] can't be reached. [overNavigationBar]: nothing below it keeps it clear of
 * the system's navigation bar, so it does.
 */
@Composable
internal fun ConnectionBanner(
    banner: Banner,
    serverName: String,
    overNavigationBar: Boolean,
    onRetry: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Surface(
        modifier
            .fillMaxWidth()
            .semantics { liveRegion = LiveRegionMode.Polite },
        color = MaterialTheme.colorScheme.secondaryContainer,
    ) {
        Row(
            Modifier
                .then(if (overNavigationBar) Modifier.windowInsetsPadding(WindowInsets.navigationBars) else Modifier)
                .padding(start = 16.dp, end = 8.dp, top = 8.dp, bottom = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            when (banner) {
                Banner.Unreachable -> {
                    Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                        Text(stringResource(R.string.connect_unreachable, serverName), style = MaterialTheme.typography.titleSmall)
                        Text(stringResource(R.string.connect_unreachable_step), style = MaterialTheme.typography.bodySmall)
                    }
                    TextButton(onClick = onRetry) { Text(stringResource(R.string.library_retry)) }
                }
                Banner.Connecting -> Text(
                    stringResource(R.string.connection_connecting, serverName),
                    style = MaterialTheme.typography.titleSmall,
                    modifier = Modifier.padding(vertical = 12.dp),
                )
            }
        }
    }
}

/** In place of the pages while the connection waits on the viewer: what happened, and the way back to Connect. */
@Composable
internal fun CoveredScreen(
    covered: Frame.Covered,
    snackbars: SnackbarHostState,
    onRetry: () -> Unit,
    onSignOut: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Scaffold(modifier, snackbarHost = { SnackbarHost(snackbars) }) { padding ->
        Column(
            Modifier
                .fillMaxSize()
                .padding(padding)
                .consumeWindowInsets(padding)
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 24.dp, vertical = 32.dp),
            verticalArrangement = Arrangement.spacedBy(24.dp),
        ) {
            NoticeView(lostText(covered.lost), isError = false)
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp, Alignment.End)) {
                if (covered.lost == Lost.SignedOut) {
                    Button(onClick = onSignOut) { Text(stringResource(R.string.connection_sign_in)) }
                } else {
                    TextButton(onClick = onSignOut) { Text(stringResource(R.string.settings_sign_out)) }
                    Button(onClick = onRetry, enabled = !covered.retrying) { Text(stringResource(R.string.library_retry)) }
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
