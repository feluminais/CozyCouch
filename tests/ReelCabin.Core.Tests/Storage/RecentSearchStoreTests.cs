using ReelCabin.Core.Storage;
using ReelCabin.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Storage;

public sealed class RecentSearchStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-recent-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly LibraryDatabase _db;
    private readonly RecentSearchStore _store;

    public RecentSearchStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _store = new RecentSearchStore(_db, _clock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void ARepeat_MovesToTheFront_CaseInsensitively_AndTakesTheNewCasing()
    {
        _store.Add("dune");
        _store.Add("Severance");
        _store.Add("DUNE");

        Assert.Equal(["DUNE", "Severance"], _store.Recent());
    }

    [Fact]
    public void TheList_IsCappedAt20_NewestFirst()
    {
        for (var i = 1; i <= 25; i++) _store.Add($"query {i}");

        var recent = _store.Recent();

        Assert.Equal(RecentSearchStore.Max, recent.Count);
        Assert.Equal("query 25", recent[0]);
        Assert.Equal("query 6", recent[^1]);
    }

    [Fact]
    public void Recent_GivesAtMostTheCountAsked()
    {
        _store.Add("a");
        _store.Add("b");
        _store.Add("c");

        Assert.Equal(["c", "b"], _store.Recent(2));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankQueries_AreNotStored(string query)
    {
        _store.Add(query);

        Assert.Empty(_store.Recent());
    }

    [Fact]
    public void SurroundingSpaces_AreTrimmed()
    {
        _store.Add("  The Bear  ");

        Assert.Equal(["The Bear"], _store.Recent());
    }

    [Fact]
    public void ANewStoreOverTheSameDatabase_SeesTheHistory()
    {
        _store.Add("Dune");

        Assert.Equal(["Dune"], new RecentSearchStore(_db, _clock).Recent());
    }

    [Fact]
    public void Clear_EmptiesTheHistory()
    {
        _store.Add("Dune");

        _store.Clear();

        Assert.Empty(_store.Recent());
    }
}
