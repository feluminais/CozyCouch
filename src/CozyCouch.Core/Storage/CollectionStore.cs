using CozyCouch.Core.Metadata;
using Dapper;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Storage;

public sealed record CollectionRow(int Id, string Name);

/// <summary>A library title in a collection.</summary>
public sealed record CollectionMember(int CollectionId, int TitleId);

/// <summary>A watchlist title in a collection, by its TMDB id: it has no library title while its files are not here.</summary>
public sealed record CollectionSavedMember(int CollectionId, int TmdbId, TitleKind Kind);

/// <summary>
/// Collections: named groups of titles that exist only in the database. A title can be in several, and a collection
/// can be empty. A collection holds library titles and watchlist titles; the two are kept apart because a watchlist
/// title has no library row. A title id that no longer exists is skipped.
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

    public IReadOnlyList<CollectionMember> Members()
    {
        using var connection = db.Open();
        return connection.Query<MemberRow>("SELECT collection_id AS CollectionId, title_id AS TitleId FROM collection_titles")
            .Select(r => new CollectionMember((int)r.CollectionId, (int)r.TitleId))
            .ToList();
    }

    public IReadOnlyList<CollectionSavedMember> Saved()
    {
        using var connection = db.Open();
        return connection.Query<SavedRow>("SELECT collection_id AS CollectionId, kind, tmdb_id AS TmdbId FROM collection_saved")
            .Select(r => new CollectionSavedMember((int)r.CollectionId, (int)r.TmdbId, r.Kind == "show" ? TitleKind.Show : TitleKind.Movie))
            .ToList();
    }

    /// <summary>Makes a collection holding the titles; none makes an empty one. Returns its id.</summary>
    /// <exception cref="ArgumentException">The name is blank.</exception>
    public int Create(string name, IReadOnlyCollection<int> titleIds)
    {
        var text = Clean(name);
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        var id = connection.ExecuteScalar<int>("INSERT INTO collections(name) VALUES (@text) RETURNING id", new { text }, transaction);
        Put(connection, transaction, id, titleIds);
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

    /// <summary>Adds the titles to the collection. They stay in the other collections they are in.</summary>
    /// <exception cref="ArgumentException">There is no such collection.</exception>
    public void Add(int id, IReadOnlyCollection<int> titleIds)
    {
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        Require(connection, transaction, id);
        Put(connection, transaction, id, titleIds);
        transaction.Commit();
    }

    /// <summary>Takes the titles out of the collection, also where one is in it as a watchlist title.</summary>
    public void Remove(int id, IReadOnlyCollection<int> titleIds)
    {
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        foreach (var titleId in titleIds)
        {
            connection.Execute(
                """
                DELETE FROM collection_titles WHERE collection_id = @id AND title_id = @titleId;
                DELETE FROM collection_saved
                WHERE collection_id = @id
                  AND EXISTS (SELECT 1 FROM titles t WHERE t.id = @titleId AND t.kind = collection_saved.kind AND t.tmdb_id = collection_saved.tmdb_id);
                """,
                new { id, titleId }, transaction);
        }

        transaction.Commit();
    }

    /// <summary>Adds a watchlist title to the collection.</summary>
    /// <exception cref="ArgumentException">There is no such collection.</exception>
    public void AddSaved(int id, int tmdbId, TitleKind kind)
    {
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        Require(connection, transaction, id);
        connection.Execute(
            "INSERT OR IGNORE INTO collection_saved(collection_id, kind, tmdb_id) VALUES (@id, @kind, @tmdbId)",
            new { id, kind = TitleStore.KindText(kind), tmdbId }, transaction);
        transaction.Commit();
    }

    public void RemoveSaved(int id, int tmdbId, TitleKind kind)
    {
        using var connection = db.Open();
        connection.Execute(
            "DELETE FROM collection_saved WHERE collection_id = @id AND kind = @kind AND tmdb_id = @tmdbId",
            new { id, kind = TitleStore.KindText(kind), tmdbId });
    }

    /// <summary>
    /// A title's files moved to another title (a fixed match, or a file named only after itself being identified).
    /// When none is left on it, the other title takes its place in each collection it is not in already.
    /// </summary>
    internal static void Follow(SqliteConnection connection, SqliteTransaction transaction, int fromTitleId, int toTitleId) =>
        connection.Execute(
            """
            UPDATE OR IGNORE collection_titles SET title_id = @toTitleId
            WHERE title_id = @fromTitleId
              AND NOT EXISTS (SELECT 1 FROM file_titles WHERE title_id = @fromTitleId)
            """,
            new { fromTitleId, toTitleId }, transaction);

    private static void Put(SqliteConnection connection, SqliteTransaction transaction, int id, IReadOnlyCollection<int> titleIds)
    {
        foreach (var titleId in titleIds)
        {
            connection.Execute(
                "INSERT OR IGNORE INTO collection_titles(collection_id, title_id) SELECT @id, id FROM titles WHERE id = @titleId",
                new { id, titleId }, transaction);
        }
    }

    private static void Require(SqliteConnection connection, SqliteTransaction transaction, int id)
    {
        if (connection.ExecuteScalar<int>("SELECT EXISTS (SELECT 1 FROM collections WHERE id = @id)", new { id }, transaction) == 0)
            throw Unknown(id);
    }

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
        public long CollectionId { get; set; }
        public long TitleId { get; set; }
    }

    private sealed class SavedRow
    {
        public long CollectionId { get; set; }
        public string Kind { get; set; } = "";
        public long TmdbId { get; set; }
    }
}
