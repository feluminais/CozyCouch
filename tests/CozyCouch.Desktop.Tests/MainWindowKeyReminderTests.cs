using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;
using CozyCouch.Desktop.Views;

namespace CozyCouch.Desktop.Tests;

public partial class MainWindowViewModelTests
{
    private int _guides;

    private (MainWindowViewModel Shell, SettingsStore Store) WithReminder(Action? inGuide = null)
    {
        var store = new SettingsStore(Path.Combine(Path.GetTempPath(), $"cozycouch-card-{Guid.NewGuid():N}.json"));
        var reminder = new KeyReminderViewModel(store, () =>
        {
            _guides++;
            inGuide?.Invoke();
            return Task.CompletedTask;
        }, _hub);
        var shell = new MainWindowViewModel(_library, new StatusBarViewModel(_hub), new ActivityPanelViewModel(_hub), _hub,
            new FoldersViewModel(_library, new IdleFolderActions(), _hub, () => Task.FromResult<string?>(null), _ => Task.FromResult(true)),
            new SettingsViewModel(store, new CozyCouch.Core.Players.PlayerDetector(_ => false, () => [], _hub),
                _hub, () => Task.FromResult<string?>(null), _ => { }),
            Posters.None(), new Titles(_library, _hub).Services(), keyReminder: reminder);
        return (shell, store);
    }

    private static T Named<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Press(Button button)
    {
        button.Command?.Execute(button.CommandParameter);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Flush();
    }

    [AvaloniaFact]
    public void KeyCard_SitsAboveTheStatusBarAtItsEnd_AndGoesOnceAKeyIsSaved()
    {
        var (shell, store) = WithReminder();
        var window = new MainWindow { DataContext = shell };
        window.Show();
        Flush();
        var card = Named<Border>(window, "KeyCard");
        var strip = Named<Button>(window, "StatusStrip");

        Assert.True(card.IsEffectivelyVisible);
        var corner = card.TranslatePoint(new Point(card.Bounds.Width, card.Bounds.Height), window)!.Value;
        Assert.InRange(corner.Y, 0, strip.TranslatePoint(default, window)!.Value.Y);
        Assert.InRange(corner.X, window.ClientSize.Width - 40, window.ClientSize.Width);

        store.Update(s => s with { OmdbKey = "abc" });
        Flush();

        Assert.False(card.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void FirstOpen_OpensTheGuide_AndTheCardTakesNoFocus()
    {
        var (shell, _) = WithReminder();
        var window = new MainWindow { DataContext = shell };
        Flush();
        Assert.Equal(0, _guides); // nothing opens before the window does, as in a start in the tray

        window.Show();
        Flush();

        Assert.Equal(1, _guides);
        var focused = window.FocusManager?.GetFocusedElement() as Visual;
        Assert.DoesNotContain(Named<Border>(window, "KeyCard"), focused?.GetVisualAncestors() ?? []);
        window.Hide();
        window.Show();
        Flush();
        Assert.Equal(1, _guides);
        window.Close();
    }

    [AvaloniaFact]
    public void KeyCard_SetUp_OpensTheGuide()
    {
        var (shell, store) = WithReminder();
        store.Update(s => s with { KeyGuideShown = true });
        var window = new MainWindow { DataContext = shell };
        window.Show();
        Flush();

        Press(Named<Button>(window, "KeyCardSetUp"));

        Assert.Equal(1, _guides);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("KeyCardClose", false)]
    [InlineData("KeyCardMute", true)]
    public void KeyCard_Dismissed_LeavesTheFocusSomewhereVisible_AndTheStatusBarAsItWas(string name, bool forGood)
    {
        var (shell, store) = WithReminder();
        var window = new MainWindow { DataContext = shell };
        window.Show();
        Flush();
        var button = Named<Button>(window, name);
        button.Focus();

        Press(button);

        Assert.False(Named<Border>(window, "KeyCard").IsEffectivelyVisible);
        Assert.True(Named<Button>(window, "KeyProblemButton").IsEffectivelyVisible);
        Assert.True(window.FocusManager?.GetFocusedElement() is Control { IsEffectivelyVisible: true });
        Assert.Equal(forGood, store.Load().KeyReminderOff);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Home_AddKey_OpensTheGuide_AndStaysOnHome()
    {
        var (shell, _) = WithReminder();
        var home = Assert.IsType<HomeViewModel>(shell.CurrentPage);

        home.AddKeyCommand.Execute(null);
        await WaitUntil(() => _guides == 1);

        Assert.Same(home, shell.CurrentPage);
    }

    [AvaloniaFact]
    public async Task Home_AddKey_GoneAfterTheGuide_LeavesTheFocusSomewhereVisible()
    {
        // As the app does once a key is saved in the guide.
        var (shell, store) = WithReminder(() => _hub.SetKeyState(CozyCouch.Core.Activity.KeyState.Ok));
        store.Update(s => s with { KeyGuideShown = true });
        var home = Assert.IsType<HomeViewModel>(shell.CurrentPage);
        var window = new MainWindow { DataContext = shell };
        window.Show();
        _library.RaiseChanged();
        await WaitUntil(() => home.ShowKeyPrompt);
        var add = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Add a key"));
        Assert.True(add.Focus());

        Press(add);
        await WaitUntil(() => !add.IsEffectivelyVisible
            && window.FocusManager?.GetFocusedElement() is Control { IsEffectivelyVisible: true });

        Assert.Equal(1, _guides);
        window.Close();
    }

    [AvaloniaFact]
    public async Task SmallestWindow_TheCardLeavesHomesButtonsClear()
    {
        var (shell, store) = WithReminder();
        store.Update(s => s with { KeyGuideShown = true });
        var home = Assert.IsType<HomeViewModel>(shell.CurrentPage);
        var window = new MainWindow { DataContext = shell, Width = 720, Height = 480 };
        window.Show();
        _library.RaiseChanged();
        await WaitUntil(() => home.ShowKeyPrompt);
        window.UpdateLayout();
        var card = Named<Border>(window, "KeyCard");
        var cardArea = new Rect(card.TranslatePoint(default, window)!.Value, card.Bounds.Size);

        foreach (var button in window.GetVisualDescendants().OfType<Button>()
                     .Where(b => Equals(b.Content, "Add a folder") || Equals(b.Content, "Add a key")))
        {
            var area = new Rect(button.TranslatePoint(default, window)!.Value, button.Bounds.Size);
            Assert.False(area.Intersects(cardArea), $"{button.Content} at {area} is under the card at {cardArea}");
        }

        window.Close();
    }

    [AvaloniaFact]
    public void WithoutAReminder_ThereIsNoCard()
    {
        var window = new MainWindow { DataContext = Create() };
        window.Show();
        Flush();

        Assert.False(Named<Border>(window, "KeyCard").IsEffectivelyVisible);
        window.Close();
    }
}
