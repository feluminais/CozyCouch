using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

public partial class TitleView : UserControl
{
    private TitleViewModel? _page;

    public TitleView()
    {
        InitializeComponent();
        List.AddHandler(ContextRequestedEvent, OnEpisodeContextRequested, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => Listen(DataContext as TitleViewModel);
        DetachedFromVisualTree += (_, _) => Listen(null);
        AttachedToVisualTree += (_, _) => Listen(DataContext as TitleViewModel);
    }

    // Fills the menu of the episode row under the pointer. A row with nothing to offer opens none; a text box in the
    // row keeps its own menu.
    private void OnEpisodeContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Control source || source.FindAncestorOfType<TextBox>(includeSelf: true) is not null
            || source.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("episodeRow")) is not { } row
            || row.ContextMenu is not { } menu) return;

        var entries = row.DataContext is EpisodeItem { HasLabel: true, IsEditing: false } episode
            ? _page?.Graph?.RatingMenu(episode.SeasonNumber, episode.Number) ?? []
            : [];
        if (entries.Count == 0) e.Handled = true;
        else menu.ItemsSource = MenuViews.Items(entries);
    }

    private void Listen(TitleViewModel? page)
    {
        if (ReferenceEquals(page, _page)) return;

        if (_page is not null) _page.ScrollRequested -= OnScrollRequested;
        _page = page;
        if (_page is not null) _page.ScrollRequested += OnScrollRequested;
    }

    // The viewer pressed an episode in the graph: its season is listed now, so bring its row into view.
    private void OnScrollRequested(EpisodeItem episode)
    {
        var at = _page?.Rows.IndexOf(episode) ?? -1;
        if (at >= 0) List.ScrollIntoView(at);
    }
}
