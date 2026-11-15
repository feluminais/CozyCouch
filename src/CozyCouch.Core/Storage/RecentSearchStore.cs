using Dapper;

namespace CozyCouch.Core.Storage;

/// <summary>The palette's search history: the last <see cref="Max"/> distinct queries, newest first.</summary>
public sealed class RecentSearchStore(LibraryDatabase db, TimeProvider? timeProvider = null)
{
    public const int Max = 20;

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// Puts the query at the front. Blank text is ignored, surrounding spaces are dropped, and a query already there
    /// (in any letter case) moves up and takes the new casing.
    /// </summary>
    public void Add(string query)
    {
        var text = query.Trim();
        if (text.Length == 0) return;

        using var connection = db.Open();
        using var transaction = connection.BeginTransaction();
        connection.Execute("DELETE FROM recent_searches WHERE query = @text", new { text }, transaction);
        connection.Execute(
            "INSERT INTO recent_searches(query, last_used) VALUES (@text, @at)",
            new { text, at = FileStore.FormatTime(_time.GetUtcNow()) }, transaction);
        connection.Execute(
            "DELETE FROM recent_searches WHERE rowid NOT IN " +
            "(SELECT rowid FROM recent_searches ORDER BY last_used DESC, rowid DESC LIMIT @Max)",
            new { Max }, transaction);
        transaction.Commit();
    }

    public IReadOnlyList<string> Recent(int count = Max)
    {
        using var connection = db.Open();
        return connection.Query<string>(
            "SELECT query FROM recent_searches ORDER BY last_used DESC, rowid DESC LIMIT @count",
            new { count }).ToList();
    }

    public void Clear()
    {
        using var connection = db.Open();
        connection.Execute("DELETE FROM recent_searches");
    }
}
