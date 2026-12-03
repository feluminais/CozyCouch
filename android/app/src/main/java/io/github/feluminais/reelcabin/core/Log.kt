package io.github.feluminais.reelcabin.core

/**
 * The app's one way to log, over android.util.Log. Tags are short feature names ("Connect", "Api"). A line never
 * holds a token, a fingerprint, an invite or a file path: the log can be read by anyone with the phone on a cable.
 */
public object Log {
    public fun d(tag: String, message: String, throwable: Throwable? = null) {
        android.util.Log.d(PREFIX + tag, message, throwable)
    }

    public fun w(tag: String, message: String, throwable: Throwable? = null) {
        android.util.Log.w(PREFIX + tag, message, throwable)
    }

    public fun e(tag: String, message: String, throwable: Throwable? = null) {
        android.util.Log.e(PREFIX + tag, message, throwable)
    }

    private const val PREFIX = "ReelCabin."
}
