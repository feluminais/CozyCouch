using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Players;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;
using ReelCabin.Desktop.Views;

namespace ReelCabin.Desktop.Tests;

public sealed class PlayerListTests : IDisposable
{
    private static readonly string Vlc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VideoLAN", "VLC", "vlc.exe");
    // Any program that is on every PC, registered under App Paths as MPC-HC: its icon is what the list shows.
    private static readonly string Mpc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");

    private readonly ShellStack _stack = new();
    private readonly ActivityHub _hub = new();

    public void Dispose() => _stack.Dispose();

    [AvaloniaFact]
    public async Task EachPlayerInTheList_SaysWhereItWasFound()
    {
        var detector = new PlayerDetector(path => path == Vlc || path == Mpc, () => [], _hub, storeAppInstalled: _ => true,
            appPaths: exe => exe == "mpc-hc64.exe" ? [Mpc] : []);
        var settings = new SettingsViewModel(_stack.Settings, detector, _hub, () => Task.FromResult<string?>(null), _ => { });
        var view = new SettingsView { DataContext = settings };
        var window = new Window { Width = 900, Height = 700, Content = view };
        window.Show();
        try
        {
            await settings.LoadPlayersAsync();
            await Ui.WaitUntil(() => settings.Players.Count > 0);
            var box = view.GetVisualDescendants().OfType<ComboBox>().First(c => ReferenceEquals(c.ItemsSource, settings.Players));
            box.IsDropDownOpen = true;
            Ui.Flush();

            var rows = TopLevel.GetTopLevel(box)!.GetVisualDescendants().OfType<ComboBoxItem>()
                .Concat(box.GetLogicalDescendants().OfType<ComboBoxItem>()).Distinct().ToList();
            var places = rows.Select(row => row.GetVisualDescendants().OfType<TextBlock>().Last().Text).ToList();
            Assert.Equal([Mpc, Vlc, "Microsoft Store app", "Microsoft Store app", "Microsoft Store app"], places);

            var icons = rows.Select(row => row.GetVisualDescendants().OfType<Image>().Single().Source).ToList();
            Assert.NotNull(icons[0]); // the icon of the program found
            Assert.Null(icons[1]); // no exe, no icon

            Assert.Equal(Vlc, settings.VlcIconPath);
            Assert.Equal(Mpc, settings.MpcIconPath);
            Assert.Null(settings.MpvIconPath);

            box.IsDropDownOpen = false;
            Ui.Flush();
            Assert.IsType<Bitmap>(FollowIcon(view, settings.MpcHint)); // the program's own icon
            Assert.IsType<DrawingImage>(FollowIcon(view, settings.MpvHint)); // the drawn one, for a player not on this PC
            Assert.IsType<DrawingImage>(FollowIcon(view, settings.VlcHint)); // found, but its program gives no icon
        }
        finally
        {
            window.Close();
        }
    }

    // The icon beside a line of "Other players", found by the line's hint.
    private static IImage? FollowIcon(SettingsView view, string hint)
    {
        var line = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == hint);
        line.BringIntoView();
        Ui.Flush();
        return line.FindAncestorOfType<DockPanel>()!.Children.OfType<Image>().Single().Source;
    }
}
