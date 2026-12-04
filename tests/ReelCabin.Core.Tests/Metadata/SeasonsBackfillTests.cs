using ReelCabin.Core.Activity;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Settings;
using ReelCabin.Core.Storage;
using ReelCabin.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Metadata;

public sealed class SeasonsBackfillTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-seasons-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly FakeMetadataProvider _tmdb = new();
    private readonly ActivityHub _hub;
    private readonly TitleStore _titles;
    private readonly MetadataCache _cache;
    private readonly SeasonsBackfill _backfill;

    public SeasonsBackfillTests()
    {
        Directory.CreateDirectory(_dir);
        var db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _hub = new ActivityHub(_clock);
        _titles = new TitleStore(db, _clock);
        _cache = new MetadataCache(_tmdb, new MetadataCacheStore(db, _clock),
            (id, kind) => _titles.ByTmdb(id, kind) is not null, () => RatingSource.Tmdb, time: _clock);
        _backfill = new SeasonsBackfill(_cache, _titles, _hub);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TitleDetails Show(int id, params int[] seasons) =>
        new(id, TitleKind.Show, $"Show {id}", 2019, 2025, null, 8, null, 45, seasons, Ongoing: false);

    private static SeasonDetails Season(int season, int episodes) =>
        new(season, Enumerable.Range(1, episodes).Select(n => new EpisodeDetails(season, n, $"S{season}E{n}", 45, null)).ToList());

    // A library show as a scan leaves it: its details stored, and only the seasons its files are in.
    private async Task<int> LibraryShowAsync(TitleDetails show, params SeasonDetails[] held)
    {
        _tmdb.OnTitle(show);
        var id = _titles.Upsert(show);
        await _cache.GetTitleAsync(show.TmdbId, TitleKind.Show, Ct);
        foreach (var season in held) _titles.UpsertEpisodes(id, season);
        _tmdb.TitleFetches.Clear();
        return id;
    }

    [Fact]
    public async Task AShowWithFilesOfOneSeason_GetsTheOtherRegularSeasons_WithoutFetchingTheTitle()
    {
        var id = await LibraryShowAsync(Show(1, 0, 1, 2, 3), Season(1, 6));
        _tmdb.OnSeason(1, Season(0, 2)).OnSeason(1, Season(2, 6)).OnSeason(1, Season(3, 8));

        var done = await _backfill.RunAsync(Ct);

        Assert.Equal(1, done);
        Assert.Equal([1, 2, 3], _titles.StoredSeasons(id));
        Assert.Equal(8, _titles.GetSeason(id, 3)!.Episodes.Count);
        Assert.Equal([(1, 2), (1, 3)], _tmdb.SeasonFetches);
        Assert.Empty(_tmdb.TitleFetches);
    }

    [Fact]
    public async Task AShowThatHasEverySeason_IsLeftAlone()
    {
        await LibraryShowAsync(Show(2, 1, 2), Season(1, 3), Season(2, 3));

        Assert.Equal(0, await _backfill.RunAsync(Ct));
        Assert.Empty(_tmdb.SeasonFetches);
    }

    [Fact]
    public async Task ASecondRun_AsksForNothing_EvenForASeasonWithNoEpisodesYet()
    {
        var id = await LibraryShowAsync(Show(3, 1, 2, 3), Season(1, 3));
        _tmdb.OnSeason(3, Season(2, 3)).OnSeason(3, Season(3, 0));
        await _backfill.RunAsync(Ct);
        _tmdb.SeasonFetches.Clear();

        Assert.Equal(0, await _backfill.RunAsync(Ct));
        Assert.Empty(_tmdb.SeasonFetches);
        Assert.Equal([1, 2], _titles.StoredSeasons(id));
    }

    [Fact]
    public async Task ASeasonTheSourceRejects_IsLogged_AndTheRestAreStored()
    {
        var id = await LibraryShowAsync(Show(4, 1, 2, 3), Season(1, 3));
        _tmdb.OnSeason(4, Season(3, 3)); // season 2 answers 404

        await _backfill.RunAsync(Ct);

        Assert.Equal([1, 3], _titles.StoredSeasons(id));
        Assert.Contains(_hub.Recent, e => e.Message == "Couldn't load season 2 of Show 4.");
    }

    [Fact]
    public async Task WhenTheSourceCannotBeAsked_TheRunStops_AndTheNextOneCarriesOn()
    {
        var first = await LibraryShowAsync(Show(5, 1, 2), Season(1, 3));
        var second = await LibraryShowAsync(Show(6, 1, 2), Season(1, 3));
        _tmdb.OnSeason(5, Season(2, 3)).OnSeason(6, Season(2, 3));
        _tmdb.Unavailable = UnavailableReason.Offline;

        Assert.Equal(0, await _backfill.RunAsync(Ct));
        Assert.Equal([1], _titles.StoredSeasons(first));

        _tmdb.Unavailable = null;
        Assert.Equal(2, await _backfill.RunAsync(Ct));
        Assert.Equal([1, 2], _titles.StoredSeasons(second));
    }
}
