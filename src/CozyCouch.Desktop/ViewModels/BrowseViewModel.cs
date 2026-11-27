using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>What a results page lists: titles that match any of the filters, and for a person, their TMDB credits.</summary>
/// <param name="PersonId">TMDB's id of a person; 0 for a genre or decade.</param>
public sealed record BrowseTarget(string Name, IReadOnlyList<TitleFilter> Filters, int PersonId = 0, bool Acting = false, bool Directing = false)
{
    public static BrowseTarget Of(Facet facet) =>
        new(facet.Value, [facet.ToFilter()], facet.PersonId, facet.Kind == FacetKind.Actor, facet.Kind == FacetKind.Director);

    /// <summary>A person found online: everything they acted in or directed.</summary>
    public static BrowseTarget Of(PersonCandidate person) =>
        new(person.Name, [new TitleFilter(Actor: person.Name), new TitleFilter(Director: person.Name)], person.Id, true, true);
}

/// <summary>
/// The page behind a genre, person or decade picked in the search: library titles first, then the watchlist, then, for a
/// person, what TMDB lists that is in neither.
/// </summary>
public sealed partial class BrowseViewModel : PageViewModel
{
    public const string LoadingNote = "Loading from TMDB…";
    public const string UnavailableNote = "TMDB couldn't be reached.";

    private readonly BrowseTarget _target;
    private readonly ILibrary _library;
    private readonly IWatchlist? _watchlist;
    private readonly ISearchService _search;
    private readonly ActivityHub _hub;
    private readonly PosterLoader _posters;
    private readonly Action<int> _openTitle;
    private readonly Action<int, TitleKind> _openOnline;
    private readonly Action _back;
    private readonly BackgroundQuery _query;
    private IReadOnlyList<SearchCandidate>? _credits;
    private Task? _creditsTask;
    private IReadOnlyDictionary<string, PosterCardViewModel> _known = new Dictionary<string, PosterCardViewModel>();

    public BrowseViewModel(
        BrowseTarget target, ILibrary library, IWatchlist? watchlist, ISearchService search, ActivityHub hub, PosterLoader posters,
        Action<int> openTitle, Action<int, TitleKind> openOnline, Action back)
        : base(target.Name)
    {
        _target = target;
        _library = library;
        _watchlist = watchlist;
        _search = search;
        _hub = hub;
        _posters = posters;
        _openTitle = openTitle;
        _openOnline = openOnline;
        _back = back;
        _query = new BackgroundQuery(hub, "the results", NoteLoadFailed);
    }

    public BulkObservableCollection<PosterCardViewModel> Items { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    public partial bool IsLoaded { get; private set; }

    /// <summary>"Loading from TMDB…" or why a person's other titles are missing; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote), nameof(ShowEmpty))]
    public partial string? Note { get; private set; }

    public bool HasNote => Note is not null;

    public bool ShowEmpty => IsLoaded && Items.Count == 0 && Note is null;

    [RelayCommand]
    private void Back() => _back();

    public override Task RefreshAsync()
    {
        if (_target.PersonId > 0) _creditsTask ??= LoadCreditsAsync();
        return ReloadAsync();
    }

    /// <summary>Completes when the TMDB part has arrived or failed.</summary>
    public Task CreditsTask => _creditsTask ?? Task.CompletedTask;

    private Task ReloadAsync()
    {
        var known = _known;
        var credits = _credits;
        return _query.RunAsync(() => Load(known, credits), cards =>
        {
            _known = PosterCards.Index(cards);
            if (!PosterCards.SameCards(Items, cards)) CollectionUpdate.Apply(Items, cards);
            IsLoaded = true;
            OnPropertyChanged(nameof(ShowEmpty));
        });
    }

    private async Task LoadCreditsAsync()
    {
        Note = LoadingNote;
        try
        {
            if (await _search.GetPersonCreditsAsync(_target.PersonId, CancellationToken.None) is not { } credits)
            {
                Note = UnavailableNote;
                _creditsTask = null; // the next refresh tries again
                return;
            }

            IEnumerable<SearchCandidate> wanted = [];
            if (_target.Acting) wanted = wanted.Concat(credits.Acting);
            if (_target.Directing) wanted = wanted.Concat(credits.Directing);
            _credits = wanted.DistinctBy(c => (c.Kind, c.TmdbId)).ToList();
            Note = null;
            await ReloadAsync();
        }
        catch (Exception e)
        {
            Note = UnavailableNote;
            _hub.Log(ActivityLevel.Warning, $"Couldn't load {_target.Name}'s titles: {e.Message}");
        }
    }

    // Thread pool.
    private List<PosterCardViewModel> Load(
        IReadOnlyDictionary<string, PosterCardViewModel> known, IReadOnlyList<SearchCandidate>? credits)
    {
        bool Matches(FilterSubject subject) => _target.Filters.Any(f => f.Matches(subject));

        var library = _library.RecentlyAdded(int.MaxValue);
        var cards = PosterCards.Build(library.Where(c => Matches(FilterSubject.Of(c))).OrderByDescending(c => c.Year ?? 0).ToList(),
            known, card => PosterCardViewModel.For(card, _posters, c => _openTitle(c.TitleId)));

        var saved = _watchlist?.Entries() ?? [];
        cards.AddRange(PosterCards.Build(
            saved.Where(e => e.LibraryTitleId is null && Matches(FilterSubject.Of(e))).ToList(), known,
            entry => PosterCardViewModel.For(entry, _posters, _ => _openOnline(entry.TmdbId, entry.Kind),
                _ => Remove(entry), listed: true)));

        if (credits is null) return cards;

        var held = library.Where(c => c.TmdbId is not null).Select(c => (c.TmdbId!.Value, c.Kind))
            .Concat(saved.Select(e => (e.TmdbId, e.Kind)))
            .ToHashSet();
        cards.AddRange(PosterCards.Build(credits.Where(c => !held.Contains((c.TmdbId, c.Kind))).ToList(), known,
            candidate => PosterCardViewModel.For(candidate, _posters, _ => _openOnline(candidate.TmdbId, candidate.Kind))));
        return cards;
    }

    private void Remove(WatchlistEntry entry) => _ = Task.Run(() =>
    {
        try
        {
            _watchlist!.Remove(entry.TmdbId, entry.Kind);
        }
        catch (Exception e)
        {
            _hub.Log(ActivityLevel.Error, $"Couldn't remove it from the watchlist: {e.Message}");
        }
    });
}
