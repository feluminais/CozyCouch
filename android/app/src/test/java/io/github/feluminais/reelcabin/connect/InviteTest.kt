package io.github.feluminais.reelcabin.connect

import io.github.feluminais.reelcabin.Fixtures
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Test
import java.util.Base64
import kotlin.test.assertEquals
import kotlin.test.assertFalse
import kotlin.test.assertNotNull
import kotlin.test.assertNull

class InviteTest {
    private val sample = Fixtures.json("invite/invite.json")
    private val text = sample.getValue("text").jsonPrimitive.content

    @Test
    fun Invite_DecodesTheDesktopsString() {
        val expected = sample.getValue("payload").jsonObject

        val invite = assertNotNull(Invite.decode(text))

        assertEquals(expected.getValue("serverName").jsonPrimitive.content, invite.serverName)
        assertEquals(expected.getValue("addresses").jsonArray.map { it.jsonPrimitive.content }, invite.addresses)
        assertEquals(expected.getValue("fingerprint").jsonPrimitive.content, invite.fingerprint)
        assertEquals(expected.getValue("code").jsonPrimitive.content, invite.code)
        assertFalse(invite.code in invite.toString())
    }

    @Test
    fun Invite_IgnoresSpacesAndLineBreaks() {
        val broken = "  \r\n" + text.substring(0, 12) + "\r\n" + text.substring(12, 30) + " \t" + text.substring(30) + "\n "

        assertEquals(Invite.decode(text)?.code, assertNotNull(Invite.decode(broken)).code)
    }

    @Test
    fun Invite_GarbageIsNull() {
        val garbage = listOf("", "   ", "mb1-", "mb1-!!!not base64!!!", "hello world", "mb2-eyJjb2RlIjoiYSJ9")
        garbage.forEach { assertNull(Invite.decode(it), it) }

        val incomplete = listOf(
            "not json",
            "null",
            "[]",
            "{}",
            """{"serverName":"x","addresses":[],"fingerprint":"$PRINT","code":"c"}""",
            """{"serverName":"x","addresses":[null],"fingerprint":"$PRINT","code":"c"}""",
            """{"serverName":"x","addresses":[""],"fingerprint":"$PRINT","code":"c"}""",
            """{"serverName":"x","addresses":["a"],"fingerprint":"","code":"c"}""",
            """{"serverName":"x","addresses":["a"],"fingerprint":"${PRINT.dropLast(1)}","code":"c"}""",
            """{"serverName":"x","addresses":["a"],"fingerprint":"${"g" + PRINT.drop(1)}","code":"c"}""",
            """{"serverName":"x","addresses":["a"],"fingerprint":"$PRINT","code":""}""",
            """{"serverName":"x","addresses":["a"],"fingerprint":"$PRINT"}""",
            """{"serverName":null,"addresses":["a"],"fingerprint":"$PRINT","code":"c"}""",
            """{"serverName":"x","addresses":"a","fingerprint":"$PRINT","code":"c"}""",
        )
        incomplete.forEach { assertNull(Invite.decode(wrap(it.encodeToByteArray())), it) }

        val complete = """{"serverName":"x","addresses":["a"],"fingerprint":"$PRINT","code":"c"}"""
        assertNotNull(Invite.decode(wrap(complete.encodeToByteArray())))
        val invalidUtf8 = complete.replace("\"x\"", "\"x?\"").encodeToByteArray().also { it[it.indexOf('?'.code.toByte())] = 0xFF.toByte() }
        assertNull(Invite.decode(wrap(invalidUtf8)))
    }

    private companion object {
        const val PRINT = "ab12cd34ab12cd34ab12cd34ab12cd34ab12cd34ab12cd34ab12cd34ab12cd34"

        fun wrap(json: ByteArray): String = "mb1-" + Base64.getUrlEncoder().withoutPadding().encodeToString(json)
    }
}
