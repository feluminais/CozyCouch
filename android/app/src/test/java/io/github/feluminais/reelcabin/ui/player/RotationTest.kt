package io.github.feluminais.reelcabin.ui.player

import org.junit.Test
import kotlin.test.assertEquals
import kotlin.test.assertNull

class RotationTest {
    @Test
    fun HeldAs_UprightOrUpsideDown_IsPortrait_OnItsSide_IsLandscape_HalfwayIsNeither() {
        listOf(0, 20, 350, 180, 160).forEach { assertEquals(Turn.Portrait, heldAs(it), "$it°") }
        listOf(90, 70, 110, 270, 250, 300).forEach { assertEquals(Turn.Landscape, heldAs(it), "$it°") }
        listOf(45, 135, 225, 315).forEach { assertNull(heldAs(it), "$it°") }
    }
}
