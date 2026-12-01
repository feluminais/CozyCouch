using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>The full lists the Home rows open.</summary>
public enum ListKind { ContinueWatching, RecentlyAdded }

/// <summary>
/// The list behind a Home row's arrow: every in-progress item, or the whole library newest first. Rows are virtualized,
/// so a library of thousands costs one screenful of controls.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "Closed disposes the feed.")]
public sealed partial class ListViewModel : PageViewModel, IServerPage, ICardPage, ISelectionPage
{
    private readonly ListKind _kind;
    private readonly ILibrary _library;
    private readonly PosterLoader _posters;
    private readonly PageActions _actions;
    private readonly BackgroundQuery _query;
    private readonly ActivityHub _hub;
    private readonly CardMenu? _menu;
    private readonly RatingSwitches? _ratings;
    private IReadOnlyDictionary<string, PosterCardViewModel> _known = new Dictionary<string, PosterCardViewModel>();
    private StatusFeed? _feed;

    public ListViewModel(
        ListKind kind, ILibrary library, ActivityHub hub, PosterLoader posters, PageActions actions,
        AppCapabilities? capabilities = null, CardMenu? menu = null, RatingSwitches? ratings = null)
        : base(kind == ListKind.ContinueWatching ? "Continue watching" : "Recently added")
    {
        _kind = kind;
        _library = library;
        _posters = posters;
        _actions = actions;
        _hub = hub;
        _menu = menu;
        _ratings = ratings;
        _query = new BackgroundQuery(hub, Title, NoteLoadFailed, capabilities);
        Selection = new CardSelection(
            () => Items, (capabilities ?? AppCapabilities.Local).CanEditLibrary, cards => _menu?.ForSelection(cards, this) ?? []);
    }

    public ListKind Kind => _kind;

    public CardSelection Selection { get; }

    public event Action<string?, int>? FocusRequested;

    public string EmptyText => _kind == ListKind.ContinueWatching ? "Nothing in progress" : BusyTitle ?? "Nothing added yet";

    /// <summary>"Titles appear as they're found." under <see cref="EmptyText"/> while the library is filling; empty otherwise.</summary>
    public string EmptyHint => BusyTitle is null ? "" : LibraryBusy.Line;

    public bool HasEmptyHint => EmptyHint.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyText), nameof(EmptyHint), nameof(HasEmptyHint))]
    private partial string? BusyTitle { get; set; }

    /// <summary>The rows. A refresh that adds or removes a few changes the list row by row, so the focused row stays.</summary>
    public BulkObservableCollection<PosterCardViewModel> Items { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    public partial bool IsLoaded { get; private set; }

    public bool ShowEmpty => IsLoaded && Items.Count == 0;

    // The shell opens a list (and brings one back from the back stack) through RefreshAsync.
    public override Task RefreshAsync()
    {
        FollowScans();
        var known = _known;
        return _query.RunAsync(() => Load(known), cards =>
        {
            if (!PosterCards.SameCards(Items, cards))
            {
                CollectionUpdate.Apply(Items, cards);
                Selection.Sync();
                OnPropertyChanged(nameof(ShowEmpty));
            }

            _known = PosterCards.Index(cards);
            IsLoaded = true;
        });
    }

    public async Task AfterEditAsync(IReadOnlyList<PosterItemViewModel> items)
    {
        var from = items.Count > 0 ? items[0] : null;
        var place = from is PosterCardViewModel card ? Items.IndexOf(card) : 0;
        Selection.Clear();
        await RefreshAsync();
        FocusRequested?.Invoke(from?.Key, place);
    }

    // A new list is made for each visit, and the hub lives as long as the app: leaving lets go of it.
    public override void Closed()
    {
        Selection.Clear();
        _feed?.Dispose();
        _feed = null;
    }

    // A scan only ever adds to the newest-first list; nothing it finds is in progress yet.
    private void FollowScans()
    {
        if (_kind != ListKind.RecentlyAdded || _feed is not null) return;
        BusyTitle = LibraryBusy.Title(_hub.Current);
        _feed = new StatusFeed(_hub, status => BusyTitle = LibraryBusy.Title(status));
    }

    // Thread pool. int.MaxValue asks for everything.
    private IReadOnlyList<PosterCardViewModel> Load(IReadOnlyDictionary<string, PosterCardViewModel> known)
    {
        var visible = _ratings?.Current ?? RatingVisibility.All;
        return _kind == ListKind.ContinueWatching
            ? PosterCards.Build(_library.ContinueWatching(int.MaxValue), known,
                item => WithMenu(PosterCardViewModel.For(item, _posters, card => _actions.PlayFile(card.FileId!.Value),
                        card => PosterCards.Dismiss(_library, _hub, card.TitleId), card => _actions.OpenTitle(card.TitleId))
                    .Limit(visible, RatingPlace.ContinueWatching)))
            : PosterCards.Build(_library.RecentlyAdded(int.MaxValue), known,
                card => WithMenu(PosterCardViewModel.For(card, _posters, c => _actions.OpenTitle(c.TitleId), withDate: true,
                        waiting: _hub.Current.IdentificationPause)
                    .Limit(visible, RatingPlace.RecentlyAdded)));
    }

    // Inside a selection of several, the menu acts on all of them.
    private PosterCardViewModel WithMenu(PosterCardViewModel card)
    {
        if (_menu is { } menu)
        {
            card.Menu = () => Selection.Count > 1 && Selection.Contains(card)
                ? menu.ForSelection(Selection.Selected(), this)
                : menu.ForCard(card, this);
        }

        return card;
    }
}

/// <summary>A sort the grid offers.</summary>
public sealed record SortOption(TitleSort Sort, string Label);

/// <summary>
/// The Movies or Shows page: a poster grid with a sort, a text filter and a "Show hidden" switch. The library sorts
/// and hides; the text filter runs in memory on the loaded titles, so typing never queries the database.
/// <para>
/// Collections come first, as folder tiles, one for each that holds a title of this page's kind; a title in a
/// collection shows inside it, not beside it. Opening one shows all its titles, movies and shows, and Back returns.
/// The text filter still finds titles inside collections.
/// </para>
/// </summary>
public sealed partial class TitleGridViewModel : PageViewModel, IServerPage, ICardPage, ISelectionPage
{
    private static readonly SortOption[] Sorts =
    [
        new SortOption(TitleSort.Name, "Name"),
        new SortOption(TitleSort.Year, "Year"),
        new SortOption(TitleSort.DateAdded, "Date added"),
    ];

    private readonly TitleKind _kind;
    private readonly ILibrary _library;
    private readonly ActivityHub _hub;
    private readonly PosterLoader _posters;
    private readonly PageActions _actions;
    private readonly BackgroundQuery _query;
    private readonly AppCapabilities _capabilities;
    private readonly CardMenu? _menu;
    private readonly RatingSwitches? _ratings;
    private IReadOnlyList<PosterCardViewModel> _all = [];
    private IReadOnlyList<Folder> _folders = [];
    private IReadOnlyDictionary<string, PosterCardViewModel> _known = new Dictionary<string, PosterCardViewModel>();
    private IReadOnlyDictionary<int, CollectionTileViewModel> _tiles = new Dictionary<int, CollectionTileViewModel>();
    private int? _openId;
    private string _filterOutside = ""; // what the grid had when a collection was opened, put back on leaving it
    private double _scrollOutside;

    public TitleGridViewModel(
        TitleKind kind, ILibrary library, ActivityHub hub, PosterLoader posters, PageActions actions,
        AppCapabilities? capabilities = null, CardMenu? menu = null, RatingSwitches? ratings = null)
        : base(kind == TitleKind.Movie ? "Movies" : "Shows")
    {
        _kind = kind;
        _library = library;
        _hub = hub;
        _posters = posters;
        _actions = actions;
        _capabilities = capabilities ?? AppCapabilities.Local;
        _menu = menu;
        _ratings = ratings;
        Filter.Changed += ApplyFilter;
        Selection = new CardSelection(
            () => Items.OfType<PosterCardViewModel>(), _capabilities.CanEditLibrary, cards => _menu?.ForSelection(cards, this) ?? []);
        _query = new BackgroundQuery(hub, Title, NoteLoadFailed, _capabilities);
        BusyTitle = LibraryBusy.Title(hub.Current);
        _ = new StatusFeed(hub, status => BusyTitle = LibraryBusy.Title(status));
    }

    public IReadOnlyList<SortOption> SortOptions => Sorts;

    /// <summary>Hidden titles never leave the owner's PC, so a viewer has nothing to switch on.</summary>
    public bool CanShowHidden => _capabilities.CanEditLibrary;

    public CardSelection Selection { get; }

    [ObservableProperty]
    public partial SortOption SelectedSort { get; set; } = Sorts[0];

    /// <summary>The filter box and the Filters panel.</summary>
    public FilterBarViewModel Filter { get; } = new(showUnwatched: true);

    /// <summary>What the filter box holds.</summary>
    public string FilterText
    {
        get => Filter.Text ?? "";
        set => Filter.Text = value;
    }

    /// <summary>Also list the titles the user hid; they are drawn faded.</summary>
    [ObservableProperty]
    public partial bool ShowHidden { get; set; }

    /// <summary>
    /// What the grid shows: collection tiles, then title cards; or the titles of the open collection; or what matches
    /// the filter. A refresh that adds or removes a few changes the list item by item, so the focused one stays;
    /// another sort or a typed filter replaces it in one change.
    /// </summary>
    public BulkObservableCollection<PosterItemViewModel> Items { get; } = new();

    /// <summary>The name of the open collection; null on the grid itself.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInCollection), nameof(Heading))]
    public partial string? CollectionName { get; private set; }

    public bool IsInCollection => CollectionName is not null;

    /// <summary>The page's heading: the open collection's name, else the page's own.</summary>
    public string Heading => CollectionName ?? Title;

    /// <summary>The open collection can be renamed and deleted from here.</summary>
    public bool CanEditCollection => _menu is not null && _capabilities.CanEditLibrary;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty), nameof(EmptyTitle), nameof(EmptyHint), nameof(HasEmptyHint))]
    public partial bool IsLoaded { get; private set; }

    public bool ShowEmpty => IsLoaded && Items.Count == 0;

    // Something is there, so an empty grid means the filter matched none of it.
    private bool HasContent => _all.Count > 0 || _openId is not null;

    public string EmptyTitle => HasContent ? "Nothing matches"
        : BusyTitle ?? (_kind == TitleKind.Movie ? "No movies yet" : "No shows yet");

    public string EmptyHint => HasContent ? ""
        : BusyTitle is not null ? LibraryBusy.Line
        : !_capabilities.ManagesFolders ? ""
        : _kind == TitleKind.Movie ? "Add a folder that has movies." : "Add a folder that has shows.";

    public bool HasEmptyHint => EmptyHint.Length > 0;

    /// <summary>"Scanning folders…" or "Identifying 3 files…" while the library is filling; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyTitle), nameof(EmptyHint), nameof(HasEmptyHint))]
    private partial string? BusyTitle { get; set; }

    public override bool RefreshesWhileHidden => false;

    public event Action<string?, int>? FocusRequested;

    /// <summary>Raised to scroll the grid: to the top on opening a collection, back to where it was on leaving.</summary>
    public event Action<double>? ScrollRequested;

    public override void Opened() => _ = RefreshAsync();

    public override void Closed() => Selection.Clear();

    public override Task RefreshAsync()
    {
        var sort = SelectedSort.Sort;
        var includeHidden = ShowHidden;
        var known = _known;
        var tiles = _tiles;
        return _query.RunAsync(() => Load(sort, includeHidden, known, tiles), data =>
        {
            _known = PosterCards.Index(data.Folders.SelectMany(f => f.Titles).Concat(data.Titles));
            _tiles = data.Folders.ToDictionary(f => f.Tile.Id, f => f.Tile);
            Filter.Offer(data.Options);
            if (!IsLoaded || !Same(data))
            {
                _all = data.Titles;
                _folders = data.Folders;
                FollowOpenCollection();
                ApplyFilter();
            }

            IsLoaded = true;
        });
    }

    public async Task AfterEditAsync(IReadOnlyList<PosterItemViewModel> items)
    {
        var from = items.Count > 0 ? items[0] : null;
        var place = from is null ? 0 : Items.IndexOf(from);
        Selection.Clear();
        await RefreshAsync();
        FocusRequested?.Invoke(from?.Key, place);
    }

    /// <summary>Shows the titles of a collection in place of the grid.</summary>
    public void OpenCollection(int id)
    {
        if (_folders.FirstOrDefault(f => f.Tile.Id == id) is not { } folder) return;

        Selection.Clear();
        if (_openId is null)
        {
            _filterOutside = FilterText;
            _scrollOutside = ScrollOffset;
        }

        _openId = id;
        CollectionName = folder.Tile.Name;
        ShowAnew("");
        Scroll(0);
        FocusRequested?.Invoke(null, 0);
    }

    /// <summary>Back from a collection to the grid, as it was left.</summary>
    [RelayCommand]
    public void CloseCollection()
    {
        if (_openId is not { } id) return;

        Selection.Clear();
        _openId = null;
        CollectionName = null;
        ShowAnew(_filterOutside);
        Scroll(_scrollOutside);
        FocusRequested?.Invoke($"c{id}", 0);
    }

    [RelayCommand]
    private Task RenameCollectionAsync() => _openId is { } id && _menu is not null
        ? _menu.RenameCollectionAsync(id, CollectionName!, [], this)
        : Task.CompletedTask;

    [RelayCommand]
    private Task DeleteCollectionAsync() => _openId is { } id && _menu is not null
        ? _menu.DeleteCollectionAsync(id, CollectionName!, [], this)
        : Task.CompletedTask;

    partial void OnSelectedSortChanged(SortOption value) => _ = RefreshAsync();

    partial void OnShowHiddenChanged(bool value) => _ = RefreshAsync();

    // Sets the filter and shows what goes with it, once.
    private void ShowAnew(string filter)
    {
        if (FilterText != filter) FilterText = filter;
        else ApplyFilter();
    }

    private void Scroll(double offset)
    {
        ScrollOffset = offset;
        ScrollRequested?.Invoke(offset);
    }

    // The open collection may have been renamed, or be gone: deleted, emptied, or all its titles hidden.
    private void FollowOpenCollection()
    {
        if (_openId is not { } id) return;

        if (_folders.FirstOrDefault(f => f.Tile.Id == id) is { } folder) CollectionName = folder.Tile.Name;
        else CloseCollection();
    }

    // Thread pool.
    private GridData Load(
        TitleSort sort, bool includeHidden, IReadOnlyDictionary<string, PosterCardViewModel> known,
        IReadOnlyDictionary<int, CollectionTileViewModel> tiles)
    {
        var titles = PosterCards.Build(_library.Titles(_kind, sort, includeHidden), known, Card);
        if (!_capabilities.CanEditLibrary) return new GridData(titles, [], OptionsOf(titles));

        // A title listed on the grid and inside a collection is one card.
        var cards = new Dictionary<string, PosterCardViewModel>(known);
        foreach (var card in titles) cards[card.Key] = card;
        var folders = _library.Collections(sort, includeHidden)
            .Select(collection => new Folder(
                WithMenu(CollectionTileViewModel.For(
                    collection, _posters, tile => OpenCollection(tile.Id), tiles.GetValueOrDefault(collection.Id))),
                PosterCards.Build(collection.Titles, cards, Card),
                collection.Titles.Any(t => t.Kind == _kind)))
            .ToList();
        return new GridData(titles, folders, OptionsOf(titles.Concat(folders.SelectMany(f => f.Titles))));
    }

    // A collection also holds the other kind, so its titles offer their values too.
    private static FilterOptions OptionsOf(IEnumerable<PosterCardViewModel> cards) =>
        FilterOptions.From(cards.Distinct().Select(c => c.Subject!));

    private PosterCardViewModel Card(TitleCard title)
    {
        // A collection also holds the other kind; the page's switch covers all it shows.
        var card = PosterCardViewModel.For(title, _posters, c => _actions.OpenTitle(c.TitleId), waiting: _hub.Current.IdentificationPause)
            .Limit(_ratings?.Current ?? RatingVisibility.All, _kind == TitleKind.Movie ? RatingPlace.Movies : RatingPlace.Shows);
        if (_menu is { } menu)
        {
            // Inside a selection of several, the menu acts on all of them.
            card.Menu = () => Selection.Count > 1 && Selection.Contains(card)
                ? menu.ForSelection(Selection.Selected(), this)
                : menu.ForCard(card, this);
        }

        return card;
    }

    private CollectionTileViewModel WithMenu(CollectionTileViewModel tile)
    {
        if (_menu is { } menu && tile.Menu is null) tile.Menu = () => menu.ForCollection(tile, this);
        return tile;
    }

    private bool Same(GridData data) =>
        PosterCards.SameCards(_all, data.Titles)
        && _folders.Count == data.Folders.Count
        && _folders.Zip(data.Folders).All(pair =>
            ReferenceEquals(pair.First.Tile, pair.Second.Tile) && pair.First.Listed == pair.Second.Listed
            && PosterCards.SameCards(pair.First.Titles, pair.Second.Titles));

    private void ApplyFilter()
    {
        var filter = Filter.Current;
        var text = FilterText.Trim();
        var filtering = text.Length > 0 || Filter.HasActive;
        bool Matches(PosterCardViewModel card) => filter.Matches(card.Subject!);
        // A collection has a name and nothing else a filter could ask about.
        bool TileMatches(PosterItemViewModel tile) =>
            !Filter.HasActive && (text.Length == 0 || tile.Name.Contains(text, StringComparison.OrdinalIgnoreCase));

        IEnumerable<PosterItemViewModel> shown;
        if (_openId is { } id)
        {
            shown = _folders.FirstOrDefault(f => f.Tile.Id == id)?.Titles.Where(Matches) ?? [];
        }
        else
        {
            // Without a filter a title in a collection is only inside it; a filter looks everywhere.
            var inside = filtering ? [] : _folders.SelectMany(f => f.Titles).Select(c => c.TitleId).ToHashSet();
            shown = _folders.Where(f => f.Listed).Select(f => (PosterItemViewModel)f.Tile).Where(TileMatches)
                .Concat(_all.Where(c => Matches(c) && !inside.Contains(c.TitleId)));
        }

        var items = shown.ToList();
        if (!PosterCards.SameCards(Items, items))
        {
            CollectionUpdate.Apply(Items, items);
            Selection.Sync();
        }

        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(EmptyTitle)); // the titles may have changed without Items changing
        OnPropertyChanged(nameof(EmptyHint));
        OnPropertyChanged(nameof(HasEmptyHint));
    }

    /// <param name="Titles">All the collection's titles, which opening it shows.</param>
    /// <param name="Listed">It holds a title of this page's kind, so its tile is on the grid.</param>
    private sealed record Folder(CollectionTileViewModel Tile, IReadOnlyList<PosterCardViewModel> Titles, bool Listed);

    private sealed record GridData(
        IReadOnlyList<PosterCardViewModel> Titles, IReadOnlyList<Folder> Folders, FilterOptions Options);
}
