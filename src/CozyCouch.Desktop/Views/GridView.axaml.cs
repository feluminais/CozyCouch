using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>The Movies and Shows poster grid.</summary>
public partial class GridView : UserControl
{
    // A row of cards: views this far outside the viewport still count as shown (the repeater realizes a little beyond it).
    private const double ViewportSlack = 304;

    // The least the heading keeps beside the filter and sort; with less, they go under it.
    private const double HeadingRoom = 220;

    private TitleGridViewModel? _page;

    public GridView()
    {
        InitializeComponent();

        var factory = new RecyclingElementFactory
        {
            RecyclePool = new RecyclePool(),
            Templates = new Dictionary<string, IDataTemplate>
            {
                [nameof(PosterCard)] = (IDataTemplate)Resources["Card"]!,
                [nameof(CollectionTile)] = (IDataTemplate)Resources["Collection"]!,
            },
        };
        factory.SelectTemplateKey += (_, e) =>
            e.TemplateKey = e.DataContext is CollectionTileViewModel ? nameof(CollectionTile) : nameof(PosterCard);
        Cards.ItemTemplate = factory;

        // The cells follow the poster size, which changes with the Display settings and the window's width.
        if (Cards.Layout is UniformGridLayout layout)
        {
            layout.Bind(UniformGridLayout.MinItemWidthProperty, this.GetResourceObservable("PosterCellWidth"));
            layout.Bind(UniformGridLayout.MinItemHeightProperty, this.GetResourceObservable("PosterCellHeight"));
        }

        // The repeater keeps the cards it scrolled past in a pool, still in the tree, and may keep an early view
        // realized: tell the cards, so they stop asking for posters and let go of their bitmaps until they are
        // shown again.
        Cards.ElementClearing += (_, e) => (e.Element as PosterHost)?.Park();
        Cards.ElementPrepared += (_, e) => (e.Element as PosterHost)?.Unpark();
        AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => SyncViewport());
        Cards.LayoutUpdated += (_, _) => SyncViewport();
        _ = new ScrollMemory(this, Scroller);
        _ = new CardGestures(this, Locate);
        Header.SizeChanged += (_, e) => PlaceHeaderControls(e.NewSize.Width);
        DataContextChanged += (_, _) => Follow(this.IsAttachedToVisualTree() ? DataContext as TitleGridViewModel : null);
        AttachedToVisualTree += (_, _) => Follow(DataContext as TitleGridViewModel);
        DetachedFromVisualTree += (_, _) => Follow(null);
    }

    private void PlaceHeaderControls(double width)
    {
        // Their width in one line, whatever they are wrapped to now.
        var inLine = HeaderControls.Children.Where(c => c.IsVisible).Sum(c => c.DesiredSize.Width);
        var below = width < inLine + HeadingRoom;
        DockPanel.SetDock(HeaderControls, below ? Dock.Bottom : Dock.Right);
        HeadingText.Margin = below ? new Thickness(0, 0, 0, 12) : new Thickness(0, 0, 16, 0);
    }

    private void Follow(TitleGridViewModel? page)
    {
        if (ReferenceEquals(_page, page)) return;

        if (_page is not null) _page.ScrollRequested -= ScrollTo;
        _page = page;
        if (_page is not null) _page.ScrollRequested += ScrollTo;
    }

    // Opening a collection starts at its top; leaving it goes back to where the grid was. The new items are laid out
    // first.
    private void ScrollTo(double offset) => Dispatcher.UIThread.Post(() =>
    {
        UpdateLayout();
        Scroller.Offset = new Vector(0, offset);
    }, DispatcherPriority.Loaded);

    // Where the focus goes after an edit: the card with the key, else the one now at its place. With no card left, the
    // way back out of a collection, else the filter's neighbours.
    private Control? Locate(string? key, int place)
    {
        if (_page is not { } page) return null;
        if (page.Items.Count == 0) return page.IsInCollection ? BackButton : this;

        var at = -1;
        for (var i = 0; i < page.Items.Count && at < 0; i++)
        {
            if (page.Items[i].Key == key) at = i;
        }

        var element = Cards.GetOrCreateElement(at >= 0 ? at : Math.Clamp(place, 0, page.Items.Count - 1));
        UpdateLayout();
        return element;
    }

    // Escape in the filter clears what was typed; with nothing typed it is left for the layers outside.
    private void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None || sender is not TextBox { Text.Length: > 0 } box) return;

        box.Text = "";
        e.Handled = true;
    }

    private void SyncViewport()
    {
        if (Scroller is not { } scroller) return;

        var top = scroller.Offset.Y - ViewportSlack;
        var bottom = scroller.Offset.Y + scroller.Viewport.Height + ViewportSlack;
        foreach (var child in Cards.Children)
        {
            if (child is PosterHost host) host.SetOffScreen(child.Bounds.Bottom < top || child.Bounds.Top > bottom);
        }
    }
}
