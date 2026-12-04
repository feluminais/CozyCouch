using Dapper;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Storage;
using ReelCabin.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace ReelCabin.Core.Tests.Storage;

public sealed class SourceAnswerStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-answers-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly LibraryDatabase _db;
    private readonly SourceAnswerStore _answers;

    public SourceAnswerStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _answers = new SourceAnswerStore(_db, _clock);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static TitleDetails Answer(string? overview = "A crew of thieves.") =>
        new(-113277, TitleKind.Movie, "Heat", 1995, null, overview, null, null, 170, [], From: TitleSource.Omdb);

    [Fact]
    public void AnAnswer_IsReadBackForThirtyDays_ThenGone()
    {
        _answers.Put(949, TitleKind.Movie, TitleSource.Omdb, Answer());

        _clock.Advance(TimeSpan.FromDays(29));
        var read = _answers.Get(949, TitleKind.Movie, TitleSource.Omdb);
        Assert.Equal(("A crew of thieves.", TitleSource.Omdb), (read?.Overview, read?.From));
        Assert.Null(_answers.Get(949, TitleKind.Movie, TitleSource.Tmdb));
        Assert.Null(_answers.Get(949, TitleKind.Show, TitleSource.Omdb));

        _clock.Advance(TimeSpan.FromDays(2));
        Assert.Null(_answers.Get(949, TitleKind.Movie, TitleSource.Omdb));
    }

    // A title one source answered and another filled is stored with both, as the cache stores it.
    [Fact]
    public void ATitleTwoSourcesAnswered_IsReadBackWithBoth()
    {
        _answers.Put(949, TitleKind.Movie, TitleSource.Omdb, Answer() with { From = TitleSource.Tmdb | TitleSource.Omdb });

        var read = _answers.Get(949, TitleKind.Movie, TitleSource.Omdb)!;

        Assert.Equal(TitleSource.Tmdb | TitleSource.Omdb, read.From);
        Assert.True(read.AnsweredBy(TitleSource.Tmdb) && read.AnsweredBy(TitleSource.Omdb));
    }

    [Fact]
    public void ASecondAnswer_ReplacesTheFirst()
    {
        _answers.Put(949, TitleKind.Movie, TitleSource.Omdb, Answer());
        _answers.Put(949, TitleKind.Movie, TitleSource.Omdb, Answer("Another plot."));

        Assert.Equal("Another plot.", _answers.Get(949, TitleKind.Movie, TitleSource.Omdb)?.Overview);
    }

    [Fact]
    public void APut_RemovesRowsOlderThanThirtyDays()
    {
        _answers.Put(1, TitleKind.Movie, TitleSource.Omdb, Answer());
        _clock.Advance(TimeSpan.FromDays(31));
        _answers.Put(2, TitleKind.Movie, TitleSource.Omdb, Answer());

        using var connection = _db.Open();
        Assert.Equal(1, connection.ExecuteScalar<int>("SELECT COUNT(*) FROM source_answers"));
    }
}
