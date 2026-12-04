package io.github.feluminais.reelcabin.connect

import io.github.feluminais.reelcabin.Fixtures
import kotlinx.coroutines.test.runTest
import kotlinx.serialization.builtins.serializer
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.int
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.After
import org.junit.Test
import java.io.IOException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.InetSocketAddress
import java.util.Base64
import kotlin.concurrent.thread
import kotlin.test.assertContentEquals
import kotlin.test.assertEquals
import kotlin.test.assertNotNull
import kotlin.test.assertNull
import kotlin.test.assertTrue
import kotlin.time.Duration.Companion.milliseconds

class DiscoveryTest {
    private val datagrams = Fixtures.json("discovery/datagrams.json")
    private val responders = mutableListOf<Responder>()

    @After
    fun stop() {
        responders.forEach(Responder::close)
    }

    @Test
    fun Probe_IsTheDesktopsBytes() {
        assertEquals(Discovery.PORT, datagrams.getValue("port").jsonPrimitive.int)
        assertEquals(Discovery.MAX_BYTES, datagrams.getValue("maxBytes").jsonPrimitive.int)
        for (name in listOf("probe", "probeForOne")) {
            val sample = datagrams.getValue(name).jsonObject
            val fingerprint = sample.getValue("fingerprint").jsonPrimitive.let { if (it.isString) it.content else null }
            assertContentEquals(bytesOf(sample), Discovery.probe(sample.text("nonce"), fingerprint), name)
        }
    }

    @Test
    fun Reply_FromTheDesktop_IsRead() {
        val named = datagrams.getValue("reply").jsonObject
        val reply = assertNotNull(Discovery.readReply(bytesOf(named)))
        assertEquals(named.text("nonce"), reply.nonce)
        assertEquals(named.getValue("port").jsonPrimitive.int, reply.port)
        assertEquals(named.text("fingerprint"), reply.fingerprint)
        assertEquals(named.getValue("api").jsonPrimitive.int, reply.api)
        assertEquals(named.text("name"), reply.name)

        assertNull(Discovery.readReply(bytesOf(datagrams.getValue("replyUnnamed").jsonObject))?.name)
    }

    @Test
    fun Reply_NameLosesControlAndDirectionCharacters() {
        val reply = Discovery.readReply(reply("abc", 1, PRINT, "Anna‮ li\nbrary ").encodeToByteArray())

        assertEquals("Anna library", reply?.name)
    }

    @Test
    fun Reply_FromTwoInterfaces_ListedOnce() = runTest {
        val quiet = respond { nonce -> reply(nonce, 5001, PRINT, null) }
        val named = respond { nonce -> reply(nonce, 5002, PRINT, "Anna's library") }
        val other = respond { nonce -> reply(nonce, 5003, OTHER_PRINT, "Other") }

        // The named one answers first, so a later unnamed reply must not replace it.
        val found = finder(named, quiet, other).find(null)

        assertEquals(2, found.size)
        assertEquals(FoundServer("127.0.0.1:5002", PRINT, "Anna's library", 1), found.single { it.fingerprint == PRINT })
    }

    @Test
    fun Reply_WithWrongNonce_Ignored() = runTest {
        val stale = respond { _ -> reply("someone else's", 5001, PRINT, "Old") }
        val rubbish = respond { _ -> "hello" }

        assertTrue(finder(stale, rubbish).find(null).isEmpty())
    }

    @Test
    fun Oversize_Ignored() = runTest {
        val padded = respond { nonce -> reply(nonce, 5001, PRINT, "Big") + " ".repeat(Discovery.MAX_BYTES) }

        assertTrue(finder(padded).find(null).isEmpty())
        assertNull(Discovery.readReply((reply("abc", 1, PRINT, null) + " ".repeat(Discovery.MAX_BYTES)).encodeToByteArray()))
    }

    private fun finder(vararg responders: Responder): UdpServerFinder =
        UdpServerFinder(targets = { responders.map { it.target } }, window = 600.milliseconds)

    private fun respond(answer: (String) -> String): Responder = Responder(answer).also(responders::add)

    /** A stand-in server on loopback that answers each probe with whatever it is told to. */
    private class Responder(private val answer: (String) -> String) : AutoCloseable {
        private val socket = DatagramSocket(0, InetAddress.getLoopbackAddress())
        val target = InetSocketAddress(InetAddress.getLoopbackAddress(), socket.localPort)

        init {
            thread(isDaemon = true) {
                val buffer = ByteArray(Discovery.MAX_BYTES)
                while (!socket.isClosed) {
                    try {
                        val packet = DatagramPacket(buffer, buffer.size)
                        socket.receive(packet)
                        val probe = Json.parseToJsonElement(packet.data.decodeToString(0, packet.length)).jsonObject
                        val out = answer(probe.text("nonce")).encodeToByteArray()
                        socket.send(DatagramPacket(out, out.size, packet.socketAddress))
                    } catch (_: IOException) {
                        // Closed: the test is over.
                    }
                }
            }
        }

        override fun close() {
            socket.close()
        }
    }

    private companion object {
        val PRINT = "a".repeat(64)
        val OTHER_PRINT = "b".repeat(64)

        fun JsonObject.text(name: String): String = getValue(name).jsonPrimitive.content

        fun bytesOf(sample: JsonObject): ByteArray = Base64.getDecoder().decode(sample.text("base64"))

        fun reply(nonce: String, port: Int, fingerprint: String, name: String?): String {
            val named = name?.let { ""","name":${Json.encodeToString(String.serializer(), it)}""" }.orEmpty()
            return """{"app":"reelcabin","v":1,"nonce":"$nonce","port":$port,"fingerprint":"$fingerprint","api":1$named}"""
        }
    }
}
