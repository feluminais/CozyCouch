using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;
using CozyCouch.Desktop.Controls;
using CozyCouch.Core.Settings;
using CozyCouch.Core.Remote;

namespace CozyCouch.Desktop.ViewModels;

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
    public const string LibraryHeader = "Library";
    public const string BrowseHeader = "Browse";
    public const int MaxFacets = 5;
    public const string OnlineHeader = "Online";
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

    /// <summary>Escape peels one layer: the typed text first, then the palette.</summary>
    [RelayCommand]
    private void Escape()
    {
        if (Query.Length > 0) Query = "";
        else _close();
    }

    partial void OnQueryChanged(string value) => Update(value);

    private void Update(string text)
    {
        Cancel();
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
            var commands = _search.Commands(trimmed[1..].Trim());
            if (commands.Count == 0) empty = NoCommands;
            else
            {
                rows.Add(Header(CommandsHeader));
                rows.AddRange(commands.Select(c => Item($"command:{c.Id}", c.Label, null, () => RunCommand(c.Id))));
            }
        }
        else if (trimmed.Length > 0)
        {
            AddLibraryGroup(rows);
            AddBrowseGroup(rows);
            AddOnlineGroup(rows);
            var waiting = _libraryPending || (_searchesServer && _onlineState is null);
            if (rows.Count == 0 && waiting) rows.Add(new PaletteRow("note:searching", SearchingNote, null, PaletteRowKind.Note, null));
            else if (rows.Count == 0 && _onlineState is not null) empty = NoMatches;
        }
        else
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

    // The library's own hits, then TMDB hits the library already has (the local search missed them, for instance
    // because it matched the original title): they open the local page. Online lists them again, as the full TMDB page.
    private void AddLibraryGroup(List<PaletteRow> rows)
    {
        var shown = new HashSet<int>(_libraryHits.Select(h => h.TitleId));
        var group = _libraryHits
            .Select(card => LibraryItem(card.TitleId, card.Name, card.Year, card.Kind,
                RatingProjection.Of(card.Rating, card.RatingFrom, card.TmdbRating, card.ImdbRating)))
            .ToList();

        foreach (var hit in _onlineHits)
        {
            if (hit.LibraryTitleId is not { } id || !shown.Add(id)) continue;
            var c = hit.Candidate;
            group.Add(LibraryItem(id, c.Name, c.Year, c.Kind, RatingProjection.Of(c.Rating, c.RatingFrom, c.TmdbRating, c.ImdbRating)));
        }

        if (group.Count == 0) return;
        rows.Add(Header(LibraryHeader));
        rows.AddRange(group);
    }

    // Genres, people and decades of the library and the watchlist.
    private void AddBrowseGroup(List<PaletteRow> rows)
    {
        if (_facetHits.Count == 0 || _actions.Browse is not { } browse) return;

        rows.Add(Header(BrowseHeader));
        rows.AddRange(_facetHits.Select(facet => Item(
            $"facet:{facet.Kind}:{facet.PersonId}:{facet.Value}",
            facet.Value,
            string.Create(CultureInfo.InvariantCulture, $"{facet.Kind} · {facet.Count}"),
            Remembering(() => browse(BrowseTarget.Of(facet))))));
    }

    private void AddOnlineGroup(List<PaletteRow> rows)
    {
        switch (_onlineState)
        {
            case OnlineState.Ok:
                // Every hit is listed, library titles too: the library page only has the seasons on disk,
                // the online page has all of them with their ratings.
                var hits = _onlineHits.Select(h => h.Candidate).ToList();
                if (hits.Count == 0 && _peopleHits.Count == 0) return;
                rows.Add(Header(OnlineHeader));
                rows.AddRange(hits.Select(c => Item(
                    $"online:{c.Kind}:{c.TmdbId}",
                    c.Name,
                    Describe(c.Year, c.Kind, RatingProjection.Of(c.Rating, c.RatingFrom, c.TmdbRating, c.ImdbRating)),
                    Remembering(() => _actions.OpenOnlineTitle(c.TmdbId, c.Kind)))));
                rows.AddRange(_peopleHits.Select(person => Item(
                    $"person:{person.Id}", person.Name, "Person",
                    Remembering(() => _actions.Browse!(BrowseTarget.Of(person))))));
                break;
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

    private PaletteRow LibraryItem(int titleId, string name, int? year, TitleKind kind, IReadOnlyList<RatingPick> ratings) =>
        Item($"title:{titleId}", name, Describe(year, kind, ratings), Remembering(() => _actions.OpenTitle(titleId)));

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

    /// <summary>"1999 · Movie · ★ 8.2 IMDb"; a missing year or rating is left out, and so is an unknown source.</summary>
    private string Describe(int? year, TitleKind kind, IReadOnlyList<RatingPick> ratings)
    {
        var parts = new List<string>(3);
        if (year is { } y) parts.Add(y.ToString(CultureInfo.InvariantCulture));
        parts.Add(kind == TitleKind.Movie ? "Movie" : "Show");
        var visible = _ratings?.Current ?? RatingVisibility.All;
        var shown = visible.Shown(ratings);
        if (shown.Count > 0)
        {
            var first = shown[0];
            parts.Add("★ " + first.Value.ToString("0.0", CultureInfo.InvariantCulture)
                + (first.Icon is { } source ? " " + SourcePill.Name(source) : ""));
        }
        return string.Join(" · ", parts);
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
