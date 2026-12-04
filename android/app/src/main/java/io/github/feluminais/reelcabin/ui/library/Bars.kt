package io.github.feluminais.reelcabin.ui.library

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import coil3.ImageLoader
import io.github.feluminais.reelcabin.R

/** A tab's bar: its name, the connection's [status] where given, and Search where [onSearch] is given. */
@OptIn(ExperimentalMaterial3Api::class) // TopAppBar is still marked experimental in Material 3 1.4.
@Composable
internal fun TabBar(title: String, modifier: Modifier = Modifier, onSearch: (() -> Unit)? = null, status: ConnectionStatus? = null) {
    TopAppBar(
        title = { Text(title) },
        modifier = modifier,
        actions = {
            status?.let { ConnectionButton(it) }
            if (onSearch != null) {
                IconButton(onClick = onSearch) {
                    Icon(Icons.Filled.Search, contentDescription = stringResource(R.string.library_search))
                }
            }
        },
    )
}

@Composable
internal fun BackButton(onBack: () -> Unit, modifier: Modifier = Modifier) {
    IconButton(onClick = onBack, modifier = modifier) {
        Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = stringResource(R.string.library_back))
    }
}

/**
 * A title as a poster with its name under it, and [detail], such as its years, under that. [progress], from 0 to 1, is
 * drawn along the poster's bottom edge, so every card's name starts at the same height.
 */
@Composable
internal fun PosterCard(
    name: String,
    detail: String?,
    posterPath: String?,
    images: ImageLoader,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    progress: Float? = null,
) {
    Column(modifier.clickable(onClick = onClick), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Box(Modifier.fillMaxWidth().clip(MaterialTheme.shapes.small)) {
            PosterImage(posterPath, images, Modifier.fillMaxWidth())
            if (progress != null) ProgressEdge(progress, Modifier.align(Alignment.BottomStart))
        }
        Text(name, style = MaterialTheme.typography.bodyMedium, maxLines = 2, overflow = TextOverflow.Ellipsis)
        if (detail != null) {
            Text(
                detail,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

/** How far into the file the viewer is: one thin bar across a darkened strip. */
@Composable
internal fun ProgressEdge(progress: Float, modifier: Modifier = Modifier) {
    Box(
        modifier
            .fillMaxWidth()
            .height(PROGRESS_HEIGHT)
            .background(Color.Black.copy(alpha = PROGRESS_TRACK_ALPHA)),
    ) {
        Box(
            Modifier
                .fillMaxWidth(progress.coerceIn(0f, 1f))
                .fillMaxHeight()
                .background(progressFill(MaterialTheme.colorScheme.primary)),
        )
    }
}

/** The accent from dim at the start to full at the head, as the player's seek bar is lit. */
internal fun progressFill(accent: Color): Brush = Brush.horizontalGradient(listOf(accent.copy(alpha = PROGRESS_FILL_START), accent))
private val PROGRESS_HEIGHT = 4.dp
private const val PROGRESS_TRACK_ALPHA = 0.6f
private const val PROGRESS_FILL_START = 0.55f
