using ReelCabin.Core.Accounts;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Scanning;
using ReelCabin.Core.Storage;
using ReelCabin.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Library;

/// <summary>An episode held in several files: a film TMDB lists whole, cut into "Part 1" to "Part 3".</summary>
public sealed class EpisodePartsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-parts-" + Guid.NewGuid().ToString("N"));
    private readonly TempLibrary _root = new();
    private readonly FakeClock _clock = new();
    private readonly LibraryDatabase _db;
    private readonly TitleStore _titles;
    private readonly MatchStore _matches;
    private readonly ProgressStore _progress;
    private readonly LibraryScanner _scanner;
    private readonly LibraryFolder _folder;
    private readonly LocalLibrary _library;
    private readonly int _show;

    public EpisodePartsTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _titles = new TitleStore(_db, _clock);
        _matches = new MatchStore(_db);
        _progress = new ProgressStore(_db, _clock);
        _scanner = new LibraryScanner(_db, new ActivityHub(_clock), _clock);
        _folder = new FolderStore(_db, _clock).Add(_root.Root);
        _library = new LocalLibrary(_db, new FakeMetadataProvider(), _ => RecycleResult.Recycled, _clock, _ => DriveType.Fixed);

        _show = _titles.Upsert(new TitleDetails(615, TitleKind.Show, "Futurama", 1999, null, "About.", 8.0, "/p.jpg", 22, [0, 1]));
        _titles.UpsertEpisodes(_show, new SeasonDetails(1,
            [new EpisodeDetails(1, 1, "Space Pilot 3000", 22, null), new EpisodeDetails(1, 2, "The Series Has Landed", 22, null)]));
        _titles.UpsertEpisodes(_show, new SeasonDetails(0, [new EpisodeDetails(0, 1, "Bender's Big Score", 88, null)]));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
        _root.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Owner => Viewer.Owner.UserId;

    private async Task<int> File(string relPath, (int Season, int Number) episode, int? part = null)
    {
        relPath = relPath.Replace('/', Path.DirectorySeparatorChar);
        _root.File(relPath, 4096);
        await _scanner.ScanAsync(_folder, Ct);
        var file = new FileStore(_db).ByFolder(_folder.Id).Single(r => r.RelPath == relPath);
        Assert.True(_matches.SetMatch(file.Id, _show, _titles.EpisodeIds(_show, [episode]), 1.0, "auto", part));
        return file.Id;
    }

    private async Task<(int P1, int P2, int P3)> Film()
    {
        var p1 = await File("S05E01 Bender's Big Score. Part 1.mkv", (0, 1), 1);
        var p2 = await File("S05E02 Bender's Big Score. Part 2.mkv", (0, 1), 2);
        var p3 = await File("S05E03 Bender's Big Score. Part 3.mkv", (0, 1), 3);
        return (p1, p2, p3);
    }

    private EpisodeRow FilmRow() => _library.Title(_show)!.Seasons.Single(s => s.Number == 0).Episodes.Single();

    [Fact]
    public async Task Parts_AreListedUnderTheirEpisode_NotAsOtherFiles()
    {
        var (p1, p2, p3) = await Film();

        var title = _library.Title(_show)!;

        Assert.Empty(title.Files);
        Assert.Equal([(1, p1), (2, p2), (3, p3)], FilmRow().Parts!.Select(p => (p.Part!.Value, p.FileId)));
    }

    [Fact]
    public async Task AnEpisodeInOneFile_ListsNoParts()
    {
        await File("S01E01.mkv", (1, 1));

        Assert.Empty(_library.Title(_show)!.Seasons.Single().Episodes[0].Parts!);
    }

    [Fact]
    public async Task TheEpisode_IsWatched_OnlyWhenEveryPartIs()
    {
        var (p1, p2, p3) = await Film();

        _progress.SetWatched(Owner, [p1, p2], true);
        Assert.False(FilmRow().Watched);
        Assert.Empty(_progress.WatchedEpisodeIds(Owner));

        _progress.SetWatched(Owner, p3, true);
        Assert.True(FilmRow().Watched);
        Assert.Single(_progress.WatchedEpisodeIds(Owner));
    }

    [Fact]
    public async Task TheEpisodeRow_PlaysTheFirstPartNotWatched_AndTheFirstOnceAllAre()
    {
        var (p1, p2, p3) = await Film();
        Assert.Equal(p1, FilmRow().FileId);

        _progress.SetWatched(Owner, p1, true);
        _progress.Save(Owner, p2, 300, 1320);
        var row = FilmRow();
        Assert.Equal((p2, 300d), (row.FileId, row.PositionS));

        _progress.SetWatched(Owner, [p2, p3], true);
        Assert.Equal(p1, FilmRow().FileId);
    }

    [Fact]
    public async Task ASecondCopyOfAPart_CountsForThatPartOnly()
    {
        var (p1, p2, p3) = await Film();
        var copy = await File(@"hd\S05E01 Bender's Big Score. Part 1.mkv", (0, 1), 1);

        _progress.SetWatched(Owner, [copy, p2], true);
        Assert.False(FilmRow().Watched);
        Assert.Equal(3, FilmRow().Parts!.Count);

        _progress.SetWatched(Owner, p3, true);
        Assert.True(FilmRow().Watched);
        _ = p1;
    }

    [Fact]
    public async Task AfterAPart_ComesTheNextPart_ThenNothingAfterTheLast()
    {
        var (p1, p2, p3) = await Film();

        Assert.Equal(p2, _library.NextEpisodeFileAfter(p1));
        Assert.Equal(p3, _library.NextEpisodeFileAfter(p2));
        Assert.Null(_library.NextEpisodeFileAfter(p3));
    }

    [Fact]
    public async Task AShowOfOnlyAFilmInParts_PlaysThePartAfterTheOneJustWatched()
    {
        var (p1, p2, _) = await Film();
        Assert.Equal(p1, _library.NextEpisodeFileId(_show));

        _progress.SetWatched(Owner, p1, true);

        Assert.Equal(p2, _library.NextEpisodeFileId(_show));
    }

    [Fact]
    public async Task ANewCopyOfAPart_DoesNotTakeThePlaceOfAnotherPartThatIsMissing()
    {
        var (p1, _, _) = await Film();
        _progress.SetWatched(Owner, p1, true);
        System.IO.File.Delete(Path.Combine(_root.Root, "S05E01 Bender's Big Score. Part 1.mkv"));
        await _scanner.ScanAsync(_folder, Ct);

        var copyOfTwo = await File(@"hd\S05E02 Bender's Big Score. Part 2.mkv", (0, 1), 2);

        Assert.NotNull(_progress.Get(Owner, p1));
        Assert.Null(_progress.Get(Owner, copyOfTwo));
    }

    [Fact]
    public async Task ANewCopyOfAPart_TakesThePlaceOfTheSamePartThatIsMissing()
    {
        var (p1, _, _) = await Film();
        _progress.SetWatched(Owner, p1, true);
        System.IO.File.Delete(Path.Combine(_root.Root, "S05E01 Bender's Big Score. Part 1.mkv"));
        await _scanner.ScanAsync(_folder, Ct);

        var copy = await File(@"hd\S05E01 Bender's Big Score. Part 1.mkv", (0, 1), 1);

        Assert.True(_progress.Get(Owner, copy)!.Watched);
    }

    // ---- An episode set by hand ----

    // A file of the show that identification linked to no episode.
    private async Task<int> Loose(string relPath)
    {
        relPath = relPath.Replace('/', Path.DirectorySeparatorChar);
        _root.File(relPath, 4096);
        await _scanner.ScanAsync(_folder, Ct);
        var file = new FileStore(_db).ByFolder(_folder.Id).Single(r => r.RelPath == relPath);
        Assert.True(_matches.SetMatch(file.Id, _show, [], 1.0, "auto"));
        return file.Id;
    }

    private int Episode(int season, int number) => _titles.EpisodeIds(_show, [(season, number)]).Single();

    [Fact]
    public async Task SetEpisode_MovesAFileFromOtherFilesToTheEpisode_AndARescanKeepsIt()
    {
        var file = await Loose("Futurama - The One With No Number.mkv");
        Assert.Single(_library.Title(_show)!.Files);

        _library.SetEpisode(file, Episode(1, 2), part: null);
        await _scanner.ScanAsync(_folder, Ct);

        var title = _library.Title(_show)!;
        Assert.Empty(title.Files);
        Assert.Equal(file, title.Seasons.Single(s => s.Number == 1).Episodes[1].FileId);
        Assert.True(title.PickedByHand);
    }

    [Fact]
    public async Task SetEpisode_WithAPart_ListsTheFilesAsPartsOfTheEpisode()
    {
        var first = await Loose("Film A.mkv");
        var second = await Loose("Film B.mkv");

        _library.SetEpisode(second, Episode(0, 1), part: 2);
        _library.SetEpisode(first, Episode(0, 1), part: 1);

        Assert.Empty(_library.Title(_show)!.Files);
        Assert.Equal([(1, first), (2, second)], FilmRow().Parts!.Select(p => (p.Part!.Value, p.FileId)));
    }

    [Fact]
    public async Task SetEpisode_OnAFileOfAnotherEpisode_MovesIt()
    {
        var file = await File("S01E01.mkv", (1, 1));

        _library.SetEpisode(file, Episode(1, 2), part: null);

        var episodes = _library.Title(_show)!.Seasons.Single(s => s.Number == 1).Episodes;
        Assert.Null(episodes[0].FileId);
        Assert.Equal(file, episodes[1].FileId);
    }

    [Fact]
    public async Task SetEpisode_RefusesAnUnknownEpisodeAndAPartBelowOne()
    {
        var file = await Loose("Film A.mkv");

        Assert.Throws<ArgumentException>(() => _library.SetEpisode(file, 9999, part: null));
        Assert.Throws<ArgumentOutOfRangeException>(() => _library.SetEpisode(file, Episode(1, 1), part: 0));
        Assert.Single(_library.Title(_show)!.Files);
    }

    [Fact]
    public async Task ShowsWithLooseFiles_CountsTheFilesWithNoEpisode_ThatAreOnDiskAndNotHidden()
    {
        await Film();
        Assert.Empty(_library.ShowsWithLooseFiles());

        var first = await Loose("Extra A.mkv");
        var second = await Loose("Extra B.mkv");
        await Loose("Extra C.mkv");
        Assert.Equal([new ShowLooseFiles(_show, "Futurama", 3)], _library.ShowsWithLooseFiles());

        System.IO.File.Delete(Path.Combine(_root.Root, "Extra C.mkv"));
        await _scanner.ScanAsync(_folder, Ct);
        _library.SetHidden(TargetKind.File, first, true);
        Assert.Equal([new ShowLooseFiles(_show, "Futurama", 1)], _library.ShowsWithLooseFiles());

        _library.SetEpisode(second, Episode(1, 1), part: null);
        Assert.Empty(_library.ShowsWithLooseFiles());
    }

    [Fact]
    public async Task PartsNamedLike_FindsTheOtherPartsOfTheStory_InTheSameFolderWithNoEpisode()
    {
        var first = await Loose("Season 05/S05E13 Wild Green Yonder. Part 1.mkv");
        var third = await Loose("Season 05/S05E15 Wild Green Yonder. Part 3.mkv");
        var second = await Loose("Season 05/S05E14 Wild Green Yonder. Part 2.mkv");
        await Loose("Season 05/S05E09 Another Story. Part 2.mkv"); // another story
        await Loose("Elsewhere/S05E16 Wild Green Yonder. Part 4.mkv"); // another folder
        await File("Season 05/S05E17 Wild Green Yonder. Part 5.mkv", (0, 1), 5); // has an episode already
        var plain = await Loose("Season 05/Making of.mkv");

        var named = _library.PartsNamedLike(first);
        Assert.Equal(1, named.Part);
        Assert.Equal([new PartFile(second, 2), new PartFile(third, 3)], named.Others);
        Assert.Equal(Episode(0, 1), named.EpisodeId); // where part 5 is
        Assert.Same(NamedParts.None, _library.PartsNamedLike(plain));
    }

    [Fact]
    public async Task PartsNamedLike_LeavesOutANumberTwoFilesClaim()
    {
        var first = await Loose("S05E13 Wild Green Yonder. Part 1.mkv");
        await Loose("S05E14 Wild Green Yonder. Part 2.mkv");
        await Loose("S05E14 Wild Green Yonder. Part 2 [1080p].mkv");
        var third = await Loose("S05E15 Wild Green Yonder. Part 3.mkv");

        var named = _library.PartsNamedLike(first);
        Assert.Equal([new PartFile(third, 3)], named.Others);
        Assert.Null(named.EpisodeId);
    }
}
