package io.github.feluminais.reelcabin.connect

import io.github.feluminais.reelcabin.net.ApiErrorCode
import io.github.feluminais.reelcabin.net.ApiException
import io.github.feluminais.reelcabin.net.ApiJson
import io.github.feluminais.reelcabin.net.IdentityChangedException
import io.github.feluminais.reelcabin.net.PairConfirmRequest
import io.github.feluminais.reelcabin.net.PairRound1
import io.github.feluminais.reelcabin.net.PairRound1Request
import io.github.feluminais.reelcabin.net.PairRound2
import io.github.feluminais.reelcabin.net.PairRound2Request
import io.github.feluminais.reelcabin.net.ServerUnreachableException
import io.github.feluminais.reelcabin.net.TestCertificate
import io.github.feluminais.reelcabin.net.address
import io.github.feluminais.reelcabin.net.deadAddress
import io.github.feluminais.reelcabin.net.httpsServer
import kotlinx.coroutines.test.runTest
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray
import okhttp3.mockwebserver.Dispatcher
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import okhttp3.mockwebserver.RecordedRequest
import org.bouncycastle.crypto.agreement.jpake.JPAKEParticipant
import org.bouncycastle.crypto.agreement.jpake.JPAKEPrimeOrderGroups
import org.bouncycastle.crypto.agreement.jpake.JPAKERound1Payload
import org.bouncycastle.crypto.agreement.jpake.JPAKERound2Payload
import org.bouncycastle.crypto.digests.SHA256Digest
import org.bouncycastle.util.BigIntegers
import org.junit.After
import org.junit.Test
import java.math.BigInteger
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.Base64
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith

class PairingClientTest {
    private val server: MockWebServer = httpsServer()
    private val client = PairingClient()

    @After
    fun stop() {
        server.shutdown()
    }

    @Test
    fun RightCode_GivesTheInvite_WithTheAddressFirst() = runTest {
        server.dispatcher = PairingServer(CODE, addresses = listOf("10.0.0.9:47880", server.address))

        val invite = client.pair(server.address, CODE)

        assertEquals(listOf(server.address, "10.0.0.9:47880"), invite.addresses)
        assertEquals(TestCertificate.fingerprint, invite.fingerprint)
        assertEquals("invite-code", invite.code)
    }

    @Test
    fun WrongCode_IsTheServersRefusal() = runTest {
        server.dispatcher = PairingServer("999999")

        val error = assertFailsWith<ApiException> { client.pair(server.address, CODE) }

        assertEquals(ApiErrorCode.WrongCode, error.code)
    }

    // A relay passes the exchange through but can't make the server tag the certificate the device saw.
    @Test
    fun TagForAnotherCertificate_IsIdentityChanged() = runTest {
        server.dispatcher = PairingServer(CODE, taggedFingerprint = "b".repeat(64))

        assertFailsWith<IdentityChangedException> { client.pair(server.address, CODE) }
    }

    @Test
    fun InviteForAnotherCertificate_IsIdentityChanged() = runTest {
        server.dispatcher = PairingServer(CODE, invitedFingerprint = "b".repeat(64))

        assertFailsWith<IdentityChangedException> { client.pair(server.address, CODE) }
    }

    @Test
    fun NothingListening_IsUnreachable() = runTest {
        assertFailsWith<ServerUnreachableException> { client.pair(deadAddress(), CODE) }
        assertFailsWith<ServerUnreachableException> { client.pair("", CODE) }
    }

    @Test
    fun ReplyWithNoCode_IsUnreachable() = runTest {
        server.enqueue(MockResponse().setResponseCode(502).setBody("<html>Bad gateway</html>"))

        assertFailsWith<ServerUnreachableException> { client.pair(server.address, CODE) }
    }

    /** The server's end of pairing, as PairingEndpoints.cs answers it. */
    private class PairingServer(
        code: String,
        private val addresses: List<String> = listOf("10.0.0.9:47880"),
        private val taggedFingerprint: String = TestCertificate.fingerprint,
        private val invitedFingerprint: String = TestCertificate.fingerprint,
    ) : Dispatcher() {
        private val participant =
            JPAKEParticipant("reelcabin-server", code.toCharArray(), JPAKEPrimeOrderGroups.NIST_3072, SHA256Digest(), SecureRandom())
        private var key = ByteArray(0)

        override fun dispatch(request: RecordedRequest): MockResponse {
            val body = request.body.readUtf8()
            return when (request.path) {
                "/api/v1/pair/round1" -> round1(ApiJson.decodeFromString<PairRound1Request>(body).round1!!)
                "/api/v1/pair/round2" -> round2(ApiJson.decodeFromString<PairRound2Request>(body).round2!!)
                "/api/v1/pair/confirm" -> confirm(ApiJson.decodeFromString<PairConfirmRequest>(body).tag!!)
                else -> MockResponse().setResponseCode(404)
            }
        }

        private fun round1(device: PairRound1): MockResponse {
            val mine = participant.createRound1PayloadToSend()
            participant.validateRound1PayloadReceived(
                JPAKERound1Payload(
                    "reelcabin-device",
                    number(device.gx1),
                    number(device.gx2),
                    device.proof1.map(::number).toTypedArray(),
                    device.proof2.map(::number).toTypedArray(),
                ),
            )
            val reply = buildJsonObject {
                put("session", SESSION)
                put(
                    "round1",
                    ApiJson.encodeToJsonElement(
                        PairRound1.serializer(),
                        PairRound1(text(mine.gx1), text(mine.gx2), texts(mine.knowledgeProofForX1), texts(mine.knowledgeProofForX2))
                    )
                )
            }
            return MockResponse().setBody(reply.toString())
        }

        private fun round2(device: PairRound2): MockResponse {
            val mine = participant.createRound2PayloadToSend()
            participant.validateRound2PayloadReceived(
                JPAKERound2Payload("reelcabin-device", number(device.a), device.proof.map(::number).toTypedArray()),
            )
            key = MessageDigest.getInstance("SHA-256").digest(BigIntegers.asUnsignedByteArray(participant.calculateKeyingMaterial()))
            val reply = buildJsonObject {
                put(
                    "round2",
                    ApiJson.encodeToJsonElement(PairRound2.serializer(), PairRound2(text(mine.a), texts(mine.knowledgeProofForX2s)))
                )
            }
            return MockResponse().setBody(reply.toString())
        }

        private fun confirm(deviceTag: String): MockResponse {
            if (deviceTag != tag("device", TestCertificate.fingerprint)) {
                return MockResponse().setResponseCode(403).setBody("""{"code":"WrongCode"}""")
            }
            val invite = buildJsonObject {
                put("serverName", "Library")
                putJsonArray("addresses") { addresses.forEach { add(kotlinx.serialization.json.JsonPrimitive(it)) } }
                put("fingerprint", invitedFingerprint)
                put("code", "invite-code")
            }
            val text = "mb1-" + Base64.getUrlEncoder().withoutPadding().encodeToString(invite.toString().encodeToByteArray())
            return MockResponse().setBody(
                buildJsonObject {
                    put("tag", tag("server", taggedFingerprint))
                    put("invite", text)
                }.toString()
            )
        }

        private fun tag(side: String, fingerprint: String): String {
            val mac = Mac.getInstance("HmacSHA256").apply { init(SecretKeySpec(key, "HmacSHA256")) }
            return Base64.getEncoder().encodeToString(mac.doFinal("reelcabin-pair|$side|$SESSION|$fingerprint".encodeToByteArray()))
        }

        private fun number(text: String) = BigInteger(1, Base64.getDecoder().decode(text))

        private fun text(number: BigInteger) = Base64.getEncoder().encodeToString(BigIntegers.asUnsignedByteArray(number))

        private fun texts(numbers: Array<BigInteger>) = numbers.map(::text)
    }

    private companion object {
        const val CODE = "481516"
        const val SESSION = "session-1"
    }
}
