using Dapper;
using CozyCouch.Core.Storage;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Tests.Storage;

public sealed class SchemaV7Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cozycouch-test-" + Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_dir, "library.db");

    private string BackupPath => Path.Combine(_dir, "library.v6.bak");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Turns an open current-schema database into what a v6 file looked like: no genres and people, no watchlist.</summary>
    internal static void DowngradeToV6(SqliteConnection connection)
    {
        SchemaV8Tests.DowngradeToV7(connection);
        connection.Execute(
            """
            DROP TABLE IF EXISTS watchlist;
            ALTER TABLE titles DROP COLUMN facts;
            PRAGMA user_version = 6;
            """);
    }

    private void MakeV6File()
    {
        using (var connection = new LibraryDatabase(DbPath).Open())
        {
            DowngradeToV6(connection);
            connection.Execute("INSERT INTO titles(kind, name) VALUES ('movie', 'Heat')");
            connection.Execute("INSERT INTO collections(name) VALUES ('Crime')");
        }

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void AV6Database_MigratesKeepingItsRows_AndLeavesABackup()
    {
        MakeV6File();

        using var connection = new LibraryDatabase(DbPath).Open();

        Assert.Equal(10, connection.ExecuteScalar<int>("PRAGMA user_version"));
        Assert.Equal("Heat", connection.ExecuteScalar<string>("SELECT name FROM titles WHERE facts IS NULL"));
        Assert.Equal("Crime", connection.ExecuteScalar<string>("SELECT name FROM collections"));
        Assert.Equal(0, connection.ExecuteScalar<int>("SELECT COUNT(*) FROM watchlist"));
        Assert.True(File.Exists(BackupPath));
    }

    [Fact]
    public void MigratedFile_HasTheSameSchema_AsANewDatabase()
    {
        MakeV6File();

        Assert.Equal(SchemaV4Tests.ShapeOf(Path.Combine(_dir, "fresh.db")), SchemaV4Tests.ShapeOf(DbPath));
    }
}
