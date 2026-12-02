using Avalonia;
using Avalonia.Controls;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>The Movies and Shows poster grid.</summary>
public partial class GridView : UserControl
{
    // The least the heading keeps beside the filter and sort; with less, they go under it.
    private const double HeadingRoom = 220;

    public GridView()
    {
        InitializeComponent();

        _ = new PosterRepeater(this, Cards, Scroller);
        _ = new ScrollMemory(this, Scroller);
        _ = new CardGestures(this, Locate);
        Header.SizeChanged += (_, e) => PlaceHeaderControls(e.NewSize.Width);
    }

    private void PlaceHeaderControls(double width)
    {
        // Their width in one line, whatever they are wrapped to now.
        var inLine = HeaderControls.Children.Where(c => c.IsVisible).Sum(c => c.DesiredSize.Width);
        var below = width < inLine + HeadingRoom;
        DockPanel.SetDock(HeaderControls, below ? Dock.Bottom : Dock.Right);
        HeadingText.Margin = below ? new Thickness(0, 0, 0, 12) : new Thickness(0, 0, 16, 0);
    }

    // Where the focus goes after an edit: the card with the key, else the one now at its place, else this page.
    private Control? Locate(string? key, int place)
    {
        if (DataContext is not TitleGridViewModel page) return null;
        if (page.Items.Count == 0) return this;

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
