using Dapper;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Storage;

namespace ReelCabin.Core.Identification;

/// <summary>
/// Libraries identified before a film in a show's folder was linked to the show's special hold such films as
/// movies. Once per library, the ones identification matched on its own are queued again when a special stored
/// with the show around them has their name; a film matched by hand stays where it was put.
/// </summary>
internal static class ShowFolderFilms
{
    private const string DoneKey = "show_folder_films";

    private sealed record Row(long Id, long FolderId, string RelPath, string ParsedJson);

    /// <summary>Does nothing after its first run. Returns how many files were queued.</summary>
    public static int QueueOnce(LibraryDatabase db, TitleStore titles, MatchStore matches)
    {
        List<Row> films;
        using (var connection = db.Open())
        {
            if (connection.ExecuteScalar<string?>("SELECT value FROM meta WHERE key = @key", new { key = DoneKey }) is not null) return 0;

            films = connection.Query<Row>(
                """
                SELECT f.id, f.folder_id AS FolderId, f.rel_path AS RelPath, f.parsed_json AS ParsedJson
                FROM files f JOIN file_titles ft ON ft.file_id = f.id JOIN titles t ON t.id = ft.title_id
                WHERE f.status = 'matched' AND f.missing = 0 AND t.kind = 'movie' AND ft.source = 'auto'
                """).ToList();
        }

        var queue = new List<long>();
        var specialsOf = new Dictionary<int, (string Name, SeasonDetails? Specials)>();
        foreach (var film in films)
        {
            if (matches.ShowAround((int)film.FolderId, film.RelPath) is not { } showId) continue;
            if (!specialsOf.TryGetValue(showId, out var show))
                specialsOf[showId] = show = (titles.Get(showId)?.Name ?? "", titles.GetSeason(showId, 0));
            if (show.Specials is null) continue;

            var parsed = ParsedJson.Deserialize(film.ParsedJson);
            if (parsed.TmdbId is null && parsed.ImdbId is null && EpisodeResolver.ResolveFilm(parsed, show.Name, show.Specials) is not null)
                queue.Add(film.Id);
        }

        using var write = db.Open();
        using var transaction = write.BeginTransaction();
        write.Execute("UPDATE files SET status = 'pending' WHERE id IN @queue AND status = 'matched'", new { queue }, transaction);
        write.Execute("INSERT OR REPLACE INTO meta(key, value) VALUES (@key, '1')", new { key = DoneKey }, transaction);
        transaction.Commit();
        return queue.Count;
    }
}
