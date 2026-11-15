using CozyCouch.Core.Settings;

namespace CozyCouch.Core.Metadata;

/// <summary>
/// Chooses which rating a model shows. The cache keeps both the TMDB and the IMDb value; this picks one when a model
/// is read, so changing the source needs no fetch. A model with no IMDb value keeps its TMDB one.
/// </summary>
public static class RatingProjection
{
    public static TitleDetails Apply(TitleDetails details, RatingSource source) =>
        source == RatingSource.Imdb && details.ImdbRating is { } rating ? details with { Rating = rating } : details;

    public static SeasonDetails Apply(SeasonDetails season, RatingSource source)
    {
        if (source != RatingSource.Imdb) return season;

        return season with
        {
            Episodes = season.Episodes
                .Select(e => e.ImdbRating is { } rating ? e with { Rating = rating, VoteCount = e.ImdbVotes } : e)
                .ToList(),
        };
    }

    /// <param name="imdbRating">The IMDb rating of the candidate's title when the cache already knows it; no request is made for it.</param>
    public static SearchCandidate Apply(SearchCandidate candidate, double? imdbRating, RatingSource source)
    {
        if (imdbRating is not { } rating) return candidate;

        return source == RatingSource.Imdb
            ? candidate with { Rating = rating, ImdbRating = rating }
            : candidate with { ImdbRating = rating };
    }
}
