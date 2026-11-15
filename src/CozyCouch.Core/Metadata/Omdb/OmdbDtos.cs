using System.Text.Json.Serialization;

namespace CozyCouch.Core.Metadata.Omdb;

// Wire shapes for the OMDb requests we make. Every value arrives as text, "N/A" when OMDb has none.

internal sealed class OmdbTitle
{
    [JsonPropertyName("Response")] public string? Response { get; set; }
    [JsonPropertyName("Error")] public string? Error { get; set; }
    [JsonPropertyName("imdbRating")] public string? ImdbRating { get; set; }
    [JsonPropertyName("imdbVotes")] public string? ImdbVotes { get; set; }
}

internal sealed class OmdbSeason
{
    [JsonPropertyName("Response")] public string? Response { get; set; }
    [JsonPropertyName("Error")] public string? Error { get; set; }
    [JsonPropertyName("Episodes")] public List<OmdbEpisode>? Episodes { get; set; }
}

internal sealed class OmdbEpisode
{
    [JsonPropertyName("Episode")] public string? Episode { get; set; }
    [JsonPropertyName("imdbRating")] public string? ImdbRating { get; set; }
}
