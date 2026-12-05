using System.Globalization;

namespace ReelCabin.Core.Players.MpcHc;

/// <summary>MPC gives display names and a selected index, with no separate language field.</summary>
internal static class MpcTrackNames
{
    public static int? Choose(string payload, string? language, bool subtitles)
    {
        var parts = MpcApi.SplitPayload(payload);
        if (parts.Count < 2 || !int.TryParse(parts[^1], CultureInfo.InvariantCulture, out var current)) return null;

        var tracks = parts.Take(parts.Count - 1).Select((name, index) => (Name: name, Index: index))
            .Where(t => !string.IsNullOrWhiteSpace(t.Name) && (!subtitles || !t.Name.Contains("No subtitles", StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (tracks.Count == 0) return null;

        var culture = language is null ? null : CultureInfo.GetCultureInfo(language);
        foreach (var track in tracks)
        {
            if (culture is not null && Matches(track.Name, culture))
                return track.Index == current ? null : track.Index;
        }

        return subtitles && tracks.All(t => t.Index != current) ? tracks[0].Index : null;
    }

    private static bool Matches(string name, CultureInfo culture) =>
        MatchesCode(name, culture.TwoLetterISOLanguageName) ||
        MatchesCode(name, culture.ThreeLetterISOLanguageName) ||
        name.Contains(culture.EnglishName, StringComparison.OrdinalIgnoreCase) ||
        name.Contains(culture.DisplayName, StringComparison.OrdinalIgnoreCase) ||
        name.Contains(culture.NativeName, StringComparison.OrdinalIgnoreCase);

    private static bool MatchesCode(string name, string code) =>
        name.Equals(code, StringComparison.OrdinalIgnoreCase) ||
        name.Contains($"[{code}]", StringComparison.OrdinalIgnoreCase) ||
        name.Contains($"({code})", StringComparison.OrdinalIgnoreCase);
}
