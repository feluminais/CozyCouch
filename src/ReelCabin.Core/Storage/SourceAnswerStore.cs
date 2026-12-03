using System.Text.Json;
using ReelCabin.Core.Metadata;
using Dapper;

namespace ReelCabin.Core.Storage;

/// <summary>
/// What a source other than the one a title is read from answered for it. Kept for <see cref="Lifetime"/>, so a
/// source that fills a gap in a title is asked once in that time and not at every refresh.
/// </summary>
public sealed class SourceAnswerStore(LibraryDatabase db, TimeProvider? timeProvider = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    /// <summary>The source's answer for the title; null when there is none or it is older than <see cref="Lifetime"/>.</summary>
    public TitleDetails? Get(int key, TitleKind kind, TitleSource source)
    {
        using var connection = db.Open();
        var json = connection.ExecuteScalar<string?>(
            "SELECT json FROM source_answers WHERE kind = @kind AND key = @key AND source = @source AND fetched_at >= @cutoff",
            new { kind = TitleStore.KindText(kind), key, source = source.ToString(), cutoff = Cutoff() });
        return json is null ? null : JsonSerializer.Deserialize<TitleDetails>(json, MetadataCacheStore.Json);
    }

    /// <summary>Stores the answer in place of the one before, and removes every answer older than <see cref="Lifetime"/>.</summary>
    public void Put(int key, TitleKind kind, TitleSource source, TitleDetails answer)
    {
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction();
        connection.Execute("DELETE FROM source_answers WHERE fetched_at < @cutoff", new { cutoff = Cutoff() }, transaction);
        connection.Execute(
            """
            INSERT INTO source_answers(kind, key, source, json, fetched_at) VALUES (@kind, @key, @source, @json, @fetchedAt)
            ON CONFLICT(kind, key, source) DO UPDATE SET json = excluded.json, fetched_at = excluded.fetched_at
            """,
            new
            {
                kind = TitleStore.KindText(kind),
                key,
                source = source.ToString(),
                json = JsonSerializer.Serialize(answer with { FetchedAt = null }, MetadataCacheStore.Json),
                fetchedAt = FileStore.FormatTime(_time.GetUtcNow()),
            },
            transaction);
        transaction.Commit();
    }

    private string Cutoff() => FileStore.FormatTime(_time.GetUtcNow() - Lifetime);
}
