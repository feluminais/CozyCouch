package io.github.feluminais.reelcabin.ui

import androidx.compose.material3.SnackbarHostState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.tooling.preview.Preview
import io.github.feluminais.reelcabin.connect.ConnectHandoff
import io.github.feluminais.reelcabin.connect.ConnectStep
import io.github.feluminais.reelcabin.connect.Form
import io.github.feluminais.reelcabin.connect.FoundServer
import io.github.feluminais.reelcabin.connect.HandoffPhase
import io.github.feluminais.reelcabin.connect.Nearby
import io.github.feluminais.reelcabin.library.AppTheme
import io.github.feluminais.reelcabin.library.SettingsState
import io.github.feluminais.reelcabin.ui.theme.ReelCabinTheme

@Preview(showBackground = true, widthDp = 390, heightDp = 844)
@Composable
internal fun ConnectStartDarkPreview() {
    ReelCabinTheme(theme = AppTheme.Dark) {
        ConnectContent(
            state = ConnectUiState(
                step = ConnectStep.Start,
                nearby = Nearby.NothingFound,
                form = Form(),
                busy = false,
                notice = null,
                serverName = null,
                handoff = null,
            ),
            callbacks = ConnectCallbacks(),
        )
    }
}

@Preview(showBackground = true, widthDp = 390, heightDp = 844)
@Composable
internal fun ConnectStartPurpleHazePreview() {
    ReelCabinTheme(theme = AppTheme.PurpleHaze) {
        ConnectContent(
            state = ConnectUiState(
                step = ConnectStep.Start,
                nearby = Nearby.Found(listOf(FoundServer("192.168.1.20:47880", "fp", "Living room PC", 1))),
                form = Form(),
                busy = false,
                notice = null,
                serverName = null,
                handoff = null,
            ),
            callbacks = ConnectCallbacks(),
        )
    }
}

@Preview(showBackground = true, widthDp = 390, heightDp = 844)
@Composable
internal fun ConnectHandoffPreview() {
    ReelCabinTheme(theme = AppTheme.PurpleHaze) {
        ConnectContent(
            state = ConnectUiState(
                step = ConnectStep.Start,
                nearby = Nearby.NothingFound,
                form = Form(),
                busy = true,
                notice = null,
                serverName = "Living room PC",
                handoff = ConnectHandoff("Living room PC", fromQrScan = true, phase = HandoffPhase.Accepted),
            ),
            callbacks = ConnectCallbacks(),
        )
    }
}

@Preview(showBackground = true, widthDp = 390, heightDp = 844)
@Composable
internal fun ConnectPasswordPreview() {
    ReelCabinTheme(theme = AppTheme.PurpleHaze) {
        ConnectContent(
            state = ConnectUiState(
                step = ConnectStep.KnownPassword,
                nearby = Nearby.NothingFound,
                form = Form(password = "secret12345"),
                busy = false,
                notice = null,
                serverName = "Living room PC",
                handoff = null,
            ),
            callbacks = ConnectCallbacks(),
        )
    }
}

@Preview(showBackground = true, widthDp = 390, heightDp = 844)
@Composable
internal fun SettingsPurpleHazePreview() {
    ReelCabinTheme(theme = AppTheme.PurpleHaze) {
        SettingsScreen(
            state = SettingsState(
                theme = AppTheme.PurpleHaze,
                serverName = "Living room PC",
                address = "192.168.1.20:47880",
                accountName = "Anna",
            ),
            snackbars = remember { SnackbarHostState() },
            onPlayerChange = {},
            onAnotherPlayerPick = {},
            onPickerDismiss = {},
            onSignOut = {},
        )
    }
}

@Preview(showBackground = true, widthDp = 390, heightDp = 120)
@Composable
internal fun BottomTabsStarPlatinumPreview() {
    ReelCabinTheme(theme = AppTheme.StarPlatinum) {
        BottomTabs(current = Tab.Home, onPick = {})
    }
}
