using ReelCabin.Core.Metadata;
using Dapper;

namespace ReelCabin.Core.Storage;

/// <summary>
/// The TMDB ids found for titles keyed by their IMDb number. Every other id of a title can be worked out: a positive
/// key is the TMDB id, and a key made from an IMDb number gives the IMDb id.
/// </summary>
public sealed class TitleIdStore(LibraryDatabase db)
{
    public TitleIds Get(int key, TitleKind kind)
    {
        var ids = TitleIds.Of(key, kind);
        if (!ImdbKeys.IsImdbKey(key)) return ids;

        using var connection = db.Open();
        var tmdbId = connection.ExecuteScalar<long?>(
            "SELECT tmdb_id FROM title_ids WHERE kind = @kind AND key = @key", new { kind = TitleStore.KindText(kind), key });
        return tmdbId is { } found ? ids with { TmdbId = (int)found } : ids;
    }

    /// <summary>Records the TMDB id of a title keyed by its IMDb number, in place of any recorded before.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The key is not made from an IMDb number, or the id is not TMDB's.</exception>
    public void Link(int key, TitleKind kind, int tmdbId)
    {
        if (!ImdbKeys.IsImdbKey(key)) throw new ArgumentOutOfRangeException(nameof(key), key, "Not a key made from an IMDb number.");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tmdbId);

        using var connection = db.Open();
        connection.Execute(
            """
            INSERT INTO title_ids(kind, key, tmdb_id) VALUES (@kind, @key, @tmdbId)
            ON CONFLICT(kind, key) DO UPDATE SET tmdb_id = excluded.tmdb_id
            """,
            new { kind = TitleStore.KindText(kind), key, tmdbId });
    }

    /// <summary>The key of every linked title, by its TMDB id. Two keys with one TMDB id are found by the lower key.</summary>
    public IReadOnlyDictionary<(int TmdbId, TitleKind Kind), int> Linked()
    {
        using var connection = db.Open();
        var linked = new Dictionary<(int, TitleKind), int>();
        foreach (var (kind, key, tmdbId) in connection.Query<(string Kind, long Key, long TmdbId)>(
                     "SELECT kind, key, tmdb_id FROM title_ids WHERE tmdb_id IS NOT NULL ORDER BY key DESC"))
        {
            linked[((int)tmdbId, kind == "show" ? TitleKind.Show : TitleKind.Movie)] = (int)key;
        }

        return linked;
    }
}
