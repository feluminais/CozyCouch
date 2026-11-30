namespace CozyCouch.Core.Settings;

/// <summary>Where a rating shows. <see cref="Elsewhere"/> has no place switch of its own: a title's page, search, the watchlist.</summary>
public enum RatingPlace
{
    Elsewhere,
    ContinueWatching,
    RecentlyAdded,
    Movies,
    Shows,
}

/// <summary>
/// Which ratings are shown: a switch for each source and one for each place with cards. A rating shows when both of its
/// switches are on. Hidden ratings are still fetched and stored.
/// </summary>
public sealed record RatingVisibility
{
    public static RatingVisibility All { get; } = new();

    public bool Tmdb { get; init; } = true;

    public bool Imdb { get; init; } = true;

    /// <summary>The Home row and its full list.</summary>
    public bool ContinueWatching { get; init; } = true;

    /// <summary>The Home row and its full list.</summary>
    public bool RecentlyAdded { get; init; } = true;

    /// <summary>The Movies grid and its collections.</summary>
    public bool Movies { get; init; } = true;

    /// <summary>The Shows grid and its collections.</summary>
    public bool Shows { get; init; } = true;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ShowsAnySource => Tmdb || Imdb;

    /// <summary>A rating with no source recorded is TMDB's.</summary>
    public bool Allows(RatingSource? source, RatingPlace place = RatingPlace.Elsewhere) =>
        (source == RatingSource.Imdb ? Imdb : Tmdb) && place switch
        {
            RatingPlace.ContinueWatching => ContinueWatching,
            RatingPlace.RecentlyAdded => RecentlyAdded,
            RatingPlace.Movies => Movies,
            RatingPlace.Shows => Shows,
            _ => true,
        };
}
