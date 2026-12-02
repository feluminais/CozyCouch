using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;

namespace ReelCabin.Desktop.Tests.Support;

internal sealed class FakeWatchlist : IWatchlist
{
    public List<WatchlistEntry> Listed { get; } = [];

    /// <summary>When set, adding throws it and saves nothing.</summary>
    public UnavailableReason? Unavailable { get; set; }

    public static WatchlistEntry Entry(
        int tmdbId, string name, TitleKind kind = TitleKind.Movie, int? year = 2000, int? libraryId = null, params string[] genres) =>
        new(tmdbId, kind, name, year, null, null, null, new DateTime(2026, 1, 1).AddMinutes(tmdbId), libraryId,
            new TitleFacts(genres, [], []));

    public IReadOnlyList<WatchlistEntry> Entries()
    {
        lock (Listed) return Listed.ToList();
    }

    public bool Contains(int tmdbId, TitleKind kind)
    {
        lock (Listed) return Listed.Any(e => e.TmdbId == tmdbId && e.Kind == kind);
    }

    public Task AddAsync(int tmdbId, TitleKind kind, CancellationToken ct)
    {
        if (Unavailable is { } reason) return Task.FromException(new MetadataUnavailableException(reason));

        lock (Listed) Listed.Add(Entry(tmdbId, $"Title {tmdbId}", kind));
        return Task.CompletedTask;
    }

    public void Remove(int tmdbId, TitleKind kind)
    {
        lock (Listed) Listed.RemoveAll(e => e.TmdbId == tmdbId && e.Kind == kind);
    }

    public TitleDetails? Saved(int tmdbId, TitleKind kind) => null;

    public SeasonDetails? SavedSeason(int showTmdbId, int season) => null;
}
