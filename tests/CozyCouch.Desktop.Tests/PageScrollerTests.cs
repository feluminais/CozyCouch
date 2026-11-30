using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;
using CozyCouch.Desktop.Views;
using Microsoft.Extensions.DependencyInjection;

namespace CozyCouch.Desktop.Tests;

public sealed class PageScrollerTests
{
    private static async Task Settle(Window window)
    {
        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
            Ui.Flush();
            window.UpdateLayout();
        }
    }

    private static ScrollViewer PageScroller(Window window) =>
        window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.IsEffectivelyVisible && s.Classes.Contains("page"));

    [AvaloniaTheory]
    [InlineData(MainWindowViewModel.MoviesPage)]
    [InlineData(MainWindowViewModel.FoldersPage)]
    [InlineData(MainWindowViewModel.SharingPage)]
    [InlineData(MainWindowViewModel.SettingsPage)]
    public async Task APagesScroller_ReachesTheWindowsRightEdge(string page)
    {
        using var stack = new ShellStack();
        var shell = stack.Services.GetRequiredService<MainWindowViewModel>();
        shell.NavigateCommand.Execute(page);
        var window = new MainWindow { DataContext = shell, Width = 1000, Height = 640 };
        window.Show();
        await Settle(window);

        var scroller = PageScroller(window);
        var right = scroller.TranslatePoint(new Point(scroller.Bounds.Width, 0), window)!.Value.X;

        Assert.Equal(window.ClientSize.Width, right, 1.0);
        window.Close();
    }

    // The bar stands outside the page's own bounds, where a parent that clips would hide it and take its presses.
    [AvaloniaFact]
    public async Task TheBarAtTheEdge_TakesThePointer()
    {
        using var stack = new ShellStack();
        var shell = stack.Services.GetRequiredService<MainWindowViewModel>();
        shell.NavigateCommand.Execute(MainWindowViewModel.SettingsPage);
        var window = new MainWindow { DataContext = shell, Width = 1000, Height = 640 };
        window.Show();
        await Settle(window);
        var scroller = PageScroller(window);
        var thumb = scroller.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.IsEffectivelyVisible)
            .GetVisualDescendants().OfType<Thumb>().Single();
        var grip = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;

        var hit = Assert.IsAssignableFrom<Visual>(window.InputHitTest(grip));

        Assert.Same(thumb, hit.FindAncestorOfType<Thumb>(includeSelf: true));
        window.Close();
    }
}
