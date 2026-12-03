namespace ReelCabin.Core.Metadata;

/// <summary>
/// Sends each question to the source that can answer it. A title is asked of the source its id belongs to (a negative
/// id is OMDb's, see <see cref="ImdbKeys"/>), so titles found either way keep working whichever keys are set later.
/// Searches go to TMDB while it has a key and to OMDb when only OMDb has one; with neither key nothing is asked, and
/// the failure names no service, since a key for either would do.
/// </summary>
public sealed class MetadataSources(IMetadataProvider tmdb, IMetadataProvider omdb, Func<bool> hasTmdbKey, Func<bool> hasOmdbKey)
    : IMetadataProvider
{
    // Searching picks a source; a title's own id has already picked one.
    private IMetadataProvider Finder => hasTmdbKey() ? tmdb
        : hasOmdbKey() ? omdb
        : throw new MetadataUnavailableException(UnavailableReason.NoKey, "No TMDB or OMDb key is set.");

    private IMetadataProvider For(int id) => ImdbKeys.IsImdbKey(id) ? omdb : tmdb;

    public Task<IReadOnlyList<SearchCandidate>> SearchAsync(string title, int? year, TitleKind kind, CancellationToken ct) =>
        Finder.SearchAsync(title, year, kind, ct);

    public Task<IReadOnlyList<SearchCandidate>> SearchAnyAsync(string query, CancellationToken ct) => Finder.SearchAnyAsync(query, ct);

    public Task<SearchEverything> SearchEverythingAsync(string query, CancellationToken ct) => Finder.SearchEverythingAsync(query, ct);

    /// <summary>A person OMDb named has no credits to look up: OMDb knows people only by name.</summary>
    public Task<PersonCredits> GetPersonCreditsAsync(int personId, CancellationToken ct) => personId < 0
        ? Task.FromResult(new PersonCredits([], []))
        : tmdb.GetPersonCreditsAsync(personId, ct);

    public Task<(int TmdbId, TitleKind Kind)?> FindByImdbIdAsync(string imdbId, CancellationToken ct) => Finder.FindByImdbIdAsync(imdbId, ct);

    public Task<TitleDetails> GetTitleAsync(int tmdbId, TitleKind kind, CancellationToken ct) => For(tmdbId).GetTitleAsync(tmdbId, kind, ct);

    public Task<SeasonDetails> GetSeasonAsync(int showTmdbId, int season, CancellationToken ct) =>
        For(showTmdbId).GetSeasonAsync(showTmdbId, season, ct);

    public Task<string?> GetEpisodeOverviewAsync(string episodeImdbId, CancellationToken ct) => omdb.GetEpisodeOverviewAsync(episodeImdbId, ct);
}
