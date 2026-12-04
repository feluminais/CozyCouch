using ReelCabin.Core.Identification;

namespace ReelCabin.Core.Library;

/// <summary>How well a name answers what was typed, from the name alone: lower is better.</summary>
public static class SearchRank
{
    public const int Whole = 0;
    public const int Start = 1;
    public const int Words = 2;
    public const int Other = 3;

    /// <summary>
    /// <see cref="Whole"/> when the name is what was typed, <see cref="Start"/> when it starts with it, <see cref="Words"/>
    /// when every typed word starts a word of it, else <see cref="Other"/>. Case, accents and punctuation do not count.
    /// </summary>
    public static int Of(string typed, string? name)
    {
        if (name is null) return Other;

        var query = TitleNormalizer.Normalize(typed);
        return Normalized(query, query.Split(' ', StringSplitOptions.RemoveEmptyEntries), TitleNormalizer.Normalize(name));
    }

    /// <summary><see cref="Of"/> for a query and name already normalized, with the query's words split once.</summary>
    internal static int Normalized(string query, string[] words, string name)
    {
        if (name == query) return Whole;
        if (name.StartsWith(query, StringComparison.Ordinal)) return Start;

        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0 && words.All(w => parts.Any(p => p.StartsWith(w, StringComparison.Ordinal))) ? Words : Other;
    }
}
