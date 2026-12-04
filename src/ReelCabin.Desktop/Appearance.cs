using Avalonia.Styling;

namespace ReelCabin.Desktop;

public static class Appearance
{
    public const string HazeId = "haze-purple-oled";
    public const string GruvboxId = "gruvbox-dark";
    public static ThemeVariant Haze { get; } = new(HazeId, ThemeVariant.Dark);
    public static ThemeVariant Gruvbox { get; } = new(GruvboxId, ThemeVariant.Dark);

    /// <summary>The themes chosen by name, each built on Dark.</summary>
    public static IReadOnlyList<ThemeVariant> Named { get; } = [Haze, Gruvbox];

    public static ThemeVariant Resolve(string? id) =>
        Named.FirstOrDefault(v => (string)v.Key == id) ?? ThemeVariant.Default;
}
