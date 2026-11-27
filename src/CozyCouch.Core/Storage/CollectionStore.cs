using Dapper;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Storage;

public sealed record CollectionRow(int Id, string Name);

/// <summary>
/// Collections: named groups of titles that exist only in the database. A title is in at most one. Every change runs
/// in one transaction, and a collection left with no title is removed with it. A title id that no longer exists is
/// skipped.
/// </summary>
public sealed class CollectionStore(LibraryDatabase db)
{
    public IReadOnlyList<CollectionRow> All()
    {
        using var connection = db.Open();
        return connection.Query<Row>("SELECT id, name FROM collections ORDER BY id")
            .Select(r => new CollectionRow((int)r.Id, r.Name))
            .ToList();
    }

    /// <summary>The collection of every title that is in one, by title id.</summary>
    public IReadOnlyDictionary<int, int> Members()
    {
        using var connection = db.Open();
        return connection.Query<MemberRow>("SELECT title_id AS TitleId, collection_id AS CollectionId FROM collection_titles")
            .ToDictionary(r => (int)r.TitleId, r => (int)r.CollectionId);
    }

    /// <summary>Makes a collection holding the titles, which leave the collections they were in. Returns its id.</summary>
    /// <exception cref="ArgumentException">The name is blank, or none of the titles exists.</exception>
    public int Create(string name, IReadOnlyCollection<int> titleIds)
    {
        var text = Clean(name);
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        var id = connection.ExecuteScalar<int>("INSERT INTO collections(name) VALUES (@text) RETURNING id", new { text }, transaction);
        if (Put(connection, transaction, id, titleIds) == 0)
            throw new ArgumentException("A collection needs a title that is in the library.", nameof(titleIds));

        DeleteEmpty(connection, transaction);
        transaction.Commit();
        return id;
    }

    /// <exception cref="ArgumentException">The name is blank, or there is no such collection.</exception>
    public void Rename(int id, string name)
    {
        var text = Clean(name);
        using var connection = db.Open();
        if (connection.Execute("UPDATE collections SET name = @text WHERE id = @id", new { id, text }) == 0) throw Unknown(id);
    }

    /// <summary>Removes the collection. Its titles stay.</summary>
    public void Delete(int id)
    {
        using var connection = db.Open();
        connection.Execute("DELETE FROM collections WHERE id = @id", new { id });
    }

    /// <summary>Moves the titles into the collection.</summary>
    /// <exception cref="ArgumentException">There is no such collection.</exception>
    public void Add(int id, IReadOnlyCollection<int> titleIds)
    {
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        if (connection.ExecuteScalar<int>("SELECT EXISTS (SELECT 1 FROM collections WHERE id = @id)", new { id }, transaction) == 0)
            throw Unknown(id);

        Put(connection, transaction, id, titleIds);
        DeleteEmpty(connection, transaction);
        transaction.Commit();
    }

    /// <summary>Takes the titles out of whichever collection each is in.</summary>
    public void Remove(IReadOnlyCollection<int> titleIds)
    {
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        foreach (var titleId in titleIds)
            connection.Execute("DELETE FROM collection_titles WHERE title_id = @titleId", new { titleId }, transaction);

        DeleteEmpty(connection, transaction);
        transaction.Commit();
    }

    /// <summary>
    /// A title's files moved to another title (a fixed match, or a file named only after itself being identified).
    /// When none is left on it, the other title takes its place in the collection, unless it is in one already.
    /// </summary>
    internal static void Follow(SqliteConnection connection, SqliteTransaction transaction, int fromTitleId, int toTitleId) =>
        connection.Execute(
            """
            UPDATE OR IGNORE collection_titles SET title_id = @toTitleId
            WHERE title_id = @fromTitleId
              AND NOT EXISTS (SELECT 1 FROM file_titles WHERE title_id = @fromTitleId)
            """,
            new { fromTitleId, toTitleId }, transaction);

    private static int Put(SqliteConnection connection, SqliteTransaction transaction, int id, IReadOnlyCollection<int> titleIds)
    {
        var put = 0;
        foreach (var titleId in titleIds)
        {
            put += connection.Execute(
                """
                INSERT INTO collection_titles(title_id, collection_id)
                SELECT id, @id FROM titles WHERE id = @titleId
                ON CONFLICT(title_id) DO UPDATE SET collection_id = excluded.collection_id
                """,
                new { id, titleId }, transaction);
        }

        return put;
    }

    private static void DeleteEmpty(SqliteConnection connection, SqliteTransaction transaction) => connection.Execute(
        "DELETE FROM collections WHERE NOT EXISTS (SELECT 1 FROM collection_titles WHERE collection_id = collections.id)",
        transaction: transaction);

    private static string Clean(string name) => string.IsNullOrWhiteSpace(name)
        ? throw new ArgumentException("A collection needs a name.", nameof(name))
        : name.Trim();

    private static ArgumentException Unknown(int id) => new($"There is no collection with id {id}.", nameof(id));

    private sealed class Row
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
    }

    private sealed class MemberRow
    {
        public long TitleId { get; set; }
        public long CollectionId { get; set; }
    }
}
