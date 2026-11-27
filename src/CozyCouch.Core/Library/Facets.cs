using System.Globalization;
using CozyCouch.Core.Identification;
using CozyCouch.Core.Metadata;

namespace CozyCouch.Core.Library;

public enum FacetKind { Genre, Actor, Director, Decade }

/// <summary>A genre, person or decade the search found among the titles.</summary>
/// <param name="Value">The genre or person's name, or the decade as "1990s".</param>
/// <param name="Count">How many titles have it.</param>
/// <param name="PersonId">TMDB's id of an actor or director; 0 for the others.</param>
public sealed record Facet(FacetKind Kind, string Value, int Count, int PersonId = 0)
{
    /// <summary>The filter that shows the titles with this facet.</summary>
    public TitleFilter ToFilter() => Kind switch
    {
        FacetKind.Genre => new TitleFilter(Genre: Value),
        FacetKind.Actor => new TitleFilter(Actor: Value),
        FacetKind.Director => new TitleFilter(Director: Value),
        _ => new TitleFilter(Decade: int.Parse(Value.AsSpan(0, 4), CultureInfo.InvariantCulture)),
    };
}

/// <summary>Searches genres, people and decades of the library and the watchlist, without the network.</summary>
public interface IFacetSearch
{
    IReadOnlyList<Facet> Find(string query, int limit);
}

public static class Facets
{
    // A person's name needs more typed than a genre: two letters start far too many names.
    private const int MinGenreLength = 2;
    private const int MinPersonLength = 3;

    /// <summary>
    /// The facets the query names: a decade ("1990s", "90s"), or a genre or person with every typed word starting a word
    /// of it. Whole-name matches come first, then names starting with the query, then the others; more titles win a tie.
    /// </summary>
    public static IReadOnlyList<Facet> Find(string query, IEnumerable<FilterSubject> subjects, int limit)
    {
        var typed = TitleNormalizer.Normalize(query ?? "");
        if (typed.Length < MinGenreLength || limit <= 0) return [];

        var words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var decade = DecadeNamed(typed);
        var found = new Dictionary<(FacetKind Kind, string Value, int PersonId), (int Rank, int Count)>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal); // a name's rank, worked out once

        void Count(FacetKind kind, string value, int personId, int minLength)
        {
            if (typed.Length < minLength) return;
            if (!seen.TryGetValue(value, out var rank)) seen[value] = rank = Rank(typed, words, TitleNormalizer.Normalize(value));
            if (rank < 0) return;

            var key = (kind, value, personId);
            found[key] = (rank, found.GetValueOrDefault(key).Count + 1);
        }

        foreach (var subject in subjects)
        {
            if (decade is not null && TitleFilter.DecadeOf(subject.Year) == decade)
            {
                var key = (FacetKind.Decade, string.Create(CultureInfo.InvariantCulture, $"{decade}s"), 0);
                found[key] = (0, found.GetValueOrDefault(key).Count + 1);
            }

            if (subject.Facts is not { } facts) continue;

            foreach (var genre in facts.Genres) Count(FacetKind.Genre, genre, 0, MinGenreLength);
            foreach (var person in facts.Cast) Count(FacetKind.Actor, person.Name, person.Id, MinPersonLength);
            foreach (var person in facts.Directors) Count(FacetKind.Director, person.Name, person.Id, MinPersonLength);
        }

        return found
            .OrderBy(f => f.Value.Rank).ThenByDescending(f => f.Value.Count).ThenBy(f => f.Key.Value, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Key.Kind)
            .Take(limit)
            .Select(f => new Facet(f.Key.Kind, f.Key.Value, f.Value.Count, f.Key.PersonId))
            .ToList();
    }

    private static int Rank(string typed, string[] words, string name)
    {
        if (name == typed) return 0;
        if (name.StartsWith(typed, StringComparison.Ordinal)) return 1;

        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.All(w => parts.Any(p => p.StartsWith(w, StringComparison.Ordinal))) ? 2 : -1;
    }

    // "1990s" and "90s". A bare year is a title search, and "1917" or "2012" are titles themselves.
    private static int? DecadeNamed(string typed)
    {
        if (typed.Length is not (3 or 5) || typed[^1] != 's') return null;
        if (!int.TryParse(typed.AsSpan(0, typed.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
        if (number % 10 != 0) return null;

        if (typed.Length == 5) return number;
        return number >= 30 ? 1900 + number : 2000 + number;
    }
}

/// <summary>
/// <see cref="IFacetSearch"/> over this PC's library and watchlist. The titles are read once and kept until the library
/// changes, so a keystroke reads nothing.
/// </summary>
public sealed class LocalFacetSearch : IFacetSearch
{
    private readonly ILibrary _library;
    private readonly IWatchlist _watchlist;
    private readonly Lock _gate = new();
    private IReadOnlyList<FilterSubject>? _subjects;
    private int _version;

    public LocalFacetSearch(ILibrary library, IWatchlist watchlist)
    {
        _library = library;
        _watchlist = watchlist;
        library.Changed += () =>
        {
            lock (_gate)
            {
                _version++;
                _subjects = null;
            }
        };
    }

    public IReadOnlyList<Facet> Find(string query, int limit) => Facets.Find(query, Subjects(), limit);

    private IReadOnlyList<FilterSubject> Subjects()
    {
        int version;
        lock (_gate)
        {
            if (_subjects is { } kept) return kept;
            version = _version;
        }

        // A saved title that is downloaded is already counted as a library title.
        var built = _library.RecentlyAdded(int.MaxValue).Select(FilterSubject.Of)
            .Concat(_watchlist.Entries().Where(e => e.LibraryTitleId is null).Select(FilterSubject.Of))
            .ToList();

        lock (_gate)
        {
            if (version == _version) _subjects = built;
        }

        return built;
    }
}
