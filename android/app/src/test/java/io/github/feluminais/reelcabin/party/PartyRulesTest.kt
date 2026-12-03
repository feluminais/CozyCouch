package io.github.feluminais.reelcabin.party

import org.junit.Test
import java.io.File
import kotlin.test.assertEquals
import kotlin.test.assertTrue
import kotlin.time.Duration.Companion.milliseconds
import kotlin.time.Duration.Companion.seconds

class PartyRulesTest {
    @Test
    fun RulesMatchTheServerValues() {
        val source = File(checkNotNull(System.getProperty("reelcabin.partyRules")) { "reelcabin.partyRules isn't set." }).readText()
        val server = RULE.findAll(source).associate { match ->
            val (name, unit, amount) = match.destructured
            name to if (unit == "Seconds") amount.toDouble().seconds else amount.toDouble().milliseconds
        }

        assertTrue(server.isNotEmpty(), "No rules read from PartyRules.cs.")
        assertEquals(server.toSortedMap(), PartyRules.byName.toSortedMap())
    }

    private companion object {
        val RULE = Regex("""public static TimeSpan (\w+) \{ get; \} = TimeSpan\.From(Seconds|Milliseconds)\(([\d.]+)\);""")
    }
}
