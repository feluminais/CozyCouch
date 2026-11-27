using System.Text.Json;
using CozyCouch.Core.Metadata;

namespace CozyCouch.Core.Storage;

/// <summary>How <see cref="TitleFacts"/> is kept in <c>titles.facts</c>.</summary>
internal static class FactsJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string? Write(TitleFacts? facts) => facts is null ? null : JsonSerializer.Serialize(facts, Options);

    public static TitleFacts? Read(string? json) => json is null ? null : JsonSerializer.Deserialize<TitleFacts>(json, Options);
}
