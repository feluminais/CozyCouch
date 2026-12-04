package io.github.feluminais.reelcabin.ui.player

import android.content.Context
import android.media.AudioManager
import android.provider.Settings
import android.view.Window
import android.view.WindowManager
import androidx.activity.compose.LocalActivity
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.VolumeUp
import androidx.compose.material.icons.filled.BrightnessMedium
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.PointerInputScope
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.library.Gestures
import kotlinx.coroutines.delay
import kotlin.math.abs
import kotlin.math.roundToInt
import kotlin.time.Duration.Companion.milliseconds

/**
 * The layer over the picture that takes the viewer's touches. A tap is [onTap]. A double tap on the left half goes
 * back [Gestures.skipSeconds] and on the right half forward, and the time skipped shows in the middle for a moment,
 * adding up over taps in a row. With [Gestures.swipes], a vertical swipe on the left half sets the screen's brightness
 * and on the right half the volume, with a bar on that side; the brightness goes back to the phone's own when the
 * player closes. A swipe that starts at the top or bottom edge is left to the system, which shows its bars from there.
 * While [locked], a tap is all it takes.
 */
@Composable
internal fun PlayerGestures(
    gestures: Gestures,
    onSkip: (Double) -> Unit,
    onTap: () -> Unit,
    modifier: Modifier = Modifier,
    locked: Boolean = false,
) {
    val window = LocalActivity.current?.window
    val audio = LocalContext.current.getSystemService(AudioManager::class.java)
    val context = LocalContext.current
    val tap by rememberUpdatedState(onTap)
    val skip by rememberUpdatedState(onSkip)
    var skipped by remember { mutableStateOf<Skipped?>(null) }
    var level by remember { mutableStateOf<Level?>(null) }
    var dragging by remember { mutableStateOf(false) }

    LaunchedEffect(skipped) {
        if (skipped != null) {
            delay(SKIP_SHOWN_FOR)
            skipped = null
        }
    }
    LaunchedEffect(level, dragging) {
        if (level != null && !dragging) {
            delay(LEVEL_SHOWN_FOR)
            level = null
        }
    }
    if (window != null) {
        DisposableEffect(window) { onDispose { window.setBrightness(WindowManager.LayoutParams.BRIGHTNESS_OVERRIDE_NONE) } }
    }

    Box(
        modifier
            .fillMaxSize()
            .pointerInput(gestures.skipSeconds, locked) {
                tapsAtOnce(
                    onTap = { tap() },
                    onSideTap = if (locked) {
                        null
                    } else {
                        { at ->
                            val seconds = if (at.x < size.width / 2f) -gestures.skipSeconds else gestures.skipSeconds
                            skip(seconds.toDouble())
                            skipped = skipped.adding(seconds)
                        }
                    },
                    skipping = { skipped != null },
                )
            }
            .then(
                if (gestures.swipes && !locked) {
                    Modifier.levelSwipes(window, audio, context, onLevel = { level = it }, onDragging = { dragging = it })
                } else {
                    Modifier
                },
            ),
    ) {
        SkipText(skipped, Modifier.align(Alignment.Center).offset(y = -SKIP_ABOVE_CENTER))
        LevelBar(level)
    }
}

/**
 * Taps with no wait for a second one: a tap is [onTap] at once, so the controls come as the finger lifts. A second tap
 * soon after is a double tap: it takes the first one back with another [onTap] and goes to [onSideTap]. While
 * [skipping] holds, as while the time skipped shows, every tap goes to [onSideTap], so taps in a row keep skipping.
 * With [onSideTap] null, every tap is [onTap].
 */
private suspend fun PointerInputScope.tapsAtOnce(onTap: () -> Unit, onSideTap: ((Offset) -> Unit)?, skipping: () -> Boolean) {
    awaitEachGesture {
        awaitFirstDown()
        val up = waitForUpOrCancellation() ?: return@awaitEachGesture
        up.consume()
        if (onSideTap != null && skipping()) {
            onSideTap(up.position)
            return@awaitEachGesture
        }
        onTap()
        if (onSideTap == null) return@awaitEachGesture
        withTimeoutOrNull(viewConfiguration.doubleTapTimeoutMillis) { awaitFirstDown() } ?: return@awaitEachGesture
        val second = waitForUpOrCancellation() ?: return@awaitEachGesture
        second.consume()
        onTap()
        onSideTap(second.position)
    }
}

/**
 * Vertical swipes that set a level: brightness on the left half, volume on the right. [onLevel] gets each new level,
 * [onDragging] whether a swipe is under way.
 */
private fun Modifier.levelSwipes(
    window: Window?,
    audio: AudioManager?,
    context: Context,
    onLevel: (Level) -> Unit,
    onDragging: (Boolean) -> Unit,
): Modifier = pointerInput(window, audio) {
    var kind: LevelKind? = null
    var value = 0f
    detectVerticalDragGestures(
        onDragStart = { start ->
            val edge = EDGE.toPx()
            kind = when {
                start.y < edge || start.y > size.height - edge -> null
                start.x < size.width / 2f -> LevelKind.Brightness.takeIf { window != null }
                else -> LevelKind.Volume.takeIf { audio != null && !audio.isVolumeFixed }
            }
            value = when (kind) {
                LevelKind.Brightness -> window?.brightness(context) ?: 0f
                LevelKind.Volume -> audio?.musicLevel() ?: 0f
                null -> 0f
            }
            onDragging(kind != null)
        },
        onDragEnd = { onDragging(false) },
        onDragCancel = { onDragging(false) },
        onVerticalDrag = { change, dy ->
            val swiping = kind ?: return@detectVerticalDragGestures
            change.consume()
            value = (value - dy / (size.height * SWIPE_SPAN)).coerceIn(0f, 1f)
            val now = when (swiping) {
                LevelKind.Brightness -> value.also { window?.setBrightness(it.coerceAtLeast(MIN_BRIGHTNESS)) }
                LevelKind.Volume -> audio?.setMusicLevel(value) ?: value
            }
            onLevel(Level(swiping, now))
        },
    )
}

/** "+30 s" or "−10 s" in the middle, fading out. */
@Composable
private fun SkipText(skipped: Skipped?, modifier: Modifier = Modifier) {
    // Kept while it fades, after the state has let it go.
    var last by remember { mutableStateOf(skipped) }
    if (skipped != null) last = skipped
    AnimatedVisibility(skipped != null, modifier, enter = fadeIn(), exit = fadeOut()) {
        val seconds = last?.seconds ?: 0
        Text(
            stringResource(if (seconds >= 0) R.string.player_skipped_forward else R.string.player_skipped_back, abs(seconds)),
            style = MaterialTheme.typography.headlineMedium,
            color = Color.White,
            modifier = Modifier
                .clip(RoundedCornerShape(50))
                .background(Color.Black.copy(alpha = SHADE))
                .padding(horizontal = 20.dp, vertical = 8.dp),
        )
    }
}

/** A tall bar on the side being swiped, filled to the level, with its icon under it. */
@Composable
private fun LevelBar(level: Level?, modifier: Modifier = Modifier) {
    var last by remember { mutableStateOf(level) }
    if (level != null) last = level
    // On the side of the last level, so a bar that fades out stays where it was.
    val side = if (last?.kind == LevelKind.Volume) Alignment.CenterEnd else Alignment.CenterStart
    Box(modifier.fillMaxSize(), contentAlignment = side) { LevelPill(level, last) }
}

@Composable
private fun LevelPill(level: Level?, last: Level?, modifier: Modifier = Modifier) {
    AnimatedVisibility(level != null, modifier.padding(horizontal = 32.dp), enter = fadeIn(), exit = fadeOut()) {
        val shown = last ?: return@AnimatedVisibility
        val label = stringResource(if (shown.kind == LevelKind.Volume) R.string.player_volume else R.string.player_brightness)
        Column(
            Modifier
                .clip(RoundedCornerShape(24.dp))
                .background(Color.Black.copy(alpha = SHADE))
                .padding(12.dp)
                .semantics { contentDescription = "$label ${(shown.value * PERCENT).roundToInt()}%" },
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Box(
                Modifier
                    .width(6.dp)
                    .height(BAR_HEIGHT)
                    .clip(RoundedCornerShape(3.dp))
                    .background(Color.White.copy(alpha = TRACK)),
                contentAlignment = Alignment.BottomCenter,
            ) {
                Box(
                    Modifier
                        .fillMaxWidth()
                        .fillMaxHeight(shown.value)
                        .background(MaterialTheme.colorScheme.primary),
                )
            }
            Icon(
                if (shown.kind == LevelKind.Volume) Icons.AutoMirrored.Filled.VolumeUp else Icons.Filled.BrightnessMedium,
                contentDescription = null,
                tint = Color.White,
                modifier = Modifier.size(20.dp),
            )
        }
    }
}

/** Seconds skipped by double taps in a row, forward when positive. */
private data class Skipped(val seconds: Int)

// Taps the same way add up while the last one still shows; the other way starts over.
private fun Skipped?.adding(seconds: Int): Skipped =
    if (this != null && (this.seconds > 0) == (seconds > 0)) Skipped(this.seconds + seconds) else Skipped(seconds)

private enum class LevelKind { Brightness, Volume }

private data class Level(val kind: LevelKind, val value: Float)

/** The window's brightness from 0 to 1; the phone's own when the player hasn't set one. */
private fun Window.brightness(context: Context): Float {
    val set = attributes.screenBrightness
    if (set >= 0f) return set
    val system = Settings.System.getInt(context.contentResolver, Settings.System.SCREEN_BRIGHTNESS, SYSTEM_MAX / 2)
    return (system.toFloat() / SYSTEM_MAX).coerceIn(0f, 1f)
}

private fun Window.setBrightness(value: Float) {
    attributes = attributes.apply { screenBrightness = value }
}

private fun AudioManager.musicLevel(): Float {
    val most = getStreamMaxVolume(AudioManager.STREAM_MUSIC).coerceAtLeast(1)
    return getStreamVolume(AudioManager.STREAM_MUSIC).toFloat() / most
}

/** Sets the media volume to the nearest step to [value], and returns the level it has now. */
private fun AudioManager.setMusicLevel(value: Float): Float {
    val most = getStreamMaxVolume(AudioManager.STREAM_MUSIC).coerceAtLeast(1)
    val step = (value * most).roundToInt()
    if (step != getStreamVolume(AudioManager.STREAM_MUSIC)) {
        // Refused while Do Not Disturb holds the volume: the level stays where it was.
        runCatching { setStreamVolume(AudioManager.STREAM_MUSIC, step, 0) }
    }
    return musicLevel()
}

private val SKIP_SHOWN_FOR = 700.milliseconds
private val LEVEL_SHOWN_FOR = 800.milliseconds
private val EDGE = 40.dp
private val SKIP_ABOVE_CENTER = 96.dp
private val BAR_HEIGHT = 140.dp
private const val SWIPE_SPAN = 0.8f
private const val MIN_BRIGHTNESS = 0.01f
private const val SYSTEM_MAX = 255
private const val SHADE = 0.55f
private const val TRACK = 0.3f
private const val PERCENT = 100
