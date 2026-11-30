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

public sealed class KeyGuideDialogTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cozycouch-guide-").FullName;
    private readonly ActivityHub _hub = new();
    private readonly List<string> _opened = [];
    private readonly SettingsStore _store;

    public KeyGuideDialogTests() => _store = new SettingsStore(Path.Combine(_dir, "settings.json"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SettingsViewModel Keys() => new(
        _store, new PlayerDetector(_ => false, () => [], _hub), _hub,
        browsePlayer: () => Task.FromResult<string?>(null), openUrl: _opened.Add);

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
        var dialog = new KeyGuideDialog(Keys());
        dialog.Show();
        Ui.Flush();
        var footer = Find<Button>(dialog, "GuideCloseButton");
        Assert.Equal("Skip for now", footer.Content);

        Find<TextBox>(dialog, box).Text = " abc ";
        Click(Find<Button>(dialog, save));

        Assert.Equal("abc", _store.Load().TitleKey);
        Assert.Equal("Done", footer.Content);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData("GuideTmdbKeyBox")]
    [InlineData("GuideOmdbKeyBox")]
    public void Enter_InAKeyBox_Saves_AndLeavesTheGuideOpen(string box)
    {
        var dialog = new KeyGuideDialog(Keys());
        dialog.Show();
        Ui.Flush();
        var field = Find<TextBox>(dialog, box);
        field.Focus();
        field.Text = "abc";

        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Ui.Flush();

        Assert.Equal("abc", _store.Load().TitleKey);
        Assert.True(dialog.IsVisible);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData("TmdbSignUpLink", SettingsViewModel.TmdbSignUpUrl)]
    [InlineData("TmdbApiLink", SettingsViewModel.HelpUrl)]
    [InlineData("OmdbKeyLink", SettingsViewModel.OmdbHelpUrl)]
    public void Link_OpensItsPage(string link, string url)
    {
        var dialog = new KeyGuideDialog(Keys());
        dialog.Show();
        Ui.Flush();

        Click(Find<Button>(dialog, link));

        Assert.Equal([url], _opened);
        dialog.Close();
    }

    [AvaloniaFact]
    public void Opens_WithoutATextBoxFocused_AndEscapeCloses()
    {
        var dialog = new KeyGuideDialog(Keys());
        var closed = false;
        dialog.Closed += (_, _) => closed = true;
        dialog.Show();
        Ui.Flush();
        Assert.IsNotType<TextBox>(dialog.FocusManager?.GetFocusedElement());

        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Ui.Flush();

        Assert.True(closed);
    }

    [AvaloniaFact]
    public void PressOnEmptySpace_TakesTheCaretOutOfAKeyBox()
    {
        var dialog = new KeyGuideDialog(Keys());
        dialog.Show();
        Ui.Flush();
        var field = Find<TextBox>(dialog, "GuideTmdbKeyBox");
        field.Focus();

        var empty = new Point(8, 120); // the guide's left margin
        dialog.MouseDown(empty, MouseButton.Left);
        dialog.MouseUp(empty, MouseButton.Left);
        Ui.Flush();

        Assert.False(field.IsFocused);
        Assert.NotNull(dialog.FocusManager?.GetFocusedElement()); // Escape still has somewhere to start from
        dialog.Close();
    }

    [AvaloniaFact]
    public void ShortScreen_ScrollsTheGuide_AndKeepsTheFooterInView()
    {
        var dialog = new KeyGuideDialog(Keys()) { MaxHeight = 400 };
        dialog.Show();
        Ui.Flush();

        var footer = Find<Button>(dialog, "GuideCloseButton");
        var body = Find<ScrollViewer>(dialog, "GuideBody");
        var bottom = footer.TranslatePoint(new Point(0, footer.Bounds.Height), dialog);

        Assert.True(dialog.ClientSize.Height <= 400);
        Assert.True(bottom!.Value.Y <= dialog.ClientSize.Height);
        Assert.True(body.Extent.Height > body.Viewport.Height);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Dialogs_OpenOneGuide_AndItOwnsLaterQuestions()
    {
        var owner = new Window();
        owner.Show();
        var dialogs = new Dialogs { Owner = owner };
        var keys = Keys();

        var first = dialogs.ShowKeyGuideAsync(keys);
        var second = dialogs.ShowKeyGuideAsync(keys);
        Ui.Flush();
        var guide = Assert.IsType<KeyGuideDialog>(Assert.Single(owner.OwnedWindows));

        var answer = dialogs.ConfirmAsync("Fetch IMDb ratings for your library?", "Fetch ratings");
        Ui.Flush();
        Assert.Single(guide.OwnedWindows).Close(false);
        Assert.False(await answer);

        guide.Close();
        await first;
        await second;
        var after = dialogs.ShowKeyGuideAsync(keys);
        Ui.Flush();
        Assert.Single(owner.OwnedWindows).Close();
        await after;
        owner.Close();
    }
}
