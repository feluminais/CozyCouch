package io.github.feluminais.reelcabin.library

import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import io.github.feluminais.reelcabin.core.Outcome
import io.github.feluminais.reelcabin.net.ContinueItem
import io.github.feluminais.reelcabin.net.TitleCard
import kotlinx.coroutines.Job
import kotlinx.coroutines.async
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

/** [failed]: nothing could be read yet. Once something has been, a failure leaves it on screen. */
public data class HomeState(
    val continueWatching: List<ContinueItem> = emptyList(),
    val recent: List<TitleCard> = emptyList(),
    val loading: Boolean = true,
    val failed: Boolean = false,
) {
    /** Read, and nothing is shared with this account. */
    val isEmpty: Boolean
        get() = !loading && !failed && continueWatching.isEmpty() && recent.isEmpty()
}

/** Home: Continue watching and Recently added, read again whenever the library changes. */
public class HomeViewModel(private val library: LibraryRepository) : ViewModel() {
    private val _state = MutableStateFlow(HomeState())
    public val state: StateFlow<HomeState> = _state.asStateFlow()

    private var loading: Job? = null
    private var read = false

    init {
        load()
        viewModelScope.launch { library.changed.collect { load() } }
    }

    public fun onRetry() {
        load()
    }

    private fun load() {
        loading?.cancel()
        loading = viewModelScope.launch {
            val continuing = async { library.continueWatching() }
            val recent = library.recent()
            val playing = continuing.await()
            read = read || playing is Outcome.Ok || recent is Outcome.Ok
            _state.update {
                it.copy(
                    continueWatching = (playing as? Outcome.Ok)?.value ?: it.continueWatching,
                    recent = (recent as? Outcome.Ok)?.value ?: it.recent,
                    loading = false,
                    failed = !read,
                )
            }
        }
    }

    public companion object {
        public fun factory(library: LibraryRepository): ViewModelProvider.Factory = viewModelFactory {
            initializer { HomeViewModel(library) }
        }
    }
}
