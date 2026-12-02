using Dapper;
using CozyCouch.Core.Storage;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Tests.Storage;

public sealed class SchemaV6Tests : IDisposable
{
    private static readonly string[] CollectionTables = ["collections", "collection_titles"];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cozycouch-test-" + Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_dir, "library.db");

    private string BackupPath => Path.Combine(_dir, "library.v5.bak");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Turns an open current-schema database into what a v5 file looked like: no collections, no poster override.</summary>
    internal static void DowngradeToV5(SqliteConnection connection)
    {
        SchemaV7Tests.DowngradeToV6(connection);
        connection.Execute(
            """
            DROP TABLE IF EXISTS collection_titles;
            DROP TABLE IF EXISTS collections;
            ALTER TABLE overrides DROP COLUMN poster_path;
            PRAGMA user_version = 5;
            """);
    }

    private void MakeV5File()
    {
        using (var connection = new LibraryDatabase(DbPath).Open())
        {
            DowngradeToV5(connection);
            connection.Execute("INSERT INTO titles(kind, name) VALUES ('show', 'Show')");
            connection.Execute("INSERT INTO overrides(target_kind, target_id, display_name, hidden) VALUES ('title', 1, 'Mine', 1)");
        }

        SqliteConnection.ClearAllPools();
    }

    private static List<string> TablesOf(SqliteConnection connection) => connection
        .Query<string>("SELECT name FROM sqlite_master WHERE type = 'table'")
        .ToList();

    private static List<string> ColumnsOf(SqliteConnection connection, string table) => connection
        .Query<string>("SELECT name FROM pragma_table_info(@table)", new { table })
        .ToList();

    [Fact]
    public void NewDatabase_HasCollectionsAndThePosterOverride()
    {
        using var connection = new LibraryDatabase(DbPath).Open();

        Assert.Equal(13, connection.ExecuteScalar<int>("PRAGMA user_version"));
        var tables = TablesOf(connection);
        foreach (var table in CollectionTables) Assert.Contains(table, tables);
        Assert.Contains("poster_path", ColumnsOf(connection, "overrides"));
    }

    [Fact]
    public void AV5Database_MigratesKeepingItsRows()
    {
        MakeV5File();

        var db = new LibraryDatabase(DbPath);
        using var connection = db.Open();

        Assert.Equal(13, connection.ExecuteScalar<int>("PRAGMA user_version"));
        Assert.Equal("Show", connection.ExecuteScalar<string>("SELECT name FROM titles"));
        var kept = Assert.Single(new OverrideStore(db).All());
        Assert.Equal(("Mine", true, null), (kept.DisplayName, kept.Hidden, kept.PosterPath));
        var tables = TablesOf(connection);
        foreach (var table in CollectionTables) Assert.Contains(table, tables);
    }

    [Fact]
    public void MigratedFile_HasTheSameSchema_AsANewDatabase()
    {
        MakeV5File();
        var fresh = Path.Combine(_dir, "fresh.db");

        Assert.Equal(SchemaV4Tests.ShapeOf(fresh), SchemaV4Tests.ShapeOf(DbPath));
    }

    [Fact]
    public void AV5Database_LeavesABackup_AsItWasBeforeTheUpgrade()
    {
        MakeV5File();

        new LibraryDatabase(DbPath).Open().Dispose();

        Assert.True(File.Exists(BackupPath));
        Assert.False(File.Exists(BackupPath + ".tmp"));
        using var backup = new SqliteConnection($"Data Source={BackupPath};Pooling=False");
        backup.Open();
        Assert.Equal(5, backup.ExecuteScalar<int>("PRAGMA user_version"));
        Assert.Equal("Show", backup.ExecuteScalar<string>("SELECT name FROM titles"));
        Assert.DoesNotContain("collections", TablesOf(backup));
        Assert.DoesNotContain("poster_path", ColumnsOf(backup, "overrides"));
    }

    [Fact]
    public void AV5Database_KeepsAnEarlierBackup()
    {
        MakeV5File();
        File.WriteAllText(BackupPath, "the first backup");

        new LibraryDatabase(DbPath).Open().Dispose();

        Assert.Equal("the first backup", File.ReadAllText(BackupPath));
    }

    [Fact]
    public void ATitle_IsInACollectionOnce_AndLeavesWithItsTitle()
    {
        using var connection = new LibraryDatabase(DbPath).Open();
        connection.Execute("INSERT INTO titles(kind, name) VALUES ('movie', 'Heat')");
        connection.Execute("INSERT INTO collections(name) VALUES ('One'), ('Two')");
        connection.Execute("INSERT INTO collection_titles(title_id, collection_id) VALUES (1, 1), (1, 2)");

        Assert.Throws<SqliteException>(() => connection.Execute("INSERT INTO collection_titles(title_id, collection_id) VALUES (1, 2)"));
        connection.Execute("DELETE FROM titles");

        Assert.Equal(0, connection.ExecuteScalar<int>("SELECT COUNT(*) FROM collection_titles"));
    }
}
