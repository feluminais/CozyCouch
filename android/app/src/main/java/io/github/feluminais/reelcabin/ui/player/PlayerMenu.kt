package io.github.feluminais.reelcabin.ui.player

/** What the player's top bar offers besides Back: the track picker, and Open in another player where it is given. */
internal class PlayerMenu(val onTracks: () -> Unit, val onOpenElsewhere: (() -> Unit)?)
