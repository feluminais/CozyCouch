using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using QRCoder;

namespace ReelCabin.Desktop.Controls;

/// <summary>
/// <see cref="Text"/> as a QR code: black modules on white with the standard quiet zone, whatever the theme, since phone
/// cameras read dark on light.
/// </summary>
public sealed class QrCode : Control
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<QrCode, string?>(nameof(Text));

    /// <summary>The side of one module in device-independent pixels.</summary>
    public static readonly StyledProperty<double> ModuleSizeProperty =
        AvaloniaProperty.Register<QrCode, double>(nameof(ModuleSize), 4);

    private bool[,] _modules = new bool[0, 0];

    static QrCode()
    {
        AffectsMeasure<QrCode>(TextProperty, ModuleSizeProperty);
        AffectsRender<QrCode>(TextProperty, ModuleSizeProperty);
    }

    // Shared module edges would show faint seams with anti-aliasing at scalings other than 100%.
    public QrCode() => RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public double ModuleSize
    {
        get => GetValue(ModuleSizeProperty);
        set => SetValue(ModuleSizeProperty, value);
    }

    /// <summary>The modules, quiet zone included: true is dark.</summary>
    public static bool[,] Modules(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var rows = data.ModuleMatrix;
        var modules = new bool[rows.Count, rows.Count];
        for (var y = 0; y < rows.Count; y++)
        for (var x = 0; x < rows.Count; x++)
            modules[y, x] = rows[y][x];
        return modules;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty) _modules = string.IsNullOrEmpty(Text) ? new bool[0, 0] : Modules(Text);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var side = _modules.GetLength(0) * ModuleSize;
        return new Size(side, side);
    }

    public override void Render(DrawingContext context)
    {
        var count = _modules.GetLength(0);
        if (count == 0) return;

        var size = ModuleSize;
        context.FillRectangle(Brushes.White, new Rect(0, 0, count * size, count * size));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (var y = 0; y < count; y++)
            for (var x = 0; x < count; x++)
            {
                if (!_modules[y, x]) continue;
                g.BeginFigure(new Point(x * size, y * size), true);
                g.LineTo(new Point((x + 1) * size, y * size));
                g.LineTo(new Point((x + 1) * size, (y + 1) * size));
                g.LineTo(new Point(x * size, (y + 1) * size));
                g.EndFigure(true);
            }
        }

        context.DrawGeometry(Brushes.Black, null, geometry);
    }
}
