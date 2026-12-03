package io.github.feluminais.reelcabin.connect

import android.annotation.SuppressLint
import io.github.feluminais.reelcabin.net.ApiErrorBody
import io.github.feluminais.reelcabin.net.ApiErrorCode
import io.github.feluminais.reelcabin.net.ApiException
import io.github.feluminais.reelcabin.net.ApiJson
import io.github.feluminais.reelcabin.net.IdentityChangedException
import io.github.feluminais.reelcabin.net.PairConfirmReply
import io.github.feluminais.reelcabin.net.PairConfirmRequest
import io.github.feluminais.reelcabin.net.PairRound1
import io.github.feluminais.reelcabin.net.PairRound1Reply
import io.github.feluminais.reelcabin.net.PairRound1Request
import io.github.feluminais.reelcabin.net.PairRound2
import io.github.feluminais.reelcabin.net.PairRound2Reply
import io.github.feluminais.reelcabin.net.PairRound2Request
import io.github.feluminais.reelcabin.net.PinnedClient
import io.github.feluminais.reelcabin.net.ServerUnreachableException
import io.github.feluminais.reelcabin.net.await
import io.github.feluminais.reelcabin.net.rootOf
import kotlinx.coroutines.CoroutineDispatcher
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.DeserializationStrategy
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.Response
import org.bouncycastle.crypto.CryptoException
import org.bouncycastle.crypto.agreement.jpake.JPAKEParticipant
import org.bouncycastle.crypto.agreement.jpake.JPAKEPrimeOrderGroups
import org.bouncycastle.crypto.agreement.jpake.JPAKERound1Payload
import org.bouncycastle.crypto.agreement.jpake.JPAKERound2Payload
import org.bouncycastle.crypto.digests.SHA256Digest
import org.bouncycastle.util.BigIntegers
import java.io.IOException
import java.math.BigInteger
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.Certificate
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.Base64
import java.util.Locale
import java.util.concurrent.atomic.AtomicReference
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec
import javax.net.ssl.X509TrustManager
import kotlin.time.Duration.Companion.seconds

// Every number is the base64 of its unsigned big-endian bytes, which any J-PAKE library can read.

/** The other end sent something the exchange can't use: malformed, or a proof that doesn't hold. */
public class PairingMessageException(cause: Throwable? = null) : Exception("The pairing message was refused.", cause)

/**
 * The device's end of a J-PAKE exchange (RFC 8236) over the 6-digit code. Both ends come out with the same key only if
 * they hold the same code, and watching or tampering with the messages gives nothing to test guesses against: each try
 * costs a live exchange. The tags then show which certificate each end saw, so a relay in the middle, which has to
 * present its own, can't pass. One instance serves one exchange.
 *
 * @param random fixed only in tests, to replay an exchange the server's side wrote.
 */
public class PairingExchange(code: String, random: SecureRandom = SecureRandom()) {
    private val participant = JPAKEParticipant(DEVICE_ID, code.toCharArray(), JPAKEPrimeOrderGroups.NIST_3072, SHA256Digest(), random)
    private var key: ByteArray? = null

    /** What this end sends first. */
    public val round1: PairRound1 = participant.createRound1PayloadToSend().let {
        PairRound1(text(it.gx1), text(it.gx2), texts(it.knowledgeProofForX1), texts(it.knowledgeProofForX2))
    }

    /**
     * @return what this end sends second.
     * @throws PairingMessageException the message was refused.
     */
    public fun receive(r: PairRound1): PairRound2 = checked {
        participant.validateRound1PayloadReceived(
            JPAKERound1Payload(SERVER_ID, number(r.gx1), number(r.gx2), proof(r.proof1), proof(r.proof2)),
        )
        val round = participant.createRound2PayloadToSend()
        PairRound2(text(round.a), texts(round.knowledgeProofForX2s))
    }

    /**
     * Ends the exchange: [tag] works from here on.
     *
     * @throws PairingMessageException the message was refused.
     */
    public fun receive(r: PairRound2) {
        checked {
            participant.validateRound2PayloadReceived(JPAKERound2Payload(SERVER_ID, number(r.a), proof(r.proof)))
            key = MessageDigest.getInstance("SHA-256").digest(BigIntegers.asUnsignedByteArray(participant.calculateKeyingMaterial()))
        }
    }

    /**
     * What the device sends to show it got the same key, over the certificate it saw.
     *
     * @throws IllegalStateException the exchange hasn't finished.
     */
    public fun tag(session: String, fingerprint: String): String = tagOf("device", session, fingerprint)

    /** Whether [tag] is what the server sends when it got the same key and shows the same certificate. */
    public fun isServerTag(tag: String, session: String, fingerprint: String): Boolean =
        MessageDigest.isEqual(tag.encodeToByteArray(), tagOf("server", session, fingerprint).encodeToByteArray())

    private fun tagOf(side: String, session: String, fingerprint: String): String {
        val key = checkNotNull(key) { "The exchange hasn't finished." }
        val mac = Mac.getInstance(HMAC).apply { init(SecretKeySpec(key, HMAC)) }
        val message = "cozycouch-pair|$side|$session|${fingerprint.lowercase(Locale.ROOT)}"
        return Base64.getEncoder().encodeToString(mac.doFinal(message.encodeToByteArray()))
    }

    private companion object {
        // The protocol's original identities, which every server checks the proofs against.
        const val DEVICE_ID = "cozycouch-device"
        const val SERVER_ID = "cozycouch-server"
        const val HMAC = "HmacSHA256"

        // The group's numbers are 3072 bits. Anything longer is no answer of an honest peer, and costs time to work on.
        const val MAX_NUMBER_BYTES = 384
        const val MAX_NUMBER_TEXT = (MAX_NUMBER_BYTES + 2) / 3 * 4

        inline fun <T> checked(step: () -> T): T = try {
            step()
        } catch (e: CryptoException) {
            throw PairingMessageException(e)
        } catch (e: IllegalArgumentException) {
            throw PairingMessageException(e)
        } catch (e: ArithmeticException) {
            throw PairingMessageException(e)
        }

        fun number(text: String): BigInteger {
            if (text.isEmpty() || text.length > MAX_NUMBER_TEXT) throw PairingMessageException()
            val bytes = Base64.getDecoder().decode(text)
            if (bytes.isEmpty() || bytes.size > MAX_NUMBER_BYTES) throw PairingMessageException()
            return BigInteger(1, bytes)
        }

        fun proof(parts: List<String>): Array<BigInteger> =
            if (parts.size == 2) arrayOf(number(parts[0]), number(parts[1])) else throw PairingMessageException()

        fun text(number: BigInteger): String = Base64.getEncoder().encodeToString(BigIntegers.asUnsignedByteArray(number))

        fun texts(numbers: Array<BigInteger>): List<String> = numbers.map(::text)
    }
}

/** Joins a server on the local network with the 6-digit code it shows. */
public fun interface CodePairer {
    /**
     * @param address host and port with no scheme.
     * @param code the six digits.
     * @return an invite to redeem, with [address] as the first one to try.
     * @throws ApiException [ApiErrorCode.WrongCode]; [ApiErrorCode.NotFound] when the server shows no code, or no
     *   longer the one this exchange began with; [ApiErrorCode.Busy].
     * @throws ServerUnreachableException no usable answer.
     * @throws IdentityChangedException what answered couldn't show it holds the certificate it presented.
     */
    public suspend fun pair(address: String, code: String): InvitePayload
}

/**
 * There is no certificate to pin yet, so the connection takes whatever the server presents, holds it to that for the
 * rest of the exchange, and trusts nothing until the server has shown, by way of the code, that it saw the same one.
 * This client asks for nothing else.
 *
 * Keep in step with PairingClient.cs: the routes, the checks on the reply and what each failure is thrown as are the
 * protocol.
 */
public class PairingClient(private val io: CoroutineDispatcher = Dispatchers.IO) : CodePairer {
    override suspend fun pair(address: String, code: String): InvitePayload {
        val root = rootOf(address) ?: throw ServerUnreachableException()
        val trust = FirstSeenTrust()
        // Nothing to check the certificate against yet. The tags at the end do that, so a second one ends the exchange.
        val http = PinnedClient.builder(trust)
            .hostnameVerifier { _, session -> trust.isSeen(session.peerCertificates.firstOrNull()) }
            .build()

        return try {
            withContext(io) { withTimeoutOrNull(EXCHANGE_TIMEOUT) { exchange(http, root, address, code, trust) } }
                ?: throw if (trust.changed) IdentityChangedException() else ServerUnreachableException()
        } catch (e: IOException) {
            throw failure(trust, e)
        } catch (e: PairingMessageException) {
            throw failure(trust, e)
        } catch (e: IllegalArgumentException) {
            // A reply that isn't the JSON asked for: SerializationException is one of these.
            throw failure(trust, e)
        } finally {
            http.dispatcher.executorService.shutdown()
            http.connectionPool.evictAll()
        }
    }

    // Every check on the server's answers throws what the caller tells apart: unreachable, or another identity.
    @Suppress("ThrowsCount")
    private suspend fun exchange(http: OkHttpClient, root: String, address: String, code: String, trust: FirstSeenTrust): InvitePayload {
        val exchange = PairingExchange(code)
        val first =
            post(http, root + "pair/round1", ApiJson.encodeToString(PairRound1Request(exchange.round1)), PairRound1Reply.serializer())
        val session = first.session
        val mine = exchange.receive(first.round1)
        val second =
            post(http, root + "pair/round2", ApiJson.encodeToString(PairRound2Request(session, mine)), PairRound2Reply.serializer())
        exchange.receive(second.round2)

        val fingerprint = trust.seen ?: throw ServerUnreachableException()
        val confirm = ApiJson.encodeToString(PairConfirmRequest(session, exchange.tag(session, fingerprint)))
        val reply = post(http, root + "pair/confirm", confirm, PairConfirmReply.serializer())

        if (!exchange.isServerTag(reply.tag, session, fingerprint)) throw IdentityChangedException()
        val invite = Invite.decode(reply.invite) ?: throw ServerUnreachableException()
        if (!invite.fingerprint.equals(fingerprint, ignoreCase = true)) throw IdentityChangedException()

        // The address that just worked goes first.
        val addresses = listOf(address) + invite.addresses.filterNot { it.equals(address, ignoreCase = true) }
        return InvitePayload(invite.serverName, addresses, invite.fingerprint, invite.code)
    }

    private suspend fun <T> post(http: OkHttpClient, url: String, body: String, reply: DeserializationStrategy<T>): T {
        val request = Request.Builder().url(url).post(body.toRequestBody(JSON)).build()
        val (status, text) = http.newCall(request).await { response -> response.use { it.code to readLimited(it) } }
        if (status == HTTP_OK) return ApiJson.decodeFromString(reply, text)

        // With no code this didn't come from the API.
        val error = try {
            ApiJson.decodeFromString(ApiErrorBody.serializer(), text)
        } catch (_: IllegalArgumentException) {
            null
        }
        throw if (error == null) ServerUnreachableException() else ApiException(error.meaning)
    }

    private fun readLimited(response: Response): String {
        val source = response.body?.source() ?: return ""
        if (source.request(MAX_REPLY_BYTES + 1)) throw IOException("The reply is too long.")
        return source.buffer.readUtf8()
    }

    private fun failure(trust: FirstSeenTrust, cause: Exception): Exception =
        if (trust.changed) IdentityChangedException() else ServerUnreachableException(cause)

    private companion object {
        const val HTTP_OK = 200
        const val MAX_REPLY_BYTES = 64L * 1024

        // For the whole exchange, which includes the arithmetic at both ends.
        val EXCHANGE_TIMEOUT = 30.seconds
        val JSON = "application/json; charset=utf-8".toMediaType()
    }
}

/** Takes the first certificate a server presents and refuses any other after it. */
// Lint warns about any custom trust manager. This one refuses every certificate but the first.
@SuppressLint("CustomX509TrustManager")
private class FirstSeenTrust : X509TrustManager {
    private val first = AtomicReference<String?>(null)

    @Volatile
    var changed: Boolean = false
        private set

    val seen: String? get() = first.get()

    override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        throw CertificateException("This client checks no client certificates.")
    }

    override fun checkServerTrusted(chain: Array<out X509Certificate>?, authType: String?) {
        if (!isSeen(chain?.firstOrNull())) {
            changed = true
            throw CertificateException("The server presented a second certificate.")
        }
    }

    override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()

    fun isSeen(certificate: Certificate?): Boolean {
        if (certificate == null) return false
        val presented = PinnedClient.fingerprintOf(certificate)
        first.compareAndSet(null, presented)
        return first.get() == presented
    }
}
