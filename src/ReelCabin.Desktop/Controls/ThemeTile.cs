using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace ReelCabin.Desktop.Controls;

/// <summary>
/// A small square that gives the feel of a theme: its page with a sidebar, a panel, the selected-item marker and an accent
/// dot, in that theme's own colours. The theme that follows Windows shows its light half beside its dark half.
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
                var half = size / 2;
                using (context.PushClip(new Rect(0, 0, half, size))) Draw(context, size, ThemeVariant.Light);
                using (context.PushClip(new Rect(half, 0, half, size))) Draw(context, size, ThemeVariant.Dark);
            }
            else
            {
                Draw(context, size, theme);
            }
        }

        // An edge in the colours of the theme that is on, so a black tile still shows on a dark list.
        if (Brush("ButtonBorderBrush", ActualThemeVariant) is { } edge)
            context.DrawRectangle(null, new Pen(edge, 1), new RoundedRect(tile.Deflate(0.5), corner));
    }

    private static void Draw(DrawingContext context, double size, ThemeVariant theme)
    {
        context.FillRectangle(Brush("PageBrush", theme) ?? Brushes.Black, new Rect(0, 0, size, size));
        context.FillRectangle(Brush("SidebarBrush", theme) ?? Brushes.Black, new Rect(0, 0, size * 0.26, size));
        if (Brush("NavIndicatorBrush", theme) is { } marker)
            context.FillRectangle(marker, new Rect(size * 0.07, size * 0.2, Math.Max(1, size * 0.06), size * 0.16));
        if (Brush("PanelBrush", theme) is { } panel)
            context.DrawRectangle(panel, null, new RoundedRect(new Rect(size * 0.36, size * 0.16, size * 0.52, size * 0.68), size * 0.08));
        if (Brush("AccentBrush", theme) is { } accent)
            context.DrawEllipse(accent, null, new Point(size * 0.66, size * 0.62), size * 0.13, size * 0.13);
    }

    private static IBrush? Brush(string key, ThemeVariant theme) =>
        Application.Current?.TryGetResource(key, theme, out var found) == true ? found as IBrush : null;
}
