using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReelCabin.Desktop.ViewModels;
using ReelCabin.Desktop.Views;

namespace ReelCabin.Desktop.Controls;

/// <summary>Where a drag would land.</summary>
/// <param name="Mark">What to draw there, in the view's coordinates: a bar between two cards, or the outline of a target.</param>
/// <param name="Outline">The mark goes around a target; else it is a bar.</param>
/// <param name="Drop">What letting go there does.</param>
public sealed record DropPlace(Rect Mark, bool Outline, Action Drop);

/// <summary>
/// Dragging poster cards and collection tiles with the mouse or a pen: a press on one, then a move, carries it. A
/// label follows the pointer, a mark shows where it would land, and letting go drops it there. Escape, or letting go
/// where there is no place, leaves everything as it was. Near the top or bottom of the scroller the page scrolls.
/// <para>The view says what a press carries and where a point lands; this class owns the gesture and what is drawn.</para>
/// </summary>
public sealed class CardDrag
{
    // How far the pointer moves before a press becomes a drag. A click-and-hold selects only while it stays inside 4.
    private const double StartSlop = 6;
    private const double ScrollEdge = 48;
    private const double ScrollStep = 14;

    private readonly Control _view;
    private readonly Func<PosterItemViewModel, IReadOnlyList<PosterItemViewModel>> _carried;
    private readonly Func<Point, IReadOnlyList<PosterItemViewModel>, DropPlace?> _placeAt;
    private readonly ScrollViewer? _scroller;
    private readonly DispatcherTimer _scroll;
    private PosterItemViewModel? _pressed;
    private Point _pressedAt;
    private Point _at;
    private IPointer? _pointer;
    private IReadOnlyList<PosterItemViewModel>? _carrying;
    private DropPlace? _place;
    private Border? _mark;
    private Border? _label;

    /// <param name="view">The page's view.</param>
    /// <param name="carried">What a drag that starts on this item carries; nothing when it can't be dragged now.</param>
    /// <param name="placeAt">Where the carried items would land at this point of the view; null where there is no place.</param>
    /// <param name="scroller">The scroller to move when the pointer is near its top or bottom.</param>
    public CardDrag(
        Control view, Func<PosterItemViewModel, IReadOnlyList<PosterItemViewModel>> carried,
        Func<Point, IReadOnlyList<PosterItemViewModel>, DropPlace?> placeAt, ScrollViewer? scroller = null)
    {
        _view = view;
        _carried = carried;
        _placeAt = placeAt;
        _scroller = scroller;
        _scroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _scroll.Tick += (_, _) => ScrollNearEdge();

        // Tunnel: a card is a button, which handles the press and the release itself.
        view.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        view.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        view.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        view.AddHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        view.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        view.DetachedFromVisualTree += (_, _) => End();
    }

    public bool IsDragging => _carrying is not null;

    /// <summary>Raised when a drag starts, with what it carries: the view shows its drop targets.</summary>
    public event Action<IReadOnlyList<PosterItemViewModel>>? Started;

    /// <summary>Raised when the drag is over, dropped or not.</summary>
    public event Action? Ended;

    /// <summary>
    /// Where a point lands among the cards of a repeater: the index to insert at, and the bar that shows it, in the
    /// view's coordinates. The nearest card decides, and the half of it the point is in says before or after.
    /// </summary>
    public static (int Index, Rect Mark)? InsertionAt(ItemsRepeater repeater, Control view, Point at)
    {
        (int Index, Rect Bounds, Thickness Margin)? best = null;
        var bestDistance = double.MaxValue;
        foreach (var child in repeater.Children)
        {
            var index = repeater.GetElementIndex(child);
            if (index < 0 || !child.IsVisible || child.TranslatePoint(default, view) is not { } origin) continue;

            // The card without the space kept around it.
            var bounds = new Rect(origin, child.Bounds.Size).Deflate(child.Margin);
            // The row first: a card in another row is never nearer than one in the pointer's row.
            var dx = Math.Max(0, Math.Max(bounds.Left - at.X, at.X - bounds.Right));
            var dy = Math.Max(0, Math.Max(bounds.Top - at.Y, at.Y - bounds.Bottom));
            var distance = (dy * 10_000) + dx;
            if (distance < bestDistance) (best, bestDistance) = ((index, bounds, child.Margin), distance);
        }

        if (best is not var (found, rect, margin)) return null;

        // The bar goes in the middle of the gap between two cards.
        var before = at.X < rect.Center.X;
        var gap = (margin.Left + margin.Right) / 2;
        var x = before ? rect.Left - gap : rect.Right + gap;
        return (before ? found : found + 1, new Rect(x - 2, rect.Top, 4, rect.Height));
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        End();
        _pressed = null;
        if (e.Pointer.Type == PointerType.Touch || e.KeyModifiers != KeyModifiers.None) return; // a finger scrolls the page
        if (!e.GetCurrentPoint(_view).Properties.IsLeftButtonPressed) return;
        if ((e.Source as Visual)?.FindAncestorOfType<PosterHost>(includeSelf: true)?.DataContext is not PosterItemViewModel item) return;

        _pressed = item;
        _pressedAt = e.GetPosition(_view);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        _at = e.GetPosition(_view);
        if (_carrying is null)
        {
            if (_pressed is not { } pressed) return;

            var moved = _at - _pressedAt;
            if (Math.Abs(moved.X) <= StartSlop && Math.Abs(moved.Y) <= StartSlop) return;

            _pressed = null;
            if (!e.GetCurrentPoint(_view).Properties.IsLeftButtonPressed) return;

            var carried = _carried(pressed);
            if (carried.Count == 0) return;

            Start(carried, e.Pointer);
        }

        Follow();
        e.Handled = true;
    }

    private void Start(IReadOnlyList<PosterItemViewModel> carried, IPointer pointer)
    {
        _carrying = carried;
        _pointer = pointer;
        // The card's button loses the pointer, so the release is no click.
        pointer.Capture(_view);
        _view.Cursor = new Cursor(StandardCursorType.DragMove);
        if (OverlayLayer.GetOverlayLayer(_view) is { } layer)
        {
            _mark = new Border { IsHitTestVisible = false, IsVisible = false, CornerRadius = new CornerRadius(2) };
            _label = new Border
            {
                IsHitTestVisible = false,
                Padding = new Thickness(10, 5),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = carried.Count == 1 ? carried[0].Name : Plural.Of(carried.Count, "title"),
                    MaxWidth = 260,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            _label[!Border.BackgroundProperty] = _view.GetResourceObservable("PanelBrush").ToBinding();
            _label[!Border.BorderBrushProperty] = _view.GetResourceObservable("AccentBrush").ToBinding();
            layer.Children.Add(_mark);
            layer.Children.Add(_label);
        }

        _scroll.Start();
        Started?.Invoke(carried);
    }

    // The label by the pointer, and the mark where the items would land.
    private void Follow()
    {
        if (_carrying is not { } carrying) return;

        _place = _placeAt(_at, carrying);
        if (OverlayLayer.GetOverlayLayer(_view) is not { } layer) return;

        if (_label is not null && _view.TranslatePoint(_at, layer) is { } at)
        {
            Canvas.SetLeft(_label, at.X + 14);
            Canvas.SetTop(_label, at.Y + 14);
        }

        if (_mark is null) return;

        _mark.IsVisible = _place is not null;
        if (_place is not { } place || _view.TranslatePoint(place.Mark.TopLeft, layer) is not { } origin) return;

        Canvas.SetLeft(_mark, origin.X);
        Canvas.SetTop(_mark, origin.Y);
        _mark.Width = place.Mark.Width;
        _mark.Height = place.Mark.Height;
        _mark.BorderThickness = new Thickness(place.Outline ? 2 : 0);
        _mark.CornerRadius = new CornerRadius(place.Outline ? 6 : 2);
        // The brushes are per theme, so the lookup names the view's.
        var accent = _view.TryFindResource("AccentBrush", _view.ActualThemeVariant, out var found) ? found as IBrush : null;
        _mark.BorderBrush = accent;
        _mark.Background = place.Outline ? null : accent;
    }

    private void ScrollNearEdge()
    {
        if (_carrying is null || _scroller is not { } scroller || _view.TranslatePoint(_at, scroller) is not { } at) return;

        var step = at.Y < ScrollEdge ? -ScrollStep : at.Y > scroller.Bounds.Height - ScrollEdge ? ScrollStep : 0;
        if (step == 0 || at.X < 0 || at.X > scroller.Bounds.Width) return;

        var offset = Math.Clamp(scroller.Offset.Y + step, 0, Math.Max(0, scroller.Extent.Height - scroller.Viewport.Height));
        if (offset == scroller.Offset.Y) return;

        scroller.Offset = new Vector(scroller.Offset.X, offset);
        _view.UpdateLayout();
        Follow();
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        _pressed = null;
        if (_carrying is null) return;

        _at = e.GetPosition(_view);
        Follow();
        var place = _place;
        End();
        e.Handled = true;
        place?.Drop();
    }

    private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        // The card's button losing the pointer to this view is the start of the drag, not its end.
        if (ReferenceEquals(e.Source, _view)) End();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_carrying is null || e.Key != Key.Escape) return;

        End();
        e.Handled = true;
    }

    private void End()
    {
        _pressed = null;
        if (_carrying is null) return;

        _carrying = null;
        _place = null;
        _scroll.Stop();
        _view.Cursor = null;
        if (OverlayLayer.GetOverlayLayer(_view) is { } layer)
        {
            if (_mark is not null) layer.Children.Remove(_mark);
            if (_label is not null) layer.Children.Remove(_label);
        }

        _mark = null;
        _label = null;
        var pointer = _pointer;
        _pointer = null;
        if (ReferenceEquals(pointer?.Captured, _view)) pointer!.Capture(null);
        Ended?.Invoke();
    }
}
