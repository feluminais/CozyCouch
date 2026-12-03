using System.Globalization;

namespace ReelCabin.Core.Metadata;

/// <summary>
/// Titles are keyed by an int everywhere (the database, the cache, the sharing API). A TMDB title keeps TMDB's id,
/// which is positive. A title that had no TMDB id when it was found is keyed by its IMDb number as a negative:
/// tt0944947 is -944947. The two never meet.
/// </summary>
public static class ImdbKeys
{
    /// <summary>True for a key made from an IMDb number.</summary>
    public static bool IsImdbKey(int id) => id < 0;

    /// <summary>The id of an IMDb title ("tt0944947"), or null when the text is not an IMDb title id.</summary>
    public static int? FromImdb(string? imdbId)
    {
        if (imdbId is not ['t', 't', .. var digits] || digits.Length is < 7 or > 9) return null;
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0) return null;

        return -number;
    }

    /// <summary>The IMDb id of a key made from an IMDb number: -944947 is "tt0944947".</summary>
    public static string ToImdb(int id)
    {
        if (!IsImdbKey(id)) throw new ArgumentOutOfRangeException(nameof(id), id, "Not a key made from an IMDb number.");

        return "tt" + (-(long)id).ToString("D7", CultureInfo.InvariantCulture);
    }
}
