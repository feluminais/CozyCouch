package io.github.feluminais.reelcabin.ui.connect

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.QrCodeScanner
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.ListItem
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.connect.FoundServer
import io.github.feluminais.reelcabin.connect.Nearby

/** The servers on this network that wait for a new device, or what stands in the way of the list. */
@Composable
internal fun NearbySection(
    nearby: Nearby,
    enabled: Boolean,
    onPick: (FoundServer) -> Unit,
    onSearch: () -> Unit,
    onOpenSettings: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Column(modifier, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Text(stringResource(R.string.connect_nearby), style = MaterialTheme.typography.titleMedium)
        when (nearby) {
            Nearby.Searching -> Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                CircularProgressIndicator(Modifier.size(20.dp), strokeWidth = 2.dp)
                Text(stringResource(R.string.connect_searching), style = MaterialTheme.typography.bodyMedium)
            }
            is Nearby.Found -> {
                Text(
                    stringResource(R.string.connect_nearby_note),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
                nearby.servers.forEach { server ->
                    ServerRow(server, enabled, onPick)
                }
                TextButton(onClick = onSearch, enabled = enabled) { Text(stringResource(R.string.connect_search_again)) }
            }
            Nearby.NothingFound -> {
                NoticeView(
                    NoticeText(
                        stringResource(R.string.connect_nothing_found),
                        listOf(
                            stringResource(R.string.connect_nearby_note),
                            stringResource(R.string.connect_step_same_network),
                            stringResource(R.string.connect_nothing_found_step_firewall),
                        ),
                        stringResource(R.string.connect_nothing_found_why),
                    ),
                    isError = false,
                )
                TextButton(onClick = onSearch, enabled = enabled) { Text(stringResource(R.string.connect_search_again)) }
            }
            Nearby.Refused -> {
                NoticeView(
                    NoticeText(stringResource(R.string.connect_refused), listOf(stringResource(R.string.connect_refused_step))),
                    isError = false,
                )
                TextButton(onClick = onOpenSettings) { Text(stringResource(R.string.connect_open_settings)) }
            }
        }
    }
}

@Composable
private fun ServerRow(server: FoundServer, enabled: Boolean, onPick: (FoundServer) -> Unit, modifier: Modifier = Modifier) {
    ListItem(
        headlineContent = { Text(server.name.orEmpty()) },
        modifier = modifier.fillMaxWidth().clickable(enabled = enabled) { onPick(server) },
    )
}

/** The invite, pasted or scanned from the PC's screen, which works wherever the server is. */
@Composable
internal fun InviteSection(
    invite: String,
    enabled: Boolean,
    onInviteChange: (String) -> Unit,
    onScan: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Column(modifier, verticalArrangement = Arrangement.spacedBy(8.dp)) {
        Text(stringResource(R.string.connect_invite), style = MaterialTheme.typography.titleMedium)
        OutlinedTextField(
            value = invite,
            onValueChange = onInviteChange,
            enabled = enabled,
            label = { Text(stringResource(R.string.connect_invite_field)) },
            minLines = 2,
            maxLines = 4,
            modifier = Modifier.fillMaxWidth(),
        )
        OutlinedButton(onClick = onScan, enabled = enabled) {
            Icon(Icons.Outlined.QrCodeScanner, contentDescription = null, modifier = Modifier.size(ButtonDefaults.IconSize))
            Spacer(Modifier.width(ButtonDefaults.IconSpacing))
            Text(stringResource(R.string.connect_scan_invite))
        }
    }
}
