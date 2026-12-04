using ReelCabin.Core.Metadata;
using ReelCabin.Core.Storage;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Metadata;

public sealed class KeyedPostersTests : IDisposable
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-posters-" + Guid.NewGuid().ToString("N"));
    private readonly TitleIdStore _ids;
    private readonly Recording _tmdb = new();

    public KeyedPostersTests()
    {
        Directory.CreateDirectory(_dir);
        _ids = new TitleIdStore(new LibraryDatabase(Path.Combine(_dir, "library.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private sealed class Recording : IPosterSource
    {
        public List<(int TmdbId, TitleKind Kind)> Asked { get; } = [];

        public Task<IReadOnlyList<string>> GetPostersAsync(int tmdbId, TitleKind kind, CancellationToken ct)
        {
            Asked.Add((tmdbId, kind));
            return Task.FromResult<IReadOnlyList<string>>(["/a.jpg"]);
        }
    }

    [Fact]
    public async Task ALinkedTitle_IsAskedByItsTmdbId()
    {
        _ids.Link(-944947, TitleKind.Show, 1399);

        var posters = await new KeyedPosters(_tmdb, _ids).GetPostersAsync(-944947, TitleKind.Show, Ct);

        Assert.Equal(["/a.jpg"], posters);
        Assert.Equal([(1399, TitleKind.Show)], _tmdb.Asked);
    }

    [Fact]
    public async Task ATitleTmdbDoesNotKnow_HasNoOtherPosters_AndNothingIsAsked()
    {
        Assert.Empty(await new KeyedPosters(_tmdb, _ids).GetPostersAsync(-944947, TitleKind.Show, Ct));
        Assert.Empty(_tmdb.Asked);
    }

    [Fact]
    public async Task ATmdbKey_IsPassedThrough()
    {
        await new KeyedPosters(_tmdb, _ids).GetPostersAsync(949, TitleKind.Movie, Ct);

        Assert.Equal([(949, TitleKind.Movie)], _tmdb.Asked);
    }
}
