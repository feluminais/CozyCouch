using ReelCabin.Core.Storage;

namespace ReelCabin.Core.Metadata;

/// <summary>
/// Reads a title from the sources that are on, whichever of them found it first. A title keeps the key it was stored
/// under; what changes is who answers for it. <paramref name="sources"/> are in order of preference: the first one
/// that is on and knows the title by one of its ids answers.
/// </summary>
public sealed class TitleAssembler(IReadOnlyList<ITitleSource> sources, TitleIdStore ids)
{
    /// <summary>Asks the sources that are on for ids the title is not yet known by, and keeps what they find.</summary>
    /// <returns>True when this call found an id.</returns>
    /// <exception cref="MetadataUnavailableException">A source could not look.</exception>
    public async Task<bool> LinkAsync(int key, TitleKind kind, CancellationToken ct)
    {
        var known = ids.Get(key, kind);
        return await ResolveAsync(known, ct).ConfigureAwait(false) != known;
    }

    /// <summary>The title under <paramref name="key"/>, whichever source answers.</summary>
    /// <exception cref="MetadataUnavailableException">The source that was asked could not answer.</exception>
    public async Task<TitleDetails> GetTitleAsync(int key, TitleKind kind, CancellationToken ct)
    {
        var known = ids.Get(key, kind);
        TitleIds found;
        try
        {
            found = await ResolveAsync(known, ct).ConfigureAwait(false);
        }
        catch (MetadataUnavailableException) when (sources.Any(s => s.IsOn && s.Knows(known)))
        {
            found = known; // a source that cannot look now leaves the title with the one that has it
        }

        var answer = await SourceOf(found).GetTitleAsync(found, ct).ConfigureAwait(false);
        return answer with { TmdbId = key, ImdbId = answer.ImdbId ?? found.ImdbId };
    }

    /// <summary>A season of the show under <paramref name="showKey"/>, from one source. Looks up no ids.</summary>
    /// <exception cref="MetadataUnavailableException">The source that was asked could not answer.</exception>
    public Task<SeasonDetails> GetSeasonAsync(int showKey, int season, CancellationToken ct)
    {
        var known = ids.Get(showKey, TitleKind.Show);
        return SourceOf(known).GetSeasonAsync(known, season, ct);
    }

    private async Task<TitleIds> ResolveAsync(TitleIds known, CancellationToken ct)
    {
        var found = known;
        foreach (var source in sources.Where(s => s.IsOn))
        {
            found = await source.ResolveAsync(found, ct).ConfigureAwait(false);
        }

        if (known.TmdbId is null && found.TmdbId is { } tmdbId) ids.Link(known.Key, known.Kind, tmdbId);
        return found;
    }

    // With no source on that knows the title, one that is off is asked: it fails naming the key that is missing.
    private ITitleSource SourceOf(TitleIds title) =>
        sources.FirstOrDefault(s => s.IsOn && s.Knows(title))
        ?? sources.FirstOrDefault(s => s.Knows(title))
        ?? throw new MetadataUnavailableException(UnavailableReason.ServerError, "No source has this title.");
}
