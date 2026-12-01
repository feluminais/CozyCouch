using CozyCouch.Core.Activity;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Settings;
using CozyCouch.Core.Storage;
using CozyCouch.Core.Tests.Support;
using Dapper;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Tests.Metadata;

public sealed class MetadataSourcesTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private readonly FakeMetadataProvider _tmdb = new();
    private readonly FakeMetadataProvider _omdb = new();
    private bool _tmdbKey;
    private bool _omdbKey;

    private MetadataSources Sources => new(_tmdb, _omdb, () => _tmdbKey, () => _omdbKey);

    [Theory]
    [InlineData(true, true, "tmdb")]
    [InlineData(true, false, "tmdb")]
    [InlineData(false, true, "omdb")]
    public async Task ASearch_GoesToTmdbWhileItHasAKey_ElseToOmdb(bool tmdbKey, bool omdbKey, string asked)
    {
        (_tmdbKey, _omdbKey) = (tmdbKey, omdbKey);

        await Sources.SearchAsync("Heat", 1995, TitleKind.Movie, Ct);

        Assert.Equal(asked == "tmdb" ? 1 : 0, _tmdb.Searches.Count);
        Assert.Equal(asked == "omdb" ? 1 : 0, _omdb.Searches.Count);
    }

    [Fact]
    public async Task ASearch_WithNoKeyAtAll_AsksNobody_AndNamesNoService()
    {
        (_tmdbKey, _omdbKey) = (false, false);

        var e = await Assert.ThrowsAsync<MetadataUnavailableException>(() => Sources.SearchAsync("Heat", 1995, TitleKind.Movie, Ct));

        Assert.Equal(new MetadataProblem(UnavailableReason.NoKey), e.Problem); // a key for either service would do
        Assert.Empty(_tmdb.Searches);
        Assert.Empty(_omdb.Searches);
    }

    [Fact]
    public async Task ATitle_IsAskedOfTheSourceItsIdBelongsTo_WhateverKeysAreSet()
    {
        (_tmdbKey, _omdbKey) = (true, false);
        _tmdb.OnTitle(new TitleDetails(949, TitleKind.Movie, "Heat", 1995, null, null, 7.9, null, 170, []));
        _omdb.OnTitle(new TitleDetails(-113277, TitleKind.Movie, "Heat", 1995, null, null, null, null, 170, []));

        await Sources.GetTitleAsync(949, TitleKind.Movie, Ct);
        await Sources.GetTitleAsync(-113277, TitleKind.Movie, Ct);

        Assert.Equal([(949, TitleKind.Movie)], _tmdb.TitleFetches);
        Assert.Equal([(-113277, TitleKind.Movie)], _omdb.TitleFetches);
    }

    [Fact]
    public async Task APersonOmdbNamed_HasNoCreditsToLookUp()
    {
        var credits = await Sources.GetPersonCreditsAsync(-5, Ct);

        Assert.Empty(credits.Acting);
        Assert.Empty(credits.Directing);
    }
}

public sealed class RatingProjectionTests
{
    [Theory]
    [InlineData(RatingSource.Imdb, 7.0, 8.0, 8.0, RatingSource.Imdb)]
    [InlineData(RatingSource.Tmdb, 7.0, 8.0, 7.0, RatingSource.Tmdb)]
    [InlineData(RatingSource.Imdb, 7.0, null, 7.0, RatingSource.Tmdb)]
    [InlineData(RatingSource.Tmdb, null, 8.0, 8.0, RatingSource.Imdb)]
    public void TheChosenSourceLeads_WhenItHasARating(RatingSource lead, double? tmdb, double? imdb, double shown, RatingSource from) =>
        Assert.Equal(new RatingPick(shown, from), RatingProjection.Pick(tmdb, imdb, lead));

    [Fact]
    public void NoRatingAtAll_IsNone()
    {
        Assert.Null(RatingProjection.Pick(null, null, RatingSource.Imdb));
        Assert.Empty(RatingProjection.Both(null, null, RatingSource.Imdb));
    }

    [Fact]
    public void Both_PutsTheLeadingOneFirst() =>
        Assert.Equal([new RatingPick(8.0, RatingSource.Imdb), new RatingPick(7.0, RatingSource.Tmdb)],
            RatingProjection.Both(7.0, 8.0, RatingSource.Imdb));

    [Fact]
    public void Applying_Twice_KeepsBothValues()
    {
        var raw = new TitleDetails(1, TitleKind.Movie, "M", 2020, null, null, 7.0, null, 90, [], ImdbRating: 8.0);

        var imdb = RatingProjection.Apply(raw, RatingSource.Imdb);
        var tmdb = RatingProjection.Apply(imdb, RatingSource.Tmdb);

        Assert.Equal((8.0, RatingSource.Imdb), (imdb.Rating, imdb.RatingFrom));
        Assert.Equal((7.0, RatingSource.Tmdb, 8.0), (tmdb.Rating, tmdb.RatingFrom, tmdb.ImdbRating));
        Assert.Equal(raw, RatingProjection.Raw(imdb));
    }
}

public sealed class LibraryRatingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cozycouch-ratings-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly FakeMetadataProvider _tmdb = new();
    private readonly FakeRatingLookup _imdb = new();
    private readonly LibraryDatabase _db;
    private readonly TitleStore _titles;
    private readonly SettingsStore _settings;
    private readonly MetadataCache _cache;

    public LibraryRatingsTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _titles = new TitleStore(_db, _clock);
        _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));
        _cache = new MetadataCache(_tmdb, new MetadataCacheStore(_db, _clock), (id, kind) => _titles.ByTmdb(id, kind) is not null,
            () => _settings.Load().LeadRating, _imdb, _clock, () => _settings.Load().HasOmdbKey);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static TitleDetails Heat(double? tmdb = 7.9) =>
        new(949, TitleKind.Movie, "Heat", 1995, null, null, tmdb, null, 170, [], Ongoing: false, ImdbId: "tt0113277");

    [Fact]
    public void Upsert_KeepsBothRatings_AndWhoseTheShownOneIs()
    {
        _titles.Upsert(RatingProjection.Apply(Heat() with { ImdbRating = 8.3 }, RatingSource.Imdb));

        var row = _titles.ByTmdb(949, TitleKind.Movie)!;

        Assert.Equal((8.3, RatingSource.Imdb, 7.9, 8.3), (row.Rating, row.RatingFrom, row.TmdbRating, row.ImdbRating));
    }

    [Fact]
    public void Upsert_OfARawOmdbTitle_ShowsItsImdbRating()
    {
        _titles.Upsert(new TitleDetails(-113277, TitleKind.Movie, "Heat", 1995, null, null, null, null, 170, [], ImdbRating: 8.3));

        var row = _titles.ByTmdb(-113277, TitleKind.Movie)!;

        Assert.Equal((8.3, RatingSource.Imdb), (row.Rating, row.RatingFrom));
    }

    [Fact]
    public async Task TheBackfill_FetchesMissingImdbRatings_AndCopiesThemToTheLibrary()
    {
        _titles.Upsert(Heat());
        _tmdb.OnTitle(Heat());
        await _cache.GetTitleAsync(949, TitleKind.Movie, CancellationToken.None); // stored before there was an OMDb key
        _settings.Update(s => s with { TmdbKey = "tmdb", OmdbKey = "omdb", RatingSource = RatingSource.Imdb });
        _imdb.OnTitle("tt0113277", 8.3);
        var hub = new ActivityHub(_clock);
        using var backfill = new ImdbBackfill(_cache, new MetadataRefresher(_cache, _titles, new Connectivity(_ => Task.FromResult(true), _clock, hub), hub, _clock),
            _settings, hub, _clock);
        var changed = 0;
        backfill.RatingsChanged += () => changed++;
        Assert.Equal(1, backfill.Pending());

        backfill.FillMissing();
        await backfill.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(0, backfill.Pending());
        Assert.True(changed > 0);
        var row = _titles.ByTmdb(949, TitleKind.Movie)!;
        Assert.Equal((8.3, RatingSource.Imdb, 7.9), (row.Rating, row.RatingFrom, row.TmdbRating));
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(300, 3)]
    [InlineData(720, 6)]
    public void TheEstimate_FollowsTheBackgroundShareOfTheHourlyLimit(int requests, int hours) =>
        Assert.Equal(TimeSpan.FromHours(hours), ImdbBackfill.Estimate(requests));

    [Fact]
    public void TheEstimate_PastADay_CountsDays() => Assert.Equal(TimeSpan.FromDays(3), ImdbBackfill.Estimate(2000));

    [Fact]
    public async Task TheBackfill_OverOmdbsLimit_SaysWhenItGoesOn_WaitsUntilThen_AndFinishes()
    {
        _titles.Upsert(Heat());
        _tmdb.OnTitle(Heat());
        await _cache.GetTitleAsync(949, TitleKind.Movie, CancellationToken.None); // stored before there was an OMDb key
        _settings.Update(s => s with { TmdbKey = "tmdb", OmdbKey = "omdb", RatingSource = RatingSource.Imdb });
        var budget = new ApiBudget(_db, _clock);
        using (ApiBudget.BackgroundScope())
        {
            while (budget.TryTake(ApiService.Omdb))
            {
            }
        }

        _imdb.Unavailable = UnavailableReason.RateLimited; // what OMDb's client throws while the allowance is used up
        var hub = new ActivityHub(_clock);
        var paused = new TaskCompletionSource<ActivityEntry>();
        hub.EntryReplaced += (_, entry) =>
        {
            if (!entry.Message.StartsWith("IMDb ratings paused", StringComparison.Ordinal)) return;

            // The wait that follows ends at once on the fake clock: OMDb answers from then on.
            _imdb.Unavailable = null;
            _imdb.OnTitle("tt0113277", 8.3);
            paused.TrySetResult(entry);
        };
        using var backfill = new ImdbBackfill(_cache, new MetadataRefresher(_cache, _titles, new Connectivity(_ => Task.FromResult(true), _clock, hub), hub, _clock),
            _settings, hub, _clock, budget);

        backfill.FillMissing();
        await backfill.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        var entry = await paused.Task;
        Assert.Equal(("IMDb ratings paused until 13:00.", "OMDb request limit reached. 1 left to fetch."), (entry.Message, entry.Hint));
        Assert.Contains(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1), _clock.Delays);
        Assert.Equal(0, backfill.Pending());
        Assert.Equal("IMDb ratings are up to date.", Assert.Single(hub.Recent).Message);
    }

    [Fact]
    public async Task TheBackfill_WithNothingMissing_SaysNothing()
    {
        _settings.Update(s => s with { TmdbKey = "tmdb", OmdbKey = "omdb" });
        var hub = new ActivityHub(_clock);
        using var backfill = new ImdbBackfill(_cache, new MetadataRefresher(_cache, _titles, new Connectivity(_ => Task.FromResult(true), _clock, hub), hub, _clock),
            _settings, hub, _clock);

        backfill.FillMissing();
        await backfill.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Empty(hub.Recent);
    }
}
