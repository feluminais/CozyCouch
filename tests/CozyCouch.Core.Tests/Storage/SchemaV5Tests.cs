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

    private string BackupPath => Path.Combine(_dir, "library.v4.bak");

    private static List<string> TablesOf(SqliteConnection connection) => connection
        .Query<string>("SELECT name FROM sqlite_master WHERE type = 'table'")
        .ToList();

    // A v4 file is a current one without the tables v5 added.
    private void MakeV4File()
    {
        using (var connection = new LibraryDatabase(DbPath).Open())
        {
            connection.Execute("INSERT INTO titles(kind, name) VALUES ('show', 'Show')");
            connection.Execute(
                "DROP TABLE title_cache; DROP TABLE season_cache; DROP TABLE api_usage; DROP TABLE recent_searches; DROP TABLE watchlist; ALTER TABLE titles DROP COLUMN facts; PRAGMA user_version = 4;");
        }

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void NewDatabase_HasTheCacheTables_AtTheCurrentVersion()
    {
        using var connection = new LibraryDatabase(DbPath).Open();

        Assert.Equal(7, connection.ExecuteScalar<int>("PRAGMA user_version"));
        var tables = TablesOf(connection);
        foreach (var table in CacheTables) Assert.Contains(table, tables);
    }

    [Fact]
    public void AV4Database_MigratesKeepingItsRows()
    {
        MakeV4File();

        using var again = new LibraryDatabase(DbPath).Open();

        Assert.Equal(7, again.ExecuteScalar<int>("PRAGMA user_version"));
        Assert.Equal("Show", again.ExecuteScalar<string>("SELECT name FROM titles"));
        var tables = TablesOf(again);
        foreach (var table in CacheTables) Assert.Contains(table, tables);
    }

    [Fact]
    public void AV4Database_LeavesABackup_AsItWasBeforeTheUpgrade()
    {
        MakeV4File();

        new LibraryDatabase(DbPath).Open().Dispose();

        Assert.True(File.Exists(BackupPath));
        Assert.False(File.Exists(BackupPath + ".tmp"));
        using var backup = new SqliteConnection($"Data Source={BackupPath};Pooling=False");
        backup.Open();
        Assert.Equal(4, backup.ExecuteScalar<int>("PRAGMA user_version"));
        Assert.Equal("Show", backup.ExecuteScalar<string>("SELECT name FROM titles"));
        Assert.DoesNotContain("title_cache", TablesOf(backup));
    }

    [Fact]
    public void AV4Database_KeepsAnEarlierBackup()
    {
        MakeV4File();
        File.WriteAllText(BackupPath, "the first backup");

        new LibraryDatabase(DbPath).Open().Dispose();

        Assert.Equal("the first backup", File.ReadAllText(BackupPath));
    }

    [Fact]
    public void AV3Database_LeavesOnlyTheV3Backup()
    {
        using (var connection = new LibraryDatabase(DbPath).Open())
            SchemaV4Tests.DowngradeToV3(connection);
        SqliteConnection.ClearAllPools();

        new LibraryDatabase(DbPath).Open().Dispose();

        Assert.True(File.Exists(Path.Combine(_dir, "library.v3.bak")));
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public void NewAndCurrentDatabases_LeaveNoBackup()
    {
        new LibraryDatabase(DbPath).Open().Dispose();
        SqliteConnection.ClearAllPools();
        new LibraryDatabase(DbPath).Open().Dispose();

        Assert.Empty(Directory.GetFiles(_dir, "*.bak"));
    }

    [Fact]
    public void ACacheRow_NeedsAKnownScope()
    {
        using var connection = new LibraryDatabase(DbPath).Open();

        Assert.Throws<SqliteException>(() => connection.Execute(
            "INSERT INTO title_cache(scope, kind, tmdb_id, json, fetched_at) VALUES ('other', 'show', 1, '{}', '2026-01-01')"));
    }
}
