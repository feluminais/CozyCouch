using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "The window cancels monitoring when hidden or closed. The polling task disposes its cancellation source.")]
public partial class PartyWindow : Window
{
    private static readonly TimeSpan DetailsEvery = TimeSpan.FromSeconds(2);
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private PartyBarViewModel? _room;
    private CancellationTokenSource? _monitor;
    private bool _closing;

    public PartyWindow()
    {
        InitializeComponent();
        DialogFrame.Decorate(this);
        Icon = AppIcons.Current();
        _clock.Tick += (_, _) => _room?.RefreshStats();
    }

    private void OnMinimize(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    public void Present(bool activate)
    {
        if (!IsVisible)
        {
            ShowActivated = activate;
            Show();
        }

        if (activate)
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }
    }

    public void CloseWithLibrary()
    {
        if (_closing) return;

        _closing = true;
        Close();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_room is not null) _room.PropertyChanged -= OnRoomChanged;
        _room = DataContext as PartyBarViewModel;
        if (_room is not null) _room.PropertyChanged += OnRoomChanged;
        UpdateMonitoring();
        base.OnDataContextChanged(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty || change.Property == WindowStateProperty)
            UpdateMonitoring();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!_closing && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing = true;
        if (_room is not null) _room.PropertyChanged -= OnRoomChanged;
        _room = null;
        UpdateMonitoring();
        base.OnClosed(e);
    }

    private void OnRoomChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PartyBarViewModel.RoomId))
            UpdateMonitoring();
    }

    private void UpdateMonitoring()
    {
        _monitor?.Cancel();
        _monitor = null;
        _clock.Stop();

        if (!IsVisible || WindowState == WindowState.Minimized || _room is not { RoomId: not null } room)
            return;

        room.RefreshStats();
        _clock.Start();
        _monitor = new CancellationTokenSource();
        _ = MonitorDetailsAsync(room, _monitor);
    }

    private async Task MonitorDetailsAsync(PartyBarViewModel room, CancellationTokenSource source)
    {
        try
        {
            using var timer = new PeriodicTimer(DetailsEvery);
            do
            {
                if (!await room.RefreshDetailsAsync(source.Token))
                    break;
            }
            while (await timer.WaitForNextTickAsync(source.Token));
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            // The room window closed, was minimized, or switched rooms.
        }
        finally
        {
            if (ReferenceEquals(_monitor, source)) _monitor = null;
            source.Dispose();
        }
    }
}
