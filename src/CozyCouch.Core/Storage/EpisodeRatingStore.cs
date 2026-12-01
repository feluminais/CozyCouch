using CozyCouch.Core.Settings;
using Dapper;

namespace CozyCouch.Core.Storage;

public readonly record struct EpisodeRatingKey(int Season, int Episode, RatingSource Source);
public sealed record EditedEpisodeRating(int ShowId, EpisodeRatingKey Episode, double Rating);

/// <summary>Local edits keyed by provider show identity, independently of cached metadata and file matches.</summary>
public sealed class EpisodeRatingStore(LibraryDatabase database)
{
    public IReadOnlyList<EditedEpisodeRating> All()
    {
        using var connection = database.Open();
        return connection.Query<(int ShowId, int Season, int Episode, int Source, double Rating)>(
                "SELECT show_id, season, episode, source, rating FROM episode_ratings ORDER BY show_id, season, episode, source")
            .Select(row => new EditedEpisodeRating(row.ShowId, new(row.Season, row.Episode, (RatingSource)row.Source), row.Rating))
            .ToList();
    }

    public bool RemoveIfUnchanged(EditedEpisodeRating edit)
    {
        using var connection = database.Open();
        return connection.Execute(
            """
            DELETE FROM episode_ratings
            WHERE show_id = @ShowId AND season = @Season AND episode = @Episode AND source = @Source AND rating = @Rating
            """,
            new { edit.ShowId, edit.Episode.Season, edit.Episode.Episode, Source = (int)edit.Episode.Source, edit.Rating }) == 1;
    }

    public IReadOnlyDictionary<EpisodeRatingKey, double> ForShow(int showId)
    {
        using var connection = database.Open();
        return connection.Query<(int Season, int Episode, int Source, double Rating)>(
            "SELECT season, episode, source, rating FROM episode_ratings WHERE show_id = @showId", new { showId })
            .ToDictionary(row => new EpisodeRatingKey(row.Season, row.Episode, (RatingSource)row.Source), row => row.Rating);
    }

    public void Set(int showId, EpisodeRatingKey key, double? rating)
    {
        ArgumentOutOfRangeException.ThrowIfZero(showId);
        if (key.Season < 0 || key.Episode <= 0) throw new ArgumentOutOfRangeException(nameof(key));
        if (rating is { } value && (!double.IsFinite(value) || value is < 0 or > 10))
            throw new ArgumentOutOfRangeException(nameof(rating));

        using var connection = database.Open();
        var args = new { showId, key.Season, key.Episode, Source = (int)key.Source, rating };
        if (rating is null)
            connection.Execute("DELETE FROM episode_ratings WHERE show_id = @showId AND season = @Season AND episode = @Episode AND source = @Source", args);
        else
            connection.Execute(
                """
                INSERT INTO episode_ratings (show_id, season, episode, source, rating)
                VALUES (@showId, @Season, @Episode, @Source, @rating)
                ON CONFLICT (show_id, season, episode, source) DO UPDATE SET rating = excluded.rating
                """, args);
    }
}
