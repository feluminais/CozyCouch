using Avalonia.Styling;

namespace ReelCabin.Desktop;

public static class Appearance
{
    public const string HazeId = "haze-purple-oled";
    public static ThemeVariant Haze { get; } = new(HazeId, ThemeVariant.Dark);

    public static ThemeVariant Resolve(string? id) => id == HazeId ? Haze : ThemeVariant.Default;
}
