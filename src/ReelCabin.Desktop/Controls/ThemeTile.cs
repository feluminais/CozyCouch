using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace ReelCabin.Desktop.Controls;

/// <summary>
/// A small square in the colours of a theme, in bands sized by how much of the app each one covers: the page, the panels,
/// the accent and one highlight. The theme that follows Windows shows its light bands above its dark ones.
/// </summary>
public sealed class ThemeTile : Control
{
    public static readonly StyledProperty<string?> ThemeIdProperty = AvaloniaProperty.Register<ThemeTile, string?>(nameof(ThemeId));

    static ThemeTile() => AffectsRender<ThemeTile>(ThemeIdProperty);

    public ThemeTile() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    /// <summary>The id a theme is saved under (Appearance); any id it does not know is the theme that follows Windows.</summary>
    public string? ThemeId
    {
        get => GetValue(ThemeIdProperty);
        set => SetValue(ThemeIdProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 0) return;

        var tile = new Rect(0, 0, size, size);
        var corner = size * 0.2;
        var shape = new RoundedRect(tile, corner);
        var theme = Appearance.Resolve(ThemeId);
        using (context.PushClip(shape))
        {
            if (theme == ThemeVariant.Default)
            {
                Draw(context, size, ThemeVariant.Light, 0, size / 2);
                Draw(context, size, ThemeVariant.Dark, size / 2, size / 2);
            }
            else
            {
                Draw(context, size, theme, 0, size);
            }
        }

        // An edge in the colours of the theme that is on, so a black tile still shows on a dark list.
        if (Brush("ButtonBorderBrush", ActualThemeVariant) is { } edge)
            context.DrawRectangle(null, new Pen(edge, 1), new RoundedRect(tile.Deflate(0.5), corner));
    }

    // Widths of the page, panel, accent and highlight bands, as parts of the tile.
    private static readonly double[] Bands = [0.4, 0.25, 0.23, 0.12];

    private static readonly string[] HighlightKeys = ["NavIndicatorBrush", "LinkTextBrush"];

    private static void Draw(DrawingContext context, double size, ThemeVariant theme, double top, double height)
    {
        var x = 0.0;
        foreach (var (brush, part) in Colours(theme).Zip(Bands))
        {
            var width = size * part;
            if (brush is not null) context.FillRectangle(brush, new Rect(x, top, width + 0.5, height));
            x += width;
        }
    }

    // The highlight is the selected-item marker where it has its own colour (Star Platinum's gold), else the link colour
    // where that differs from the accent (Purple Haze's light purple), else the text (Hierophant Green's cream).
    private static IBrush?[] Colours(ThemeVariant theme)
    {
        var accent = Brush("AccentBrush", theme);
        var highlight = HighlightKeys.Select(key => Brush(key, theme))
            .FirstOrDefault(b => !SameColour(b, accent)) ?? Brush("SystemControlForegroundBaseHighBrush", theme);
        return [Brush("PageBrush", theme), Brush("PanelBrush", theme), accent, highlight];
    }

    private static bool SameColour(IBrush? a, IBrush? b) =>
        a is ISolidColorBrush x && b is ISolidColorBrush y ? x.Color == y.Color : ReferenceEquals(a, b);

    private static IBrush? Brush(string key, ThemeVariant theme) =>
        Application.Current?.TryGetResource(key, theme, out var found) == true ? found as IBrush : null;
}
