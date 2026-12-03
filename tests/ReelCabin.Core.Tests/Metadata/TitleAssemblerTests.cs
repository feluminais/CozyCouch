using ReelCabin.Core.Metadata;
using ReelCabin.Core.Storage;
using ReelCabin.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Metadata;

public sealed class TitleAssemblerTests : IDisposable
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-assembler-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTitleSource _tmdb = new(TitleSource.Tmdb);
    private readonly FakeTitleSource _omdb = new(TitleSource.Omdb);
    private readonly TitleIdStore _ids;

    public TitleAssemblerTests()
    {
        Directory.CreateDirectory(_dir);
        _ids = new TitleIdStore(new LibraryDatabase(Path.Combine(_dir, "library.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private TitleAssembler Assembler => new([_tmdb, _omdb], _ids);

    private static TitleDetails Got(int id, TitleSource from) =>
        new(id, TitleKind.Show, "Game of Thrones", 2011, 2019, "Nine families.", null, null, 57, [1, 2], From: from);

    [Fact]
    public async Task AnImdbKeyedTitle_IsLinkedAndReadFromTmdb_OnceTmdbIsOn_UnderItsOwnKey()
    {
        _tmdb.OnFind("tt0944947", 1399).OnTitle(Got(1399, TitleSource.Tmdb));
        _omdb.OnTitle(Got(-944947, TitleSource.Omdb));

        var title = await Assembler.GetTitleAsync(-944947, TitleKind.Show, Ct);

        Assert.Equal(-944947, title.TmdbId);
        Assert.True(title.AnsweredBy(TitleSource.Tmdb));
        Assert.Equal("tt0944947", title.ImdbId);
        Assert.Equal(1399, _ids.Get(-944947, TitleKind.Show).TmdbId);
        Assert.Empty(_omdb.TitleAsks);
    }

    [Fact]
    public async Task ATitleTmdbDoesNotHave_StaysWithOmdb()
    {
        _omdb.OnTitle(Got(-944947, TitleSource.Omdb));

        var title = await Assembler.GetTitleAsync(-944947, TitleKind.Show, Ct);

        Assert.True(title.AnsweredBy(TitleSource.Omdb));
        Assert.Null(_ids.Get(-944947, TitleKind.Show).TmdbId);
    }

    [Fact]
    public async Task ALinkedTitle_IsReadFromOmdbAgain_WhenTmdbIsSwitchedOff()
    {
        _ids.Link(-944947, TitleKind.Show, 1399);
        _tmdb.IsOn = false;
        _omdb.OnTitle(Got(-944947, TitleSource.Omdb));

        var title = await Assembler.GetTitleAsync(-944947, TitleKind.Show, Ct);

        Assert.True(title.AnsweredBy(TitleSource.Omdb));
        Assert.Empty(_tmdb.TitleAsks);
        Assert.Empty(_tmdb.Resolves);
    }

    [Fact]
    public async Task ATitleOmdbHas_IsStillRead_WhileTmdbCannotLookItUp()
    {
        _tmdb.Fails = new MetadataUnavailableException(UnavailableReason.RateLimited, "TMDB request limit reached.");
        _omdb.OnTitle(Got(-944947, TitleSource.Omdb));

        var title = await Assembler.GetTitleAsync(-944947, TitleKind.Show, Ct);

        Assert.True(title.AnsweredBy(TitleSource.Omdb));
    }

    [Fact]
    public async Task ATmdbTitle_KeepsItsKey_AndIsNotLookedUp()
    {
        _tmdb.OnTitle(Got(1399, TitleSource.Tmdb) with { ImdbId = "tt0944947" });

        var title = await Assembler.GetTitleAsync(1399, TitleKind.Show, Ct);

        Assert.Equal((1399, "tt0944947"), (title.TmdbId, title.ImdbId));
        Assert.Empty(_omdb.TitleAsks);
    }

    [Fact]
    public async Task ASeasonOfALinkedShow_ComesFromTmdb_ByItsTmdbId()
    {
        _ids.Link(-944947, TitleKind.Show, 1399);
        _tmdb.OnSeason(1399, new SeasonDetails(1, []) { From = TitleSource.Tmdb });

        var season = await Assembler.GetSeasonAsync(-944947, 1, Ct);

        Assert.True(season.AnsweredBy(TitleSource.Tmdb, -944947));
        Assert.Empty(_omdb.SeasonAsks);
        Assert.Empty(_tmdb.Resolves);
    }

    // The failure names the key that would bring the title back, as it did when a key's sign picked the source.
    [Fact]
    public async Task WhenTheOnlySourceThatKnowsATitleIsOff_TheFailureNamesItsKey()
    {
        _tmdb.IsOn = false;

        var title = await Assert.ThrowsAsync<MetadataUnavailableException>(() => Assembler.GetTitleAsync(949, TitleKind.Movie, Ct));
        var season = await Assert.ThrowsAsync<MetadataUnavailableException>(() => Assembler.GetSeasonAsync(1399, 1, Ct));

        Assert.Equal(new MetadataProblem(UnavailableReason.NoKey, ApiService.Tmdb), title.Problem);
        Assert.Equal(new MetadataProblem(UnavailableReason.NoKey, ApiService.Tmdb), season.Problem);
        Assert.Empty(_omdb.TitleAsks);
    }

    [Fact]
    public async Task LinkAsync_SaysWhetherThisCallFoundAnId()
    {
        _tmdb.OnFind("tt0944947", 1399);

        Assert.True(await Assembler.LinkAsync(-944947, TitleKind.Show, Ct));
        Assert.False(await Assembler.LinkAsync(-944947, TitleKind.Show, Ct));
        Assert.False(await Assembler.LinkAsync(-113277, TitleKind.Movie, Ct));
        Assert.False(await Assembler.LinkAsync(949, TitleKind.Movie, Ct));
    }

    [Fact]
    public async Task LinkAsync_PassesOnAFailureToLook()
    {
        _tmdb.Fails = new MetadataUnavailableException(UnavailableReason.Offline, "TMDB is unreachable.");

        await Assert.ThrowsAsync<MetadataUnavailableException>(() => Assembler.LinkAsync(-944947, TitleKind.Show, Ct));
    }
}
