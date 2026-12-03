package io.github.feluminais.reelcabin.connect

import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.Api
import io.github.feluminais.reelcabin.net.RedeemRequest
import io.github.feluminais.reelcabin.net.ServerEndpoint
import io.github.feluminais.reelcabin.net.ServerLocator
import io.github.feluminais.reelcabin.net.SessionReply
import io.github.feluminais.reelcabin.net.apiCall
import kotlinx.coroutines.CoroutineScope
import java.util.concurrent.atomic.AtomicReference

/** The two requests that make a device part of a library. */
public interface Joiner {
    /** Turns the code a nearby server shows into an invite, with [address] as the first one to try. */
    public suspend fun pair(address: String, code: String): Outcome<InvitePayload>

    /**
     * Spends [invite] on a token. With no [password] it only asks which form to show: the server refuses with
     * PasswordTooShort for a new account and WrongPassword for a known one.
     */
    public suspend fun redeem(invite: InvitePayload, password: String?, deviceName: String): Outcome<Joined>
}

/**
 * Sends both over the network. The redeem goes through an [Api] for the invite's server, made once per invite, so the
 * request carrying a password reuses the address the first one found.
 *
 * @param scope runs the network searches the [Api] asks for.
 */
public class ServerJoiner(
    private val finder: ServerFinder,
    private val scope: CoroutineScope,
    private val pairer: CodePairer = PairingClient(),
) : Joiner {
    private val current = AtomicReference<Joining?>(null)

    override suspend fun pair(address: String, code: String): Outcome<InvitePayload> = apiCall { pairer.pair(address, code) }

    override suspend fun redeem(invite: InvitePayload, password: String?, deviceName: String): Outcome<Joined> = apiCall {
        val joining = joiningFor(invite.endpoint)
        val reply = joining.api.send<SessionReply>("POST", REDEEM, RedeemRequest(invite.code, password, deviceName))
        Joined(joining.endpoint(), reply.token, reply.name)
    }

    private fun joiningFor(endpoint: ServerEndpoint): Joining =
        checkNotNull(current.updateAndGet { it?.takeIf { joining -> joining.server == endpoint } ?: Joining(endpoint) })

    private inner class Joining(val server: ServerEndpoint) {
        // Where a search found the server, when none of the invite's addresses worked.
        private val located = AtomicReference<String?>(null)

        // Nothing is signed in yet, so no request carries a token.
        val api = Api(server, { null }, ServerLocator(finder, server.fingerprint, scope, reached = located::set))

        /** The invite's server, with the address a search found first. */
        fun endpoint(): ServerEndpoint {
            val found = located.get() ?: return server
            return server.copy(addresses = listOf(found) + server.addresses.filterNot { it.equals(found, ignoreCase = true) })
        }
    }

    private companion object {
        const val REDEEM = "invites/redeem"
    }
}
