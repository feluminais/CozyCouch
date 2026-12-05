using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Settings;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>What a results page lists: titles that match any of the filters, and for a person, their TMDB credits.</summary>
/// <param name="PersonId">TMDB's id of a person; 0 for a genre or decade.</param>
public sealed record BrowseTarget(string Name, IReadOnlyList<TitleFilter> Filters, int PersonId = 0, bool Acting = false, bool Directing = false)
{
    public string? Department { get; init; }

    public static BrowseTarget Of(Facet facet) =>
        new(facet.Value, [facet.ToFilter()], facet.PersonId, facet.Kind == FacetKind.Actor, facet.Kind == FacetKind.Director);

    /// <summary>A person found online: everything they acted in or directed.</summary>
    public static BrowseTarget Of(PersonCandidate person) =>
        new(person.Name, [new TitleFilter(Actor: person.Name), new TitleFilter(Director: person.Name)], person.Id, true, true)
        { Department = person.Department };
}

/// <summary>
/// The page behind a genre, person or decade picked in the search: library titles first, then the watchlist, then, for a
/// person, what TMDB lists that is in neither.
/// </summary>
public sealed partial class BrowseViewModel : CardPageViewModel
{
    public const string LoadingNote = "Loading from TMDB…";
    public const string UnavailableNote = "TMDB didn't answer";
    public const string AddEntry = "Add to Watchlist";
    public const string LibraryHeader = "Library";
    public const string OthersHeader = "Online";
    public const string VoiceNote = "Voice";
    public const string DirectorNote = "Director";

    private static readonly string[] Sorts = ["Newest first", "Oldest first", "Highest rated"];
    private static readonly int[] VoteThresholds = [0, 10, 50, 100, 250, 500, 1000, 2500, 5000, 10000, 50000, 100000];

    private readonly BrowseTarget _target;
    private readonly TitleServices _s;
    private readonly CardMenu? _menu;
    private readonly Action<int> _openTitle;
    private readonly Action<int, TitleKind> _openOnline;
    private readonly BackgroundQuery _query;
    private PersonCredits? _credits;
    private Task? _creditsTask;
    private IReadOnlyDictionary<string, PosterCardViewModel> _known = new Dictionary<string, PosterCardViewModel>();
    private Cards _cards = new([], []);
    private int _sortIndex;
    private int _voteSourceIndex = 1;
    private bool _voteSourceChosen;

    [ObservableProperty]
    public partial bool ShowRoleFilters { get; private set; }

    [ObservableProperty]
    public partial bool ShowVoteFilter { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VoteFilterLabel))]
    public partial bool ShowVoteSourcePicker { get; private set; }

    public IReadOnlyList<string> VoteSourceLabels { get; } = ["IMDb", "TMDB"];

    public int VoteSourceIndex
    {
        get => _voteSourceIndex;
        set
        {
            if (value is < 0 or > 1 || value == _voteSourceIndex) return;

            _voteSourceIndex = value;
            _voteSourceChosen = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(VoteFilterLabel));
            ApplyControls();
        }
    }

    private RatingSource ActiveVoteSource => _voteSourceIndex == 0 ? RatingSource.Imdb : RatingSource.Tmdb;

    public string VoteFilterLabel => ShowVoteSourcePicker ? "Min. votes" : ActiveVoteSource == RatingSource.Imdb ? "Min. IMDb votes" : "Min. TMDB votes";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MinimumVotesText))]
    public partial double VoteThresholdIndex { get; set; }

    public static double LastVoteThresholdIndex => VoteThresholds.Length - 1;

    private int MinimumVotes => VoteThresholds[Math.Clamp((int)Math.Round(VoteThresholdIndex), 0, VoteThresholds.Length - 1)];

    public string MinimumVotesText => MinimumVotes == 0 ? "Any" : MinimumVotes.ToString("N0", CultureInfo.CurrentCulture);

    partial void OnVoteThresholdIndexChanged(double value) => ApplyControls();

    [ObservableProperty]
    public partial bool VoiceOnly { get; set; }

    [ObservableProperty]
    public partial bool OnScreenOnly { get; set; }

    partial void OnVoiceOnlyChanged(bool value) => ApplyControls();

    partial void OnOnScreenOnlyChanged(bool value) => ApplyControls();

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

    public override string? ContextLabel => (_target.Acting, _target.Directing, _target.Department) switch
    {
        (true, false, _) or (true, true, "Acting") => "Actor",
        (false, true, _) or (true, true, "Directing") => "Director",
        (true, true, _) => "Filmography",
        _ => null,
    };

    public override IReadOnlyList<string> SortLabels => _target.Acting || _target.Directing ? Sorts : [];

    public override int SortIndex
    {
        get => _sortIndex;
        set
        {
            if (value < 0 || value >= SortLabels.Count || value == _sortIndex) return;

            _sortIndex = value;
            OnPropertyChanged();
            ApplyControls();
        }
    }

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
            _cards = cards;
            ShowRoleFilters = _target.Acting && credits?.Acting.Any(c => c.IsVoice || c.IsOnScreen) == true;
            var visible = _s.VisibleRatings;
            var hasImdb = visible.Imdb && (cards.Library.Any(c => VotesFor(c, RatingSource.Imdb) > 0) || cards.Others.Any(c => VotesFor(c, RatingSource.Imdb) > 0));
            var hasTmdb = visible.Tmdb && (cards.Library.Any(c => VotesFor(c, RatingSource.Tmdb) > 0) || cards.Others.Any(c => VotesFor(c, RatingSource.Tmdb) > 0));
            ShowVoteFilter = HasSort && (hasImdb || hasTmdb);
            ShowVoteSourcePicker = ShowVoteFilter && hasImdb && hasTmdb;
            var preferred = (hasImdb, hasTmdb) switch
            {
                (true, false) => 0,
                (false, true) => 1,
                (true, true) when !_voteSourceChosen => _s.LeadRating() == RatingSource.Imdb ? 0 : 1,
                _ => _voteSourceIndex,
            };
            if (preferred != _voteSourceIndex)
            {
                _voteSourceIndex = preferred;
                OnPropertyChanged(nameof(VoteSourceIndex));
                OnPropertyChanged(nameof(VoteFilterLabel));
            }
            IsLoaded = true;
            ApplyControls();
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

            _credits = new PersonCredits(_target.Acting ? credits.Acting : [], _target.Directing ? credits.Directing : []);
            Note = null;
            await ReloadAsync();
        }
        catch (Exception e)
        {
            Note = UnavailableNote;
            _s.Hub.Log(ActivityLevel.Warning, $"Couldn't load {_target.Name}'s titles: {e.Message}");
        }
    }

    private sealed record Cards(List<PosterCardViewModel> Library, List<PosterCardViewModel> Others,
        IReadOnlyDictionary<(int, TitleKind), SearchCandidate>? Acting = null);

    private void ApplyControls()
    {
        if (!HasSort)
        {
            Show(_cards.Library, _cards.Others);
            return;
        }

        bool MatchesRole(PosterCardViewModel card)
        {
            var key = card.Source switch
            {
                TitleCard { TmdbId: { } id } local => (id, local.Kind),
                WatchlistEntry saved => (saved.TmdbId, saved.Kind),
                SearchCandidate online => (online.TmdbId, online.Kind),
                _ => ((int, TitleKind)?)null,
            };
            return key is { } title && _cards.Acting?.GetValueOrDefault(title) is { } credit
                && ((VoiceOnly && credit.IsVoice) || (OnScreenOnly && credit.IsOnScreen));
        }

        IReadOnlyList<PosterCardViewModel> Display(List<PosterCardViewModel> cards)
        {
            var matches = VoiceOnly || OnScreenOnly ? cards.Where(MatchesRole) : cards;
            if (MinimumVotes > 0) matches = matches.Where(c => Rating(c) is > 0 && VotesFor(c, ActiveVoteSource) >= MinimumVotes);
            return SortIndex switch
            {
                1 => matches.OrderBy(c => Year(c) ?? int.MaxValue).ToList(),
                2 => matches.OrderByDescending(c => Rating(c)).ThenByDescending(c => Year(c)).ToList(),
                _ => matches.OrderByDescending(c => Year(c)).ToList(),
            };
        }

        Show(Display(_cards.Library), Display(_cards.Others));
    }

    private static int? Year(PosterCardViewModel card) => card.Source is SearchCandidate online ? online.Year : card.Subject?.Year;

    private static double? Rating(PosterCardViewModel card) => card.Source is SearchCandidate online ? online.Rating : card.Subject?.Rating;

    private static int VotesFor(PosterCardViewModel card, RatingSource source) => card.Source switch
    {
        TitleCard local => source == RatingSource.Imdb ? local.ImdbVotes : local.TmdbVotes,
        WatchlistEntry saved => source == RatingSource.Imdb ? saved.ImdbVotes : saved.TmdbVotes,
        SearchCandidate online => source == RatingSource.Imdb ? online.ImdbVotes : online.VoteCount,
        _ => 0,
    };

    // Thread pool. A person's page lists the library's titles apart from the others: those the filters find (their
    // names among the first-billed) and those their TMDB credits name.
    private Cards Load(
        IReadOnlyDictionary<string, PosterCardViewModel> known, PersonCredits? credits)
    {
        bool Matches(FilterSubject subject) => _target.Filters.Any(f => f.Matches(subject));

        var acting = credits?.Acting.DistinctBy(c => (c.TmdbId, c.Kind)).ToDictionary(c => (c.TmdbId, c.Kind));
        var titles = (credits?.Acting ?? []).Concat(credits?.Directing ?? []).DistinctBy(c => (c.TmdbId, c.Kind)).ToList();
        var credited = titles.ToDictionary(c => (c.TmdbId, c.Kind));
        SearchCandidate? Credit(int? tmdbId, TitleKind kind) => tmdbId is { } id ? credited.GetValueOrDefault((id, kind)) : null;

        var notes = new Dictionary<(int, TitleKind), string>();
        foreach (var c in credits?.Acting ?? [])
        {
            if (c.IsVoice) notes[(c.TmdbId, c.Kind)] = VoiceNote;
        }

        if (_target.Acting && _target.Directing && credits is not null)
        {
            foreach (var c in credits.Directing.Where(c => acting?.ContainsKey((c.TmdbId, c.Kind)) != true))
                notes[(c.TmdbId, c.Kind)] = DirectorNote;
        }

        var library = _s.Library.RecentlyAdded(int.MaxValue);
        var cards = PosterCards.Build(
            library.Where(c => Matches(FilterSubject.Of(c)) || Credit(c.TmdbId, c.Kind) is not null).OrderByDescending(c => c.Year ?? 0).ToList(),
            known, title =>
            {
                var credit = Credit(title.TmdbId, title.Kind);
                if (title.TmdbVotes == 0 && credit?.VoteCount is > 0) title = title with { TmdbVotes = credit.VoteCount };
                return LibraryCard(title, title.TmdbId is { } id ? notes.GetValueOrDefault((id, title.Kind)) : null);
            });

        var saved = _s.Watchlist?.Entries() ?? [];
        var others = PosterCards.Build(
            saved.Where(e => e.LibraryTitleId is null && (Matches(FilterSubject.Of(e)) || Credit(e.TmdbId, e.Kind) is not null)).ToList(),
            known, entry =>
            {
                var credit = Credit(entry.TmdbId, entry.Kind);
                if (entry.TmdbVotes == 0 && credit?.VoteCount is > 0) entry = entry with { TmdbVotes = credit.VoteCount };
                return SavedCard(entry, notes.GetValueOrDefault((entry.TmdbId, entry.Kind)));
            });
        if (_target.PersonId <= 0)
        {
            cards.AddRange(others); // a genre or decade: one grid, as before
            others = [];
        }

        if (credits is null) return new Cards(cards, others);

        var held = library.Where(c => c.TmdbId is not null).Select(c => (c.TmdbId!.Value, c.Kind))
            .Concat(saved.Select(e => (e.TmdbId, e.Kind)))
            .ToHashSet();
        others.AddRange(PosterCards.Build(titles.Where(c => !held.Contains((c.TmdbId, c.Kind))).ToList(), known,
            candidate => OnlineCard(candidate, notes.GetValueOrDefault((candidate.TmdbId, candidate.Kind)))));
        return new Cards(cards, others, acting);
    }

    private PosterCardViewModel LibraryCard(TitleCard title, string? note)
    {
        var card = PosterCardViewModel.For(title, _s.Posters, c => _openTitle(c.TitleId), waiting: _s.Hub.Current.IdentificationPause, note: note)
            .Limit(_s.VisibleRatings);
        if (_menu is { } menu) card.Menu = () => menu.ForCard(card, this);
        return card;
    }

    private PosterCardViewModel SavedCard(WatchlistEntry entry, string? note)
    {
        var card = PosterCardViewModel.For(entry, _s.Posters, _ => _openOnline(entry.TmdbId, entry.Kind), _ => { }, listed: true, note: note)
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
