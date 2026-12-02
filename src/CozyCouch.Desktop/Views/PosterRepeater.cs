using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace CozyCouch.Desktop.Views;

/// <summary>
/// What every grid of poster tiles does with its repeater: the cells follow the poster size, and tiles out of view stop
/// asking for posters and let go of their bitmaps until they are shown again.
/// </summary>
internal sealed class PosterRepeater
{
    // A row of cards: views this far outside the viewport still count as shown (the repeater realizes a little beyond it).
    private const double ViewportSlack = 304;

    private readonly ItemsRepeater _tiles;
    private readonly ScrollViewer _scroller;

    public PosterRepeater(Control view, ItemsRepeater tiles, ScrollViewer scroller)
    {
        _tiles = tiles;
        _scroller = scroller;

        // The cells follow the poster size, which changes with the Display settings and the window's width.
        if (tiles.Layout is UniformGridLayout layout)
        {
            layout.Bind(UniformGridLayout.MinItemWidthProperty, view.GetResourceObservable("PosterCellWidth"));
            layout.Bind(UniformGridLayout.MinItemHeightProperty, view.GetResourceObservable("PosterCellHeight"));
        }

        // The repeater keeps the cards it scrolled past in a pool, still in the tree, and may keep an early view
        // realized: they are told.
        tiles.ElementClearing += (_, e) => (e.Element as PosterHost)?.Park();
        tiles.ElementPrepared += (_, e) => (e.Element as PosterHost)?.Unpark();
        view.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => SyncViewport());
        tiles.LayoutUpdated += (_, _) => SyncViewport();
    }

    private void SyncViewport()
    {
        // A repeater under other content in the scroller starts lower than the scroller's own top.
        var start = _scroller.Content is Visual content && !ReferenceEquals(content, _tiles)
            ? _tiles.TranslatePoint(default, content)?.Y ?? 0
            : 0;
        var top = _scroller.Offset.Y - start - ViewportSlack;
        var bottom = _scroller.Offset.Y - start + _scroller.Viewport.Height + ViewportSlack;
        foreach (var child in _tiles.Children)
        {
            if (child is PosterHost host) host.SetOffScreen(child.Bounds.Bottom < top || child.Bounds.Top > bottom);
        }
    }
}
