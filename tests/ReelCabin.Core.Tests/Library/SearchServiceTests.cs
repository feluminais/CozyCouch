using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Remote;
using ReelCabin.Core.Settings;
using ReelCabin.Core.Storage;
using ReelCabin.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Library;

public sealed class SearchServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-test-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly FakeMetadataProvider _tmdb = new();
    private readonly FakeLibrary _library = new();
    private readonly LibraryDatabase _db;
    private readonly TitleStore _titles;
    private readonly Connectivity _connectivity;
    private readonly SearchService _service;

    public SearchServiceTests()
    {
        _db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _titles = new TitleStore(_db, _clock);
        _connectivity = new Connectivity(_ => Task.FromResult(false), _clock, new ActivityHub(_clock));
        _service = new SearchService(_library, _tmdb, _connectivity, _titles);
    }

    public void Dispose()
    {
        _connectivity.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TitleCard Card(int id, string name, TitleKind kind = TitleKind.Movie) =>
        new(id, kind, name, 2021, null, "/p.jpg", 7.8, false, false, false, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

    private static SearchCandidate Hit(int tmdbId, string name, TitleKind kind = TitleKind.Movie) =>
        new(tmdbId, kind, name, null, 2021, 50, 8.1, "/o.jpg", null);

    private static TitleDetails Details(int tmdbId, string name, TitleKind kind = TitleKind.Movie) =>
        new(tmdbId, kind, name, 2021, null, "An overview.", 8.1, "/o.jpg", 155, []);

    // ---- Confirming a library title, and refreshing ----

    private sealed record Wired(SearchService Service, MetadataCache Cache, MetadataRefresher Refresher);

    private Wired WireWithRefresher(Viewer? viewer = null)
    {
        var cache = new MetadataCache(
            _tmdb, new MetadataCacheStore(_db, _clock), (id, kind) => _titles.ByTmdb(id, kind) is not null,
            () => RatingSource.Tmdb, null, _clock);
        var refresher = new MetadataRefresher(cache, _titles, _connectivity, new ActivityHub(_clock), _clock);
        var service = new SearchService(_library, cache, _connectivity, _titles, viewer: viewer, refresher: refresher);
        return new Wired(service, cache, refresher);
    }

    private static TitleDetails Show(int id, bool ongoing, params int[] seasons) =>
        new(id, TitleKind.Show, "Show", 2011, ongoing ? null : 2019, "An overview.", 8.1, "/o.jpg", 60, seasons, Ongoing: ongoing);

    [Fact]
    public async Task OnlineDetails_ForALibraryTitle_ConfirmWithTmdb_InsteadOfUsingTheCache()
    {
        var wired = WireWithRefresher();
        _titles.Upsert(Show(1399, ongoing: false, 1));
        _tmdb.OnTitle(Show(1399, ongoing: false, 1));
        await wired.Cache.GetTitleAsync(1399, TitleKind.Show, Ct);
        _tmdb.OnTitle(Show(1399, ongoing: true, 1, 2)); // renewed since

        var details = (await wired.Service.GetOnlineDetailsAsync(1399, TitleKind.Show, Ct)).Value;

        Assert.True(details!.Ongoing);
        Assert.Equal(2, _tmdb.TitleFetches.Count);
    }

    [Fact]
    public async Task OnlineDetails_ForATitleNotInTheLibrary_UseTheCacheForADay()
    {
        var wired = WireWithRefresher();
        _tmdb.OnTitle(Show(1399, ongoing: false, 1));

        await wired.Service.GetOnlineDetailsAsync(1399, TitleKind.Show, Ct);
        await wired.Service.GetOnlineDetailsAsync(1399, TitleKind.Show, Ct);

        Assert.Single(_tmdb.TitleFetches);
    }

    [Fact]
    public async Task OnlineSeason_RetriesAnImdbFailureThroughTheMetadataCache()
    {
        const string imdbId = "tt0944947";
        var imdb = new FakeRatingLookup { Unavailable = UnavailableReason.RateLimited };
        var cache = new MetadataCache(_tmdb, new MetadataCacheStore(_db, _clock), (_, _) => false,
            () => RatingSource.Imdb, imdb, _clock);
        var service = new SearchService(_library, cache, _connectivity, _titles);
        _tmdb.OnTitle(Show(1399, ongoing: false, 1) with { ImdbId = imdbId })
            .OnSeason(1399, new SeasonDetails(1, [new EpisodeDetails(1, 1, "Pilot", 50, null, Rating: 8.1)]));
        await cache.GetTitleAsync(1399, TitleKind.Show, Ct);

        var first = (await service.GetOnlineSeasonAsync(1399, 1, Ct)).Value;
        imdb.Unavailable = null;
        imdb.OnSeason(imdbId, 1, (1, 9.2));
        var second = (await service.GetOnlineSeasonAsync(1399, 1, Ct)).Value;

        Assert.Equal(8.1, first!.Episodes[0].Rating);
        Assert.Equal(9.2, second!.Episodes[0].Rating);
        Assert.Single(_tmdb.SeasonFetches);
    }

    [Fact]
    public async Task AConfirmThatUpdated_ClearsTheKeptSeasonsOfThatShow()
    {
        var wired = WireWithRefresher();
        _titles.Upsert(Show(1399, ongoing: true, 1));
        _tmdb.OnTitle(Show(1399, ongoing: true, 1))
            .OnSeason(1399, new SeasonDetails(1, [new EpisodeDetails(1, 1, "Old", 50, null)]));
        await wired.Cache.GetTitleAsync(1399, TitleKind.Show, Ct);
        var first = (await wired.Service.GetOnlineSeasonAsync(1399, 1, Ct)).Value;
        _tmdb.OnSeason(1399, new SeasonDetails(1, [new EpisodeDetails(1, 1, "New", 50, null)]));

        await wired.Service.ConfirmTitleAsync(1399, TitleKind.Show, Ct);
        var second = (await wired.Service.GetOnlineSeasonAsync(1399, 1, Ct)).Value;

        Assert.Equal("Old", first!.Episodes[0].Name);
        Assert.Equal("New", second!.Episodes[0].Name);
    }

    [Fact]
    public async Task AViewersSearch_NeverConfirms_AndCannotRefresh()
    {
        var wired = WireWithRefresher(viewer: new Viewer(2, null, OverNetwork: true));
        _titles.Upsert(Show(1399, ongoing: false, 1));
        _tmdb.OnTitle(Show(1399, ongoing: false, 1));
        await wired.Cache.GetTitleAsync(1399, TitleKind.Show, Ct);

        await wired.Service.GetOnlineDetailsAsync(1399, TitleKind.Show, Ct);
        var confirm = await wired.Service.ConfirmTitleAsync(1399, TitleKind.Show, Ct);
        var refresh = await wired.Service.RefreshTitleAsync(1399, TitleKind.Show, Ct);

        Assert.Single(_tmdb.TitleFetches);
        Assert.Equal(RefreshState.NotAllowed, confirm.State);
        Assert.Equal(RefreshState.NotAllowed, refresh.State);
        Assert.False(wired.Service.CanRefresh);
    }

    [Fact]
    public async Task CanRefresh_IsTrueForTheOwnerWithARefresher_AndFalseWithoutOne()
    {
        var wired = WireWithRefresher();

        Assert.True(wired.Service.CanRefresh);
        Assert.False(_service.CanRefresh);
        Assert.Equal(RefreshState.NotAllowed, (await _service.RefreshTitleAsync(1, TitleKind.Show, Ct)).State);
        Assert.Equal(RefreshState.NotAllowed, (await _service.RefreshIfDueAsync(1, TitleKind.Show, Ct)).State);
    }

    [Fact]
    public async Task RefreshTitleAsync_RefetchesAndReturnsUpdated()
    {
        var wired = WireWithRefresher();
        _tmdb.OnTitle(Show(1399, ongoing: false, 1));

        var outcome = await wired.Service.RefreshTitleAsync(1399, TitleKind.Show, Ct);

        Assert.Equal(RefreshState.Updated, outcome.State);
        Assert.Single(_tmdb.TitleFetches);
    }

    [Fact]
    public async Task ASearchOverTheTmdbLimit_ReportsLimited()
    {
        _tmdb.Unavailable = UnavailableReason.RateLimited;

        var results = await _service.SearchAsync("dune", Ct);

        Assert.Equal(OnlineState.Limited, results.State);
        Assert.Empty(results.Online);
    }

    [Fact]
    public void RememberSearch_ThenRecentSearches_RoundTrips_NewestFirst()
    {
        var service = new SearchService(_library, _tmdb, _connectivity, _titles, recents: new RecentSearchStore(_db, _clock));

        service.RememberSearch("Dune");
        service.RememberSearch("  Severance ");

        Assert.Equal(["Severance", "Dune"], service.RecentSearches());
    }

    [Fact]
    public void WithoutAStore_NothingIsRemembered()
    {
        _service.RememberSearch("Dune");

        Assert.Empty(_service.RecentSearches());
    }

    [Fact]
    public void ARemoteSearch_RemembersInMemory_WithTheSameRules()
    {
        var remote = new RemoteSearchService(null!); // remembering never touches the client

        remote.RememberSearch("dune");
        remote.RememberSearch("Severance");
        remote.RememberSearch("DUNE");
        remote.RememberSearch("   ");

        Assert.Equal(["DUNE", "Severance"], remote.RecentSearches());
    }

    [Fact]
    public void ARemoteSearch_KeepsAtMost20()
    {
        var remote = new RemoteSearchService(null!);

        for (var i = 1; i <= 25; i++) remote.RememberSearch($"query {i}");

        Assert.Equal(RecentSearchStore.Max, remote.RecentSearches().Count);
        Assert.Equal("query 25", remote.RecentSearches()[0]);
    }

    [Fact]
    public async Task LibraryResults_ComeFirst_AndWorkOffline()
    {
        _library.Add(Card(1, "Dune"));
        _library.Add(Card(2, "Arrival"));
        _connectivity.ReportOffline();

        var results = await _service.SearchAsync("dune", Ct);

        Assert.Equal([1], results.Library.Select(c => c.TitleId));
        Assert.Empty(results.Online);
        Assert.Equal(OnlineState.Offline, results.State);
        Assert.Empty(_tmdb.AnySearches);
    }

    [Fact]
    public async Task Offline_StateOffline_NoThrow()
    {
        _tmdb.Unavailable = UnavailableReason.Offline;

        var results = await _service.SearchAsync("dune", Ct);

        Assert.Equal(OnlineState.Offline, results.State);
        Assert.Empty(results.Online);
        Assert.False(_connectivity.IsOnline);
    }

    [Theory]
    [InlineData(UnavailableReason.NoKey, OnlineState.NoKey)]
    [InlineData(UnavailableReason.KeyRejected, OnlineState.KeyRejected)]
    [InlineData(UnavailableReason.ServerError, OnlineState.Failed)]
    [InlineData(UnavailableReason.RateLimited, OnlineState.Limited)]
    public async Task ProviderFailure_MapsToState_AndCarriesTheServiceAndTheRetryTime(UnavailableReason reason, OnlineState expected)
    {
        _library.Add(Card(1, "Dune"));
        _tmdb.Unavailable = reason;
        _tmdb.Service = ApiService.Omdb;
        _tmdb.RetryAt = new DateTimeOffset(2026, 10, 28, 14, 32, 0, TimeSpan.Zero);

        var results = await _service.SearchAsync("dune", Ct);

        Assert.Equal(expected, results.State);
        Assert.Equal(new MetadataProblem(reason, ApiService.Omdb, _tmdb.RetryAt), results.Problem);
        Assert.True(_connectivity.IsOnline); // the service answered, or was never asked
        Assert.Equal([1], results.Library.Select(c => c.TitleId));
        Assert.Empty(results.Online);
    }

    [Fact]
    public async Task QueryUnder2Chars_SkipsOnline()
    {
        _library.Add(Card(1, "Alien"));
        _tmdb.OnSearchAny("a", Hit(10, "Avatar"));

        var results = await _service.SearchAsync("  a ", Ct);

        Assert.Equal(OnlineState.TooShort, results.State);
        Assert.Empty(results.Online);
        Assert.Equal([1], results.Library.Select(c => c.TitleId));
        Assert.Empty(_tmdb.AnySearches);
    }

    [Fact]
    public async Task Online_AnswersWithTrimmedQuery()
    {
        _tmdb.OnSearchAny("dune", Hit(438631, "Dune"));

        var results = await _service.SearchAsync("  dune ", Ct);

        Assert.Equal(OnlineState.Ok, results.State);
        var online = Assert.Single(results.Online);
        Assert.Equal(438631, online.Candidate.TmdbId);
        Assert.Null(online.LibraryTitleId);
    }

    [Fact]
    public async Task OnlineHitInLibrary_LinksLocalTitle()
    {
        var localId = _titles.Upsert(Details(438631, "Dune"));
        _tmdb.OnSearchAny("dune", Hit(438631, "Dune"), Hit(841, "Dune"), Hit(438631, "Dune", TitleKind.Show));

        var results = await _service.SearchAsync("dune", Ct);

        Assert.Equal(OnlineState.Ok, results.State);
        Assert.Equal(localId, results.Online[0].LibraryTitleId);
        Assert.Null(results.Online[1].LibraryTitleId);
        Assert.Null(results.Online[2].LibraryTitleId); // same TMDB id, other kind
    }

    [Fact]
    public async Task ResultsAreLimitedToTen()
    {
        for (var i = 1; i <= 14; i++) _library.Add(Card(i, $"Dune {i}"));
        _tmdb.OnSearchAny("dune", Enumerable.Range(1, 14).Select(i => Hit(i, $"Dune {i}")).ToArray());

        var results = await _service.SearchAsync("dune", Ct);

        Assert.Equal(10, results.Library.Count);
        Assert.Equal(10, results.Online.Count);
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _service.SearchAsync("dune", cts.Token));
    }

    [Theory]
    [InlineData(UnavailableReason.Offline)]
    public async Task OnlineDetails_Unavailable_ReturnsNull(UnavailableReason reason)
    {
        _tmdb.OnTitle(Details(438631, "Dune"));
        _tmdb.Unavailable = reason;

        Assert.Null((await _service.GetOnlineDetailsAsync(438631, TitleKind.Movie, Ct)).Value);
    }

    [Fact]
    public async Task OnlineSeason_WithOmdbScores_AsksTheProviderForThem_WhateverWasKeptWithout()
    {
        _tmdb.OnSeason(1399, new SeasonDetails(2, [new EpisodeDetails(2, 1, "Pilot", null, null)]));

        Assert.NotNull((await _service.GetOnlineSeasonAsync(1399, 2, Ct)).Value);
        Assert.Empty(_tmdb.OmdbScoreFetches);

        Assert.NotNull((await _service.GetOnlineSeasonAsync(1399, 2, omdbScores: true, Ct)).Value);
        Assert.Equal([(1399, 2)], _tmdb.OmdbScoreFetches);
    }

    [Fact]
    public async Task OnlineSeason_IsAskedOnce_AndKept()
    {
        var season = new SeasonDetails(2, [new EpisodeDetails(2, 1, "Pilot", null, null, "Plot.", 8.4, 90, "/s.jpg")]);
        _tmdb.OnSeason(1399, season);

        Assert.Same(season, (await _service.GetOnlineSeasonAsync(1399, 2, Ct)).Value);
        Assert.Same(season, (await _service.GetOnlineSeasonAsync(1399, 2, Ct)).Value);

        Assert.Equal([(1399, 2)], _tmdb.SeasonFetches);
    }

    [Theory]
    [InlineData(UnavailableReason.Offline)]
    public async Task OnlineSeason_Unavailable_ReturnsNull(UnavailableReason reason)
    {
        _tmdb.OnSeason(1399, new SeasonDetails(1, []));
        _tmdb.Unavailable = reason;

        Assert.Null((await _service.GetOnlineSeasonAsync(1399, 1, Ct)).Value);
    }

    // With no internet the episode list still has its descriptions and stills, which were stored while there was one.
    [Fact]
    public async Task OnlineSeason_Offline_AnswersWhatIsStored_WithoutAsking()
    {
        var wired = WireWithRefresher();
        _titles.Upsert(Show(1399, ongoing: true, 1));
        _tmdb.OnTitle(Show(1399, ongoing: true, 1));
        _tmdb.OnSeason(1399, new SeasonDetails(1, [new EpisodeDetails(1, 1, "Pilot", null, null, StillPath: "/s.jpg")]));
        await wired.Cache.GetSeasonAsync(1399, 1, Ct);
        _tmdb.SeasonFetches.Clear();
        _clock.Advance(TimeSpan.FromDays(30));
        _connectivity.ReportOffline();

        var stored = (await wired.Service.GetOnlineSeasonAsync(1399, 1, Ct)).Value;

        Assert.Equal("/s.jpg", Assert.Single(stored!.Episodes).StillPath);
        Assert.Null((await wired.Service.GetOnlineSeasonAsync(1399, 2, Ct)).Value);
        Assert.Empty(_tmdb.SeasonFetches);
    }

    [Fact]
    public async Task OnlineSeason_AFailureIsNotKept()
    {
        _tmdb.OnSeason(1399, new SeasonDetails(1, []));
        _tmdb.Unavailable = UnavailableReason.ServerError;
        Assert.Null((await _service.GetOnlineSeasonAsync(1399, 1, Ct)).Value);

        _tmdb.Unavailable = null;

        Assert.NotNull((await _service.GetOnlineSeasonAsync(1399, 1, Ct)).Value);
    }

    [Theory]
    [InlineData("re", new[] { "rescan" })]
    [InlineData("RES", new[] { "rescan" })]
    [InlineData("lib", new[] { "rescan" })] // a prefix of any word in the label
    [InlineData("o", new[] { "settings" })]
    [InlineData("s", new[] { "settings", "hidden" })] // "settings" and "Show"
    [InlineData("hid", new[] { "hidden" })]
    [InlineData("items", new[] { "hidden" })]
    [InlineData("scan", new string[0])] // not a prefix of any word
    [InlineData("   ", new[] { "rescan", "settings", "hidden" })] // a blank filter lists every command
    public void Commands_FilterByPrefix(string filter, string[] expectedIds)
    {
        Assert.Equal(expectedIds, _service.Commands(filter).Select(c => c.Id));
    }

    private sealed class FakeLibrary : ILibrary
    {
        private readonly List<TitleCard> _cards = [];

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public void Add(TitleCard card) => _cards.Add(card);

        public IReadOnlyList<TitleCard> SearchLocal(string query, int limit) =>
            _cards.Where(c => c.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(limit).ToList();

        public IReadOnlyList<ContinueItem> ContinueWatching(int limit) => throw new NotSupportedException();

        public void DismissContinue(int titleId) => throw new NotSupportedException();
        public IReadOnlyList<TitleCard> RecentlyAdded(int limit) => throw new NotSupportedException();
        public IReadOnlyList<TitleCard> Titles(TitleKind kind, TitleSort sort, bool includeHidden) => throw new NotSupportedException();
        public TitleDetailsView? Title(int titleId) => throw new NotSupportedException();
        public IReadOnlyList<ReviewItem> NeedsReview() => throw new NotSupportedException();
        public int NeedsReviewCount() => throw new NotSupportedException();
        public IReadOnlyList<FolderRow> Folders() => throw new NotSupportedException();
        public int? NextEpisodeFileId(int titleId) => throw new NotSupportedException();
        public void Rename(TargetKind kind, int id, string? displayName) => throw new NotSupportedException();
        public void SetHidden(TargetKind kind, int id, bool hidden) => throw new NotSupportedException();
        public void SetWatched(int fileId, bool watched) => throw new NotSupportedException();
        public void ResetProgress(int fileId) => throw new NotSupportedException();
        public void SetShowWatched(int titleId, bool watched) => throw new NotSupportedException();
        public void SetShowEpisodesWatched(int titleId, bool watched) => throw new NotSupportedException();
        public void SetTitleWatched(int titleId, IReadOnlyCollection<int> fileIds, bool watched) => throw new NotSupportedException();
        public Task FixMatchAsync(int fileId, int tmdbId, TitleKind kind, CancellationToken ct) => throw new NotSupportedException();
        public Task FixFileMatchAsync(int fileId, int tmdbId, TitleKind kind, CancellationToken ct) => throw new NotSupportedException();
        public void SetEpisode(int fileId, int episodeId, int? part) => throw new NotSupportedException();

        public IReadOnlyList<int> ForgetMatch(int titleId) => throw new NotSupportedException();

        public int? TitleOfFile(int fileId) => throw new NotSupportedException();
        public void MarkNotMedia(int fileId) => throw new NotSupportedException();
        public IReadOnlyList<int> FileIdsOf(int titleId) => throw new NotSupportedException();
        public void RestoreNotMedia(int fileId) => throw new NotSupportedException();
        public int RemoveMissing(TargetKind kind, int id) => throw new NotSupportedException();
        public DeletePreview PreviewDelete(int titleId) => throw new NotSupportedException();
        public DeletePreview PreviewDelete(IReadOnlyCollection<int> titleIds) => throw new NotSupportedException();
        public Task<DeleteResult> DeleteFromDiskAsync(DeletePreview preview) => throw new NotSupportedException();
        public IReadOnlyList<CollectionView> Collections(bool includeHidden) => throw new NotSupportedException();
        public void MarkWatched(IReadOnlyCollection<int> titleIds, IReadOnlyCollection<int> fileIds, bool watched) => throw new NotSupportedException();
        public void SetTitlesHidden(IReadOnlyCollection<int> titleIds, bool hidden) => throw new NotSupportedException();
        public int CreateCollection(string name, IReadOnlyCollection<int> titleIds) => throw new NotSupportedException();
        public void RenameCollection(int collectionId, string name) => throw new NotSupportedException();
        public void DeleteCollection(int collectionId) => throw new NotSupportedException();
        public void SetCollectionImage(int collectionId, byte[]? png) => throw new NotSupportedException();
        public void AddToCollection(int collectionId, IReadOnlyCollection<int> titleIds) => throw new NotSupportedException();
        public void RemoveFromCollection(int collectionId, IReadOnlyCollection<int> titleIds) => throw new NotSupportedException();
        public void AddSavedToCollection(int collectionId, int tmdbId, TitleKind kind) => throw new NotSupportedException();
        public void RemoveSavedFromCollection(int collectionId, int tmdbId, TitleKind kind) => throw new NotSupportedException();
        public void ReorderCollections(IReadOnlyList<int> collectionIds) => throw new NotSupportedException();
        public void ReorderCollection(int collectionId, IReadOnlyList<int> titleIds) => throw new NotSupportedException();

        public void ReorderTitles(IReadOnlyList<int> titleIds) => throw new NotSupportedException();
        public void ReorderSavedInCollection(int collectionId, IReadOnlyList<SavedRef> saved) => throw new NotSupportedException();
        public PosterState? Poster(int titleId) => throw new NotSupportedException();
        public void SetPoster(int titleId, string? posterPath) => throw new NotSupportedException();
        public void SetPosterImage(int titleId, byte[] png) => throw new NotSupportedException();
    }
}
