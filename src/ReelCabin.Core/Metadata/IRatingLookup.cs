namespace ReelCabin.Core.Metadata;

/// <summary>
/// Source of IMDb ratings, keyed by IMDb id. Methods throw <see cref="MetadataUnavailableException"/> when the
/// source cannot answer (no key, key rejected, offline, over its limit). A title or season the source does not have a
/// rating for is <c>null</c> or absent, never an exception.
/// </summary>
public interface IRatingLookup
{
    Task<ImdbRating?> GetTitleAsync(string imdbId, CancellationToken ct);

    /// <summary>The ratings of one season's episodes, by episode number; an episode with no rating is left out.</summary>
    Task<IReadOnlyDictionary<int, ImdbRating>> GetSeasonAsync(string showImdbId, int season, CancellationToken ct);
}
