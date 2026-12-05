namespace ReelCabin.Core.Players;

/// <summary>Startup track preferences. Null lets the player choose. Subtitles can also be on or off.</summary>
public sealed record PlaybackTracks(string? AudioLanguage = null, string? Subtitles = null)
{
    public const string On = "on";
    public const string Off = "off";

    internal string? AudioCode => LanguageCode(AudioLanguage);

    internal string? SubtitleCode => Subtitles is On or Off ? null : LanguageCode(Subtitles);

    private static string? LanguageCode(string? value) =>
        value is { Length: 2 or 3 } && value.All(char.IsAsciiLetter) ? value.ToLowerInvariant() : null;
}
