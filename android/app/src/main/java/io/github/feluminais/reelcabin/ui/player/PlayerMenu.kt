package io.github.feluminais.reelcabin.ui.player

/**
 * What the controls offer besides playback: the track picker, Open in a third-party player where it is given, Lock,
 * which hides the controls and stops touches until a slide unlocks them, Rotate, and picture-in-picture where the
 * phone allows it. [skipSeconds] is how far the buttons beside Play go back and forward.
 */
internal class PlayerMenu(
    val onTracks: () -> Unit,
    val onOpenElsewhere: (() -> Unit)?,
    val onLock: () -> Unit,
    val onRotate: () -> Unit,
    val skipSeconds: Int,
    val onPictureInPicture: (() -> Unit)? = null,
)
