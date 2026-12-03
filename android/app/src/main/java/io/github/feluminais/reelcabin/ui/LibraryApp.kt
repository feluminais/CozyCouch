package io.github.feluminais.reelcabin.ui

import android.Manifest
import android.os.Build
import androidx.activity.compose.LocalActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Download
import androidx.compose.material.icons.filled.Home
import androidx.compose.material.icons.filled.Movie
import androidx.compose.material.icons.filled.Settings
import androidx.compose.material.icons.filled.Tv
import androidx.compose.material3.Icon
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.Scaffold
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.ProcessLifecycleOwner
import androidx.lifecycle.compose.LifecycleEventEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.compose.LocalViewModelStoreOwner
import androidx.lifecycle.viewmodel.compose.viewModel
import androidx.navigation.NavDestination
import androidx.navigation.NavDestination.Companion.hasRoute
import androidx.navigation.NavGraph.Companion.findStartDestination
import androidx.navigation.NavGraphBuilder
import androidx.navigation.NavHostController
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.currentBackStackEntryAsState
import androidx.navigation.compose.rememberNavController
import androidx.navigation.toRoute
import io.github.feluminais.reelcabin.R
import io.github.feluminais.reelcabin.downloads.DownloadProblem
import io.github.feluminais.reelcabin.downloads.DownloadsEvent
import io.github.feluminais.reelcabin.downloads.DownloadsViewModel
import io.github.feluminais.reelcabin.external.ExternalPlaybackViewModel
import io.github.feluminais.reelcabin.external.ExternalPlayers
import io.github.feluminais.reelcabin.library.Banner
import io.github.feluminais.reelcabin.library.ConnectionEvent
import io.github.feluminais.reelcabin.library.ConnectionViewModel
import io.github.feluminais.reelcabin.library.Frame
import io.github.feluminais.reelcabin.library.GridViewModel
import io.github.feluminais.reelcabin.library.HomeViewModel
import io.github.feluminais.reelcabin.library.LibrarySession
import io.github.feluminais.reelcabin.library.MediaKind
import io.github.feluminais.reelcabin.library.SearchViewModel
import io.github.feluminais.reelcabin.library.Sessions
import io.github.feluminais.reelcabin.library.SettingsEvent
import io.github.feluminais.reelcabin.library.SettingsViewModel
import io.github.feluminais.reelcabin.library.TitleEvent
import io.github.feluminais.reelcabin.library.TitleViewModel
import io.github.feluminais.reelcabin.party.PartyBarEvent
import io.github.feluminais.reelcabin.party.PartyBarViewModel
import io.github.feluminais.reelcabin.party.PartyProblem
import io.github.feluminais.reelcabin.player.MpvPlayer
import io.github.feluminais.reelcabin.player.PlayerViewModel
import io.github.feluminais.reelcabin.ui.downloads.problemText
import io.github.feluminais.reelcabin.ui.library.PageLoading
import kotlinx.serialization.Serializable
import java.io.File

@Serializable internal data object HomeRoute

@Serializable internal data object MoviesRoute

@Serializable internal data object ShowsRoute

@Serializable internal data object DownloadsRoute

@Serializable internal data object SettingsRoute

@Serializable internal data object SearchRoute

@Serializable internal data class TitleRoute(val id: Int)

@Serializable internal data class PlayerRoute(val titleId: Int, val fileId: Int)

private enum class Tab(val route: Any, val label: Int, val icon: ImageVector) {
    Home(HomeRoute, R.string.tab_home, Icons.Filled.Home),
    Movies(MoviesRoute, R.string.tab_movies, Icons.Filled.Movie),
    Shows(ShowsRoute, R.string.tab_shows, Icons.Filled.Tv),
    Downloads(DownloadsRoute, R.string.tab_downloads, Icons.Filled.Download),
    Settings(SettingsRoute, R.string.tab_settings, Icons.Filled.Settings),
    ;

    companion object {
        fun of(destination: NavDestination?): Tab? = destination?.let { entries.firstOrNull { tab -> it.hasRoute(tab.route::class) } }
    }
}

/** What the pages need from the phone for downloads: when to ask for notifications, and how another player reads a file. */
public class DownloadAccess(public val notifications: () -> Boolean, public val contentUri: (File) -> String)

/**
 * The library of the server this phone has joined. [onLeave] runs once the phone has signed out, from Settings or a
 * screen that covers the pages, or finds it has no saved connection; Connect comes next.
 */
@Composable
public fun LibraryApp(sessions: Sessions, access: DownloadAccess, onLeave: () -> Unit, modifier: Modifier = Modifier) {
    val opened by produceState<Opened?>(null, sessions) { value = Opened(sessions.current()) }
    val session = opened?.session
    when {
        opened == null -> PageLoading(modifier)
        session == null -> {
            val leave by rememberUpdatedState(onLeave)
            LaunchedEffect(opened) { leave() }
            PageLoading(modifier)
        }
        // The session owns the view models, so they end with it rather than with this screen.
        else -> key(session) {
            CompositionLocalProvider(LocalViewModelStoreOwner provides session) { SessionPages(session, access, onLeave, modifier) }
        }
    }
}

private class Opened(val session: LibrarySession?)

@Composable
private fun SessionPages(session: LibrarySession, access: DownloadAccess, onLeave: () -> Unit, modifier: Modifier = Modifier) {
    val connection: ConnectionViewModel = viewModel(factory = ConnectionViewModel.factory(session.monitor, session.signOut))
    val frame by connection.frame.collectAsStateWithLifecycle()
    // Kept here, so a covered page that clears returns to where the viewer was.
    val navController = rememberNavController()
    val snackbars = remember { SnackbarHostState() }
    val leave by rememberUpdatedState(onLeave)
    val signOutFailed = stringResource(R.string.connection_sign_out_failed)
    LaunchedEffect(connection) {
        connection.events.collect { event ->
            when (event) {
                ConnectionEvent.SignOutFailed -> snackbars.showSnackbar(signOutFailed)
            }
        }
    }

    PartyInBackground(session)
    when (val shown = frame) {
        is Frame.Covered -> CoveredScreen(shown, snackbars, connection::onRetry, connection::onSignOut, modifier)
        is Frame.Pages -> Pages(navController, session, access, shown.banner, connection::onRetry, modifier)
        Frame.Left -> {
            LaunchedEffect(shown) { leave() }
            PageLoading(modifier)
        }
    }
}

@Composable
private fun Pages(
    navController: NavHostController,
    session: LibrarySession,
    access: DownloadAccess,
    banner: Banner?,
    onRetry: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val entry by navController.currentBackStackEntryAsState()
    val tab = Tab.of(entry?.destination)
    val context = LocalContext.current.applicationContext
    val players = remember(context) { ExternalPlayers(context) }
    // The session's, so a page that hands a file over and the answer that comes back share it.
    val external: ExternalPlaybackViewModel = viewModel(
        factory = ExternalPlaybackViewModel.factory(
            session.library,
            session.streams,
            session.progress,
            session.preferences,
            players,
            session.downloads,
            access.contentUri,
        ),
    )
    val downloads: DownloadsViewModel =
        viewModel(factory = DownloadsViewModel.factory(session.downloads, session.downloadSource, access.notifications))
    val party: PartyBarViewModel = viewModel(factory = PartyBarViewModel.factory(session.party, session.parties))
    val bar by party.bar.collectAsStateWithLifecycle()
    val snackbars = remember { SnackbarHostState() }
    DownloadEvents(downloads, snackbars)
    PartyEvents(party, snackbars)
    PartyOpens(session, navController)
    val playing = entry?.destination?.hasRoute<PlayerRoute>() == true
    ExternalPlayback(
        external,
        players,
        snackbars,
        onPlayHere = { titleId, fileId -> navController.navigate(PlayerRoute(titleId, fileId)) },
        onHandedOver = { if (navController.currentDestination?.hasRoute<PlayerRoute>() == true) navController.popBackStack() },
    )
    // Each page keeps itself clear of the status bar; the bars below keep the pages clear of the navigation bar.
    Scaffold(
        modifier,
        contentWindowInsets = WindowInsets(0),
        snackbarHost = { SnackbarHost(snackbars) },
        // The player shows the bar above its picture.
        topBar = { bar?.takeIf { !playing }?.let { PartyBarView(it, party) } },
        bottomBar = {
            Column {
                // The player fills the screen, and a downloaded film plays on with no connection: no banner over it.
                if (banner != null && !playing) {
                    ConnectionBanner(banner, session.connection.endpoint.serverName, overNavigationBar = tab == null, onRetry = onRetry)
                }
                if (tab != null) BottomTabs(tab, onPick = { navController.openTab(it) })
            }
        },
    ) { padding ->
        NavHost(
            navController,
            startDestination = HomeRoute,
            modifier = Modifier
                .padding(padding)
                .consumeWindowInsets(padding),
        ) {
            tabs(navController, session, players, Shared(external, downloads, party))
            composable<SearchRoute> {
                val search: SearchViewModel = viewModel(factory = SearchViewModel.factory(session.library))
                val query by search.query.collectAsStateWithLifecycle()
                val results by search.results.collectAsStateWithLifecycle()
                SearchScreen(
                    query = query,
                    results = results,
                    images = session.images,
                    onQueryChange = search::onQueryChanged,
                    onOpen = { navController.navigate(TitleRoute(it)) },
                    onBack = { navController.navigateUp() },
                )
            }
            composable<TitleRoute> { backStackEntry ->
                TitlePage(navController, session, Shared(external, downloads, party), backStackEntry.toRoute<TitleRoute>().id)
            }
            composable<PlayerRoute> { backStackEntry ->
                PlayerPage(navController, session, Shared(external, downloads, party), backStackEntry.toRoute())
            }
        }
    }
}

@Composable
private fun TitlePage(navController: NavHostController, session: LibrarySession, shared: Shared, id: Int) {
    val title: TitleViewModel = viewModel(factory = TitleViewModel.factory(session.library, id, session.progress.pending))
    val state by title.state.collectAsStateWithLifecycle()
    // Back from the player: the page reads where the film stopped.
    LifecycleEventEffect(Lifecycle.Event.ON_RESUME) { title.onShown() }
    LifecycleEventEffect(Lifecycle.Event.ON_PAUSE) { title.onHidden() }
    val byFile by shared.downloads.byFile.collectAsStateWithLifecycle()
    val snackbars = remember { SnackbarHostState() }
    val notSaved = stringResource(R.string.title_mark_not_saved)
    LaunchedEffect(title) {
        title.events.collect { event ->
            when (event) {
                TitleEvent.MarkNotSaved -> snackbars.showSnackbar(notSaved)
            }
        }
    }
    TitleScreen(
        state = state,
        images = session.images,
        snackbars = snackbars,
        onSeasonPick = title::onSeasonPicked,
        onWatchedChange = title::onWatchedChanged,
        onRetry = title::onRetry,
        onBack = { navController.navigateUp() },
        onPlay = { fileId -> shared.external.onPlay(id, fileId) },
        onOpenElsewhere = { fileId -> shared.external.onOpenElsewhere(id, fileId) },
        downloads = byFile,
        onDownload = { fileIds -> shared.downloads.onDownload(id, fileIds) },
        onWatchTogether = shared.party::onWatchTogether,
    )
}

@Composable
private fun PlayerPage(navController: NavHostController, session: LibrarySession, shared: Shared, route: PlayerRoute) {
    val context = LocalContext.current.applicationContext
    val external = shared.external
    val player: PlayerViewModel = viewModel(
        factory = PlayerViewModel.factory(
            session.library,
            session.streams,
            session.progress,
            route.titleId,
            route.fileId,
            session.downloads,
            session.party,
        ) { MpvPlayer(context) },
    )
    val state by player.state.collectAsStateWithLifecycle()
    val playback by player.playback.collectAsStateWithLifecycle()
    val bar by shared.party.bar.collectAsStateWithLifecycle()
    // Locked, or another app in front: the film waits where it was. A turn of the phone also stops the activity, to
    // make it anew; the player lives on in its view model and only its surface is handed over, so it plays on.
    val activity = LocalActivity.current
    LifecycleEventEffect(Lifecycle.Event.ON_STOP) {
        if (activity?.isChangingConfigurations != true) player.onLeft()
    }
    LifecycleEventEffect(Lifecycle.Event.ON_START) { player.onShown() }
    PlayerScreen(
        state = state,
        playback = playback,
        output = player.output,
        actions = player,
        onPlayNext = { next ->
            navController.navigate(PlayerRoute(route.titleId, next)) { popUpTo<PlayerRoute> { inclusive = true } }
        },
        // Paused and saved while the viewer picks; the other player starts where this one was. A session plays only
        // in the built-in player.
        onOpenElsewhere = if (bar == null) {
            {
                player.onLeft()
                external.onOpenElsewhere(route.titleId, route.fileId, playback.positionS.takeIf { it > 0 })
            }
        } else {
            null
        },
        onBack = { navController.navigateUp() },
        partyBar = bar?.let { shown -> { PartyBarView(shown, shared.party) } },
    )
}

/** The view models the pages share, in the session's store. */
private class Shared(val external: ExternalPlaybackViewModel, val downloads: DownloadsViewModel, val party: PartyBarViewModel)

/** Says why a session couldn't be started or joined. */
@Composable
private fun PartyEvents(party: PartyBarViewModel, snackbars: SnackbarHostState) {
    val problems = mapOf(
        PartyProblem.Unreachable to stringResource(R.string.player_unreachable),
        PartyProblem.Gone to stringResource(R.string.party_gone),
        PartyProblem.NotShared to stringResource(R.string.player_not_shared),
        PartyProblem.Failed to stringResource(R.string.party_failed),
    )
    LaunchedEffect(party) {
        party.events.collect { event ->
            when (event) {
                is PartyBarEvent.NotEntered -> snackbars.showSnackbar(problems.getValue(event.problem))
            }
        }
    }
}

/** The room's file opens in the built-in player, in place of one already open. */
@Composable
private fun PartyOpens(session: LibrarySession, navController: NavHostController) {
    LaunchedEffect(session) {
        session.party.opens.collect { open ->
            navController.navigate(PlayerRoute(open.titleId, open.fileId)) { popUpTo<PlayerRoute> { inclusive = true } }
        }
    }
}

/** The app out of sight for long leaves the session; back in time, it stays. */
@Composable
private fun PartyInBackground(session: LibrarySession) {
    DisposableEffect(session) {
        val app = ProcessLifecycleOwner.get().lifecycle
        val observer = LifecycleEventObserver { _, event ->
            when (event) {
                Lifecycle.Event.ON_STOP -> session.party.onBackground()
                Lifecycle.Event.ON_START -> session.party.onForeground()
                else -> Unit
            }
        }
        app.addObserver(observer)
        onDispose { app.removeObserver(observer) }
    }
}

/** Says what came of a download asked for, and asks for the notification permission once the first is queued. */
@Composable
private fun DownloadEvents(downloads: DownloadsViewModel, snackbars: SnackbarHostState) {
    val problems = DownloadProblem.entries.associateWith { problemText(it) }
    val notRemoved = stringResource(R.string.downloads_not_removed)
    // The answer changes nothing: without the permission the download runs with its notification out of sight.
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {}
    LaunchedEffect(downloads) {
        downloads.events.collect { event ->
            when (event) {
                is DownloadsEvent.Refused -> snackbars.showSnackbar(problems.getValue(event.problem))
                // Sent only on Android 13 and newer, where the permission exists.
                DownloadsEvent.AskNotifications -> if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    permission.launch(Manifest.permission.POST_NOTIFICATIONS)
                }
                DownloadsEvent.NotRemoved -> snackbars.showSnackbar(notRemoved)
            }
        }
    }
}

private fun NavGraphBuilder.tabs(navController: NavHostController, session: LibrarySession, players: ExternalPlayers, shared: Shared) {
    val open: (Int) -> Unit = { navController.navigate(TitleRoute(it)) }
    val search: () -> Unit = { navController.navigate(SearchRoute) }
    composable<HomeRoute> {
        val home: HomeViewModel = viewModel(factory = HomeViewModel.factory(session.library))
        val state by home.state.collectAsStateWithLifecycle()
        val rooms by shared.party.rooms.collectAsStateWithLifecycle()
        HomeScreen(
            state,
            session.images,
            onOpen = open,
            onSearch = search,
            onRetry = home::onRetry,
            rooms = rooms,
            onJoin = shared.party::onJoin,
        )
    }
    composable<MoviesRoute> {
        val movies: GridViewModel = viewModel(factory = GridViewModel.factory(session.library, MediaKind.Movie))
        val state by movies.state.collectAsStateWithLifecycle()
        GridScreen(
            title = stringResource(R.string.tab_movies),
            empty = stringResource(R.string.library_no_movies),
            state = state,
            images = session.images,
            onOpen = open,
            onSearch = search,
            onRetry = movies::onRetry,
        )
    }
    composable<ShowsRoute> {
        val shows: GridViewModel = viewModel(factory = GridViewModel.factory(session.library, MediaKind.Show))
        val state by shows.state.collectAsStateWithLifecycle()
        GridScreen(
            title = stringResource(R.string.tab_shows),
            empty = stringResource(R.string.library_no_shows),
            state = state,
            images = session.images,
            onOpen = open,
            onSearch = search,
            onRetry = shows::onRetry,
        )
    }
    composable<DownloadsRoute> {
        val state by shared.downloads.state.collectAsStateWithLifecycle()
        DownloadsScreen(
            state,
            session.images,
            onPlay = shared.external::onPlay,
            onRetry = shared.downloads::onRetry,
            onRemove = shared.downloads::onRemove,
        )
    }
    composable<SettingsRoute> {
        val settings: SettingsViewModel = viewModel(
            factory = SettingsViewModel.factory(session.account, session.preferences, session.signOut, session.downloads.all, players),
        )
        val state by settings.state.collectAsStateWithLifecycle()
        val snackbars = remember { SnackbarHostState() }
        val signOutFailed = stringResource(R.string.connection_sign_out_failed)
        val notSaved = stringResource(R.string.settings_player_not_saved)
        LaunchedEffect(settings) {
            settings.events.collect { event ->
                when (event) {
                    SettingsEvent.SignOutFailed -> snackbars.showSnackbar(signOutFailed)
                    SettingsEvent.NotSaved -> snackbars.showSnackbar(notSaved)
                }
            }
        }
        SettingsScreen(
            state,
            snackbars,
            onPlayerChange = settings::onPlayerChosen,
            onAnotherPlayerPick = settings::onAnotherPlayerPicked,
            onPickerDismiss = settings::onPickerDismissed,
            onSignOut = settings::onSignOut,
        )
    }
}

@Composable
private fun BottomTabs(current: Tab, onPick: (Tab) -> Unit, modifier: Modifier = Modifier) {
    NavigationBar(modifier) {
        Tab.entries.forEach { tab ->
            NavigationBarItem(
                selected = tab == current,
                onClick = { onPick(tab) },
                icon = { Icon(tab.icon, contentDescription = null) },
                label = { Text(stringResource(tab.label)) },
            )
        }
    }
}

/** One page per tab: going back to a tab finds it as it was left, and Back from any tab ends at Home. */
private fun NavHostController.openTab(tab: Tab) {
    navigate(tab.route) {
        popUpTo(graph.findStartDestination().id) { saveState = true }
        launchSingleTop = true
        restoreState = true
    }
}
