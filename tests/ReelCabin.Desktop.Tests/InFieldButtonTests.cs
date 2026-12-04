using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Players;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;
using ReelCabin.Desktop.Views;

namespace ReelCabin.Desktop.Tests;

public sealed class InFieldButtonTests : IDisposable
{
    private readonly ShellStack _stack = new();
    private readonly ActivityHub _hub = new();

    public void Dispose() => _stack.Dispose();

    private (SettingsViewModel, SettingsView, Window) Open()
    {
        var detector = new PlayerDetector(_ => false, () => [], _hub, storeAppInstalled: _ => false, appPaths: _ => []);
        var settings = new SettingsViewModel(_stack.Settings, detector, _hub, () => Task.FromResult<string?>(null), _ => { });
        var view = new SettingsView { DataContext = settings };
        var window = new Window { Width = 900, Height = 700, Content = view };
        window.Show();
        Ui.Flush();
        return (settings, view, window);
    }

    [AvaloniaFact]
    public void AShownKey_StaysShownAndCopyable_AfterTheFieldLosesAndRegainsFocus_AndItsToggleReadsHide()
    {
        var (settings, view, window) = Open();
        try
        {
            var box = view.FindControl<TextBox>("KeyBox")!;
            settings.TmdbKey = "not-a-real-key";
            var show = box.GetVisualDescendants().OfType<ToggleButton>().Single();
            Assert.Equal("Show", show.Content);
            box.Focus();
            show.Focus(); // pressing Show takes focus from the field
            show.IsChecked = true;
            Ui.Flush();
            box.Focus();
            show.Focus();
            box.Focus();
            Ui.Flush();

            Assert.True(settings.ShowKey);
            Assert.Equal("Hide", show.Content);
            Assert.Equal(default, box.PasswordChar);
            box.SelectAll();
            Assert.True(box.CanCopy);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void EveryButtonInsideAField_FillsInsideTheFieldsBorder_WithSmallerCorners()
    {
        var (_, view, window) = Open();
        try
        {
            var fields = view.GetVisualDescendants().OfType<TextBox>().Where(b => b.InnerRightContent != null).ToList();
            Assert.NotEmpty(fields);
            foreach (var field in fields)
            {
                var buttons = field.GetVisualDescendants().OfType<Button>().Cast<TemplatedControl>()
                    .Concat(field.GetVisualDescendants().OfType<ToggleButton>())
                    .Where(b => b.Classes.Contains("inField") && b.IsEffectivelyVisible).ToList();
                foreach (var button in buttons)
                {
                    var origin = button.TranslatePoint(new Point(0, 0), field)!.Value;
                    var rect = new Rect(origin, button.Bounds.Size);
                    var border = field.BorderThickness;
                    Assert.True(rect.Top >= border.Top + 2, $"{field.Name}: fill top at {rect.Top}");
                    Assert.True(rect.Bottom <= field.Bounds.Height - border.Bottom - 2, $"{field.Name}: fill bottom at {rect.Bottom} of {field.Bounds.Height}");
                    Assert.True(rect.Right <= field.Bounds.Width - border.Right - 2, $"{field.Name}: fill right at {rect.Right} of {field.Bounds.Width}");
                    Assert.InRange(button.CornerRadius.TopLeft, 0.5, field.CornerRadius.TopLeft - 1);
                }
            }
        }
        finally
        {
            window.Close();
        }
    }
}
