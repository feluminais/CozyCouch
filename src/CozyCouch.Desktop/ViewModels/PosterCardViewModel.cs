using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// One poster card: a title in a grid or row, a Continue watching entry, or a picture to choose. The poster is found
/// only when the card is shown (<see cref="RequestPoster"/>) and the request is dropped when the card goes away
/// (<see cref="CancelPoster"/>).
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "ResolveAsync disposes the cancellation source it is given.")]
public sealed partial class PosterCardViewModel : PosterItemViewModel
{
    private readonly PosterLoader _loader;
    private readonly Action<PosterCardViewModel> _open;
    private readonly Action<PosterCardViewModel>? _remove;
    private readonly Action<PosterCardViewModel>? _openTitle;
    private readonly bool _isDimmed;
    private CancellationTokenSource? _request;

    private PosterCardViewModel(
        object source, string key, int titleId, int? fileId, string name, string? subtitle, string? detail,
        string? posterPath, double progress, bool isDimmed, PosterLoader loader, Action<PosterCardViewModel> open,
        Action<PosterCardViewModel>? remove = null, Action<PosterCardViewModel>? openTitle = null)
        : base(source, key, name)
    {
        _remove = remove;
        _openTitle = openTitle;
        TitleId = titleId;
        FileId = fileId;
        Subtitle = subtitle;
        Detail = detail;
        PosterPath = posterPath;
        Progress = progress;
        _isDimmed = isDimmed;
        _loader = loader;
        _open = open;
    }

    public int TitleId { get; }

    /// <summary>The file a Continue watching card plays; null for a title card.</summary>
    public int? FileId { get; }

    /// <summary>A click starts a file rather than opening the title page.</summary>
    public bool CanPlay => FileId is not null;

    public TitleKind Kind { get; private init; }

    /// <summary>What can be done with the title, for the menu.</summary>
    public CardState State { get; private init; } = new(false, false, false, false, false, false, null);

    /// <summary>The title is listed only because hidden titles are shown.</summary>
    public bool IsHidden { get; private init; }

    public string? Subtitle { get; }

    /// <summary>A second muted line in list rows ("Added 3 Mar 2026").</summary>
    public string? Detail { get; }

    public string? PosterPath { get; }

    /// <summary>How far through the file the viewer is, 0 to 1; 0 hides the bar.</summary>
    public double Progress { get; }

    /// <summary>Hidden or missing: drawn faded.</summary>
    public override bool IsDimmed => _isDimmed;

    public override bool IsLookingForPoster => _request is not null;

    public bool HasProgress => Progress > 0;

    public bool HasSubtitle => !string.IsNullOrEmpty(Subtitle);

    /// <summary>The rating shown next to the year; null hides it.</summary>
    public double? Rating { get; private set; }

    /// <summary>Whose <see cref="Rating"/> is, for the source pill; null shows no pill.</summary>
    public RatingSource? RatingFrom { get; private set; }

    /// <summary>The line under the name has something to show.</summary>
    public bool HasSubtitleLine => HasSubtitle || Rating is not null;

    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    /// <summary>The cached image file, once found. Null shows the placeholder.</summary>
    [ObservableProperty]
    public partial string? PosterLocalPath { get; private set; }

    /// <summary>Part of the page's selection (or the chosen picture of a picker).</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>A Continue watching card can be taken off the list.</summary>
    public bool CanRemove => _remove is not null;

    /// <summary>Clicking the poster: starts the file on a Continue watching card, opens the title page on any other.</summary>
    protected override void OnOpen() => _open(this);

    /// <summary>Clicking the name and subtitle: always the title page, as if the title were opened from Movies or Shows.</summary>
    [RelayCommand]
    private void OpenTitle() => (_openTitle ?? _open)(this);

    /// <summary>Takes the title off Continue watching; its progress stays.</summary>
    [RelayCommand]
    private void Remove() => _remove?.Invoke(this);

    public override IReadOnlyList<MenuEntry> MenuEntries() =>
        Menu is not null ? Menu()
        : CanRemove ? [new MenuEntry(CardMenu.RemoveFromList, () => { RemoveCommand.Execute(null); return Task.CompletedTask; })]
        : [];

    public static PosterCardViewModel For(TitleCard card, PosterLoader loader, Action<PosterCardViewModel> open, bool withDate = false) =>
        new(card, $"t{card.TitleId}", card.TitleId, null, card.Name, TitleSubtitle(card),
            withDate ? "Added " + card.DateAdded.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture) : null,
            card.PosterPath, 0, card.Hidden || card.Missing, loader, open)
        {
            Kind = card.Kind,
            IsHidden = card.Hidden,
            Rating = card.Offline ? null : card.Rating,
            RatingFrom = card.RatingFrom,
            State = card.State ?? new CardState(!card.Missing, false, false, false, !card.Missing, false, null),
        };

    public static PosterCardViewModel For(
        ContinueItem item, PosterLoader loader, Action<PosterCardViewModel> open, Action<PosterCardViewModel>? remove = null,
        Action<PosterCardViewModel>? openTitle = null) =>
        new(item, $"f{item.FileId}", item.TitleId, item.FileId, item.TitleName, ContinueSubtitle(item), null,
            item.PosterPath, item.IsNext ? 0 : StartedProgress(item), item.Missing, loader, open, remove, openTitle)
        {
            Kind = item.Kind,
            Rating = item.Rating,
            RatingFrom = item.RatingFrom,
            State = item.State ?? new CardState(!item.Missing, !item.IsNext, false, false, !item.Missing, false, null),
        };

    /// <summary>
    /// Takes the rating off a card whose source or place is switched off, and the source's icon off one whose icon is.
    /// For the card's making, before it is shown.
    /// </summary>
    internal PosterCardViewModel Limit(RatingVisibility visible, RatingPlace place = RatingPlace.Elsewhere)
    {
        if (!visible.Allows(RatingFrom, place)) Rating = null;
        RatingFrom = Rating is null ? null : visible.Icon(RatingFrom);

        return this;
    }

    /// <summary>A poster to choose, with a few words under it.</summary>
    public static PosterCardViewModel Picture(string posterPath, string? caption, PosterLoader loader, Action<PosterCardViewModel> choose) =>
        new(posterPath, "p" + posterPath, 0, null, caption ?? "", null, null, posterPath, 0, false, loader, choose);

    /// <summary>The least a started file's bar shows, so a file opened for a moment (or with no known length) still looks started.</summary>
    internal const double MinStartedProgress = 0.03;

    private static double StartedProgress(ContinueItem item)
    {
        var ratio = item.DurationS > 0 ? item.PositionS / item.DurationS : 0;
        return Math.Clamp(ratio, MinStartedProgress, 1);
    }

    public override void RequestPoster()
    {
        if (PosterPath is null || PosterLocalPath is not null || _request is not null) return;

        var request = _request = new CancellationTokenSource();
        _ = ResolveAsync(PosterPath, request);
    }

    public override void CancelPoster()
    {
        _request?.Cancel();
        _request = null;
    }

    /// <summary>Takes over a poster already found for the same picture, so a rebuilt card doesn't flash the placeholder.</summary>
    internal void Inherit(PosterCardViewModel previous)
    {
        if (previous.PosterLocalPath is not null && previous.PosterPath == PosterPath) PosterLocalPath = previous.PosterLocalPath;
    }

    private async Task ResolveAsync(string posterPath, CancellationTokenSource request)
    {
        string? local = null;
        try
        {
            local = await _loader.LoadAsync(posterPath, request.Token); // resumes on the UI thread
        }
        catch (OperationCanceledException)
        {
        }

        if (!request.IsCancellationRequested) PosterLocalPath = local;
        if (ReferenceEquals(_request, request)) _request = null;
        request.Dispose();
    }

    private static string? TitleSubtitle(TitleCard card)
    {
        if (card.Offline) return "Not identified (offline)";
        if (card.Year is not { } year) return null;
        return card.EndYear is { } end && end != year ? $"{year}–{end}" : year.ToString(CultureInfo.InvariantCulture);
    }

    private static string? ContinueSubtitle(ContinueItem item)
    {
        var episode = item.EpisodeLabel is null ? item.EpisodeName : item.EpisodeName is null ? item.EpisodeLabel : $"{item.EpisodeLabel} · {item.EpisodeName}";
        return item.IsNext && episode is not null ? "Next: " + episode : episode;
    }
}

/// <summary>Builds the cards of a list, keeping the previous card for every record that didn't change and shows the same rating.</summary>
internal static class PosterCards
{
    /// <summary>
    /// Runs on the thread pool because a viewer's library waits for the server, and this is called from a click. The list
    /// refreshes from the library's <c>Changed</c>, so nothing waits for the result; a failure goes to the activity log.
    /// </summary>
    public static void Dismiss(ILibrary library, ActivityHub hub, int titleId) => _ = Task.Run(() =>
    {
        try
        {
            library.DismissContinue(titleId);
        }
        catch (Exception e)
        {
            hub.Log(ActivityLevel.Error, $"Couldn't remove it from Continue watching: {e.Message}");
        }
    });

    public static List<PosterCardViewModel> Build<T>(
        IReadOnlyList<T> records, IReadOnlyDictionary<string, PosterCardViewModel> previous, Func<T, PosterCardViewModel> create)
    {
        var cards = new List<PosterCardViewModel>(records.Count);
        foreach (var record in records)
        {
            var card = create(record);
            if (previous.TryGetValue(card.Key, out var old))
            {
                if (old.Source.Equals(card.Source) && old.Rating == card.Rating && old.RatingFrom == card.RatingFrom) card = old;
                else card.Inherit(old);
            }

            cards.Add(card);
        }

        return cards;
    }

    /// <summary>The same items in the same order.</summary>
    public static bool SameCards(IReadOnlyList<PosterItemViewModel> a, IReadOnlyList<PosterItemViewModel> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (!ReferenceEquals(a[i], b[i])) return false;
        }

        return true;
    }

    public static Dictionary<string, PosterCardViewModel> Index(IEnumerable<PosterCardViewModel> cards)
    {
        var index = new Dictionary<string, PosterCardViewModel>();
        foreach (var card in cards) index[card.Key] = card;
        return index;
    }
}
