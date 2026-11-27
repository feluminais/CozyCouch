using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>The Movies and Shows poster grid.</summary>
public partial class GridView : UserControl
{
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

        _ = new PosterRepeater(this, Cards, Scroller);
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
}
