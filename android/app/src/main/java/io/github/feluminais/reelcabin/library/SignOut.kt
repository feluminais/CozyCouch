package io.github.feluminais.reelcabin.library

import io.github.feluminais.reelcabin.connect.Account
import io.github.feluminais.reelcabin.core.Log
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.Api
import io.github.feluminais.reelcabin.net.ConnectionMonitor
import io.github.feluminais.reelcabin.net.apiCall

/**
 * Ends this phone's session: the server is told when it can still hear it, then the token and the saved connection go,
 * so the next screen is Connect. A server that can't be told keeps its side of the session, which its owner can end.
 *
 * Keep in step with ViewerAccount.SignOutAsync in ViewerAccount.cs: which states skip telling the server.
 */
public class SignOut(private val api: Api, private val monitor: ConnectionMonitor, private val account: Account) {
    public suspend operator fun invoke(): Outcome<Unit> {
        // Signed out already, or behind another certificate or version: nothing it says can reach this session.
        if (!monitor.state.value.isFinal) {
            val told = apiCall { api.send<Unit>("POST", SIGN_OUT) }
            if (told is Outcome.Err) Log.w(TAG, "The server wasn't told: ${told.error.javaClass.simpleName}")
        }
        return account.signOut()
    }

    private companion object {
        const val TAG = "SignOut"
        const val SIGN_OUT = "sign-out"
    }
}
