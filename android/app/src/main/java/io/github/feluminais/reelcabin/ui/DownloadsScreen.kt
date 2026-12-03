package io.github.feluminais.reelcabin.ui

import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Scaffold
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.ui.library.PageMessage
import io.github.feluminais.reelcabin.ui.library.TabBar

/** Downloads: empty until the phone can keep files. */
@Composable
public fun DownloadsScreen(modifier: Modifier = Modifier) {
    Scaffold(modifier, topBar = { TabBar(stringResource(R.string.tab_downloads)) }) { padding ->
        PageMessage(
            stringResource(R.string.library_no_downloads),
            Modifier
                .padding(padding)
                .consumeWindowInsets(padding),
        )
    }
}
