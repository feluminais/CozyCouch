using Avalonia;
using Avalonia.Controls;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>
/// The guide as a window of its own: it opens in the middle of the app, can be moved and resized, and leaves the app usable
/// beside it.
/// </summary>
public partial class GuideWindow : Window
{
    private const double Edge = 40;
    private bool _placed;

    public GuideWindow()
    {
        InitializeComponent();
        DialogFrame.Apply(this, "Guide");
    }

    /// <summary>The size it opens at: the sidebar and a column of prose, no larger than <paramref name="app"/> has room for.</summary>
    public void FitInto(Window app)
    {
        Width = Math.Max(MinWidth, Math.Min(Size("GuideWidth", 780), app.ClientSize.Width - Edge));
        Height = Math.Max(MinHeight, Math.Min(Size("GuideHeight", 590), app.ClientSize.Height - Edge));
    }

    private double Size(string key, double fallback) => this.TryFindResource(key, out var found) && found is double size ? size : fallback;

    public void TakeFocus() => Guide.TakeFocus();

    // The first time only, so a window that was moved stays where it was put. By hand: the system's centring was off to
    // one side of the app on a scaled display.
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_placed || Owner is not Window app) return;

        _placed = true;
        var middle = app.PointToScreen(new Point(app.ClientSize.Width / 2, app.ClientSize.Height / 2));
        var size = PixelSize.FromSize(ClientSize, RenderScaling);
        Position = new PixelPoint(middle.X - size.Width / 2, middle.Y - size.Height / 2);
    }

    // Closed by the viewer, not along with the app.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || e.CloseReason != WindowCloseReason.WindowClosing) return;
        if (DataContext is GuideViewModel { IsOpen: true } guide) guide.CloseCommand.Execute(null);
    }
}
