package io.github.feluminais.reelcabin

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.job
import kotlinx.coroutines.runBlocking

/**
 * The view models a test made. A test ends them with [clear] before `Dispatchers.resetMain()`, as leaving a screen
 * does: a request still waiting on the test's server would otherwise resume on the real Main dispatcher, which a
 * unit test lacks, and the coroutines test library throws that in the next test's `runTest`.
 */
internal class TestViewModels {
    private val made = mutableListOf<ViewModel>()

    fun <T : ViewModel> add(viewModel: T): T = viewModel.also(made::add)

    fun clear() {
        runBlocking { made.forEach { it.viewModelScope.coroutineContext.job.cancelAndJoin() } }
        made.clear()
    }
}
