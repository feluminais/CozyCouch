package io.github.feluminais.reelcabin

import android.app.Application

public class ReelCabinApp : Application() {
    public lateinit var container: AppContainer
        private set

    override fun onCreate() {
        super.onCreate()
        container = AppContainer(this)
    }
}
