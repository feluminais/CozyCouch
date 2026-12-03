package io.github.feluminais.reelcabin.net

import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.mockwebserver.MockResponse
import okhttp3.mockwebserver.MockWebServer
import okhttp3.tls.HandshakeCertificates
import okhttp3.tls.HeldCertificate
import org.junit.After
import org.junit.Test
import java.io.IOException
import kotlin.test.assertEquals
import kotlin.test.assertFailsWith

class PinnedClientTest {
    private val server = MockWebServer()

    @After
    fun stop() {
        server.shutdown()
    }

    // The server's certificate names some other host, and the client reaches it by address.
    @Test
    fun RightPin_AnyHostname_Connects() {
        val certificate = certificate(host = "someone-else.example")
        serve(certificate)

        assertEquals("ok", get(PinnedClient.create(PinnedClient.fingerprintOf(certificate.certificate))))
    }

    @Test
    fun CaSignedCertWithAnotherKey_IsRefused() {
        val pinned = certificate()
        val authority = HeldCertificate.Builder().certificateAuthority(0).commonName("Some public CA").build()
        val impostor = certificate(signedBy = authority)
        serve(impostor, authority)

        // Valid for this host to anyone who trusts the CA, as a public CA's certificate would be.
        val trusting = HandshakeCertificates.Builder().addTrustedCertificate(authority.certificate).build()
        assertEquals("ok", get(OkHttpClient.Builder().sslSocketFactory(trusting.sslSocketFactory(), trusting.trustManager).build()))

        assertFailsWith<IOException> { get(PinnedClient.create(PinnedClient.fingerprintOf(pinned.certificate))) }
    }

    @Test
    fun NoPin_IsRefused() {
        val certificate = certificate()
        serve(certificate)

        assertFailsWith<IOException> { get(PinnedClient.create("")) }
        assertFailsWith<IOException> { get(PinnedClient.create("not a fingerprint")) }
    }

    private fun certificate(host: String = "127.0.0.1", signedBy: HeldCertificate? = null): HeldCertificate =
        HeldCertificate.Builder()
            .commonName(host)
            .addSubjectAlternativeName(host)
            .apply { if (signedBy != null) signedBy(signedBy) }
            .build()

    private fun serve(certificate: HeldCertificate, authority: HeldCertificate? = null) {
        val chain = listOfNotNull(authority?.certificate).toTypedArray()
        val handshake = HandshakeCertificates.Builder().heldCertificate(certificate, *chain).build()
        server.useHttps(handshake.sslSocketFactory(), false)
        repeat(2) { server.enqueue(MockResponse().setBody("ok")) }
        server.start()
    }

    private fun get(client: OkHttpClient): String =
        client.newCall(Request.Builder().url("https://127.0.0.1:${server.port}/").build()).execute().use { it.body!!.string() }
}
