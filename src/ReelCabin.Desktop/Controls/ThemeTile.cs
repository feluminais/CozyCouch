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

        // Square corners and bands inside the outline: at list-row size a rounded corner or an outline drawn over the
        // bands would hide the narrow highlight band at the edge.
        var tile = new Rect(0, 0, size, size);
        var inside = tile.Deflate(1);
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var theme = Appearance.Resolve(ThemeId);
        if (theme == ThemeVariant.Default)
        {
            var middle = Snap(inside.Top + inside.Height / 2, scale);
            Draw(context, inside, scale, ThemeVariant.Light, inside.Top, middle - inside.Top);
            Draw(context, inside, scale, ThemeVariant.Dark, middle, inside.Bottom - middle);
        }
        else
        {
            Draw(context, inside, scale, theme, inside.Top, inside.Height);
        }

        // An edge in the colours of the theme that is on, so a black tile still shows on a dark list.
        if (Brush("ButtonBorderBrush", ActualThemeVariant) is { } edge)
            context.DrawRectangle(null, new Pen(edge, 1), tile.Deflate(0.5));
    }

    // Widths of the page, panel, accent and highlight bands, as parts of the tile.
    private static readonly double[] Bands = [0.34, 0.22, 0.24, 0.2];

    private static readonly string[] HighlightKeys = ["NavIndicatorBrush", "LinkTextBrush"];

    // Band edges fall on whole screen pixels, also at 125% or 150%, so no blended sliver shows between two colours.
    private static void Draw(DrawingContext context, Rect area, double scale, ThemeVariant theme, double top, double height)
    {
        var left = area.Left;
        var covered = 0.0;
        foreach (var (brush, part) in Colours(theme).Zip(Bands))
        {
            covered += part;
            var right = Snap(area.Left + area.Width * covered, scale);
            if (brush is not null && right > left) context.FillRectangle(brush, new Rect(left, top, right - left, height));
            left = right;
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

    private static double Snap(double value, double scale) => Math.Round(value * scale) / scale;

    private static IBrush? Brush(string key, ThemeVariant theme) =>
        Application.Current?.TryGetResource(key, theme, out var found) == true ? found as IBrush : null;
}
