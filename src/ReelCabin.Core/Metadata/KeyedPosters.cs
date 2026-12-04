using ReelCabin.Core.Storage;

namespace ReelCabin.Core.Metadata;

/// <summary>TMDB's posters for a title by the key the app holds it under. A title TMDB does not know has none.</summary>
public sealed class KeyedPosters(IPosterSource tmdb, TitleIdStore ids) : IPosterSource
{
    public Task<IReadOnlyList<string>> GetPostersAsync(int tmdbId, TitleKind kind, CancellationToken ct) =>
        ids.Get(tmdbId, kind).TmdbId is { } known
            ? tmdb.GetPostersAsync(known, kind, ct)
            : Task.FromResult<IReadOnlyList<string>>([]);
}
