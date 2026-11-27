namespace CozyCouch.Core.Metadata;

/// <summary>The other posters a title can show. Throws <see cref="MetadataUnavailableException"/> when the source cannot answer.</summary>
public interface IPosterSource
{
    /// <summary>The poster paths of a title, best rated first.</summary>
    Task<IReadOnlyList<string>> GetPostersAsync(int tmdbId, TitleKind kind, CancellationToken ct);
}
