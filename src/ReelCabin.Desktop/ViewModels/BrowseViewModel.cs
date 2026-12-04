using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;

namespace ReelCabin.Desktop.ViewModels;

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
public sealed class BrowseViewModel : CardPageViewModel
{
    public const string LoadingNote = "Loading from TMDB…";
    public const string UnavailableNote = "TMDB didn't answer";
    public const string AddEntry = "Add to Watchlist";
    public const string LibraryHeader = "Library";
    public const string OthersHeader = "Online";
    public const string VoiceNote = "Voice";
    public const string DirectorNote = "Director";

    private readonly BrowseTarget _target;
    private readonly TitleServices _s;
    private readonly CardMenu? _menu;
    private readonly Action<int> _openTitle;
    private readonly Action<int, TitleKind> _openOnline;
    private readonly BackgroundQuery _query;
    private IReadOnlyList<SearchCandidate>? _credits;
    private Task? _creditsTask;
    private IReadOnlyDictionary<string, PosterCardViewModel> _known = new Dictionary<string, PosterCardViewModel>();

    public BrowseViewModel(
        BrowseTarget target, TitleServices services, CardMenu? menu, Action<int> openTitle, Action<int, TitleKind> openOnline,
        Action back)
        : base(target.Name, back: back)
    {
        _target = target;
        _s = services;
        _menu = menu;
        _openTitle = openTitle;
        _openOnline = openOnline;
        _query = new BackgroundQuery(services.Hub, "the results", NoteLoadFailed);
        if (target.PersonId > 0)
        {
            ItemsHeader = LibraryHeader;
            MoreHeader = OthersHeader;
        }
    }

    /// <summary>Completes when the TMDB part has arrived or failed.</summary>
    public Task CreditsTask => _creditsTask ?? Task.CompletedTask;

    public override Task RefreshAsync()
    {
        if (_target.PersonId > 0 && _credits is null && _creditsTask is not { IsCompleted: false }) _creditsTask = LoadCreditsAsync();
        return ReloadAsync();
    }

    private Task ReloadAsync()
    {
        var known = _known;
        var credits = _credits;
        return _query.RunAsync(() => Load(known, credits), cards =>
        {
            _known = PosterCards.Index([.. cards.Library, .. cards.Others]);
            IsLoaded = true;
            Show(cards.Library, cards.Others);
        });
    }

    private async Task LoadCreditsAsync()
    {
        Note = LoadingNote;
        try
        {
            // On the thread pool: counting the request writes to the database before anything is awaited.
            var asked = await Task.Run(() => _s.Search.GetPersonCreditsAsync(_target.PersonId, CancellationToken.None));
            if (asked.Value is not { } credits)
            {
                // The next refresh tries again.
                Note = asked.Problem is { } problem ? ProblemText.Line(problem, _s.Time) : UnavailableNote;
                return;
            }

            IEnumerable<SearchCandidate> wanted = [];
            if (_target.Acting) wanted = wanted.Concat(credits.Acting);
            if (_target.Directing) wanted = wanted.Concat(credits.Directing);
            _credits = wanted.DistinctBy(c => (c.Kind, c.TmdbId)).ToList();
            _notes = NotesOf(credits);
            Note = null;
            await ReloadAsync();
        }
        catch (Exception e)
        {
            Note = UnavailableNote;
            _s.Hub.Log(ActivityLevel.Warning, $"Couldn't load {_target.Name}'s titles: {e.Message}");
        }
    }

    private IReadOnlyDictionary<(int TmdbId, TitleKind Kind), string> _notes = new Dictionary<(int, TitleKind), string>();

    private sealed record Cards(List<PosterCardViewModel> Library, List<PosterCardViewModel> Others);

    // What a person did in a title, where it is not the plain acting part the page is about: a voice part, or, on a page
    // of everything they did, directing it.
    private Dictionary<(int, TitleKind), string> NotesOf(PersonCredits credits)
    {
        var notes = new Dictionary<(int, TitleKind), string>();
        if (_target.Acting)
        {
            foreach (var c in credits.Acting.Where(c => c.IsVoice)) notes[(c.TmdbId, c.Kind)] = VoiceNote;
        }

        if (_target.Acting && _target.Directing)
        {
            var acted = credits.Acting.Select(c => (c.TmdbId, c.Kind)).ToHashSet();
            foreach (var c in credits.Directing.Where(c => !acted.Contains((c.TmdbId, c.Kind)))) notes[(c.TmdbId, c.Kind)] = DirectorNote;
        }

        return notes;
    }

    // Thread pool. A person's page lists the library's titles apart from the others: those the filters find (their
    // names among the first-billed) and those their TMDB credits name.
    private Cards Load(
        IReadOnlyDictionary<string, PosterCardViewModel> known, IReadOnlyList<SearchCandidate>? credits)
    {
        bool Matches(FilterSubject subject) => _target.Filters.Any(f => f.Matches(subject));

        var credited = credits?.Select(c => (c.TmdbId, c.Kind)).ToHashSet() ?? [];
        var notes = _notes;
        bool Credited(int? tmdbId, TitleKind kind) => tmdbId is { } id && credited.Contains((id, kind));

        var library = _s.Library.RecentlyAdded(int.MaxValue);
        var cards = PosterCards.Build(
            library.Where(c => Matches(FilterSubject.Of(c)) || Credited(c.TmdbId, c.Kind)).OrderByDescending(c => c.Year ?? 0).ToList(),
            known, title => LibraryCard(title, title.TmdbId is { } id ? notes.GetValueOrDefault((id, title.Kind)) : null));

        var saved = _s.Watchlist?.Entries() ?? [];
        var others = PosterCards.Build(
            saved.Where(e => e.LibraryTitleId is null && (Matches(FilterSubject.Of(e)) || Credited(e.TmdbId, e.Kind))).ToList(),
            known, SavedCard);
        if (_target.PersonId <= 0)
        {
            cards.AddRange(others); // a genre or decade: one grid, as before
            others = [];
        }

        if (credits is null) return new Cards(cards, others);

        var held = library.Where(c => c.TmdbId is not null).Select(c => (c.TmdbId!.Value, c.Kind))
            .Concat(saved.Select(e => (e.TmdbId, e.Kind)))
            .ToHashSet();
        others.AddRange(PosterCards.Build(credits.Where(c => !held.Contains((c.TmdbId, c.Kind))).ToList(), known,
            candidate => OnlineCard(candidate, notes.GetValueOrDefault((candidate.TmdbId, candidate.Kind)))));
        return new Cards(cards, others);
    }

    private PosterCardViewModel LibraryCard(TitleCard title, string? note)
    {
        var card = PosterCardViewModel.For(title, _s.Posters, c => _openTitle(c.TitleId), waiting: _s.Hub.Current.IdentificationPause, note: note)
            .Limit(_s.VisibleRatings);
        if (_menu is { } menu) card.Menu = () => menu.ForCard(card, this);
        return card;
    }

    private PosterCardViewModel SavedCard(WatchlistEntry entry)
    {
        var card = PosterCardViewModel.For(entry, _s.Posters, _ => _openOnline(entry.TmdbId, entry.Kind), _ => { }, listed: true)
            .Limit(_s.VisibleRatings);
        card.Menu = () =>
        [
            OpenEntry(entry.TmdbId, entry.Kind),
            MenuEntry.Separator,
            new MenuEntry(WatchlistViewModel.RemoveEntry, () => ChangeWatchlistAsync(list =>
            {
                list.Remove(entry.TmdbId, entry.Kind);
                return Task.CompletedTask;
            })),
        ];
        return card;
    }

    private PosterCardViewModel OnlineCard(SearchCandidate candidate, string? note)
    {
        var card = PosterCardViewModel.For(candidate, _s.Posters, _ => _openOnline(candidate.TmdbId, candidate.Kind), note)
            .Limit(_s.VisibleRatings);
        card.Menu = () => _s.Watchlist is null
            ? [OpenEntry(candidate.TmdbId, candidate.Kind)]
            :
            [
                OpenEntry(candidate.TmdbId, candidate.Kind),
                MenuEntry.Separator,
                new MenuEntry(AddEntry,
                    () => ChangeWatchlistAsync(list => list.AddAsync(candidate.TmdbId, candidate.Kind, CancellationToken.None))),
            ];
        return card;
    }

    private MenuEntry OpenEntry(int tmdbId, TitleKind kind) => new("Open", () =>
    {
        _openOnline(tmdbId, kind);
        return Task.CompletedTask;
    });

    // The library's change event reloads the page.
    private async Task ChangeWatchlistAsync(Func<IWatchlist, Task> change)
    {
        if (_s.Watchlist is not { } watchlist) return;

        try
        {
            await Task.Run(() => change(watchlist));
        }
        catch (Exception e)
        {
            _s.Hub.Log(ActivityLevel.Error, $"Couldn't change the watchlist: {e.Message}");
        }
    }
}
