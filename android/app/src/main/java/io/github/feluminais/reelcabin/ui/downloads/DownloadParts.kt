package io.github.feluminais.reelcabin.ui.downloads

import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Download
import androidx.compose.material.icons.filled.DownloadDone
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.downloads.Download
import io.github.feluminais.reelcabin.downloads.DownloadProblem
import io.github.feluminais.reelcabin.downloads.DownloadState

/** Where a file's download stands, in a few words. */
@Composable
internal fun downloadText(download: Download): String = when (download.state) {
    DownloadState.Queued -> stringResource(R.string.downloads_queued)
    DownloadState.Running -> stringResource(R.string.downloads_running, percentOf(download))
    DownloadState.Paused -> stringResource(R.string.downloads_paused)
    DownloadState.Done -> stringResource(R.string.downloads_done)
    DownloadState.Failed -> problemText(download.reason ?: DownloadProblem.Failed)
    DownloadState.Locked -> stringResource(R.string.downloads_locked)
}

/** Why a download was refused or stopped. */
@Composable
internal fun problemText(problem: DownloadProblem): String = stringResource(
    when (problem) {
        DownloadProblem.DownloadsOff -> R.string.downloads_off
        DownloadProblem.NoSpace -> R.string.downloads_no_space
        DownloadProblem.NotShared -> R.string.player_not_shared
        DownloadProblem.Missing -> R.string.player_gone
        DownloadProblem.Unreachable -> R.string.player_unreachable
        DownloadProblem.Storage -> R.string.downloads_storage
        DownloadProblem.Failed -> R.string.downloads_failed
        DownloadProblem.ServerBehind -> R.string.connection_server_behind
    },
)

/**
 * A file's download button: Download while there is none, or to try again one that stopped; its progress while it is
 * queued or on its way; a mark once it is on the phone.
 */
@Composable
internal fun DownloadButton(download: Download?, onDownload: () -> Unit, modifier: Modifier = Modifier) {
    val label = download?.let { downloadText(it) } ?: stringResource(R.string.downloads_download)
    when (download?.state) {
        null, DownloadState.Paused, DownloadState.Failed -> IconButton(onClick = onDownload, modifier) {
            Icon(Icons.Filled.Download, contentDescription = label)
        }
        DownloadState.Queued, DownloadState.Running -> Box(
            modifier
                .size(48.dp)
                .semantics { contentDescription = label },
            contentAlignment = Alignment.Center,
        ) {
            if (download.state == DownloadState.Running) {
                CircularProgressIndicator(progress = { percentOf(download) / PERCENT }, Modifier.size(24.dp))
            } else {
                CircularProgressIndicator(Modifier.size(24.dp))
            }
        }
        DownloadState.Done -> IconButton(onClick = {}, modifier, enabled = false) {
            Icon(Icons.Filled.DownloadDone, contentDescription = label)
        }
        DownloadState.Locked -> IconButton(onClick = {}, modifier, enabled = false) {
            Icon(Icons.Filled.Lock, contentDescription = label)
        }
    }
}

private fun percentOf(download: Download): Int =
    if (download.sizeBytes > 0) (download.doneBytes * PERCENT / download.sizeBytes).toInt().coerceIn(0, PERCENT.toInt()) else 0

private const val PERCENT = 100f
