package io.github.feluminais.reelcabin.party

import io.github.feluminais.reelcabin.Fixtures
import io.github.feluminais.reelcabin.net.ApiJson
import io.github.feluminais.reelcabin.net.PartyCommand
import io.github.feluminais.reelcabin.net.PartyState
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.boolean
import kotlinx.serialization.json.double
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.long
import org.junit.Test
import kotlin.math.abs
import kotlin.test.assertTrue
import kotlin.test.fail

/**
 * The follower's scenarios, the JSON files in tests/fixtures/party, which the desktop's PartyScenarioTests runs against
 * PartyReconciler.cs: the format is described there.
 */
class PartyReconcilerTest {
    @Test
    fun EveryPartyScenarioPasses() {
        val files = Fixtures.file("party").listFiles { file -> file.extension == "json" }.orEmpty().sortedBy { it.name }
        assertTrue(files.isNotEmpty(), "No scenarios in tests/fixtures/party.")
        val failures = files.flatMap { file -> run(file.name, Json.parseToJsonElement(file.readText()).jsonObject) }
        assertTrue(failures.isEmpty(), failures.joinToString("\n"))
    }

    private fun run(name: String, scenario: JsonObject): List<String> {
        var reconciler = PartyReconciler()
        var state: PartyState? = null
        scenario.getValue("steps").jsonArray.forEachIndexed { i, element ->
            val step = element.jsonObject
            if (step["fresh"]?.jsonPrimitive?.boolean == true) reconciler = PartyReconciler()
            step["state"]?.let { state = ApiJson.decodeFromJsonElement(PartyState.serializer(), it) }
            val room = state ?: return listOf("$name, step $i: no state yet")
            val player = step.getValue("player").takeUnless { it is JsonNull }?.jsonObject?.let {
                PlayerSnapshot(it.getValue("playing").jsonPrimitive.boolean, it.getValue("positionS").jsonPrimitive.double)
            }

            val actual = reconciler.step(room, player, step.getValue("nowMs").jsonPrimitive.long)

            val expected = step.getValue("expect").jsonArray.map(::actionOf)
            if (!same(expected, actual)) return listOf("$name, step $i: expected $expected, got $actual")
            val reported = step["reported"]?.jsonPrimitive?.content
            if (reported != null && reported != reconciler.reported.name) {
                return listOf("$name, step $i: reported ${reconciler.reported}, expected $reported")
            }
        }
        return emptyList()
    }

    private fun actionOf(element: JsonElement): PartyAction {
        val action = element.jsonObject
        return when (val kind = action.getValue("action").jsonPrimitive.content) {
            "Play" -> PartyAction.Play
            "Pause" -> PartyAction.Pause
            "Seek" -> PartyAction.Seek(action.getValue("positionS").jsonPrimitive.double)
            "Send" -> PartyAction.Send(ApiJson.decodeFromJsonElement(PartyCommand.serializer(), action.getValue("command")))
            "Notice" -> PartyAction.Notice(PartyNotice.valueOf(action.getValue("notice").jsonPrimitive.content))
            else -> fail("No action is called $kind.")
        }
    }

    private fun same(expected: List<PartyAction>, actual: List<PartyAction>): Boolean =
        expected.size == actual.size && expected.zip(actual).all { (e, a) -> same(e, a) }

    private fun same(expected: PartyAction, actual: PartyAction): Boolean = when {
        expected is PartyAction.Seek && actual is PartyAction.Seek -> close(expected.positionS, actual.positionS)
        expected is PartyAction.Send && actual is PartyAction.Send -> {
            val e = expected.command
            val a = actual.command
            val positions = e.positionS?.let { at -> a.positionS?.let { close(at, it) } ?: false } ?: (a.positionS == null)
            e.kind == a.kind && e.seq == a.seq && positions
        }
        else -> expected == actual
    }

    // Positions are sums of seconds and milliseconds: another order of the same sum may differ in the last bit.
    private fun close(expected: Double, actual: Double): Boolean = abs(expected - actual) <= PRECISION

    private companion object {
        const val PRECISION = 1e-9
    }
}
