using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Players;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;
using CozyCouch.Desktop.Views;

namespace CozyCouch.Desktop.Tests;

public sealed class KeyGuidePanelTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cozycouch-guide-").FullName;
    private readonly ActivityHub _hub = new();
    private readonly List<string> _opened = [];
    private readonly SettingsStore _store;

    public KeyGuidePanelTests() => _store = new SettingsStore(Path.Combine(_dir, "settings.json"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private (Window Window, KeyGuideViewModel Guide) Shown()
    {
        var keys = new SettingsViewModel(_store, new PlayerDetector(_ => false, () => [], _hub), _hub,
            browsePlayer: () => Task.FromResult<string?>(null), openUrl: _opened.Add);
        var guide = new KeyGuideViewModel(_store, keys, _hub);
        var window = new Window { Width = 420, Height = 500, Content = new KeyGuidePanel { DataContext = guide } };
        window.Show();
        Ui.Flush();
        return (window, guide);
    }

    private static T Find<T>(Window window, string name)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(Button button)
    {
        button.Command?.Execute(button.CommandParameter);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Ui.Flush();
    }

    [AvaloniaTheory]
    [InlineData("GuideTmdbKeyBox", "GuideTmdbSave")]
    [InlineData("GuideOmdbKeyBox", "GuideOmdbSave")]
    public void SaveButton_SavesThatKey_AndTheFooterSaysDone(string box, string save)
    {
        var (window, guide) = Shown();
        var footer = Find<Button>(window, "GuideCloseButton");
        Assert.Equal("Skip for now", footer.Content);

        Find<TextBox>(window, box).Text = " abc ";
        Click(Find<Button>(window, save));

        Assert.Equal("abc", _store.Load().TitleKey);
        Assert.Equal("Done", footer.Content);
        Assert.True(guide.IsOpen);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("GuideTmdbKeyBox")]
    [InlineData("GuideOmdbKeyBox")]
    public void Enter_InAKeyBox_Saves_AndLeavesTheGuideOpen(string box)
    {
        var (window, guide) = Shown();
        var field = Find<TextBox>(window, box);
        field.Focus();
        field.Text = "abc";

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Ui.Flush();

        Assert.Equal("abc", _store.Load().TitleKey);
        Assert.True(guide.IsOpen);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("TmdbSignUpLink", SettingsViewModel.TmdbSignUpUrl)]
    [InlineData("TmdbApiLink", SettingsViewModel.HelpUrl)]
    [InlineData("OmdbKeyLink", SettingsViewModel.OmdbHelpUrl)]
    public void Link_OpensItsPage(string link, string url)
    {
        var (window, _) = Shown();

        Click(Find<Button>(window, link));

        Assert.Equal([url], _opened);
        window.Close();
    }

    [AvaloniaFact]
    public void PressOnEmptySpace_TakesTheCaretOutOfAKeyBox()
    {
        var (window, _) = Shown();
        var field = Find<TextBox>(window, "GuideTmdbKeyBox");
        field.Focus();

        var empty = new Point(4, 120); // the guide's left margin
        window.MouseDown(empty, MouseButton.Left);
        window.MouseUp(empty, MouseButton.Left);
        Ui.Flush();

        Assert.False(field.IsFocused);
        Assert.NotNull(window.FocusManager?.GetFocusedElement()); // Escape still has somewhere to start from
        window.Close();
    }
}
