using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Players;
using ReelCabin.Core.Settings;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;
using ReelCabin.Desktop.Views;

namespace ReelCabin.Desktop.Tests;

public sealed class ThemeListTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("reelcabin-themes-").FullName;
    private readonly ActivityHub _hub = new();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [AvaloniaFact]
    public void EachThemeInTheList_ShowsItsOwnTile()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var settings = new SettingsViewModel(store, new PlayerDetector(_ => false, () => [], _hub), _hub,
            browsePlayer: () => Task.FromResult<string?>(null), openUrl: _ => { });
        var view = new SettingsView { DataContext = settings };
        var window = new Window { Width = 640, Height = 700, Content = view };
        window.Show();
        try
        {
            Ui.Flush();
            var list = view.GetVisualDescendants().OfType<ComboBox>().Single(c => ReferenceEquals(c.ItemsSource, settings.ThemeOptions));
            list.IsDropDownOpen = true;
            Ui.Flush();

            var tiles = list.GetLogicalDescendants().OfType<ThemeTile>().Select(t => t.ThemeId).Distinct().Order().ToArray();
            Assert.Equal(settings.ThemeOptions.Select(o => o.Id).Order().ToArray(), tiles);
            Assert.All(list.GetLogicalDescendants().OfType<ThemeTile>(), t => Assert.True(t.Bounds.Width > 0));
        }
        finally
        {
            window.Close();
        }
    }
}
