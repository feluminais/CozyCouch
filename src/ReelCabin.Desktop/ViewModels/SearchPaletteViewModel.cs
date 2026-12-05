using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Identification;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Desktop.Controls;
using ReelCabin.Core.Settings;
using ReelCabin.Core.Remote;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>What a palette choice can ask the shell to do. All but <see cref="Rescan"/> run on the UI thread and return at once.</summary>
/// <param name="OpenTitle">Opens a library title's page.</param>
/// <param name="OpenOnlineTitle">Opens the page of a TMDB title that is not in the library.</param>
/// <param name="Rescan">Rescans every enabled folder. The task never throws.</param>
/// <param name="ShowHidden">Shows the grid with "Show hidden" on.</param>
/// <param name="Browse">Opens the results page of a genre, person or decade; null leaves those out of the palette.</param>
public sealed record PaletteActions(
    Action<int> OpenTitle,
    Action<int, TitleKind> OpenOnlineTitle,
    Action OpenSettings,
    Func<Task> Rescan,
    Action ShowHidden,
    Action<BrowseTarget>? Browse = null);

public enum PaletteRowKind { Header, Note, Item }

/// <summary>The palette's sections, in the order they come when they answer the text equally well.</summary>
public enum PaletteSection { Movies, Shows, People, Genres, Decades }

/// <summary>
/// One line of the palette: a group header ("Library"), a note that cannot be chosen ("Offline"), or a choice.
/// <see cref="Key"/> names what the row stands for, so the selection can stay on it when the list is rebuilt.
/// </summary>
public sealed partial class PaletteRow(string key, string text, string? detail, PaletteRowKind kind, Action? open) : ObservableObject
{
    public string Key { get; } = key;

    public string Text { get; } = text;

    /// <summary>The year, type and rating of a title; null for everything else.</summary>
    public string? Detail { get; } = detail;

    public bool HasDetail => Detail is not null;

    public bool IsHeader => kind == PaletteRowKind.Header;

    public bool IsNote => kind == PaletteRowKind.Note;

    public bool IsSelectable => kind == PaletteRowKind.Item;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand]
    private void Open() => open?.Invoke();
}

/// <summary>
/// The Ctrl+F palette. One box: text searches the library (a result per keystroke, never the network) and, after a
/// 300 ms typing pause, TMDB; a leading <c>&gt;</c> lists commands instead. Every keystroke cancels the search in
/// flight and a late answer is dropped. The library part asks <see cref="ILibrary.SearchLocal"/> directly: the
/// search service's <c>SearchAsync</c> waits for TMDB, so it is only called once the pause has passed. A viewer's library
/// is a server away, so for a viewer nothing goes out until the pause. Then both go at once, each filling its own group,
/// so library hits still don't wait for TMDB.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A cancellation source with no timer or linked token holds nothing to release.")]
public sealed partial class SearchPaletteViewModel : ObservableObject
{
    public const string MoviesHeader = "Movies";
    public const string ShowsHeader = "Shows";
    public const string PeopleHeader = "People";
    public const string GenresHeader = "Genres";
    public const string DecadesHeader = "Decades";
    public const int MaxFacets = 20;
    public const string OnlineHeader = "Online";
    public const string LibraryTag = "Library";
    public const string DefaultPlaceholder = "Search movies, shows, people, genres, decades, or > for commands";

    /// <summary>How many choices a section lists before its "Show more".</summary>
    public const int SectionSize = 4;
    public const string CommandsHeader = "Commands";
    public const string RecentHeader = "Recent";
    public const string OfflineNote = "Offline";
    public const string NoKeyChoice = "Add a TMDB or OMDb key";
    public const string ServerNoKeyNote = "This library has no TMDB or OMDb key";
    public const string SearchingNote = "Searching…";
    public const string NoMatches = "No matches";
    public const string NoCommands = "No commands";

    /// <summary>How long typing must pause before TMDB is asked.</summary>
    public static readonly TimeSpan OnlineDelay = TimeSpan.FromMilliseconds(300);

    private readonly ISearchService _search;
    private readonly ILibrary _library;
    private readonly PaletteActions _actions;
    private readonly ActivityHub _hub;
    private readonly TimeProvider _time;
    private readonly Action _close;
    private readonly bool _searchesServer;
    private MetadataProblem? _onlineProblem;
    private readonly BackgroundQuery _libraryQuery;
    private readonly IFacetSearch? _facets;
    private readonly RatingSwitches? _ratings;
    private IReadOnlyList<Facet> _facetHits = [];
    private IReadOnlyList<PersonCandidate> _peopleHits = [];

    private CancellationTokenSource? _onlineCancel;
    private IReadOnlyList<TitleCard> _libraryHits = [];
    private IReadOnlyList<OnlineResult> _onlineHits = [];
    private OnlineState? _onlineState; // null until TMDB answered for the current text
    private Task _libraryTask = Task.CompletedTask;
    private Task _onlineTask = Task.CompletedTask;
    private string? _lastFailure;
    private bool _libraryPending; // a viewer's library group hasn't answered for the current text
    private string _rowQuery = ""; // the text the rows being built answer for; opening one of them remembers it
    private PaletteSection? _scope; // a "Search people" command keeps the results to that section
    private readonly HashSet<PaletteSection> _expanded = []; // sections whose "Show more" was chosen for this text

    public SearchPaletteViewModel(
        ISearchService search,
        ILibrary library,
        PaletteActions actions,
        ActivityHub hub,
        TimeProvider time,
        Action close,
        AppCapabilities? capabilities = null,
        IFacetSearch? facets = null,
        RatingSwitches? ratings = null)
    {
        _ratings = ratings;
        _facets = facets;
        _search = search;
        _library = library;
        _actions = actions;
        _hub = hub;
        _time = time;
        _close = close;
        _searchesServer = capabilities?.Connection is not null;
        _libraryQuery = new BackgroundQuery(hub, "the search results", _searchesServer ? OnLibraryFailed : null, capabilities);
    }

    /// <summary>What the box holds.</summary>
    [ObservableProperty]
    public partial string Query { get; set; } = "";

    /// <summary>The one section searched, beside the box ("People"); null when every section is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScope), nameof(Placeholder))]
    public partial string? ScopeText { get; private set; }

    public bool HasScope => ScopeText is not null;

    public string Placeholder => _scope is { } scope ? $"Search {HeaderOf(scope).ToLowerInvariant()}" : DefaultPlaceholder;

    /// <summary>Headers, notes and choices, in the order shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    public partial IReadOnlyList<PaletteRow> Rows { get; private set; } = [];

    /// <summary>Index into <see cref="Rows"/> of the row Enter opens; -1 when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Selected))]
    public partial int SelectedIndex { get; private set; } = -1;

    /// <summary>"No matches" once everything has answered and nothing was found; otherwise null.</summary>
    [ObservableProperty]
    public partial string? EmptyText { get; private set; }

    public bool HasRows => Rows.Count > 0;

    public PaletteRow? Selected => SelectedIndex >= 0 && SelectedIndex < Rows.Count ? Rows[SelectedIndex] : null;

    /// <summary>Completes when the library part of the latest keystroke has been applied or dropped.</summary>
    public Task LibraryTask => _libraryTask;

    /// <summary>Completes when the latest keystroke has been answered in full (or dropped): library and online.</summary>
    public Task Settled => Task.WhenAll(_libraryTask, _onlineTask);

    /// <summary>Empties the box and the results, for the next time the palette opens.</summary>
    public void Reset()
    {
        SetScope(null);
        Query = "";
        Update(""); // the text may already have been empty, which raises no change
    }

    /// <summary>Stops the search in flight; the palette closed.</summary>
    public void Cancel()
    {
        _onlineCancel?.Cancel();
        _libraryQuery.Discard();
    }

    [RelayCommand]
    private void MoveDown() => Move(1);

    [RelayCommand]
    private void MoveUp() => Move(-1);

    [RelayCommand]
    private void OpenSelected() => Selected?.OpenCommand.Execute(null);

    [RelayCommand]
    private void Close() => _close();

    /// <summary>Escape peels one layer: the typed text first, then the section searched, then the palette.</summary>
    [RelayCommand]
    private void Escape()
    {
        if (Query.Length > 0) Query = "";
        else if (_scope is not null) ClearScope();
        else _close();
    }

    /// <summary>Back to searching every section; Backspace in an empty box does it.</summary>
    [RelayCommand]
    private void ClearScope()
    {
        SetScope(null);
        Update(Query);
    }

    private void SetScope(PaletteSection? scope)
    {
        _scope = scope;
        ScopeText = scope is { } s ? HeaderOf(s) : null;
        OnPropertyChanged(nameof(Placeholder));
    }

    partial void OnQueryChanged(string value) => Update(value);

    private void Update(string text)
    {
        Cancel();
        _expanded.Clear();
        _onlineHits = [];
        _peopleHits = [];
        _onlineState = null;

        var trimmed = text.Trim();
        if (trimmed.Length == 0 || trimmed[0] == '>') // nothing typed, or commands: no search runs
        {
            _libraryHits = [];
            _facetHits = [];
            _libraryPending = false;
            _libraryTask = Task.CompletedTask;
            _onlineTask = Task.CompletedTask;
            Rebuild(keepSelection: false);
        }
        else
        {
            var cancel = _onlineCancel = new CancellationTokenSource();
            if (_searchesServer)
            {
                // The last text's hits must go with it: Enter would open one of them.
                _libraryHits = [];
                _libraryPending = true;
                _libraryTask = Task.CompletedTask;
            }
            else
            {
                _libraryTask = SearchLibraryAsync(trimmed);
            }

            _onlineTask = RunOnlineAsync(trimmed, cancel.Token);
            Rebuild(keepSelection: false); // the online group of the last keystroke goes at once
        }
    }

    private Task SearchLibraryAsync(string text) => _libraryQuery.RunAsync(
        () => (Titles: _library.SearchLocal(text, SearchService.MaxLibraryResults),
            Facets: _actions.Browse is null ? [] : _facets?.Find(text, MaxFacets) ?? []),
        hits =>
        {
            _libraryHits = hits.Titles;
            _facetHits = hits.Facets;
            _libraryPending = false;
            Rebuild(keepSelection: false);
        });

    private void OnLibraryFailed()
    {
        _libraryPending = false;
        Rebuild(keepSelection: true);
    }

    // Waits out the pause, then asks the search service on the thread pool: its library part is synchronous work.
    private async Task RunOnlineAsync(string text, CancellationToken ct)
    {
        var library = Task.CompletedTask;
        try
        {
            await Task.Delay(OnlineDelay, _time, ct);
            if (_searchesServer) library = _libraryTask = SearchLibraryAsync(text);

            var results = await Task.Run(() => _search.SearchAsync(text, ct), ct);
            if (ct.IsCancellationRequested) return;

            _lastFailure = null;
            _onlineHits = results.Online;
            _peopleHits = _actions.Browse is null || _searchesServer ? [] : results.People ?? [];
            _onlineState = results.State;
            _onlineProblem = results.Failure;
            Rebuild(keepSelection: true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // A newer keystroke, or the palette closed.
        }
        catch (OperationCanceledException)
        {
            // TMDB timed out without us cancelling: the same as being offline.
            ShowOffline();
        }
        catch (Exception e) when (_searchesServer && e is ServerUnreachableException or ApiException or IdentityChangedException)
        {
            // The status bar already says what's wrong with the connection.
            ShowOffline();
        }
        catch (Exception e)
        {
            if (!ct.IsCancellationRequested) Report(e);
        }

        await library;
    }

    private void ShowOffline()
    {
        _onlineHits = [];
        _peopleHits = [];
        _onlineState = OnlineState.Offline;
        _onlineProblem = null;
        Rebuild(keepSelection: true);
    }

    private void Report(Exception e)
    {
        if (_searchesServer) ShowOffline(); // or "Searching" would stay
        if (e.Message == _lastFailure) return;

        _lastFailure = e.Message;
        _hub.Log(ActivityLevel.Error, $"Couldn't search online: {e.Message}");
    }

    private void Rebuild(bool keepSelection)
    {
        var kept = keepSelection ? Selected?.Key : null;
        var rows = new List<PaletteRow>();
        var trimmed = Query.Trim();
        _rowQuery = trimmed;
        string? empty = null;

        if (trimmed.Length > 0 && trimmed[0] == '>')
        {
            var filter = trimmed[1..].Trim();
            var scopes = PaletteCommands.Filter(ScopeCommands, filter);
            var commands = _search.Commands(filter);
            if (commands.Count == 0 && scopes.Count == 0) empty = NoCommands;
            else
            {
                rows.Add(Header(CommandsHeader));
                rows.AddRange(scopes.Select(c => new PaletteRow(
                    $"command:{c.Id}", c.Label, null, PaletteRowKind.Item, () => ScopeTo(Enum.Parse<PaletteSection>(c.Id[6..])))));
                rows.AddRange(commands.Select(c => Item($"command:{c.Id}", c.Label, null, () => RunCommand(c.Id))));
            }
        }
        else if (trimmed.Length > 0)
        {
            AddSections(rows, trimmed);
            AddOnlineProblem(rows);
            var waiting = _libraryPending || (_searchesServer && _onlineState is null);
            if (rows.Count == 0 && waiting) rows.Add(new PaletteRow("note:searching", SearchingNote, null, PaletteRowKind.Note, null));
            else if (rows.Count == 0 && _onlineState is not null) empty = NoMatches;
        }
        else if (_scope is null)
        {
            AddRecentGroup(rows);
        }

        Rows = rows;
        EmptyText = empty;
        var keptIndex = kept is null ? -1 : rows.FindIndex(r => r.IsSelectable && r.Key == kept);
        Select(keptIndex >= 0 ? keptIndex : rows.FindIndex(r => r.IsSelectable));
    }

    // With nothing typed: the searches the person opened a result of. Choosing one fills the box and searches again.
    private void AddRecentGroup(List<PaletteRow> rows)
    {
        var recent = _search.RecentSearches();
        if (recent.Count == 0) return;

        rows.Add(Header(RecentHeader));
        rows.AddRange(recent.Select(query => new PaletteRow($"recent:{query}", query, null, PaletteRowKind.Item, () => Query = query)));
    }

    // Opening a result is what makes a search worth remembering; typing towards it, or looking one up again, is not.
    private Action Remembering(Action open)
    {
        var query = _rowQuery;
        return () =>
        {
            _search.RememberSearch(query);
            open();
        };
    }

    // ---- Sections ----

    private static readonly IReadOnlyList<PaletteCommand> ScopeCommands =
    [
        new("scope:Movies", "Search movies"),
        new("scope:Shows", "Search shows"),
        new("scope:People", "Search people"),
    ];

    private void ScopeTo(PaletteSection scope)
    {
        SetScope(scope);
        Query = "";
        Update("");
    }

    // A choice of a section, with how well its name answers the text and where it came from.
    private sealed record Entry(int Rank, bool Library, int Order, PaletteRow Row);

    // Movies, shows, people, genres and decades, each under its heading. The section whose best choice answers the text
    // best comes first, so "bob od" leads with Bob Odenkirk and "heat" with the film. Within a section the same rule
    // orders the choices, then what the library has, then the order the search gave.
    private void AddSections(List<PaletteRow> rows, string text)
    {
        var sections = new Dictionary<PaletteSection, List<Entry>>();
        void Add(PaletteSection section, Entry entry)
        {
            if (_scope is { } scope && scope != section) return;
            if (!sections.TryGetValue(section, out var list)) sections[section] = list = [];
            list.Add(entry);
        }

        AddTitles(text, Add);
        AddPeople(text, Add);
        if (_actions.Browse is { } browse)
        {
            var order = 0;
            foreach (var facet in _facetHits.Where(f => f.Kind is FacetKind.Genre or FacetKind.Decade))
            {
                var section = facet.Kind == FacetKind.Genre ? PaletteSection.Genres : PaletteSection.Decades;
                var titles = facet.Count == 1 ? "1 title" : string.Create(CultureInfo.InvariantCulture, $"{facet.Count} titles");
                Add(section, new Entry(SearchRank.Of(text, facet.Value), true, order++, Item(
                    $"facet:{facet.Kind}:{facet.Value}", facet.Value, titles, Remembering(() => browse(BrowseTarget.Of(facet))))));
            }
        }

        var ordered = sections
            .Select(pair => (Section: pair.Key, Entries: pair.Value.OrderBy(e => e.Rank).ThenBy(e => !e.Library).ThenBy(e => e.Order).ToList()))
            .OrderBy(group => group.Entries[0].Rank).ThenBy(group => group.Section);
        foreach (var (section, entries) in ordered)
        {
            rows.Add(Header(HeaderOf(section)));
            var whole = _scope is not null || _expanded.Contains(section) || entries.Count <= SectionSize + 1;
            rows.AddRange(entries.Take(whole ? entries.Count : SectionSize).Select(e => e.Row));
            if (!whole) rows.Add(MoreRow(section, entries.Count - SectionSize));
        }
    }

    // The library's hits open the local page; TMDB hits the library has (the local search missed them, for instance
    // because it matched the original title) open it too, and are listed once.
    private void AddTitles(string text, Action<PaletteSection, Entry> add)
    {
        var shown = new HashSet<int>();
        var order = 0;
        foreach (var card in _libraryHits)
        {
            if (!shown.Add(card.TitleId)) continue;
            add(SectionOf(card.Kind), new Entry(SearchRank.Of(text, card.Name), true, order++, LibraryItem(
                card.TitleId, card.Name, card.Year, RatingProjection.Of(card.Rating, card.RatingFrom, card.TmdbRating,
                    card.ImdbRating, card.TmdbVotes, card.ImdbVotes))));
        }

        if (_onlineState != OnlineState.Ok) return;

        foreach (var hit in _onlineHits)
        {
            var c = hit.Candidate;
            var rank = Math.Min(SearchRank.Of(text, c.Name), SearchRank.Of(text, c.OriginalName));
            var ratings = RatingProjection.Of(c.Rating, c.RatingFrom, c.TmdbRating, c.ImdbRating, c.VoteCount, c.ImdbVotes);
            if (hit.LibraryTitleId is { } id)
            {
                if (shown.Add(id)) add(SectionOf(c.Kind), new Entry(rank, true, order++, LibraryItem(id, c.Name, c.Year, ratings)));
                continue;
            }

            add(SectionOf(c.Kind), new Entry(rank, false, order++, Item(
                $"online:{c.Kind}:{c.TmdbId}", c.Name, Describe(c.Year, ratings, library: false),
                Remembering(() => _actions.OpenOnlineTitle(c.TmdbId, c.Kind)))));
        }
    }

    // A person the library knows and the same person TMDB found are one choice: TMDB's, which lists all they did,
    // with how many library titles they are in.
    private void AddPeople(string text, Action<PaletteSection, Entry> add)
    {
        if (_actions.Browse is not { } browse) return;

        var known = _facetHits.Where(f => f.Kind is FacetKind.Actor or FacetKind.Director)
            .GroupBy(f => f.PersonId > 0 ? f.PersonId.ToString(CultureInfo.InvariantCulture) : NameKey(f.Value))
            .ToDictionary(g => g.Key, g => g.ToList());
        var order = 0;
        foreach (var person in _peopleHits)
        {
            var key = person.Id.ToString(CultureInfo.InvariantCulture);
            if (!known.Remove(key, out var facets) && known.Remove(NameKey(person.Name), out var named)) facets = named;

            var count = facets?.Max(f => f.Count) ?? 0;
            var role = facets is { Count: > 0 } ? RoleOf(facets) : RoleOf(person.Department);
            add(PaletteSection.People, new Entry(SearchRank.Of(text, person.Name), count > 0, order++, Item(
                $"person:{person.Id}", person.Name, PersonDetail(role, count), Remembering(() => browse(BrowseTarget.Of(person))))));
        }

        foreach (var facets in known.Values)
        {
            var facet = facets[0];
            add(PaletteSection.People, new Entry(SearchRank.Of(text, facet.Value), true, order++, Item(
                $"facet:{facet.PersonId}:{facet.Value}", facet.Value, PersonDetail(RoleOf(facets), facets.Max(f => f.Count)),
                Remembering(() => browse(BrowseTarget.Of(facet))))));
        }
    }

    private static string NameKey(string name) => "name:" + TitleNormalizer.Normalize(name);

    private static string? RoleOf(List<Facet> facets) =>
        facets.Any(f => f.Kind == FacetKind.Actor) ? "Actor" : facets.Any(f => f.Kind == FacetKind.Director) ? "Director" : null;

    // TMDB's department names what a person is known for.
    private static string? RoleOf(string? department) => department switch
    {
        null or "" => null,
        "Acting" => "Actor",
        "Directing" => "Director",
        "Writing" => "Writer",
        "Production" => "Producer",
        "Editing" => "Editor",
        _ => department,
    };

    // "Actor · 3 in library".
    private static string? PersonDetail(string? role, int inLibrary)
    {
        var parts = new List<string>(2);
        if (role is not null) parts.Add(role);
        if (inLibrary > 0) parts.Add(string.Create(CultureInfo.InvariantCulture, $"{inLibrary} in library"));
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    // Lists the rest of a section in place; the selection moves to the first choice it adds.
    private PaletteRow MoreRow(PaletteSection section, int hidden)
    {
        var key = $"more:{section}";
        return new PaletteRow(key, $"Show {hidden} more", null, PaletteRowKind.Item, () =>
        {
            var at = Rows.ToList().FindIndex(r => r.Key == key);
            _expanded.Add(section);
            Rebuild(keepSelection: false);
            if (at >= 0 && at < Rows.Count && Rows[at].IsSelectable) Select(at);
        });
    }

    private static PaletteSection SectionOf(TitleKind kind) => kind == TitleKind.Movie ? PaletteSection.Movies : PaletteSection.Shows;

    private static string HeaderOf(PaletteSection section) => section switch
    {
        PaletteSection.Movies => MoviesHeader,
        PaletteSection.Shows => ShowsHeader,
        PaletteSection.People => PeopleHeader,
        PaletteSection.Genres => GenresHeader,
        PaletteSection.Decades => DecadesHeader,
        _ => throw new ArgumentOutOfRangeException(nameof(section), section, null),
    };

    // When TMDB could not answer, why, under its own heading after the sections.
    private void AddOnlineProblem(List<PaletteRow> rows)
    {
        switch (_onlineState)
        {
            case OnlineState.Offline:
                rows.Add(Header(OnlineHeader));
                rows.Add(new PaletteRow("note:offline", OfflineNote, null, PaletteRowKind.Note, null));
                break;
            case OnlineState.NoKey:
                rows.Add(Header(OnlineHeader));
                rows.Add(_searchesServer
                    ? new PaletteRow("note:no-key", ServerNoKeyNote, null, PaletteRowKind.Note, null)
                    : Item("key:missing", NoKeyChoice, null, _actions.OpenSettings));
                break;
            case OnlineState.KeyRejected:
                rows.Add(Header(OnlineHeader));
                rows.Add(new PaletteRow("note:rejected", ProblemNote(UnavailableReason.KeyRejected), null, PaletteRowKind.Note, null));
                break;
            case OnlineState.Limited:
                rows.Add(Header(OnlineHeader));
                rows.Add(new PaletteRow("note:limited", ProblemNote(UnavailableReason.RateLimited), null, PaletteRowKind.Note, null));
                break;
            case OnlineState.Failed:
                rows.Add(Header(OnlineHeader));
                rows.Add(new PaletteRow("note:failed", ProblemNote(UnavailableReason.ServerError), null, PaletteRowKind.Note, null));
                break;
        }
    }

    // Which service it is and when it ends, as the search said; the reason alone when it said no more. A viewer's
    // searches run on the owner's keys, so a key problem comes without advice there.
    private string ProblemNote(UnavailableReason reason) =>
        ProblemText.Line(_onlineProblem ?? new MetadataProblem(reason), _time, ownKeys: !_searchesServer);

    private PaletteRow LibraryItem(int titleId, string name, int? year, IReadOnlyList<RatingPick> ratings) =>
        Item($"title:{titleId}", name, Describe(year, ratings, library: true), Remembering(() => _actions.OpenTitle(titleId)));

    private static PaletteRow Header(string text) => new($"header:{text}", text, null, PaletteRowKind.Header, null);

    // Choosing closes the palette first, then does the thing.
    private PaletteRow Item(string key, string text, string? detail, Action action) =>
        new(key, text, detail, PaletteRowKind.Item, () =>
        {
            _close();
            action();
        });

    private void RunCommand(string id)
    {
        switch (id)
        {
            case "rescan":
                _ = _actions.Rescan();
                break;
            case "settings":
                _actions.OpenSettings();
                break;
            case "hidden":
                _actions.ShowHidden();
                break;
        }
    }

    /// <summary>
    /// "Library · 1999 · ★ 8.2 IMDb"; the section says whether it is a movie or a show. A missing year or rating is left
    /// out, and so is an unknown source.
    /// </summary>
    private string? Describe(int? year, IReadOnlyList<RatingPick> ratings, bool library)
    {
        var parts = new List<string>(3);
        if (library) parts.Add(LibraryTag);
        if (year is { } y) parts.Add(y.ToString(CultureInfo.InvariantCulture));
        var visible = _ratings?.Current ?? RatingVisibility.All;
        var shown = visible.Shown(ratings);
        if (shown.Count > 0)
        {
            var first = shown[0];
            parts.Add("★ " + first.Value.ToString("0.0", CultureInfo.InvariantCulture)
                + (first.Icon is { } source ? " " + SourcePill.Name(source) : "")
                + (first.Votes > 0 ? " " + RatingLabel.FormatVotes(first.Votes) : ""));
        }
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    // The selection wraps round, and headers and notes are skipped.
    private void Move(int step)
    {
        var choices = new List<int>();
        for (var i = 0; i < Rows.Count; i++)
        {
            if (Rows[i].IsSelectable) choices.Add(i);
        }

        if (choices.Count == 0) return;

        var at = choices.IndexOf(SelectedIndex);
        var next = at < 0 ? (step > 0 ? 0 : choices.Count - 1) : (at + step + choices.Count) % choices.Count;
        Select(choices[next]);
    }

    private void Select(int index)
    {
        foreach (var row in Rows) row.IsSelected = false;
        SelectedIndex = index;
        OnPropertyChanged(nameof(Selected)); // the rows may be new while the index is not
        if (Selected is { } selected) selected.IsSelected = true;
    }
}
