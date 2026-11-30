using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.Views;

namespace CozyCouch.Desktop.Tests;

public sealed class SharingGuideDialogTests
{
    private static List<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();

    [AvaloniaFact]
    public void NamesTheSharedPort_InThePictureAndTheAdvice()
    {
        var dialog = new SharingGuideDialog(50123);
        dialog.Show();
        Ui.Flush();

        var texts = Texts(dialog);

        Assert.Contains("TCP port 50123 forwarded", texts);
        Assert.Contains(texts, t => t.StartsWith("Forward TCP port 50123 only", StringComparison.Ordinal));
        Assert.DoesNotContain(texts, t => t.Contains("47880", StringComparison.Ordinal));
        dialog.Close();
    }

    [AvaloniaFact]
    public void Escape_Closes()
    {
        var dialog = new SharingGuideDialog(47880);
        var closed = false;
        dialog.Closed += (_, _) => closed = true;
        dialog.Show();
        Ui.Flush();

        dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Ui.Flush();

        Assert.True(closed);
    }

    [AvaloniaFact]
    public void ShortScreen_ScrollsTheGuide_KeepsCloseInView_AndThePictureWhole()
    {
        var dialog = new SharingGuideDialog(47880) { MaxHeight = 400 };
        dialog.Show();
        Ui.Flush();

        var close = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SharingGuideClose");
        var body = dialog.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "SharingGuideBody");
        var picture = dialog.GetVisualDescendants().OfType<SharingDiagram>().Single();

        Assert.True(close.TranslatePoint(new Point(0, close.Bounds.Height), dialog)!.Value.Y <= dialog.ClientSize.Height);
        Assert.True(body.Extent.Height > body.Viewport.Height);
        Assert.True(picture.TranslatePoint(default, dialog)!.Value.X >= 0);
        Assert.True(picture.TranslatePoint(new Point(picture.Bounds.Width, 0), dialog)!.Value.X <= dialog.ClientSize.Width);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Dialogs_ShowTheGuideOverTheWindow()
    {
        var owner = new Window();
        owner.Show();
        var dialogs = new Dialogs { Owner = owner };

        var shown = dialogs.ShowSharingGuideAsync(47880);
        Ui.Flush();
        Assert.IsType<SharingGuideDialog>(Assert.Single(owner.OwnedWindows)).Close();

        await shown;
        owner.Close();
    }
}
