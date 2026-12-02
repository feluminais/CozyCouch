using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ReelCabin.Desktop.Tests.Support;

namespace ReelCabin.Desktop.Tests;

public class DialogsTests
{
    [AvaloniaFact]
    public async Task WithoutAWindow_EveryPromptSaysNo()
    {
        Assert.False(await new Dialogs().ConfirmAsync("Remove it?", "Remove"));
        Assert.Null(await new Dialogs().PickFolderAsync());
        Assert.Null(await new Dialogs().PickProgramAsync());
        Assert.False(await new Dialogs().AskClosePlayerAsync("MPC-HC")); // leaves the player playing
    }

    [AvaloniaFact]
    public async Task HiddenWindow_ComesBackForTheDialog()
    {
        var owner = new Window();
        owner.Show();
        owner.Hide();
        var dialogs = new Dialogs { Owner = owner };

        var answer = dialogs.AskFinishedAsync("Heat");
        Ui.Flush();

        Assert.True(owner.IsVisible);
        Assert.Single(owner.OwnedWindows).Close();
        Assert.Null(await answer);
        owner.Close();
    }

    [AvaloniaTheory]
    [InlineData("Remove", true)]
    [InlineData("Cancel", false)]
    public async Task Confirm_ShowsTheQuestion_AndReturnsTheButtonPressed(string button, bool expected)
    {
        var owner = new Window();
        owner.Show();
        var dialogs = new Dialogs { Owner = owner };

        var answer = dialogs.ConfirmAsync("Remove \"Movies\" from the library? Your files are never touched.", "Remove");
        Ui.Flush();

        var dialog = Assert.Single(owner.OwnedWindows);
        var texts = dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("Remove \"Movies\" from the library? Your files are never touched.", texts);
        dialog.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == button)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(expected, await answer);
        owner.Close();
    }

    [AvaloniaTheory]
    [InlineData(true, "danger")]
    [InlineData(false, "accent")]
    public async Task Confirm_StylesTheYesButton(bool danger, string style)
    {
        var owner = new Window();
        owner.Show();
        var dialogs = new Dialogs { Owner = owner };

        var answer = dialogs.ConfirmAsync("Remove Anna?", "Remove", danger);
        Ui.Flush();

        var dialog = Assert.Single(owner.OwnedWindows);
        var yes = dialog.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == "Remove");
        Assert.Contains(style, yes.Classes);
        yes.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        await answer;
        owner.Close();
    }

    [AvaloniaTheory]
    [InlineData("Close it", true)]
    [InlineData("Leave it playing", false)]
    public async Task AskClosePlayer_NamesThePlayer_AndReturnsTheButtonPressed(string button, bool expected)
    {
        var owner = new Window();
        owner.Show();
        var dialogs = new Dialogs { Owner = owner };

        var answer = dialogs.AskClosePlayerAsync("MPC-HC");
        Ui.Flush();

        var dialog = Assert.Single(owner.OwnedWindows);
        var texts = dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("Close MPC-HC too?", texts);
        Assert.Contains("If it keeps playing, its position isn't saved.", texts);
        var buttons = dialog.GetVisualDescendants().OfType<Button>().ToList();
        var leave = buttons.Single(b => (string?)b.Content == "Leave it playing");
        Assert.True(leave.IsDefault);
        Assert.True(leave.IsCancel);
        buttons.Single(b => (string?)b.Content == button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(expected, await answer);
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Confirm_CentersEachButtonLabel()
    {
        var owner = new Window();
        owner.Show();
        var dialogs = new Dialogs { Owner = owner };

        var answer = dialogs.ConfirmAsync("Mark \"Heat\" as not a movie or show?", "Mark", detail: "It leaves the library.");
        Ui.Flush();

        var dialog = Assert.Single(owner.OwnedWindows);
        foreach (var button in dialog.GetVisualDescendants().OfType<Button>().Where(b => b.Content is "Mark" or "Cancel"))
        {
            var label = button.GetVisualDescendants().OfType<TextBlock>().Single();
            var at = label.TranslatePoint(default, button)!.Value;
            var right = button.Bounds.Width - at.X - label.Bounds.Width;
            Assert.InRange(at.X - right, -1, 1);
        }
        dialog.Close();
        await answer;
        owner.Close();
    }
}
