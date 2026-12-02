using Dapper;
using CozyCouch.Core.Storage;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Tests.Storage;

public sealed class SchemaV8Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cozycouch-test-" + Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_dir, "library.db");

    private string BackupPath => Path.Combine(_dir, "library.v7.bak");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Turns an open current-schema database into what a v7 file looked like: one rating per title.</summary>
    internal static void DowngradeToV7(SqliteConnection connection)
    {
        SchemaV9Tests.DowngradeToV8(connection);
        connection.Execute(
            """
            ALTER TABLE titles DROP COLUMN tmdb_rating;
            ALTER TABLE titles DROP COLUMN imdb_rating;
            ALTER TABLE titles DROP COLUMN rating_source;
            PRAGMA user_version = 7;
            """);
    }

    // Heat was shown with its IMDb rating, Alien with TMDB's (no IMDb one stored), and Ronin was stored before the cache.
    private void MakeV7File()
    {
        using (var connection = new LibraryDatabase(DbPath).Open())
        {
            DowngradeToV7(connection);
            connection.Execute(
                """
                INSERT INTO titles(tmdb_id, kind, name, rating) VALUES (949, 'movie', 'Heat', 8.3), (348, 'movie', 'Alien', 8.1),
                                                                     (8195, 'movie', 'Ronin', 7.1);
                INSERT INTO title_cache(scope, kind, tmdb_id, json, fetched_at) VALUES
                    ('library', 'movie', 949, '{"rating":7.9,"imdbRating":8.3}', '2026-01-01T00:00:00.000Z'),
                    ('library', 'movie', 348, '{"rating":8.1}', '2026-01-01T00:00:00.000Z');
                INSERT INTO titles(kind, name) VALUES ('movie', 'Unknown');
                """);
        }

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void AV7Database_KeepsBothRatings_AndWhoseTheShownOneIs()
    {
        MakeV7File();

        using var connection = new LibraryDatabase(DbPath).Open();

        Assert.Equal(12, connection.ExecuteScalar<int>("PRAGMA user_version"));
        var rows = connection.Query<(string Name, double? Rating, double? Tmdb, double? Imdb, string? Source)>(
                "SELECT name, rating, tmdb_rating, imdb_rating, rating_source FROM titles ORDER BY id")
            .ToList();
        Assert.Equal(
            [
                ("Heat", 8.3, 7.9, 8.3, "imdb"),
                ("Alien", 8.1, 8.1, null, "tmdb"),
                ("Ronin", 7.1, 7.1, null, "tmdb"),
                ("Unknown", null, null, null, null),
            ],
            rows);
        Assert.True(File.Exists(BackupPath));
    }

    [Fact]
    public void MigratedFile_HasTheSameSchema_AsANewDatabase()
    {
        MakeV7File();

        Assert.Equal(SchemaV4Tests.ShapeOf(Path.Combine(_dir, "fresh.db")), SchemaV4Tests.ShapeOf(DbPath));
    }
}
