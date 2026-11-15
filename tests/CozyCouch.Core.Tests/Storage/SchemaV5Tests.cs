using Dapper;
using CozyCouch.Core.Storage;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Tests.Storage;

public sealed class SchemaV5Tests : IDisposable
{
    private static readonly string[] CacheTables = ["title_cache", "season_cache", "api_usage", "recent_searches"];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cozycouch-test-" + Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_dir, "library.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static List<string> TablesOf(SqliteConnection connection) => connection
        .Query<string>("SELECT name FROM sqlite_master WHERE type = 'table'")
        .ToList();

    [Fact]
    public void NewDatabase_HasTheCacheTables_AtVersion5()
    {
        using var connection = new LibraryDatabase(DbPath).Open();

        Assert.Equal(5, connection.ExecuteScalar<int>("PRAGMA user_version"));
        var tables = TablesOf(connection);
        foreach (var table in CacheTables) Assert.Contains(table, tables);
    }

    [Fact]
    public void AV4Database_MigratesKeepingItsRows()
    {
        using (var connection = new LibraryDatabase(DbPath).Open())
        {
            connection.Execute("INSERT INTO titles(kind, name) VALUES ('show', 'Show')");
            connection.Execute(
                "DROP TABLE title_cache; DROP TABLE season_cache; DROP TABLE api_usage; DROP TABLE recent_searches; PRAGMA user_version = 4;");
        }

        SqliteConnection.ClearAllPools();
        using var again = new LibraryDatabase(DbPath).Open();

        Assert.Equal(5, again.ExecuteScalar<int>("PRAGMA user_version"));
        Assert.Equal("Show", again.ExecuteScalar<string>("SELECT name FROM titles"));
        var tables = TablesOf(again);
        foreach (var table in CacheTables) Assert.Contains(table, tables);
    }

    [Fact]
    public void ACacheRow_NeedsAKnownScope()
    {
        using var connection = new LibraryDatabase(DbPath).Open();

        Assert.Throws<SqliteException>(() => connection.Execute(
            "INSERT INTO title_cache(scope, kind, tmdb_id, json, fetched_at) VALUES ('other', 'show', 1, '{}', '2026-01-01')"));
    }
}
