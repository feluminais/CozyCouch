package io.github.feluminais.reelcabin.net

import io.github.feluminais.reelcabin.connect.FoundServer
import io.github.feluminais.reelcabin.connect.ServerFinder
import kotlinx.coroutines.CoroutineScope
import okhttp3.mockwebserver.MockWebServer
import okhttp3.tls.HandshakeCertificates
import okhttp3.tls.HeldCertificate
import java.net.ServerSocket

/** A server's self-signed certificate, as the desktop makes one, and what the client pins of it. */
internal object TestCertificate {
    val held: HeldCertificate = HeldCertificate.Builder().commonName("ReelCabin").addSubjectAlternativeName("127.0.0.1").build()
    val fingerprint: String = PinnedClient.fingerprintOf(held.certificate)
}

/** A MockWebServer on HTTPS with [TestCertificate], started. */
internal fun httpsServer(): MockWebServer = MockWebServer().apply {
    useHttps(HandshakeCertificates.Builder().heldCertificate(TestCertificate.held).build().sslSocketFactory(), false)
    start()
}

internal val MockWebServer.address: String get() = "127.0.0.1:$port"

/** An address nothing listens on. */
internal fun deadAddress(): String = ServerSocket(0).use { "127.0.0.1:${it.localPort}" }

/** Finds whatever it is given, and counts the searches. */
internal class FakeFinder(private vararg val addresses: String) : ServerFinder {
    var searches: Int = 0
        private set

    override suspend fun find(fingerprint: String?): List<FoundServer> {
        searches++
        return addresses.map { FoundServer(it, TestCertificate.fingerprint, null, 1) }
    }
}

internal fun testApi(
    scope: CoroutineScope,
    vararg addresses: String,
    token: String? = null,
    finder: ServerFinder = FakeFinder(),
    reached: (String) -> Unit = {},
): Api = Api(
    ServerEndpoint("Test library", addresses.toList(), TestCertificate.fingerprint),
    { token },
    ServerLocator(finder, TestCertificate.fingerprint, scope, reached),
)
