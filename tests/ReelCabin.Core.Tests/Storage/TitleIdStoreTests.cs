using ReelCabin.Core.Metadata;
using ReelCabin.Core.Storage;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Storage;

public sealed class TitleIdStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-ids-" + Guid.NewGuid().ToString("N"));
    private readonly TitleIdStore _ids;

    public TitleIdStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _ids = new TitleIdStore(new LibraryDatabase(Path.Combine(_dir, "library.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void AnUnlinkedKey_KnowsOnlyWhatTheKeySays()
    {
        Assert.Equal(new TitleIds(-944947, TitleKind.Show, "tt0944947", null), _ids.Get(-944947, TitleKind.Show));
        Assert.Equal(new TitleIds(1399, TitleKind.Show, null, 1399), _ids.Get(1399, TitleKind.Show));
    }

    [Fact]
    public void ALinkedKey_KnowsItsTmdbId_AndIsFoundByIt()
    {
        _ids.Link(-944947, TitleKind.Show, 1399);

        Assert.Equal(1399, _ids.Get(-944947, TitleKind.Show).TmdbId);
        Assert.Equal(-944947, _ids.Linked()[(1399, TitleKind.Show)]);
        Assert.False(_ids.Linked().ContainsKey((1399, TitleKind.Movie)));
    }

    [Fact]
    public void ALink_ReplacesTheOneBefore()
    {
        _ids.Link(-944947, TitleKind.Show, 1);
        _ids.Link(-944947, TitleKind.Show, 1399);

        Assert.Equal(1399, _ids.Get(-944947, TitleKind.Show).TmdbId);
        Assert.Single(_ids.Linked());
    }

    [Fact]
    public void TwoKeysWithOneTmdbId_AreFoundByTheLowerKey()
    {
        _ids.Link(-5, TitleKind.Movie, 949);
        _ids.Link(-9, TitleKind.Movie, 949);

        Assert.Equal(-9, _ids.Linked()[(949, TitleKind.Movie)]);
    }

    [Fact]
    public void OnlyAnImdbKey_CanBeLinked()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _ids.Link(1399, TitleKind.Show, 1399));
        Assert.Throws<ArgumentOutOfRangeException>(() => _ids.Link(-944947, TitleKind.Show, 0));
    }
}
