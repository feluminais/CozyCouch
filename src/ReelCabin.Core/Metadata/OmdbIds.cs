using System.Globalization;

namespace ReelCabin.Core.Metadata;

/// <summary>
/// Titles are keyed by an int everywhere (the database, the cache, the sharing API). A TMDB title keeps TMDB's id,
/// which is positive. A title read from OMDb, when there is no TMDB key, is keyed by its IMDb number as a negative:
/// tt0944947 is -944947. The two never meet, and the sign alone says which source to ask.
/// </summary>
public static class OmdbIds
{
    /// <summary>True for an id that stands for an IMDb title read from OMDb.</summary>
    public static bool IsOmdb(int id) => id < 0;

    /// <summary>The id of an IMDb title ("tt0944947"), or null when the text is not an IMDb title id.</summary>
    public static int? FromImdb(string? imdbId)
    {
        if (imdbId is not ['t', 't', .. var digits] || digits.Length is < 7 or > 9) return null;
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0) return null;

        return -number;
    }

    /// <summary>The IMDb id of an OMDb title id: -944947 is "tt0944947".</summary>
    public static string ToImdb(int id)
    {
        if (!IsOmdb(id)) throw new ArgumentOutOfRangeException(nameof(id), id, "Not an OMDb title id.");

        return "tt" + (-(long)id).ToString("D7", CultureInfo.InvariantCulture);
    }
}
