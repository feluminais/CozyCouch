using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Settings;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>What the graph colours the cells by: how far the viewer got, or what TMDB's viewers rate them.</summary>
public enum GraphMode { Progress, Ratings }

/// <summary>Where a library episode stands. <see cref="Unknown"/> is an episode of a show that is not in the library.</summary>
public enum EpisodeState { Unknown, NoFile, Missing, Unwatched, Started, Watched }

/// <summary>One episode on the graph: its place, its rating (null while nobody rated it), where the viewer is with it, and what the hover card shows.</summary>
/// <param name="Rating">The rating shown first, which colours the cell.</param>
/// <param name="Progress">0 to 1, how far through the file the viewer is; only for <see cref="EpisodeState.Started"/>.</param>
/// <param name="Ratings">Every rating of the episode with its source, the one shown first leading; null for none.</param>
public sealed record GraphEpisode(
    int Season,
    int Number,
    string Name,
    double? Rating,
    int VoteCount,
    string? Overview,
    string? StillPath,
    EpisodeState State = EpisodeState.Unknown,
    double Progress = 0,
    bool Hidden = false,
    int? RuntimeMin = null,
    string? AirDate = null,
    string? StatusText = null,
    IReadOnlyList<RatingPick>? Ratings = null,
    string? RatingNote = null,
    DateOnly? Airs = null)
{
    /// <summary>What stands in the cell of an episode that has not aired and has no rating: to be released.</summary>
    public const string ToBeReleased = "TBR";

    /// <summary>
    /// The rating as drawn on the cell and used for its colour: one decimal. Without one, "TBR" for an episode with
    /// an air date still ahead (<see cref="Airs"/>) and "?" for any other.
    /// </summary>
    public string RatingText => Rating is { } r ? Rounded(r).ToString("0.0", CultureInfo.InvariantCulture)
        : Airs is not null ? ToBeReleased : "?";

    public double? RoundedRating => Rating is { } r ? Rounded(r) : null;

    private static double Rounded(double rating) => Math.Round(rating, 1, MidpointRounding.AwayFromZero);

    public string Subtitle => $"Season {Season} Episode {Number}";

    /// <summary>What else is known, comma-separated: where the viewer is, the air date, the length, the votes.</summary>
    public string Facts => string.Join(", ", new[]
    {
        StatusText,
        AirDate,
        RuntimeMin is { } m ? $"{m} min" : null,
        VoteCount > 0 ? $"{VoteCount.ToString("N0", CultureInfo.InvariantCulture)} {(VoteCount == 1 ? "vote" : "votes")}" : null,
    }.Where(s => !string.IsNullOrEmpty(s)));
}

public sealed record GraphSeason(int Number, IReadOnlyList<GraphEpisode> Episodes);

/// <summary>A season of a library show as the graph needs it.</summary>
public sealed record LibrarySeason(int Number, IReadOnlyList<LibraryEpisode> Episodes);

public sealed record LibraryEpisode(
    int Number, string Name, string? AirDate, int? RuntimeMin, bool Hidden, EpisodeState State, double Progress, string StatusText);

/// <summary>
/// The episode graph of a show: every season's episodes as cells. A show that is not in the library shows TMDB's ratings,
/// filled in as the seasons arrive (the request queue paces them, so a 30-season show takes a couple of seconds and the
/// page never waits for it). A library show shows where the viewer is with each episode, and takes TMDB's ratings,
/// descriptions and stills from the same seasons when it can reach them. A season that did not arrive is counted in
/// <see cref="Status"/> and <see cref="LoadCommand"/> asks for only those again.
/// </summary>
/// <remarks>
/// Everything here runs on the UI thread. One load runs at a time: <c>_run</c> is its cancellation source, and null
/// when none runs. <see cref="Stop"/> ends a load by clearing <c>_run</c> and cancelling it; the stopped load checks its
/// token after every await and leaves without touching the state, so a load started right after sees none of it.
/// </remarks>
[SuppressMessage("Design", "CA1001", Justification = "LoadAsync disposes the cancellation source it creates.")]
public sealed partial class EpisodeGraphViewModel : ObservableObject
{
    private readonly int _tmdbId;
    private readonly IReadOnlyList<int> _numbers;
    private readonly ISearchService _search;
    private readonly Dictionary<int, SeasonDetails> _loaded = [];
    private readonly HashSet<int> _pending; // seasons to ask for; one that failed, or came without some ratings, stays
    private readonly HashSet<int> _failed = []; // of those, the seasons the last attempt got nothing for
    private readonly RatingVisibility _visible;
    private readonly ActivityHub? _hub;
    private readonly string? _showName;
    private IReadOnlyList<LibrarySeason>? _library;
    private CancellationTokenSource? _run;
    private string? _lastError; // what the last load's failed request said, for Activity

    /// <param name="seasonNumbers">The show's seasons; season 0 (the specials) is not part of the graph.</param>
    /// <param name="loadStill">Turns a still's TMDB path into a local file (the poster loader); null when there is none.</param>
    /// <param name="library">The show is in the library: the graph starts on the viewer's progress and takes ratings as a second view.</param>
    /// <param name="ratings">Which ratings are shown; null shows all.</param>
    public EpisodeGraphViewModel(
        int tmdbId, IEnumerable<int> seasonNumbers, ISearchService search, Func<string, CancellationToken, Task<string?>> loadStill,
        bool library = false, RatingVisibility? ratings = null, ActivityHub? hub = null, string? showName = null)
    {
        _visible = ratings ?? RatingVisibility.All;
        _tmdbId = tmdbId;
        _numbers = SeasonNumbers(seasonNumbers);
        _pending = [.. _numbers];
        _search = search;
        _hub = hub;
        _showName = showName;
        IsLibrary = library;
        Mode = library ? GraphMode.Progress : GraphMode.Ratings;
        Card = new EpisodeCardViewModel(loadStill);
    }

    public bool IsLibrary { get; }

    public bool Matches(int tmdbId, IEnumerable<int> numbers, RatingVisibility ratings, RatingSource lead) =>
        _tmdbId == tmdbId && _visible == ratings && LeadRating == lead && _numbers.SequenceEqual(SeasonNumbers(numbers));

    private static int[] SeasonNumbers(IEnumerable<int> numbers) => numbers.Where(n => n > 0).Distinct().Order().ToArray();

    public string Heading => IsLibrary ? "Episodes" : "Episode ratings";

    /// <summary>The seasons that arrived, in season order.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<GraphSeason> Seasons { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowProgressLegend), nameof(ShowRatingLegend))]
    public partial GraphMode Mode { get; set; }

    public bool ShowProgressLegend => Mode == GraphMode.Progress;

    public bool ShowRatingLegend => Mode == GraphMode.Ratings;

    /// <summary>A library show whose ratings arrived: the viewer can switch between progress and ratings.</summary>
    [ObservableProperty]
    public partial bool HasRatings { get; private set; }

    public bool ShowModes => IsLibrary && _tmdbId != 0 && _visible.ShowsAnySource;

    [RelayCommand]
    private void ShowProgress() => Mode = GraphMode.Progress;

    [RelayCommand]
    private void ShowRatings() => Mode = GraphMode.Ratings;

    /// <summary>The season whose episodes the page lists under the graph (library shows); drawn as chosen in the graph.</summary>
    [ObservableProperty]
    public partial int? SelectedSeason { get; set; }

    /// <summary>The card for the episode under the pointer; its <see cref="EpisodeCardViewModel.Episode"/> is null when none is.</summary>
    public EpisodeCardViewModel Card { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus), nameof(ShowStatus), nameof(ShowRetry))]
    public partial string? Status { get; private set; }

    public bool HasStatus => Status is not null;

    public bool ShowStatus => HasStatus && (!IsLibrary || _visible.ShowsAnySource);

    /// <summary>The last load ended with seasons still to ask for; false while one runs and after <see cref="Stop"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRetry))]
    public partial bool CanRetry { get; private set; }

    public bool ShowRetry => CanRetry && !IsLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRetry))]
    public partial bool IsLoading { get; private set; }

    /// <summary>Every season arrived and none of them lists an episode.</summary>
    [ObservableProperty]
    public partial bool HasNoEpisodes { get; private set; }

    public bool IsComplete => _pending.Count == 0;

    /// <summary>The viewer clicked a cell (season and episode) or a season's heading (episode null).</summary>
    public event Action<int, int?>? Chosen;

    private (int Season, int Episode)? _reveal;

    public event Action<int, int>? RevealRequested;

    public void Choose(int season, int? episode)
    {
        if (IsLibrary)
        {
            Chosen?.Invoke(season, episode);
        }
        else if (episode is { } number)
        {
            _reveal = (season, number);
            RevealIfReady();
        }
    }

    private void RevealIfReady()
    {
        if (_reveal is not { } target || !Seasons.Any(s => s.Number == target.Season && s.Episodes.Any(e => e.Number == target.Episode)))
            return;

        _reveal = null;
        RevealRequested?.Invoke(target.Season, target.Episode);
    }

    internal Func<int, int, IReadOnlyList<MenuEntry>>? EpisodeMenu { get; set; }

    internal IReadOnlyDictionary<int, IReadOnlyList<RatingPick>> RatingsForSeason(int season) =>
        Seasons.FirstOrDefault(s => s.Number == season) is { } details
            ? details.Episodes.GroupBy(e => e.Number).ToDictionary(g => g.Key, g => g.First().Ratings ?? [])
            : new Dictionary<int, IReadOnlyList<RatingPick>>();

    /// <summary>Call on the UI thread. A library show hands over its seasons again whenever the library changed.</summary>
    public void SetLibrary(IReadOnlyList<LibrarySeason> seasons)
    {
        _library = seasons;
        Rebuild();
    }

    /// <summary>
    /// Reads the ratings entered by hand, then loads the seasons that are not here yet. Returns when they all arrived
    /// or failed, or <see cref="Stop"/> ran; at once while another load runs.
    /// </summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        if (_run is not null) return;

        using var run = new CancellationTokenSource();
        _run = run;
        var asked = !IsComplete;
        if (asked) ShowLoading();
        try
        {
            await ReadRatingEditsAsync(run.Token); // a season that lost its edit elsewhere is asked for again
            if (!IsComplete)
            {
                asked = true;
                ShowLoading();
                await LoadPendingAsync(run.Token);
            }
        }
        catch (OperationCanceledException) when (run.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            _hub?.Log(ActivityLevel.Error, $"Couldn't load episode ratings for {ShowName}.", e.Message);
        }

        if (!ReferenceEquals(_run, run)) return; // Stop ran, and set the state it leaves

        _run = null;
        if (!asked) return; // every season is here, as it was

        IsLoading = false;
        ShowOutcome();
    }

    private void ShowLoading()
    {
        IsLoading = true;
        CanRetry = false;
    }

    // Asks for each pending season once. Every await is followed by a look at the token: after Stop nothing is written.
    private async Task LoadPendingAsync(CancellationToken ct)
    {
        _lastError = null;
        var asking = _numbers.Where(_pending.Contains).ToArray();
        var done = _numbers.Count - asking.Length;
        foreach (var number in asking)
        {
            Status = $"Loading {++done} of {_numbers.Count}";
            SeasonDetails? details = null;
            try
            {
                var answer = await _search.GetOnlineSeasonAsync(_tmdbId, number, ct);
                details = answer.Value;
                if (answer.Problem is { } problem) _lastError = ProblemText.Line(problem);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                _lastError = e.Message;
            }

            ct.ThrowIfCancellationRequested();
            if (details is null)
            {
                _failed.Add(number);
                continue;
            }

            _failed.Remove(number);
            _loaded[number] = details;
            if (RatingsIssueOf(details) is null) _pending.Remove(number);
            Rebuild();
        }
    }

    // What a finished load leaves on the page and in Activity.
    private void ShowOutcome()
    {
        Rebuild(); // the cells of a season that failed now say so
        var failed = _failed.Count;
        Status = _pending.Count > failed ? "Some ratings didn't load"
            : failed == 1 ? "1 season didn't load"
            : failed > 1 ? $"{failed} seasons didn't load"
            : IsLibrary && ShowModes && !HasRatings ? "No episode ratings available"
            : null;
        CanRetry = !IsComplete;
        HasNoEpisodes = !IsLibrary && failed == 0 && Seasons.Count == 0;
        ReportLoad();
    }

    /// <summary>
    /// The page is not on screen: stop asking TMDB. What already arrived stays, and the next <see cref="LoadAsync"/>
    /// asks for the rest.
    /// </summary>
    public void Stop()
    {
        if (_run is not { } run) return;

        _run = null;
        run.Cancel();
        IsLoading = false;
        CanRetry = false;
        Status = null;
    }

    /// <summary>Asks for every season again; what is on screen stays until its season arrives.</summary>
    public Task ReloadAsync()
    {
        Stop();
        _pending.UnionWith(_numbers);
        return LoadAsync();
    }

    private void Rebuild()
    {
        Seasons = _library is { } library ? FromLibrary(library) : FromOnline();
        HasRatings = Seasons.Any(s => s.Episodes.Any(e => e.Rating is not null));
        UpdateMissingRatings();
        RevealIfReady();
    }

    // The season came, but not as the source has it now: null when that takes nothing from what is shown.
    private SeasonRatingsIssue? RatingsIssueOf(SeasonDetails? details) => details?.RatingsIssue switch
    {
        SeasonRatingsIssue.RefreshFailed => SeasonRatingsIssue.RefreshFailed,
        SeasonRatingsIssue.ImdbUnavailable when _visible.Imdb => SeasonRatingsIssue.ImdbUnavailable,
        _ => null,
    };

    private GraphEpisode WithRatings(GraphEpisode episode, EpisodeDetails? details)
    {
        var ratings = RatingsOf(episode.Season, episode.Number, details);
        if (ratings.Count > 0)
        {
            var first = ratings[0];
            var votes = first.IsEdited || details is null ? 0 : first.Source == RatingSource.Imdb ? details.ImdbVotes
                : details.RatingFrom != RatingSource.Imdb ? details.VoteCount : 0;
            return episode with { Rating = first.Value, VoteCount = votes, Ratings = ratings };
        }

        var airs = AirsLater(episode, details);
        return episode with { Ratings = ratings, RatingNote = BlankNote(episode.Season, details, airs), Airs = airs };
    }

    // The air date when it is still ahead: the source's, else the one the library row carries.
    private static DateOnly? AirsLater(GraphEpisode episode, EpisodeDetails? details)
    {
        var date = details?.AirDate
            ?? (DateOnly.TryParseExact(episode.AirDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var listed)
                ? listed
                : (DateOnly?)null);
        return date > DateOnly.FromDateTime(DateTime.UtcNow) ? date : null;
    }

    // Why the cell has no rating, for the hover card.
    private string BlankNote(int season, EpisodeDetails? details, DateOnly? airs)
    {
        if (!_visible.ShowsAnySource) return "Ratings are turned off";
        if (airs is { } date) return $"Airs {date.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
        if (_tmdbId == 0) return "Match this show to load ratings";
        if (_failed.Contains(season)) return "This season's ratings didn't load";

        switch (RatingsIssueOf(_loaded.GetValueOrDefault(season)))
        {
            case SeasonRatingsIssue.ImdbUnavailable:
                return "IMDb ratings didn't load";
            case SeasonRatingsIssue.RefreshFailed:
                return "No stored rating. The refresh failed.";
        }

        if (_pending.Contains(season)) return "Ratings are loading";
        if (details is null) return "Not in the provider's episode list";

        var shown = ShownSources();
        var hidden = new[] { (Source: RatingSource.Imdb, Value: details.ImdbRating), (Source: RatingSource.Tmdb, Value: details.TmdbValue) }
            .Where(r => r.Value is > 0 && !_visible.Allows(r.Source))
            .Select(r => ProviderLinks.Name(r.Source))
            .FirstOrDefault();
        var none = $"No {string.Join(" or ", shown.Select(ProviderLinks.Name))} rating";
        if (hidden is not null) return $"{none}. {hidden} ratings are turned off.";

        return none;
    }

    private List<GraphSeason> FromOnline() =>
        _numbers.Where(_loaded.ContainsKey)
            .Select(n => new GraphSeason(n, _loaded[n].Episodes
                .Where(e => e.Number > 0)
                .OrderBy(e => e.Number)
                .Select(e => WithRatings(new GraphEpisode(n, e.Number, e.Name, null, 0, e.Overview, e.StillPath,
                    RuntimeMin: e.RuntimeMin, AirDate: e.AirDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), e))
                .ToList()))
            .Where(s => s.Episodes.Count > 0)
            .ToList();

    private List<GraphSeason> FromLibrary(IReadOnlyList<LibrarySeason> library) =>
        library.Where(s => s.Number > 0 && s.Episodes.Count > 0)
            .OrderBy(s => s.Number)
            .Select(s =>
            {
                var online = _loaded.TryGetValue(s.Number, out var details)
                    ? details.Episodes.GroupBy(e => e.Number).ToDictionary(g => g.Key, g => g.First())
                    : null;
                return new GraphSeason(s.Number, s.Episodes
                    .OrderBy(e => e.Number)
                    .Select(e =>
                    {
                        var extra = online?.GetValueOrDefault(e.Number);
                        return WithRatings(new GraphEpisode(s.Number, e.Number, e.Name, null, 0, extra?.Overview, extra?.StillPath,
                            e.State, e.Progress, e.Hidden, e.RuntimeMin ?? extra?.RuntimeMin, e.AirDate, e.StatusText), extra);
                    })
                    .ToList());
            })
            .ToList();
}

/// <summary>
/// The hover card: what to say about the episode under the pointer, and its still frame, which is fetched only once
/// the pointer has rested on the cell for a moment, so sweeping across a thousand cells downloads nothing.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A cancellation source with no timer or linked token holds nothing to release.")]
public sealed partial class EpisodeCardViewModel(Func<string, CancellationToken, Task<string?>> loadStill) : ObservableObject
{
    private static readonly TimeSpan StillDelay = TimeSpan.FromMilliseconds(250);

    private CancellationTokenSource? _still;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible), nameof(Title), nameof(Subtitle), nameof(Facts), nameof(HasFacts), nameof(Overview), nameof(HasOverview), nameof(RatingText), nameof(HasRating), nameof(Ratings), nameof(RatingNote), nameof(IsRatingEdited))]
    public partial GraphEpisode? Episode { get; private set; }

    [ObservableProperty]
    public partial string? StillLocalPath { get; private set; }

    public bool IsVisible => Episode is not null;

    public string Title => Episode?.Name ?? "";

    public string Subtitle => Episode?.Subtitle ?? "";

    public string Facts => Episode?.Facts ?? "";

    public bool HasFacts => Facts.Length > 0;

    public string RatingText => Episode?.RatingText ?? "";

    public bool HasRating => Episode?.Rating is not null;

    public bool IsRatingEdited => Ratings is { Count: > 0 } && Ratings[0].IsEdited;

    /// <summary>Every rating of the episode, each with its source.</summary>
    public IReadOnlyList<RatingPick> Ratings => Episode?.Ratings ?? [];

    public string? RatingNote => Episode?.RatingNote;

    public string? Overview => Episode?.Overview;

    public bool HasOverview => !string.IsNullOrWhiteSpace(Episode?.Overview);

    /// <summary>Call on the UI thread. Null hides the card.</summary>
    public void Show(GraphEpisode? episode)
    {
        if (Equals(episode, Episode)) return;

        _still?.Cancel();
        _still = null;
        StillLocalPath = null;
        Episode = episode;
        if (episode?.StillPath is { } path) _ = LoadStillAsync(path);
    }

    private async Task LoadStillAsync(string path)
    {
        var source = _still = new CancellationTokenSource();
        try
        {
            await Task.Delay(StillDelay, source.Token);
            var local = await loadStill(path, source.Token); // resumes on the UI thread
            if (!source.IsCancellationRequested) StillLocalPath = local;
        }
        catch (OperationCanceledException)
        {
        }
    }
}
