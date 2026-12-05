using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using ReelCabin.Desktop.Tests.Support;

namespace ReelCabin.Desktop.Tests;

public class SmoothScrollingTests
{
    [AvaloniaFact]
    public async Task WheelTicks_AccumulateAndEaseToTheirDestination()
    {
        var (window, page) = ShowPage();
        try
        {
            WheelDown(window, page);
            WheelDown(window, page);
            Assert.Equal(0, page.Offset.Y);

            await Ui.WaitForFramesUntil(() => page.Offset.Y > 0);
            Assert.InRange(page.Offset.Y, 0.01, 179.99);
            await Ui.WaitForFramesUntil(() => page.Offset.Y == 180);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void DisablingSmoothScrolling_SettlesTheCurrentScroll_AndMakesTheNextWheelTickImmediate()
    {
        var (window, page) = ShowPage();
        try
        {
            WheelDown(window, page);
            Assert.Equal(0, page.Offset.Y);

            window.Resources["SmoothScrolling"] = false;
            Ui.Flush();
            Assert.Equal(90, page.Offset.Y);

            WheelDown(window, page);
            Assert.Equal(140, page.Offset.Y);
        }
        finally
        {
            window.Close();
        }
    }

    private static (Window Window, ScrollViewer Page) ShowPage()
    {
        var page = new ScrollViewer { Classes = { "page" }, Content = new Border { Height = 1200 } };
        var window = new Window { Width = 600, Height = 400, Content = page };
        window.Show();
        Ui.Flush();
        Assert.True(page.Extent.Height > page.Viewport.Height);
        return (window, page);
    }

    private static void WheelDown(Window window, ScrollViewer page)
    {
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
        var content = (Control)page.Content!;
        content.RaiseEvent(new PointerWheelEventArgs(content, pointer, window, new Point(50, 50), 0,
            new PointerPointProperties(), KeyModifiers.None, new Vector(0, -1)));
    }
}
