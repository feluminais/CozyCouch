using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

/// <summary>
/// The guide as a window of its own: it opens in the middle of the app, can be moved and resized, and leaves the app usable
/// beside it.
/// </summary>
public partial class GuideWindow : Window
{
    private const double Edge = 40;
    private bool _placed;
    private GuideViewModel? _guide;

    public GuideWindow()
    {
        InitializeComponent();
        DialogFrame.Decorate(this);
    }

    /// <summary>The size it opens at: the sidebar and a column of prose, no larger than <paramref name="app"/> has room for.</summary>
    public void FitInto(Window app)
    {
        Width = Math.Max(MinWidth, Math.Min(Size("GuideWidth", 780), app.ClientSize.Width - Edge));
        Height = Math.Max(MinHeight, Math.Min(Size("GuideHeight", 590), app.ClientSize.Height - Edge));
    }

    private double Size(string key, double fallback) => this.TryFindResource(key, out var found) && found is double size ? size : fallback;

    public void TakeFocus() => Guide.TakeFocus();

    /// <summary>
    /// Keeps the window in front of the app's while the guide is pinned, and lets the app come in front of it when not.
    /// Again after each show: showing makes the window the app's on screen.
    /// </summary>
    public void ApplyPin() => SetSystemOwner(_guide is { IsPinned: true } ? Owner : null);

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_guide is not null) _guide.PropertyChanged -= OnGuideChanged;
        _guide = DataContext as GuideViewModel;
        if (_guide is not null) _guide.PropertyChanged += OnGuideChanged;
        base.OnDataContextChanged(e);
    }

    private void OnGuideChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GuideViewModel.IsPinned) && IsVisible) ApplyPin();
    }

    // The guide outlives its windows: a new one opens each time.
    protected override void OnClosed(EventArgs e)
    {
        if (_guide is not null) _guide.PropertyChanged -= OnGuideChanged;
        _guide = null;
        base.OnClosed(e);
    }

    // Windows keeps an owned window above its owner. Avalonia can't change the owner of a window on screen, so change
    // the system's owner and leave Avalonia's: the guide still closes with the app.
    private void SetSystemOwner(WindowBase? owner)
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } own) return;

        var ownerHandle = owner?.TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle ? handle.Handle : IntPtr.Zero;
        SetWindowLongPtr(own.Handle, OwnerIndex, ownerHandle);
    }

    private const int OwnerIndex = -8; // GWLP_HWNDPARENT

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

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
