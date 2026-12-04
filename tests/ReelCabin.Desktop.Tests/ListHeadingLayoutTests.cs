using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using ReelCabin.Desktop.ViewModels;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.Views;
using SkiaSharp;

namespace ReelCabin.Desktop.Tests;

/// <summary>The List and Tiles switch beside the heading of a full Home list: List first, centred on the capitals.</summary>
public class ListHeadingLayoutTests
{
    private readonly CardWorld _world = new();

    // Twice the usual title size, as a large UI size gives, so a gap of a pixel or two at the usual size shows.
    private async Task<(ListView View, Window Window)> Shown()
    {
        _world.Library.Recent.Add(FakeLibrary.Card(1, "Klaus"));
        var view = new ListView { DataContext = await _world.List(ListKind.RecentlyAdded) };
        var window = new Window { Width = 1000, Height = 700, Content = view };
        window.Resources["PageTitleFontSize"] = 56.0;
        window.Show();
        for (var pass = 0; pass < 2; pass++)
        {
            Ui.Flush();
            window.UpdateLayout();
        }

        return (view, window);
    }

    private static T Named<T>(Visual view, string name) where T : Control =>
        view.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public async Task TheSwitch_PutsListBeforeTiles()
    {
        var (view, window) = await Shown();
        var list = Named<Button>(view, "ListButton").TranslatePoint(default, view)!.Value.X;
        var tiles = Named<Button>(view, "TilesButton").TranslatePoint(default, view)!.Value.X;
        Assert.True(list < tiles, $"List at {list}, Tiles at {tiles}");
        window.Close();
    }

    // Measured on the drawn frame: the middle of the heading's first capital and of the Tiles icon's strokes, a pixel
    // apart at most.
    [AvaloniaFact]
    public async Task TheSwitch_IsCentredOnTheHeadingCapitals()
    {
        var (view, window) = await Shown();
        var heading = Named<TextBlock>(view, "Heading");
        var icon = Named<Button>(view, "TilesButton").GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();

        using var frame = Assert.IsAssignableFrom<Bitmap>(window.CaptureRenderedFrame());
        using var png = new MemoryStream();
        frame.Save(png, PngBitmapEncoderOptions.Default);
        png.Position = 0;
        using var pixels = SKBitmap.Decode(png);

        var capital = Bounds(heading, window).WithWidth(heading.FontSize * 0.5);
        var capitalMiddle = InkMiddle(pixels, capital);
        var iconMiddle = InkMiddle(pixels, Bounds(icon, window));
        Assert.True(Math.Abs(capitalMiddle - iconMiddle) <= 1, $"capitals at {capitalMiddle}, icon at {iconMiddle}");
        window.Close();
    }

    private static Rect Bounds(Visual visual, Visual root) =>
        new(visual.TranslatePoint(default, root)!.Value, visual.Bounds.Size);

    // The middle row between the first and last rows with ink, taking the box's top left pixel as the background.
    private static double InkMiddle(SKBitmap pixels, Rect box)
    {
        var background = pixels.GetPixel((int)box.Left, (int)box.Top);
        int? first = null, last = null;
        for (var y = (int)box.Top; y < (int)box.Bottom; y++)
        {
            for (var x = (int)box.Left; x < (int)box.Right; x++)
            {
                var p = pixels.GetPixel(x, y);
                if (Math.Abs(p.Red - background.Red) + Math.Abs(p.Green - background.Green) + Math.Abs(p.Blue - background.Blue) < 120) continue;
                first ??= y;
                last = y;
                break;
            }
        }

        Assert.NotNull(first);
        return (first.Value + last!.Value) / 2.0;
    }
}
