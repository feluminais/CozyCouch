using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

public partial class HomeView : UserControl
{
    private const double WheelStep = 120;
    private const double Edge = 1;

    public HomeView()
    {
        InitializeComponent();
        // Tunnel, so the row sees the wheel before the page's own scroll viewer does.
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        _ = new CardGestures(this, Locate);
        AttachedToVisualTree += (_, _) => WatchRooms(DataContext as HomeViewModel);
        DetachedFromVisualTree += (_, _) => WatchRooms(null);
        DataContextChanged += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is not null) WatchRooms(DataContext as HomeViewModel);
        };
    }

    private HomeViewModel? _home;

    private void WatchRooms(HomeViewModel? home)
    {
        if (_home is not null) _home.RoomsChanging -= KeepRoomFocus;
        _home = home;
        if (home is not null) home.RoomsChanging += KeepRoomFocus;
    }

    private void KeepRoomFocus()
    {
        var top = TopLevel.GetTopLevel(this);
        var focus = top?.FocusManager;
        if (_home is not { } home || focus?.GetFocusedElement() is not Button button) return;
        var row = button.DataContext as PartyRow;
        if (row is null && button != RetryRooms) return;
        var place = row is null ? 0 : home.Parties.IndexOf(row);

        Dispatcher.UIThread.Post(() =>
        {
            if (_home != home || !IsEffectivelyVisible || !IsEffectivelyEnabled) return;
            var current = focus.GetFocusedElement();
            if (current is not null && current != button) return;
            if (current == button && button.IsEffectivelyVisible && (row is null || button.DataContext == row)) return;
            if (home.HasParties)
            {
                var index = row is null ? -1 : home.Parties.IndexOf(row);
                if (index < 0) index = Math.Clamp(place, 0, home.Parties.Count - 1);
                Rooms.ScrollIntoView(index);
                Rooms.UpdateLayout();
                if (FocusTargets.First(Rooms.ContainerFromIndex(index))?.Focus() == true) return;
            }

            (FocusTargets.First(this) ?? FocusTargets.First(top))?.Focus();
        }, DispatcherPriority.Loaded);
    }

    // Where the focus goes after an edit: the card with the key, else the one at its place in a row, else the page.
    private Control? Locate(string? key, int place)
    {
        var cards = this.GetVisualDescendants().OfType<PosterCard>().Where(c => c.IsEffectivelyVisible).ToList();
        return cards.FirstOrDefault(c => (c.DataContext as PosterCardViewModel)?.Key == key)
               ?? (Control?)cards.ElementAtOrDefault(Math.Clamp(place, 0, Math.Max(0, cards.Count - 1)))
               ?? this;
    }

    // The wheel scrolls the page; a row only takes over once the page has run out of room below,
    // so the row reads as the page's last stretch of scrolling, just sideways.
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Delta.Y == 0) return;
        if ((e.Source as Visual)?.FindAncestorOfType<ScrollViewer>(includeSelf: true) is not { } row || !row.Classes.Contains("row")) return;

        var rowMax = row.Extent.Width - row.Viewport.Width;
        var pageMax = Page.Extent.Height - Page.Viewport.Height;
        if (!RowTakesWheel(e.Delta.Y, row.Offset.X, rowMax, Page.Offset.Y, pageMax)) return;

        row.Offset = row.Offset.WithX(Math.Clamp(row.Offset.X - e.Delta.Y * WheelStep, 0, rowMax));
        e.Handled = true;
    }

    // Down: the row scrolls only with the page at its bottom and the row not yet at its end.
    // Up: a row that was scrolled sideways comes back to its start first; from there the page scrolls up.
    public static bool RowTakesWheel(double deltaY, double rowX, double rowMax, double pageY, double pageMax)
    {
        if (rowMax <= Edge) return false;
        if (deltaY > 0) return rowX > Edge;
        return pageMax - pageY <= Edge && rowX < rowMax - Edge;
    }
}
