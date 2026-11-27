using CozyCouch.Core.Settings;
using CozyCouch.Core.Storage;

namespace CozyCouch.Core.Metadata;

/// <summary>What a refresh fetched, shaped for the source in use.</summary>
public sealed record CacheRefresh(TitleDetails Details, IReadOnlyList<SeasonDetails> Seasons);

/// <summary>
/// The provider the app talks to: it answers from the database where it can and asks <c>inner</c> (TMDB) where it
/// cannot. Titles in the library, or on the watchlist, are kept in the <see cref="CacheScope.Library"/> scope and a finished show or a movie
/// is never fetched again on its own; an ongoing show is checked once a day. Anything else is in the
/// <see cref="CacheScope.Search"/> scope and is good for one day. When <c>inner</c> cannot answer, an older copy is
/// served rather than an error.
/// </summary>
/// <remarks>
/// The cache stores the TMDB and the IMDb rating side by side and picks one when it hands a model out, by
/// <paramref name="source"/>, so switching the source needs no fetch. IMDb ratings are only fetched while the source is
/// IMDb; a title cached before that is completed with an IMDb-only request the next time it is read.
/// </remarks>
public sealed class MetadataCache(
    IMetadataProvider inner,
    MetadataCacheStore store,
    Func<int, TitleKind, bool> inLibrary,
    Func<RatingSource> source,
    IRatingLookup? ratings = null,
    TimeProvider? time = null) : IMetadataProvider
{
    /// <summary>How long a search-scope entry, and an ongoing show in the library, is good for.</summary>
    public static readonly TimeSpan Daily = TimeSpan.FromHours(24);

    private readonly TimeProvider _clock = time ?? TimeProvider.System;

    // ---- IMetadataProvider ----------------------------------------------------------------------

    public Task<IReadOnlyList<SearchCandidate>> SearchAsync(string title, int? year, TitleKind kind, CancellationToken ct) =>
        inner.SearchAsync(title, year, kind, ct);

    public Task<(int TmdbId, TitleKind Kind)?> FindByImdbIdAsync(string imdbId, CancellationToken ct) =>
        inner.FindByImdbIdAsync(imdbId, ct);

    /// <summary>Never cached. Candidates the cache already knows get their IMDb rating; no request is made for the others.</summary>
    public async Task<IReadOnlyList<SearchCandidate>> SearchAnyAsync(string query, CancellationToken ct) =>
        WithKnownRatings(await inner.SearchAnyAsync(query, ct).ConfigureAwait(false));

    /// <summary>Never cached, like <see cref="SearchAnyAsync"/>.</summary>
    public async Task<SearchEverything> SearchEverythingAsync(string query, CancellationToken ct)
    {
        var found = await inner.SearchEverythingAsync(query, ct).ConfigureAwait(false);
        return found with { Titles = WithKnownRatings(found.Titles) };
    }

    /// <summary>Never cached.</summary>
    public async Task<PersonCredits> GetPersonCreditsAsync(int personId, CancellationToken ct)
    {
        var found = await inner.GetPersonCreditsAsync(personId, ct).ConfigureAwait(false);
        return new PersonCredits(WithKnownRatings(found.Acting), WithKnownRatings(found.Directing));
    }

    private List<SearchCandidate> WithKnownRatings(IReadOnlyList<SearchCandidate> found)
    {
        var chosen = source();
        return found
            .Select(c => RatingProjection.Apply(
                c, store.GetTitle(inLibrary(c.TmdbId, c.Kind) ? CacheScope.Library : CacheScope.Search, c.TmdbId, c.Kind)?.Details.ImdbRating, chosen))
            .ToList();
    }

    public async Task<TitleDetails> GetTitleAsync(int tmdbId, TitleKind kind, CancellationToken ct)
    {
        var scope = ScopeOf(tmdbId, kind);
        var entry = store.GetTitle(scope, tmdbId, kind);
        if (entry is not null && IsFresh(scope, entry))
        {
            entry = await CompleteImdbAsync(scope, entry, ct).ConfigureAwait(false);
            return RatingProjection.Apply(entry.Details, source());
        }

        try
        {
            var (details, imdbAt) = await PrepareTitleAsync(tmdbId, kind, entry, ct).ConfigureAwait(false);
            var now = _clock.GetUtcNow();
            store.PutTitle(scope, details, now, imdbAt);
            return RatingProjection.Apply(details with { FetchedAt = now }, source());
        }
        catch (MetadataUnavailableException) when (entry is not null)
        {
            return RatingProjection.Apply(entry.Details, source());
        }
    }

    /// <summary>What is stored for the title, however old, without asking the source; null if nothing is.</summary>
    public TitleDetails? Stored(int tmdbId, TitleKind kind) =>
        store.GetTitle(ScopeOf(tmdbId, kind), tmdbId, kind) is { } entry ? RatingProjection.Apply(entry.Details, source()) : null;

    /// <summary>The stored season of a show, however old, without asking the source; null if there is none.</summary>
    public SeasonDetails? StoredSeason(int showTmdbId, int season) =>
        store.GetSeason(ScopeOf(showTmdbId, TitleKind.Show), showTmdbId, season) is { } entry
            ? RatingProjection.Apply(entry.Details, source())
            : null;

    /// <summary>
    /// The title with its <see cref="TitleDetails.Facts"/>, fetched once when the stored copy was made before they were
    /// collected. Unlike <see cref="GetTitleAsync"/> it says so when the source cannot answer.
    /// </summary>
    /// <exception cref="MetadataUnavailableException">A fetch was needed and the source could not answer.</exception>
    public async Task<TitleDetails> GetFactsAsync(int tmdbId, TitleKind kind, CancellationToken ct)
    {
        var scope = ScopeOf(tmdbId, kind);
        var entry = store.GetTitle(scope, tmdbId, kind);
        if (entry?.Details.Facts is not null) return RatingProjection.Apply(entry.Details, source());

        var (details, imdbAt) = await PrepareTitleAsync(tmdbId, kind, entry, ct).ConfigureAwait(false);
        var now = _clock.GetUtcNow();
        store.PutTitle(scope, details, now, imdbAt);
        return RatingProjection.Apply(details with { FetchedAt = now }, source());
    }

    public async Task<SeasonDetails> GetSeasonAsync(int showTmdbId, int season, CancellationToken ct)
    {
        var scope = ScopeOf(showTmdbId, TitleKind.Show);
        var title = store.GetTitle(scope, showTmdbId, TitleKind.Show);
        var entry = store.GetSeason(scope, showTmdbId, season);
        if (entry is not null && SeasonIsFresh(scope, entry, title))
        {
            entry = await CompleteImdbAsync(scope, showTmdbId, entry, title, ct).ConfigureAwait(false);
            return RatingProjection.Apply(entry.Details, source());
        }

        try
        {
            var (details, imdbAt) = await PrepareSeasonAsync(showTmdbId, season, title?.Details.ImdbId, entry, ct).ConfigureAwait(false);
            store.PutSeason(scope, showTmdbId, details, _clock.GetUtcNow(), imdbAt);
            return RatingProjection.Apply(details, source());
        }
        catch (MetadataUnavailableException) when (entry is not null)
        {
            return RatingProjection.Apply(entry.Details, source());
        }
    }

    // ---- refresh --------------------------------------------------------------------------------

    /// <summary>
    /// Fetches the title again whatever the cache says, which also re-reads whether a show is still running. A full
    /// refresh also fetches every cached season; otherwise only the newest cached one. Everything is fetched before
    /// anything is written, so a failure leaves the cache, and the updated time, as it was.
    /// </summary>
    /// <exception cref="MetadataUnavailableException">The source could not answer.</exception>
    public async Task<CacheRefresh> RefreshAsync(int tmdbId, TitleKind kind, bool full, CancellationToken ct)
    {
        var scope = ScopeOf(tmdbId, kind);
        var (title, titleImdbAt) = await PrepareTitleAsync(tmdbId, kind, store.GetTitle(scope, tmdbId, kind), ct).ConfigureAwait(false);

        var seasons = new List<(SeasonDetails Details, DateTimeOffset? ImdbAt)>();
        if (kind == TitleKind.Show)
        {
            var cached = store.CachedSeasonNumbers(scope, tmdbId);
            IEnumerable<int> numbers = full ? cached : cached.Count == 0 ? [] : [cached[^1]];
            foreach (var number in numbers)
            {
                seasons.Add(await PrepareSeasonAsync(tmdbId, number, title.ImdbId, store.GetSeason(scope, tmdbId, number), ct)
                    .ConfigureAwait(false));
            }
        }

        var now = _clock.GetUtcNow();
        store.PutTitle(scope, title, now, titleImdbAt);
        foreach (var (details, imdbAt) in seasons) store.PutSeason(scope, tmdbId, details, now, imdbAt);

        var chosen = source();
        return new CacheRefresh(
            RatingProjection.Apply(title with { FetchedAt = now }, chosen),
            seasons.Select(s => RatingProjection.Apply(s.Details, chosen)).ToList());
    }

    /// <summary>The daily check: null when the title is not cached or is not due, otherwise a partial refresh.</summary>
    public async Task<CacheRefresh?> RefreshIfDueAsync(int tmdbId, TitleKind kind, CancellationToken ct)
    {
        var scope = ScopeOf(tmdbId, kind);
        if (store.GetTitle(scope, tmdbId, kind) is not { } entry || IsFresh(scope, entry)) return null;

        return await RefreshAsync(tmdbId, kind, full: false, ct).ConfigureAwait(false);
    }

    /// <summary>When the title's details last came from the source, or null if they never did.</summary>
    public DateTimeOffset? UpdatedAt(int tmdbId, TitleKind kind) =>
        store.GetTitle(ScopeOf(tmdbId, kind), tmdbId, kind)?.FetchedAt;

    /// <summary>The rating each library title shows under <paramref name="chosen"/>, for keeping the library's own rows in step.</summary>
    public IReadOnlyList<(int TmdbId, TitleKind Kind, double? Rating)> DisplayRatings(RatingSource chosen) =>
        store.AllTitles(CacheScope.Library)
            .Select(t => (t.Details.TmdbId, t.Details.Kind, RatingProjection.Apply(t.Details, chosen).Rating))
            .ToList();

    // ---- scope and freshness --------------------------------------------------------------------

    // The scope a title is read from and written to. A title that joined the library brings its search entry along.
    private CacheScope ScopeOf(int tmdbId, TitleKind kind)
    {
        if (!inLibrary(tmdbId, kind)) return CacheScope.Search;

        if (store.GetTitle(CacheScope.Library, tmdbId, kind) is null && store.GetTitle(CacheScope.Search, tmdbId, kind) is not null)
            store.Promote(tmdbId, kind);

        return CacheScope.Library;
    }

    private bool IsFresh(CacheScope scope, CachedTitle entry) =>
        (scope == CacheScope.Library && !entry.Details.Ongoing) || _clock.GetUtcNow() - entry.FetchedAt < Daily;

    // In the library only the newest season of an ongoing show goes stale; the others change only when refreshed by hand.
    private bool SeasonIsFresh(CacheScope scope, CachedSeason entry, CachedTitle? title)
    {
        if (_clock.GetUtcNow() - entry.FetchedAt < Daily) return true;
        if (scope == CacheScope.Search) return false;

        return title is null
               || !title.Details.Ongoing
               || title.Details.SeasonNumbers.Count == 0
               || entry.Details.Season != title.Details.SeasonNumbers.Max();
    }

    // ---- fetching -------------------------------------------------------------------------------

    private bool ImdbOn => source() == RatingSource.Imdb && ratings is not null;

    // A lookup that failed is "not looked up" (null), so it is tried again; one IMDb answered, even with nothing, is looked up.
    private async Task<(ImdbRating? Rating, bool Looked)> LookUpAsync(string? imdbId, CancellationToken ct)
    {
        if (!ImdbOn || imdbId is null) return (null, false);

        try
        {
            return (await ratings!.GetTitleAsync(imdbId, ct).ConfigureAwait(false), true);
        }
        catch (MetadataUnavailableException)
        {
            return (null, false);
        }
    }

    private async Task<(IReadOnlyDictionary<int, ImdbRating>? Ratings, bool Looked)> LookUpSeasonAsync(
        string? showImdbId, int season, CancellationToken ct)
    {
        if (!ImdbOn || showImdbId is null) return (null, false);

        try
        {
            return (await ratings!.GetSeasonAsync(showImdbId, season, ct).ConfigureAwait(false), true);
        }
        catch (MetadataUnavailableException)
        {
            return (null, false);
        }
    }

    private async Task<(TitleDetails Details, DateTimeOffset? ImdbAt)> PrepareTitleAsync(
        int tmdbId, TitleKind kind, CachedTitle? old, CancellationToken ct)
    {
        var details = await inner.GetTitleAsync(tmdbId, kind, ct).ConfigureAwait(false);
        var (rating, looked) = await LookUpAsync(details.ImdbId, ct).ConfigureAwait(false);
        if (looked) return (details with { ImdbRating = rating?.Value, ImdbVotes = rating?.Votes ?? 0 }, _clock.GetUtcNow());

        // Not looked up now: keep what an earlier lookup found, so a refresh made in TMDB mode does not lose it.
        return old is null
            ? (details, null)
            : (details with { ImdbRating = old.Details.ImdbRating, ImdbVotes = old.Details.ImdbVotes }, old.ImdbFetchedAt);
    }

    private async Task<(SeasonDetails Details, DateTimeOffset? ImdbAt)> PrepareSeasonAsync(
        int showTmdbId, int season, string? showImdbId, CachedSeason? old, CancellationToken ct)
    {
        var details = await inner.GetSeasonAsync(showTmdbId, season, ct).ConfigureAwait(false);
        var (found, looked) = await LookUpSeasonAsync(showImdbId, season, ct).ConfigureAwait(false);
        if (looked) return (WithImdb(details, found!), _clock.GetUtcNow());

        if (old is null) return (details, null);

        var before = old.Details.Episodes.ToDictionary(e => e.Number);
        return (details with
        {
            Episodes = details.Episodes
                .Select(e => before.TryGetValue(e.Number, out var was) ? e with { ImdbRating = was.ImdbRating, ImdbVotes = was.ImdbVotes } : e)
                .ToList(),
        }, old.ImdbFetchedAt);
    }

    private static SeasonDetails WithImdb(SeasonDetails season, IReadOnlyDictionary<int, ImdbRating> found) => season with
    {
        Episodes = season.Episodes
            .Select(e => found.TryGetValue(e.Number, out var r) ? e with { ImdbRating = r.Value, ImdbVotes = r.Votes } : e)
            .ToList(),
    };

    // A fresh title cached before the source became IMDb gets its IMDb rating without asking TMDB again.
    private async Task<CachedTitle> CompleteImdbAsync(CacheScope scope, CachedTitle entry, CancellationToken ct)
    {
        if (!ImdbOn || entry.ImdbFetchedAt is not null || entry.Details.ImdbId is null) return entry;

        var (rating, looked) = await LookUpAsync(entry.Details.ImdbId, ct).ConfigureAwait(false);
        if (!looked) return entry;

        var now = _clock.GetUtcNow();
        var details = entry.Details with { ImdbRating = rating?.Value, ImdbVotes = rating?.Votes ?? 0 };
        store.PutTitle(scope, details, entry.FetchedAt, now);
        return entry with { Details = details, ImdbFetchedAt = now };
    }

    private async Task<CachedSeason> CompleteImdbAsync(CacheScope scope, int showTmdbId, CachedSeason entry, CachedTitle? title,
        CancellationToken ct)
    {
        if (!ImdbOn || entry.ImdbFetchedAt is not null || title?.Details.ImdbId is not { } imdbId) return entry;

        var (found, looked) = await LookUpSeasonAsync(imdbId, entry.Details.Season, ct).ConfigureAwait(false);
        if (!looked) return entry;

        var now = _clock.GetUtcNow();
        var details = WithImdb(entry.Details, found!);
        store.PutSeason(scope, showTmdbId, details, entry.FetchedAt, now);
        return entry with { Details = details, ImdbFetchedAt = now };
    }
}
