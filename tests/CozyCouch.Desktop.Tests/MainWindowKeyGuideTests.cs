using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;
using CozyCouch.Desktop.Views;

namespace CozyCouch.Desktop.Tests;

public partial class MainWindowViewModelTests
{
    private (MainWindowViewModel Shell, SettingsStore Store) WithGuide(Func<AppSettings, AppSettings>? saved = null)
    {
        var store = new SettingsStore(Path.Combine(Path.GetTempPath(), $"cozycouch-guide-{Guid.NewGuid():N}.json"));
        if (saved is not null) store.Update(saved);
        var settings = new SettingsViewModel(store, new CozyCouch.Core.Players.PlayerDetector(_ => false, () => [], _hub),
            _hub, () => Task.FromResult<string?>(null), _ => { });
        var shell = new MainWindowViewModel(_library, new StatusBarViewModel(_hub), new ActivityPanelViewModel(_hub), _hub,
            new FoldersViewModel(_library, new IdleFolderActions(), _hub, () => Task.FromResult<string?>(null), _ => Task.FromResult(true)),
            settings, Posters.None(), new Titles(_library, _hub).Services(), keyGuide: new KeyGuideViewModel(store, settings, _hub));
        return (shell, store);
    }

    private static MainWindow Shown(MainWindowViewModel shell, double width = 1200, double height = 760)
    {
        var window = new MainWindow { DataContext = shell, Width = width, Height = height };
        window.Show();
        Flush();
        window.UpdateLayout();
        return window;
    }

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static Rect AreaOf(Control control, Window window) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static List<Button> PageEntries(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is NavItem && b.Classes.Contains("nav")).ToList();

    private static Visual? Focused(Window window) => window.FocusManager?.GetFocusedElement() as Visual;

    private static void Press(Button button)
    {
        button.Command?.Execute(button.CommandParameter);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush();
    }

    [AvaloniaFact]
    public void KeyGuide_WithNoKey_StandsUnderThePageEntries_RightAboveTheStatusBar()
    {
        var window = Shown(WithGuide().Shell);

        var guide = Named<Border>(window, "KeyGuideWindow");
        var area = AreaOf(guide, window);
        var entries = PageEntries(window);
        var strip = AreaOf(Named<Button>(window, "StatusStrip"), window);

        Assert.True(guide.IsEffectivelyVisible);
        Assert.Equal(AreaOf(entries[0], window).X, area.X, 1.0);
        Assert.InRange(strip.Y - area.Bottom, 0, 16);
        Assert.All(entries, entry => Assert.True(AreaOf(entry, window).Bottom <= area.Y + 0.5,
            $"{((NavItem)entry.DataContext!).Label} is under the guide"));
        window.Close();
    }

    [AvaloniaFact]
    public void KeyGuide_OpeningByItself_TakesNoFocus()
    {
        var window = Shown(WithGuide().Shell);

        Assert.DoesNotContain(Named<Border>(window, "KeyGuideWindow"), Focused(window)?.GetVisualAncestors() ?? []);
        window.Close();
    }

    [AvaloniaFact]
    public void GuideButton_WithKeysSaved_StandsWhereTheGuideOpens()
    {
        var window = Shown(WithGuide(s => s with { TmdbKey = "abc", OmdbKey = "def" }).Shell);
        var button = Named<Button>(window, "GuideButton");
        var area = AreaOf(button, window);
        var entry = AreaOf(PageEntries(window)[0], window);
        var strip = AreaOf(Named<Button>(window, "StatusStrip"), window);

        Assert.True(button.IsEffectivelyVisible);
        Assert.False(Named<Border>(window, "KeyGuideWindow").IsEffectivelyVisible);
        Assert.Equal(entry.X, area.X, 1.0);
        Assert.Equal(entry.Width, area.Width, 1.0);
        Assert.InRange(strip.Y - area.Bottom, 0, 16);
        window.Close();
    }

    [AvaloniaFact]
    public void GuideButton_OpensTheGuide_AndEscapeGivesTheFocusBack()
    {
        var window = Shown(WithGuide(s => s with { OmdbKey = "def" }).Shell);
        var button = Named<Button>(window, "GuideButton");
        button.Focus();

        Press(button);
        var guide = Named<Border>(window, "KeyGuideWindow");
        Assert.True(guide.IsEffectivelyVisible);
        Assert.Contains(guide, Focused(window)!.GetVisualAncestors());

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Flush();

        Assert.False(guide.IsEffectivelyVisible);
        Assert.Same(button, Focused(window));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("GuideDismiss", false)]
    [InlineData("GuideCloseButton", false)]
    [InlineData("GuideMute", true)]
    public void KeyGuide_Dismissed_LeavesTheButtonAndTheStatusBar(string name, bool forGood)
    {
        var (shell, store) = WithGuide();
        var window = Shown(shell);
        var button = Named<Button>(window, name);
        button.Focus();

        Press(button);

        Assert.False(Named<Border>(window, "KeyGuideWindow").IsEffectivelyVisible);
        Assert.True(Named<Button>(window, "GuideButton").IsEffectivelyVisible);
        Assert.True(Named<Button>(window, "KeyProblemButton").IsEffectivelyVisible);
        Assert.True(window.FocusManager?.GetFocusedElement() is Control { IsEffectivelyVisible: true });
        Assert.Equal(forGood, store.Load().KeyReminderOff);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Home_AddKey_OpensTheGuide_AndStaysOnHome()
    {
        var shell = WithGuide(s => s with { KeyReminderOff = true }).Shell;
        var home = Assert.IsType<HomeViewModel>(shell.CurrentPage);
        var window = Shown(shell);
        _library.RaiseChanged();
        await WaitUntil(() => home.ShowKeyPrompt);

        home.AddKeyCommand.Execute(null);
        Flush();

        Assert.True(Named<Border>(window, "KeyGuideWindow").IsEffectivelyVisible);
        Assert.Same(home, shell.CurrentPage);
        window.Close();
    }

    [AvaloniaFact]
    public void SmallestWindow_TheGuideStaysInside_WithItsFooterInView()
    {
        var window = Shown(WithGuide().Shell, 720, 480);

        var area = AreaOf(Named<Border>(window, "KeyGuideWindow"), window);
        var footer = AreaOf(Named<Button>(window, "GuideCloseButton"), window);
        var body = Named<ScrollViewer>(window, "GuideBody");

        Assert.True(area.Y >= 0 && area.Right <= window.ClientSize.Width, $"the guide is at {area}");
        Assert.True(area.Bottom <= AreaOf(Named<Button>(window, "StatusStrip"), window).Y);
        Assert.True(area.Contains(footer), $"the footer at {footer} is outside {area}");
        Assert.True(body.Viewport.Height >= 100, $"only {body.Viewport.Height} px of the guide show");
        window.Close();
    }

    [AvaloniaFact]
    public void WithoutAGuide_ThereIsNoWindowAndNoButton()
    {
        var window = Shown(Create());

        Assert.False(Named<Border>(window, "KeyGuideWindow").IsEffectivelyVisible);
        Assert.False(Named<Button>(window, "GuideButton").IsEffectivelyVisible);
        window.Close();
    }
}
