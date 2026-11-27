using Avalonia.Controls;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>The full list behind a Home row.</summary>
public partial class ListView : UserControl
{
    public ListView()
    {
        InitializeComponent();
        _ = new ScrollMemory(this, Scroller);
        _ = new CardGestures(this, Locate);
    }

    // Where the focus goes after an edit: the row with the key, else the one now at its place.
    private Control? Locate(string? key, int place)
    {
        if (DataContext is not ListViewModel { Items.Count: > 0 } page) return this;

        var at = -1;
        for (var i = 0; i < page.Items.Count && at < 0; i++)
        {
            if (page.Items[i].Key == key) at = i;
        }

        if (at < 0) at = Math.Clamp(place, 0, page.Items.Count - 1);
        Rows.ScrollIntoView(at);
        UpdateLayout();
        return Rows.ContainerFromIndex(at);
    }
}
