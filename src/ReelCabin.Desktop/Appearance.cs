using Avalonia.Styling;

namespace ReelCabin.Desktop;

public static class Appearance
{
    /// <summary>Follows Windows' light or dark mode.</summary>
    public const string DefaultId = "default";
    public const string LightId = "light";
    public const string DarkId = "dark";
    public const string StarPlatinumId = "star-platinum";
    public const string HazeId = "haze-purple-oled";
    public const string GruvboxId = "gruvbox-dark";
    public static ThemeVariant StarPlatinum { get; } = new(StarPlatinumId, ThemeVariant.Dark);
    public static ThemeVariant Haze { get; } = new(HazeId, ThemeVariant.Dark);
    public static ThemeVariant Gruvbox { get; } = new(GruvboxId, ThemeVariant.Dark);

    /// <summary>The themes chosen by name, each built on Dark.</summary>
    public static IReadOnlyList<ThemeVariant> Named { get; } = [StarPlatinum, Haze, Gruvbox];

    public static ThemeVariant Resolve(string? id) => id switch
    {
        LightId => ThemeVariant.Light,
        DarkId => ThemeVariant.Dark,
        _ => Named.FirstOrDefault(v => (string)v.Key == id) ?? ThemeVariant.Default,
    };
}
