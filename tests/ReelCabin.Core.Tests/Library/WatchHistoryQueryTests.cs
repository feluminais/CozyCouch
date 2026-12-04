using Dapper;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Scanning;
using ReelCabin.Core.Storage;
using ReelCabin.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Library;

/// <summary>The library reads what was watched from the marks per episode and title, which outlive the files.</summary>
public sealed class WatchHistoryQueryTests : IDisposable
{
    private static readonly DateOnly Aired = new(2020, 1, 1);
    private static readonly DateOnly Future = new(2099, 1, 1);

    private readonly TempLibrary _lib = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-library-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly LibraryDatabase _db;
    private readonly FileStore _files;
    private readonly TitleStore _titles;
    private readonly MatchStore _matches;
    private readonly LibraryScanner _scanner;
    private readonly LibraryFolder _folder;
    private readonly LocalLibrary _library;

    public WatchHistoryQueryTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _files = new FileStore(_db);
        _titles = new TitleStore(_db, _clock);
        _matches = new MatchStore(_db);
        _scanner = new LibraryScanner(_db, new ActivityHub(_clock), _clock);
        _folder = new FolderStore(_db, _clock).Add(_lib.Root);
        _library = new LocalLibrary(_db, new FakeMetadataProvider(), _ => RecycleResult.Recycled, _clock, _ => DriveType.Fixed);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
        _lib.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A show with the given episodes, each (season, number, air date).</summary>
    private int Show(string name, int tmdbId, params (int Season, int Number, DateOnly? AirDate)[] episodes)
    {
        var id = _titles.Upsert(new TitleDetails(
            tmdbId, TitleKind.Show, name, 2015, null, null, 8.5, null, 45, episodes.Select(e => e.Season).Distinct().ToList()));
        foreach (var season in episodes.GroupBy(e => e.Season))
        {
            _titles.UpsertEpisodes(id, new SeasonDetails(
                season.Key, season.Select(e => new EpisodeDetails(e.Season, e.Number, $"Episode {e.Number}", 45, e.AirDate)).ToList()));
        }

        return id;
    }

    private int Movie(string name, int tmdbId) =>
        _titles.Upsert(new TitleDetails(tmdbId, TitleKind.Movie, name, 2020, null, null, 7.0, null, 100, []));

    /// <summary>Creates the file, scans, and links it to the title and the given (season, number) episodes.</summary>
    private async Task<int> Linked(string relPath, int titleId, params (int Season, int Number)[] episodes)
    {
        _lib.File(relPath, 4096);
        await _scanner.ScanAsync(_folder, Ct);
        var file = _files.ByFolder(_folder.Id).Single(r => r.RelPath == relPath);
        Assert.True(_matches.SetMatch(file.Id, titleId, _titles.EpisodeIds(titleId, episodes), 1.0, "auto"));
        return file.Id;
    }

    /// <summary>The file's row goes, as when the library forgets a file that left the disk.</summary>
    private void Forget(int fileId)
    {
        using (var connection = _db.Open()) connection.Execute("DELETE FROM files WHERE id = @fileId", new { fileId });
        _library.NotifyChanged();
    }

    private TitleCard Card(TitleKind kind) => Assert.Single(_library.Titles(kind, TitleSort.Name, includeHidden: true));

    [Fact]
    public async Task AnEpisodeWatched_ThenItsFileRemoved_IsListedWatchedWithNoFile()
    {
        var show = Show("Dark", 70523, (1, 1, Aired), (1, 2, Aired));
        var e1 = await Linked("Dark.S01E01.mkv", show, (1, 1));
        await Linked("Dark.S01E02.mkv", show, (1, 2));
        _library.SetWatched(e1, true);

        Forget(e1);

        var row = _library.Title(show)!.Seasons.Single().Episodes.Single(e => e.Number == 1);
        Assert.Null(row.FileId);
        Assert.True(row.Watched);
    }

    [Fact]
    public async Task ASeasonWhoseFilesAreAllRemoved_IsStillListed_WhenAnEpisodeOfItWasWatched()
    {
        var show = Show("Dark", 70523, (1, 1, Aired), (1, 2, Aired), (2, 1, Aired));
        var s1 = await Linked("Dark.S01E01.mkv", show, (1, 1));
        await Linked("Dark.S02E01.mkv", show, (2, 1));
        _library.SetWatched(s1, true);

        Forget(s1);

        Assert.Equal([1, 2], _library.Title(show)!.Seasons.Select(s => s.Number));
    }

    [Fact]
    public async Task AShow_IsWatched_WhenEveryAiredEpisodeIs_SpecialsAndFutureEpisodesLeftOut()
    {
        var show = Show("Dark", 70523, (0, 1, Aired), (1, 1, Aired), (1, 2, Aired), (1, 3, Future), (1, 4, null));
        var e1 = await Linked("Dark.S01E01.mkv", show, (1, 1));
        var e2 = await Linked("Dark.S01E02.mkv", show, (1, 2));
        await Linked("Dark.S00E01.mkv", show, (0, 1));

        _library.SetWatched(e1, true);
        _library.SetWatched(e2, true);

        Assert.True(Card(TitleKind.Show).Watched);
    }

    [Fact]
    public async Task AShow_IsWatched_WhenOnlyAHiddenEpisodeOrSeasonIsLeft()
    {
        var show = Show("Dark", 70523, (1, 1, Aired), (1, 2, Aired), (2, 1, Aired));
        var e1 = await Linked("Dark.S01E01.mkv", show, (1, 1));
        _library.SetWatched(e1, true);

        _library.SetHidden(TargetKind.Episode, _titles.EpisodeIds(show, [(1, 2)]).Single(), true);
        _library.SetHidden(TargetKind.Season, LibraryIds.Season(show, 2), true);

        Assert.True(Card(TitleKind.Show).Watched);
    }

    [Fact]
    public async Task AnEpisodeCountsAsAired_ByTheLibrarysClock()
    {
        var tomorrow = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime).AddDays(1);
        var show = Show("Dark", 70523, (1, 1, Aired), (1, 2, tomorrow));
        var e1 = await Linked("Dark.S01E01.mkv", show, (1, 1));
        _library.SetWatched(e1, true);
        Assert.True(Card(TitleKind.Show).Watched);

        _clock.Advance(TimeSpan.FromDays(2));

        Assert.False(Card(TitleKind.Show).Watched);
    }

    [Fact]
    public async Task AShow_WithAnAiredEpisodeNeitherWatchedNorHeld_IsNotWatched()
    {
        var show = Show("Dark", 70523, (1, 1, Aired), (1, 2, Aired));
        var e1 = await Linked("Dark.S01E01.mkv", show, (1, 1));

        _library.SetWatched(e1, true);

        Assert.False(Card(TitleKind.Show).Watched);
    }

    [Fact]
    public async Task AShowWithNoAiredEpisodeStored_IsWatched_WhenEveryFileIsFinished()
    {
        var show = Show("Dark", 70523, (1, 1, null), (1, 2, Future));
        var e1 = await Linked("Dark.S01E01.mkv", show, (1, 1));
        var loose = await Linked("Dark.Extra.mkv", show);

        _library.SetWatched(e1, true);
        Assert.False(Card(TitleKind.Show).Watched);

        _library.SetWatched(loose, true);
        Assert.True(Card(TitleKind.Show).Watched);
    }

    [Fact]
    public async Task AMovie_IsWatched_ByItsMark_AfterTheWatchedCopyIsRemoved()
    {
        var movie = Movie("Heat", 949);
        var copyA = await Linked("Heat.720p.mkv", movie);
        await Linked("Heat.1080p.mkv", movie);
        _library.SetWatched(copyA, true);

        Forget(copyA);

        Assert.True(Card(TitleKind.Movie).Watched);
    }

    [Fact]
    public async Task AMovieWatchedOnARemovedCopy_ReadsWatched_OnItsPageAndInItsCardMenu()
    {
        var movie = Movie("Heat", 949);
        var copyA = await Linked("Heat.720p.mkv", movie);
        await Linked("Heat.1080p.mkv", movie);
        _library.SetWatched(copyA, true);

        Forget(copyA);

        Assert.True(_library.Title(movie)!.Watched);
        var state = Card(TitleKind.Movie).State!;
        Assert.Equal((true, true), (state.AnyWatched, state.AllWatched));
    }

    [Fact]
    public async Task AMovieWatchedOnARemovedCopy_MarkedUnwatchedFromItsPage_LosesItsMark()
    {
        var movie = Movie("Heat", 949);
        var copyA = await Linked("Heat.720p.mkv", movie);
        var copyB = await Linked("Heat.1080p.mkv", movie);
        _library.SetWatched(copyA, true);
        Forget(copyA);

        _library.SetTitleWatched(movie, [copyB], false);

        Assert.False(_library.Title(movie)!.Watched);
        Assert.False(Card(TitleKind.Movie).Watched);
    }

    [Fact]
    public async Task AMovieWatchedOnARemovedCopy_MarkedUnwatchedFromItsCard_LosesItsMark()
    {
        var movie = Movie("Heat", 949);
        var copyA = await Linked("Heat.720p.mkv", movie);
        await Linked("Heat.1080p.mkv", movie);
        _library.SetWatched(copyA, true);
        Forget(copyA);

        _library.MarkWatched([movie], [], false);

        Assert.False(Card(TitleKind.Movie).Watched);
    }

    [Fact]
    public async Task NextUp_PassesOverAnEpisodeWatchedOnAnotherCopy()
    {
        var show = Show("Dark", 70523, (1, 1, Aired), (1, 2, Aired), (1, 3, Aired));
        var e1 = await Linked("Dark.S01E01.mkv", show, (1, 1));
        var e2 = await Linked("Dark.S01E02.720p.mkv", show, (1, 2));
        await Linked("Dark.S01E02.1080p.mkv", show, (1, 2));
        var e3 = await Linked("Dark.S01E03.mkv", show, (1, 3));
        _library.SetWatched(e1, true);
        _library.SetWatched(e2, true);

        Forget(e2);

        Assert.Equal(e3, _library.NextEpisodeFileId(show));
    }
}
