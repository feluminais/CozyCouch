package io.github.feluminais.reelcabin.ui

import android.view.SurfaceHolder
import android.view.SurfaceView
import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import io.github.feluminais.reelcabin.library.Gestures
import io.github.feluminais.reelcabin.player.PlaybackActions
import io.github.feluminais.reelcabin.player.PlayerScreenState
import io.github.feluminais.reelcabin.player.PlayerState
import io.github.feluminais.reelcabin.player.VideoOutput
import io.github.feluminais.reelcabin.ui.player.PlayerControls
import io.github.feluminais.reelcabin.ui.player.PlayerGestures
import io.github.feluminais.reelcabin.ui.player.PlayerMenu
import io.github.feluminais.reelcabin.ui.player.PlayerProblemPage
import io.github.feluminais.reelcabin.ui.player.TrackPicker
import io.github.feluminais.reelcabin.ui.player.UnlockLayer
import io.github.feluminais.reelcabin.ui.player.rememberPlayerLock
import io.github.feluminais.reelcabin.ui.player.rememberRotate
import io.github.feluminais.reelcabin.ui.theme.PlayerTheme
import kotlinx.coroutines.delay
import kotlin.time.Duration.Companion.seconds

/**
 * The built-in player: the picture edge to edge with the system bars hidden, controls that come with a tap and go after
 * a few seconds of playing, and the [gestures]: a double tap on the left or right half to go back or forward, and swipes
 * for brightness and volume. Lock in the controls stops every touch until the viewer slides to unlock; Rotate turns
 * the app alone. The screen stays on while it plays. When the player closed, the page says why.
 * [onOpenElsewhere] hands the file to another player, where given. [partyBar], in a watch-together session, sits above the picture.
 */
@Composable
public fun PlayerScreen(
    state: PlayerScreenState,
    playback: PlayerState,
    output: VideoOutput?,
    actions: PlaybackActions,
    onPlayNext: (Int) -> Unit,
    onOpenElsewhere: (() -> Unit)?,
    onBack: () -> Unit,
    modifier: Modifier = Modifier,
    partyBar: (@Composable () -> Unit)? = null,
    gestures: Gestures = Gestures(),
) {
    // The bar keeps clear of the top edge.
    val belowBar = if (partyBar != null) Modifier.consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.Top)) else Modifier
    // The same Column with the bar or without, so the bar coming or going leaves the picture and the controls in place.
    Column(modifier.fillMaxSize()) {
        if (partyBar != null) PlayerTheme { partyBar() }
        PlayerContent(
            state,
            playback,
            output,
            actions,
            Exits(onPlayNext, onOpenElsewhere, onBack),
            gestures,
            Modifier
                .weight(1f)
                .then(belowBar),
        )
    }
}

@Composable
private fun PlayerContent(
    state: PlayerScreenState,
    playback: PlayerState,
    output: VideoOutput?,
    actions: PlaybackActions,
    exits: Exits,
    gestures: Gestures,
    modifier: Modifier = Modifier,
) {
    val problem = state.problem
    if (problem != null) {
        PlayerProblemPage(problem, exits.onBack, modifier)
        return
    }
    HiddenSystemBars()
    var controls by rememberSaveable { mutableStateOf(true) }
    var picking by rememberSaveable { mutableStateOf(false) }
    val lock = rememberPlayerLock(state.ended)
    val rotate = rememberRotate()
    LaunchedEffect(controls, playback.playing, picking) {
        if (controls && playback.playing && !picking) {
            delay(HIDE_CONTROLS_AFTER)
            controls = false
        }
    }
    val shown = !lock.locked && (controls || state.ended)
    // Subtitles in the margin under the picture would sit under the seek bar: they move up while it shows.
    var covered by remember { mutableIntStateOf(0) }
    LaunchedEffect(output, shown, covered) { output?.coverBottom(if (shown) covered else 0) }
    PlayerTheme {
        Box(
            modifier
                .fillMaxSize()
                .background(MaterialTheme.colorScheme.scrim),
        ) {
            VideoSurface(output, keepScreenOn = playback.playing, Modifier.fillMaxSize())
            PlayerGestures(
                gestures,
                onSkip = actions::onSkip,
                onTap = { if (lock.locked) lock.onTap() else controls = !controls },
                locked = lock.locked,
            )
            if (state.loading || playback.buffering) CircularProgressIndicator(Modifier.align(Alignment.Center))
            if (shown) {
                PlayerControls(
                    state = state,
                    playback = playback,
                    actions = actions,
                    menu = PlayerMenu(
                        onTracks = { picking = true },
                        onOpenElsewhere = exits.onOpenElsewhere,
                        onLock = lock::lock,
                        onRotate = rotate,
                    ),
                    onPlayNext = exits.onPlayNext,
                    onBack = exits.onBack,
                    onBottomCover = { covered = it },
                    modifier = Modifier.fillMaxSize(),
                )
            }
            UnlockLayer(lock, onUnlock = { controls = true })
            if (picking) TrackPicker(playback.tracks, actions::onAudioPicked, actions::onSubtitlePicked, onDismiss = { picking = false })
        }
    }
}

/** The ways off the picture: the next episode, another player where given, and back. */
private class Exits(val onPlayNext: (Int) -> Unit, val onOpenElsewhere: (() -> Unit)?, val onBack: () -> Unit)

/** Hands the player a surface as it comes and goes, as when the screen turns or the phone is locked. */
@Composable
private fun VideoSurface(output: VideoOutput?, keepScreenOn: Boolean, modifier: Modifier = Modifier) {
    AndroidView(
        factory = { context ->
            SurfaceView(context).apply {
                holder.addCallback(
                    object : SurfaceHolder.Callback {
                        override fun surfaceCreated(holder: SurfaceHolder) {
                            output?.attach(holder.surface)
                        }

                        override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {
                            output?.resize(width, height)
                        }

                        override fun surfaceDestroyed(holder: SurfaceHolder) {
                            output?.detach()
                        }
                    },
                )
            }
        },
        modifier = modifier,
        update = { it.keepScreenOn = keepScreenOn },
    )
}

/** The status and navigation bars stay hidden while the player shows; a swipe from the edge brings them for a moment. */
@Composable
private fun HiddenSystemBars() {
    val window = LocalActivity.current?.window ?: return
    DisposableEffect(window) {
        val controller = WindowCompat.getInsetsController(window, window.decorView)
        controller.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        controller.hide(WindowInsetsCompat.Type.systemBars())
        onDispose { controller.show(WindowInsetsCompat.Type.systemBars()) }
    }
}

private val HIDE_CONTROLS_AFTER = 3.seconds
