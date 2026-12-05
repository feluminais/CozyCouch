package io.github.feluminais.reelcabin.ui.connect

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.QrCodeScanner
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.connect.FoundServer
import io.github.feluminais.reelcabin.connect.Nearby
import io.github.feluminais.reelcabin.ui.theme.ReelCabinIcons
import io.github.feluminais.reelcabin.ui.theme.ReelCabinTextLink
import io.github.feluminais.reelcabin.ui.theme.reelCabinFieldColors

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
    Column(modifier, verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            Text(stringResource(R.string.connect_nearby), style = MaterialTheme.typography.titleMedium)
            Spacer(Modifier.weight(1f))
            if (nearby is Nearby.Found || nearby == Nearby.NothingFound) {
                ReelCabinTextLink(
                    onClick = onSearch,
                    enabled = enabled,
                    contentPadding = PaddingValues(horizontal = 8.dp, vertical = 4.dp),
                ) {
                    Text(stringResource(R.string.connect_search_again), style = MaterialTheme.typography.labelLarge)
                }
            }
        }
        when (nearby) {
            Nearby.Searching -> Row(
                Modifier.padding(vertical = 6.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                CircularProgressIndicator(Modifier.size(18.dp), strokeWidth = 2.dp, color = MaterialTheme.colorScheme.primary)
                Text(
                    stringResource(R.string.connect_searching),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
            }
            is Nearby.Found -> {
                Text(
                    stringResource(R.string.connect_nearby_note),
                    style = MaterialTheme.typography.bodyMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                )
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    nearby.servers.forEach { server -> ServerRow(server, enabled, onPick) }
                }
            }
            Nearby.NothingFound -> NoticeView(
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
            Nearby.Refused -> {
                NoticeView(
                    NoticeText(stringResource(R.string.connect_refused), listOf(stringResource(R.string.connect_refused_step))),
                    isError = false,
                )
                ReelCabinTextLink(onClick = onOpenSettings, contentPadding = PaddingValues(horizontal = 0.dp, vertical = 4.dp)) {
                    Text(stringResource(R.string.connect_open_settings))
                }
            }
        }
    }
}

@Composable
private fun ServerRow(server: FoundServer, enabled: Boolean, onPick: (FoundServer) -> Unit, modifier: Modifier = Modifier) {
    val colors = MaterialTheme.colorScheme
    val shape = MaterialTheme.shapes.medium
    Row(
        modifier
            .fillMaxWidth()
            .clip(shape)
            .background(colors.surfaceContainer)
            .border(1.dp, colors.outlineVariant, shape)
            .clickable(enabled = enabled, role = Role.Button) { onPick(server) }
            .padding(horizontal = 16.dp, vertical = 12.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
            Text(server.name.orEmpty(), style = MaterialTheme.typography.titleSmall, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(
                server.address,
                style = MaterialTheme.typography.bodySmall,
                color = colors.onSurfaceVariant,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
        }
        Icon(ReelCabinIcons.ChevronRight, contentDescription = null, tint = colors.onSurfaceVariant, modifier = Modifier.size(18.dp))
    }
}

/** The invite, scanned from the PC's screen or pasted as text, which works wherever the server is. */
@Composable
internal fun InviteSection(
    invite: String,
    enabled: Boolean,
    onInviteChange: (String) -> Unit,
    onScan: () -> Unit,
    onSubmit: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = MaterialTheme.colorScheme
    val tileShape = MaterialTheme.shapes.medium
    Column(modifier, verticalArrangement = Arrangement.spacedBy(12.dp)) {
        Text(stringResource(R.string.connect_invite), style = MaterialTheme.typography.titleMedium)
        Row(
            Modifier
                .fillMaxWidth()
                .clip(tileShape)
                .background(colors.surfaceContainer)
                .border(1.dp, colors.outlineVariant, tileShape)
                .clickable(enabled = enabled, role = Role.Button, onClick = onScan)
                .padding(horizontal = 14.dp, vertical = 12.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(14.dp),
        ) {
            Box(
                Modifier
                    .size(40.dp)
                    .clip(RoundedCornerShape(8.dp))
                    .background(colors.surfaceContainerHighest),
                contentAlignment = Alignment.Center,
            ) {
                Icon(Icons.Outlined.QrCodeScanner, contentDescription = null, tint = colors.tertiary, modifier = Modifier.size(22.dp))
            }
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Text(stringResource(R.string.connect_scan_invite), style = MaterialTheme.typography.titleSmall)
                Text(
                    stringResource(R.string.connect_scan_hint),
                    style = MaterialTheme.typography.bodySmall,
                    color = colors.onSurfaceVariant,
                )
            }
            Icon(ReelCabinIcons.ChevronRight, contentDescription = null, tint = colors.onSurfaceVariant, modifier = Modifier.size(18.dp))
        }
        OutlinedTextField(
            value = invite,
            onValueChange = onInviteChange,
            enabled = enabled,
            shape = MaterialTheme.shapes.small,
            colors = reelCabinFieldColors(),
            textStyle = MaterialTheme.typography.bodyMedium.copy(fontFamily = FontFamily.Monospace),
            label = { Text(stringResource(R.string.connect_invite_field)) },
            placeholder = { Text(stringResource(R.string.connect_invite_placeholder), fontFamily = FontFamily.Monospace) },
            minLines = 2,
            maxLines = 4,
            keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
            keyboardActions = KeyboardActions(onDone = { onSubmit() }),
            modifier = Modifier.fillMaxWidth(),
        )
    }
}
