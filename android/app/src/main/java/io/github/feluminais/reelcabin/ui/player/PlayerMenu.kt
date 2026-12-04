package io.github.feluminais.reelcabin.ui.player

/**
 * What the controls offer besides playback: the track picker, Open in another player where it is given, Lock, which
 * hides the controls and stops touches until a slide unlocks them, and Rotate.
 */
internal class PlayerMenu(
    val onTracks: () -> Unit,
    val onOpenElsewhere: (() -> Unit)?,
    val onLock: () -> Unit,
    val onRotate: () -> Unit,
)
