using CommunityToolkit.Mvvm.ComponentModel;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;

namespace CozyCouch.Desktop.ViewModels;

public enum WatchlistSort { Added, Name, Year, Rating }

public sealed record WatchlistSortOption(WatchlistSort Sort, string Label);

/// <summary>The Watchlist page: saved movies and shows in one poster grid, read from the database alone.</summary>
public sealed partial class WatchlistViewModel : PageViewModel
{
    private static readonly WatchlistSortOption[] Sorts =
    [
        new(WatchlistSort.Added, "Date added"),
        new(WatchlistSort.Name, "Name"),
        new(WatchlistSort.Year, "Year"),
        new(WatchlistSort.Rating, "Rating"),
    ];

    private readonly IWatchlist _watchlist;
    private readonly ActivityHub _hub;
    private readonly PosterLoader _posters;
    private readonly Action<int> _openTitle;
    private readonly Action<int, TitleKind> _openOnline;
    private readonly BackgroundQuery _query;
    private IReadOnlyList<PosterCardViewModel> _all = [];
    private IReadOnlyDictionary<string, PosterCardViewModel> _known = new Dictionary<string, PosterCardViewModel>();

    public WatchlistViewModel(
        IWatchlist watchlist, ActivityHub hub, PosterLoader posters, Action<int> openTitle, Action<int, TitleKind> openOnline)
        : base("Watchlist")
    {
        _watchlist = watchlist;
        _hub = hub;
        _posters = posters;
        _openTitle = openTitle;
        _openOnline = openOnline;
        _query = new BackgroundQuery(hub, "the watchlist", NoteLoadFailed);
        Filter.Changed += ApplyFilter;
    }

    public FilterBarViewModel Filter { get; } = new(showType: true, showDownloaded: true);

    public IReadOnlyList<WatchlistSortOption> SortOptions => Sorts;

    [ObservableProperty]
    public partial WatchlistSortOption SelectedSort { get; set; } = Sorts[0];

    public BulkObservableCollection<PosterCardViewModel> Items { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty), nameof(EmptyTitle), nameof(EmptyHint), nameof(HasEmptyHint))]
    public partial bool IsLoaded { get; private set; }

    public bool ShowEmpty => IsLoaded && Items.Count == 0;

    public string EmptyTitle => _all.Count > 0 ? "Nothing matches" : "Nothing saved yet";

    public string EmptyHint => _all.Count > 0 ? "" : "Press Ctrl+F, open a title and add it.";

    public bool HasEmptyHint => EmptyHint.Length > 0;

    public override bool RefreshesWhileHidden => false;

    public override void Opened() => _ = RefreshAsync();

    public override Task RefreshAsync()
    {
        var sort = SelectedSort.Sort;
        var known = _known;
        return _query.RunAsync(() => Load(sort, known), data =>
        {
            _known = PosterCards.Index(data.Cards);
            Filter.Offer(data.Options);
            if (!IsLoaded || !PosterCards.SameCards(_all, data.Cards))
            {
                _all = data.Cards;
                ApplyFilter();
            }

            IsLoaded = true;
        });
    }

    partial void OnSelectedSortChanged(WatchlistSortOption value) => _ = RefreshAsync();

    // Thread pool.
    private (IReadOnlyList<PosterCardViewModel> Cards, FilterOptions Options) Load(
        WatchlistSort sort, IReadOnlyDictionary<string, PosterCardViewModel> known)
    {
        var entries = _watchlist.Entries(); // newest first
        var sorted = sort switch
        {
            WatchlistSort.Name => entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            WatchlistSort.Year => entries.OrderByDescending(e => e.Year ?? int.MinValue).ToList(),
            WatchlistSort.Rating => entries.OrderByDescending(e => e.Rating ?? double.MinValue).ToList(),
            _ => entries,
        };
        var cards = PosterCards.Build(sorted, known, entry => PosterCardViewModel.For(entry, _posters, _ => Open(entry), _ => Remove(entry)));
        return (cards, FilterOptions.From(sorted.Select(FilterSubject.Of)));
    }

    private void Open(WatchlistEntry entry)
    {
        if (entry.LibraryTitleId is { } id) _openTitle(id);
        else _openOnline(entry.TmdbId, entry.Kind);
    }

    // The library's change event reloads the page; nothing waits for the write.
    private void Remove(WatchlistEntry entry) => _ = Task.Run(() =>
    {
        try
        {
            _watchlist.Remove(entry.TmdbId, entry.Kind);
        }
        catch (Exception e)
        {
            _hub.Log(ActivityLevel.Error, $"Couldn't remove it from the watchlist: {e.Message}");
        }
    });

    private void ApplyFilter()
    {
        var filter = Filter.Current;
        var shown = _all.Where(c => filter.Matches(c.Subject!)).ToList();
        if (!PosterCards.SameCards(Items, shown)) CollectionUpdate.Apply(Items, shown);
        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyHint));
        OnPropertyChanged(nameof(HasEmptyHint));
    }
}
