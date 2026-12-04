package io.github.feluminais.reelcabin.ui

import android.view.SurfaceHolder
import android.view.SurfaceView
import androidx.activity.compose.LocalActivity
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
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
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.layout.boundsInWindow
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import io.github.feluminais.reelcabin.library.Gestures
import io.github.feluminais.reelcabin.player.PlaybackActions
import io.github.feluminais.reelcabin.player.PlayerScreenState
import io.github.feluminais.reelcabin.player.PlayerState
import io.github.feluminais.reelcabin.player.VideoOutput
import io.github.feluminais.reelcabin.ui.player.PictureInPicture
import io.github.feluminais.reelcabin.ui.player.PlayerControls
import io.github.feluminais.reelcabin.ui.player.PlayerGestures
import io.github.feluminais.reelcabin.ui.player.PlayerMenu
import io.github.feluminais.reelcabin.ui.player.PlayerProblemPage
import io.github.feluminais.reelcabin.ui.player.TrackPicker
import io.github.feluminais.reelcabin.ui.player.UnlockLayer
import io.github.feluminais.reelcabin.ui.player.rememberPictureInPicture
import io.github.feluminais.reelcabin.ui.player.rememberPlayerLock
import io.github.feluminais.reelcabin.ui.player.rememberRotate
import io.github.feluminais.reelcabin.ui.theme.PlayerTheme
import kotlinx.coroutines.delay
import kotlin.time.Duration.Companion.seconds

/**
 * The built-in player: the picture edge to edge with the system bars hidden, controls that come with a tap and go after
 * a few seconds of playing, and the [gestures]: a double tap on the left or right half to go back or forward, and swipes
 * for brightness and volume. Picture-in-picture shows the picture alone in a small window. Lock in the controls stops every touch until the viewer slides to unlock; Rotate turns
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
    val pip = rememberPictureInPicture(playback.playing, actions::onPlayPause)
    // The bar keeps clear of the top edge; the small window shows the picture alone.
    val bar = partyBar.takeIf { !pip.small }
    val belowBar = if (bar != null) Modifier.consumeWindowInsets(WindowInsets.safeDrawing.only(WindowInsetsSides.Top)) else Modifier
    // The same Column with the bar or without, so the bar coming or going leaves the picture and the controls in place.
    Column(modifier.fillMaxSize()) {
        if (bar != null) PlayerTheme { bar() }
        PlayerContent(
            state,
            playback,
            output,
            actions,
            Exits(onPlayNext, onOpenElsewhere, onBack, pip),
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
    HideWhilePlaying(controls, playing = playback.playing && !picking, onHide = { controls = false })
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
            VideoSurface(
                output,
                keepScreenOn = playback.playing,
                Modifier
                    .fillMaxSize()
                    .onGloballyPositioned { exits.pip.onBounds(it.boundsInWindow()) },
            )
            if (state.loading || playback.buffering) CircularProgressIndicator(Modifier.align(Alignment.Center))
            if (exits.pip.small) return@Box
            PlayerGestures(
                gestures,
                onSkip = actions::onSkip,
                onTap = { if (lock.locked) lock.onTap() else controls = !controls },
                locked = lock.locked,
            )
            // A tap fades the controls in or out; hiding them after a few seconds of playing uses the same fade.
            AnimatedVisibility(shown, enter = fadeIn(tween(FADE_IN_MS)), exit = fadeOut(tween(FADE_OUT_MS))) {
                PlayerControls(
                    state = state,
                    playback = playback,
                    actions = actions,
                    menu = PlayerMenu(
                        onTracks = { picking = true },
                        onOpenElsewhere = exits.onOpenElsewhere,
                        onLock = lock::lock,
                        onRotate = rotate,
                        skipSeconds = gestures.skipSeconds,
                        onPictureInPicture = exits.pip.enter,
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

/** Hides the controls after a few seconds of playing with no picker open over them. */
@Composable
private fun HideWhilePlaying(shown: Boolean, playing: Boolean, onHide: () -> Unit) {
    val hide by rememberUpdatedState(onHide)
    LaunchedEffect(shown, playing) {
        if (shown && playing) {
            delay(HIDE_CONTROLS_AFTER)
            hide()
        }
    }
}

/** The ways off the full picture: the next episode, a third-party player where given, back, and the small window. */
private class Exits(
    val onPlayNext: (Int) -> Unit,
    val onOpenElsewhere: (() -> Unit)?,
    val onBack: () -> Unit,
    val pip: PictureInPicture,
)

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
private const val FADE_IN_MS = 150
private const val FADE_OUT_MS = 300
