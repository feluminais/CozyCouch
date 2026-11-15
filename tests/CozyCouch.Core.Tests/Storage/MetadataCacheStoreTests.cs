using CozyCouch.Core.Metadata;
using CozyCouch.Core.Storage;
using CozyCouch.Core.Tests.Support;
using Dapper;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Tests.Storage;

public sealed class MetadataCacheStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cozycouch-cache-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly LibraryDatabase _db;
    private readonly MetadataCacheStore _store;

    public MetadataCacheStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _store = new MetadataCacheStore(_db, _clock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static TitleDetails Show(int id) => new(id, TitleKind.Show, "Show", 2011, 2019, "Overview", 8.4, "/p.jpg", 60, [0, 1, 2],
        Ongoing: false, ImdbId: "tt0944947", ImdbRating: 9.2, ImdbVotes: 2_000_000);

    private static SeasonDetails Season(int number) => new(number,
    [
        new EpisodeDetails(number, 1, "One", 62, new DateOnly(2011, 4, 17), "About one", 8.1, 120, "/s1.jpg", 8.9, 0),
        new EpisodeDetails(number, 2, "Two", null, null),
    ]);

    [Fact]
    public void ATitle_RoundTripsEveryField_AndComesBackWithItsFetchTime()
    {
        var fetched = _clock.GetUtcNow();
        var imdbFetched = fetched.AddMinutes(1);

        _store.PutTitle(CacheScope.Library, Show(1399), fetched, imdbFetched);
        var back = _store.GetTitle(CacheScope.Library, 1399, TitleKind.Show)!;

        // A record compares its list by reference, so the lists are compared on their own.
        Assert.Equal(Show(1399) with { SeasonNumbers = back.Details.SeasonNumbers, FetchedAt = fetched }, back.Details);
        Assert.Equal(Show(1399).SeasonNumbers, back.Details.SeasonNumbers);
        Assert.Equal(fetched, back.FetchedAt);
        Assert.Equal(imdbFetched, back.ImdbFetchedAt);
    }

    [Fact]
    public void ASeason_RoundTripsItsEpisodes()
    {
        _store.PutSeason(CacheScope.Library, 1399, Season(1), _clock.GetUtcNow(), null);

        var back = _store.GetSeason(CacheScope.Library, 1399, 1)!;

        Assert.Equal(1, back.Details.Season);
        Assert.Equal(Season(1).Episodes, back.Details.Episodes);
        Assert.Null(back.ImdbFetchedAt);
        Assert.Equal([1], _store.CachedSeasonNumbers(CacheScope.Library, 1399));
    }

    [Fact]
    public void AMovieAndAShowWithTheSameTmdbId_AreKeptApart()
    {
        _store.PutTitle(CacheScope.Library, Show(5), _clock.GetUtcNow(), null);
        _store.PutTitle(CacheScope.Library, Show(5) with { Kind = TitleKind.Movie, Name = "Movie" }, _clock.GetUtcNow(), null);

        Assert.Equal("Show", _store.GetTitle(CacheScope.Library, 5, TitleKind.Show)!.Details.Name);
        Assert.Equal("Movie", _store.GetTitle(CacheScope.Library, 5, TitleKind.Movie)!.Details.Name);
    }

    [Fact]
    public void TheScopesAreKeptApart()
    {
        _store.PutTitle(CacheScope.Search, Show(1399), _clock.GetUtcNow(), null);

        Assert.Null(_store.GetTitle(CacheScope.Library, 1399, TitleKind.Show));
        Assert.NotNull(_store.GetTitle(CacheScope.Search, 1399, TitleKind.Show));
    }

    [Fact]
    public void AllTitles_ListsOnlyTheScopeAsked()
    {
        _store.PutTitle(CacheScope.Library, Show(1), _clock.GetUtcNow(), null);
        _store.PutTitle(CacheScope.Library, Show(2) with { Kind = TitleKind.Movie }, _clock.GetUtcNow(), null);
        _store.PutTitle(CacheScope.Search, Show(3), _clock.GetUtcNow(), null);

        Assert.Equal([1, 2], _store.AllTitles(CacheScope.Library).Select(t => t.Details.TmdbId).Order());
    }

    [Fact]
    public void Promote_MovesTheTitleAndItsSeasonsToTheLibrary_ReplacingAnOlderRow()
    {
        _store.PutTitle(CacheScope.Search, Show(1399), _clock.GetUtcNow(), null);
        _store.PutSeason(CacheScope.Search, 1399, Season(1), _clock.GetUtcNow(), null);
        _store.PutTitle(CacheScope.Library, Show(1399) with { Name = "Old" }, _clock.GetUtcNow().AddDays(-9), null);

        _store.Promote(1399, TitleKind.Show);

        Assert.Equal("Show", _store.GetTitle(CacheScope.Library, 1399, TitleKind.Show)!.Details.Name);
        Assert.NotNull(_store.GetSeason(CacheScope.Library, 1399, 1));
        Assert.Null(_store.GetTitle(CacheScope.Search, 1399, TitleKind.Show));
        Assert.Null(_store.GetSeason(CacheScope.Search, 1399, 1));
    }

    [Fact]
    public void Promote_OfAMovie_LeavesAShowSeasonRowWithTheSameIdAlone()
    {
        _store.PutTitle(CacheScope.Search, Show(7) with { Kind = TitleKind.Movie }, _clock.GetUtcNow(), null);
        _store.PutSeason(CacheScope.Search, 7, Season(1), _clock.GetUtcNow(), null);

        _store.Promote(7, TitleKind.Movie);

        Assert.NotNull(_store.GetSeason(CacheScope.Search, 7, 1));
        Assert.Null(_store.GetSeason(CacheScope.Library, 7, 1));
    }

    [Fact]
    public void WritingToTheSearchScope_DeletesWhatIsOlderThanADay_ButNotTheLibrary()
    {
        _store.PutTitle(CacheScope.Search, Show(1), _clock.GetUtcNow(), null);
        _store.PutSeason(CacheScope.Search, 1, Season(1), _clock.GetUtcNow(), null);
        _store.PutTitle(CacheScope.Library, Show(2), _clock.GetUtcNow(), null);
        _clock.Advance(TimeSpan.FromHours(25));

        _store.PutTitle(CacheScope.Search, Show(3), _clock.GetUtcNow(), null);

        Assert.Null(_store.GetTitle(CacheScope.Search, 1, TitleKind.Show));
        Assert.Null(_store.GetSeason(CacheScope.Search, 1, 1));
        Assert.NotNull(_store.GetTitle(CacheScope.Search, 3, TitleKind.Show));
        Assert.NotNull(_store.GetTitle(CacheScope.Library, 2, TitleKind.Show));
    }

    [Fact]
    public void ANewStoreOverTheSameDatabase_SeesWhatWasWritten()
    {
        _store.PutTitle(CacheScope.Library, Show(1399), _clock.GetUtcNow(), null);

        var again = new MetadataCacheStore(_db, _clock);

        Assert.NotNull(again.GetTitle(CacheScope.Library, 1399, TitleKind.Show));
        using var connection = _db.Open();
        Assert.Equal(0, connection.ExecuteScalar<int>("SELECT COUNT(*) FROM titles"));
    }
}
