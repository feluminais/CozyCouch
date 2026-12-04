package io.github.feluminais.reelcabin

import android.app.Application
import android.os.Build
import io.github.feluminais.reelcabin.core.Log
import io.github.feluminais.reelcabin.core.LogFile
import java.io.File

public class ReelCabinApp : Application() {
    public lateinit var container: AppContainer
        private set

    override fun onCreate() {
        super.onCreate()
        val logs = LogFile(File(filesDir, LOG_FOLDER))
        Log.file = logs
        val about = about()
        Log.d("App", "Started: $about")
        container = AppContainer(this, logs, about)
    }

    /** The app's version, Android's and the phone's model, for the top of a shared log. */
    private fun about(): String {
        val info = packageManager.getPackageInfo(packageName, 0)
        return "ReelCabin ${info.versionName} (${info.longVersionCode}), Android ${Build.VERSION.RELEASE} " +
            "(SDK ${Build.VERSION.SDK_INT}), ${Build.MANUFACTURER} ${Build.MODEL}"
    }

    private companion object {
        // Keep in step with the log path in res/xml/download_paths.xml.
        const val LOG_FOLDER = "logs"
    }
}
