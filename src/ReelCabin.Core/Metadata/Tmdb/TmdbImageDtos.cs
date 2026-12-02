using System.Text.Json.Serialization;

namespace ReelCabin.Core.Metadata.Tmdb;

// Wire shapes of /movie/{id}/images and /tv/{id}/images. Only the fields we read are declared.

internal sealed class TmdbImages
{
    [JsonPropertyName("posters")] public List<TmdbImage>? Posters { get; set; }
}

internal sealed class TmdbImage
{
    [JsonPropertyName("file_path")] public string? FilePath { get; set; }
}
