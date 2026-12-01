using CozyCouch.Core.Metadata;
using CozyCouch.Core.Settings;
using CozyCouch.Core.Storage;

namespace CozyCouch.Core.Library;

public sealed class SearchService(
    ILibrary library,
    IMetadataProvider provider,
    Connectivity connectivity,
    TitleStore titles,
    ViewerAccess? access = null,
    Viewer? viewer = null,
    RecentSearchStore? recents = null,
    MetadataRefresher? refresher = null,
    IWatchlist? watchlist = null,
    Func<RatingSource>? lead = null) : ISearchService
{
    public const int MaxLibraryResults = 10;
    public const int MaxOnlineResults = 10;
    public const int MaxPeopleResults = 3;
    public const int MinOnlineQueryLength = 2;
    private const int MaxKeptSeasons = 300;

    // Seasons answered this run, for a provider that stores none itself.
    private readonly Dictionary<(int TmdbId, int Season), SeasonDetails> _seasons = [];

    private static readonly IReadOnlyList<PaletteCommand> AllCommands =
    [
        new("rescan", "Rescan library"),
        new("settings", "Open settings"),
        new("hidden", "Show hidden items"),
    ];

    public async Task<SearchResults> SearchAsync(string query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var text = query.Trim();

        // Local first: the palette shows these while TMDB is still thinking.
        IReadOnlyList<TitleCard> local = text.Length == 0 ? [] : library.SearchLocal(text, MaxLibraryResults);

        if (text.Length < MinOnlineQueryLength) return new SearchResults(local, [], OnlineState.TooShort);
        if (!connectivity.IsOnline) return new SearchResults(local, [], OnlineState.Offline);

        try
        {
            var found = await provider.SearchEverythingAsync(text, ct).ConfigureAwait(false);
            var online = found.Titles.Take(MaxOnlineResults)
                .Select(c => new OnlineResult(c, ReachableTitleId(c)))
                .ToList();
            return new SearchResults(local, online, OnlineState.Ok, found.People.Take(MaxPeopleResults).ToList());
        }
        catch (MetadataUnavailableException e)
        {
            return new SearchResults(local, [], StateOf(e.Reason));
        }
    }

    /// <summary>The local title of an online hit, left out when the viewer can't reach it so a search doesn't reveal it.</summary>
    private int? ReachableTitleId(SearchCandidate candidate)
    {
        var id = titles.ByTmdb(candidate.TmdbId, candidate.Kind)?.Id;
        if (id is null || viewer is not { SeesHidden: false }) return id;

        ArgumentNullException.ThrowIfNull(access);
        return access.CanReachTitle(viewer, id.Value) ? id : null;
    }

    public bool CanRefresh => refresher is not null && viewer is null;

    public Task<RefreshOutcome> RefreshTitleAsync(int tmdbId, TitleKind kind, CancellationToken ct) =>
        RunRefreshAsync(tmdbId, kind, () => refresher!.RefreshAsync(tmdbId, kind, ct));

    public Task<RefreshOutcome> RefreshIfDueAsync(int tmdbId, TitleKind kind, CancellationToken ct) =>
        RunRefreshAsync(tmdbId, kind, () => refresher!.RefreshIfDueAsync(tmdbId, kind, ct));

    public Task<RefreshOutcome> ConfirmTitleAsync(int tmdbId, TitleKind kind, CancellationToken ct) =>
        RunRefreshAsync(tmdbId, kind, () => refresher!.ConfirmAsync(tmdbId, kind, ct));

    private async Task<RefreshOutcome> RunRefreshAsync(int tmdbId, TitleKind kind, Func<Task<RefreshOutcome>> refresh)
    {
        if (!CanRefresh) return new RefreshOutcome(RefreshState.NotAllowed);

        var outcome = await refresh().ConfigureAwait(false);
        if (outcome.State == RefreshState.Updated && kind == TitleKind.Show) ForgetSeasons(tmdbId);

        return outcome;
    }

    // What was kept for a show is from before the refresh.
    private void ForgetSeasons(int tmdbId)
    {
        lock (_seasons)
        {
            foreach (var key in _seasons.Keys.Where(k => k.TmdbId == tmdbId).ToList()) _seasons.Remove(key);
        }
    }

    public async Task<TitleDetails?> GetOnlineDetailsAsync(int tmdbId, TitleKind kind, CancellationToken ct)
    {
        if (!connectivity.IsOnline) return watchlist?.Saved(tmdbId, kind);

        // A title the person already has might have been renewed, and searching for it may be how they check.
        if (CanRefresh && titles.ByTmdb(tmdbId, kind) is not null) await ConfirmTitleAsync(tmdbId, kind, ct).ConfigureAwait(false);

        try
        {
            return await provider.GetTitleAsync(tmdbId, kind, ct).ConfigureAwait(false);
        }
        catch (MetadataUnavailableException e)
        {
            if (e.Reason == UnavailableReason.Offline) connectivity.ReportOffline();
            return null;
        }
    }

    public async Task<PersonCredits?> GetPersonCreditsAsync(int personId, CancellationToken ct)
    {
        if (!connectivity.IsOnline) return null;

        try
        {
            return await provider.GetPersonCreditsAsync(personId, ct).ConfigureAwait(false);
        }
        catch (MetadataUnavailableException e)
        {
            if (e.Reason == UnavailableReason.Offline) connectivity.ReportOffline();
            return null;
        }
    }

    public async Task<SeasonDetails?> GetOnlineSeasonAsync(int tmdbId, int season, CancellationToken ct)
    {
        var key = (tmdbId, season);
        lock (_seasons)
        {
            // Kept with both ratings, so a season kept before the shown rating changed shows the new one.
            if (!provider.KeepsSeasons && _seasons.TryGetValue(key, out var kept))
                return lead is null ? kept : RatingProjection.Apply(kept, lead());
        }

        // Not kept for the run: the next ask, online again, may have a newer one.
        if (!connectivity.IsOnline)
            return watchlist?.SavedSeason(tmdbId, season) ?? provider.StoredSeason(tmdbId, season);

        try
        {
            var details = await provider.GetSeasonWithOverviewsAsync(tmdbId, season, ct).ConfigureAwait(false);
            // A copy kept here would outlive the provider's own, which it refreshes and completes when it is asked.
            if (provider.KeepsSeasons) return details;

            lock (_seasons)
            {
                if (_seasons.Count >= MaxKeptSeasons) _seasons.Clear(); // a few hundred seasons is a long session
                _seasons[key] = details;
            }

            return details;
        }
        catch (MetadataUnavailableException e)
        {
            if (e.Reason == UnavailableReason.Offline) connectivity.ReportOffline();
            return null;
        }
    }

    public IReadOnlyList<string> RecentSearches() => recents?.Recent() ?? [];

    public void RememberSearch(string query) => recents?.Add(query);

    public IReadOnlyList<PaletteCommand> Commands(string filter) => PaletteCommands.Filter(AllCommands, filter);

    private OnlineState StateOf(UnavailableReason reason)
    {
        switch (reason)
        {
            case UnavailableReason.NoKey:
                return OnlineState.NoKey;
            case UnavailableReason.KeyRejected:
                return OnlineState.KeyRejected;
            case UnavailableReason.RateLimited:
                return OnlineState.Limited;
            case UnavailableReason.Offline:
                connectivity.ReportOffline();
                return OnlineState.Offline;
            default:
                return OnlineState.Offline;
        }
    }
}
