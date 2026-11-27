using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>One entry of a filter list; the "Any" entry has no value.</summary>
public sealed record FilterChoice(string Label, object? Value);

/// <summary>What the filter lists offer for a set of titles: only values that some title has.</summary>
public sealed record FilterOptions(
    IReadOnlyList<FilterChoice> Genres,
    IReadOnlyList<string> Actors,
    IReadOnlyList<string> Directors,
    IReadOnlyList<FilterChoice> Decades,
    IReadOnlyList<FilterChoice> Languages)
{
    public static FilterOptions None { get; } = From([]);

    /// <summary>Cheap enough for a few thousand titles, but not for the UI thread.</summary>
    public static FilterOptions From(IEnumerable<FilterSubject> subjects)
    {
        var genres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var actors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var decades = new HashSet<int>();
        var languages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var subject in subjects)
        {
            if (TitleFilter.DecadeOf(subject.Year) is { } decade) decades.Add(decade);
            if (subject.Facts is not { } facts) continue;

            genres.UnionWith(facts.Genres);
            actors.UnionWith(facts.Cast.Select(p => p.Name));
            directors.UnionWith(facts.Directors.Select(p => p.Name));
            if (facts.Language is { } language) languages.Add(language);
        }

        return new FilterOptions(
            Choices("Any genre", genres.Order(StringComparer.CurrentCultureIgnoreCase).Select(g => new FilterChoice(g, g))),
            actors.Order(StringComparer.CurrentCultureIgnoreCase).ToList(),
            directors.Order(StringComparer.CurrentCultureIgnoreCase).ToList(),
            Choices("Any decade", decades.OrderDescending()
                .Select(d => new FilterChoice(string.Create(CultureInfo.InvariantCulture, $"{d}s"), d))),
            Choices("Any language", languages.Select(code => new FilterChoice(TitleFilter.LanguageName(code), code))
                .OrderBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase)));
    }

    private static List<FilterChoice> Choices(string any, IEnumerable<FilterChoice> values) => [new(any, null), .. values];
}

/// <summary>
/// The filter box and the Filters panel of a poster grid. The page gives it the options its titles have
/// (<see cref="Offer"/>), reads <see cref="Current"/>, and filters again when <see cref="Changed"/> is raised.
/// </summary>
public sealed partial class FilterBarViewModel : ObservableObject
{
    private static readonly FilterChoice[] TypeChoices =
        [new("All types", null), new("Movies", TitleKind.Movie), new("Shows", TitleKind.Show)];

    private static readonly FilterChoice[] RatingChoices =
        [new("Any rating", null), new("★ 5+", 5.0), new("★ 6+", 6.0), new("★ 7+", 7.0), new("★ 8+", 8.0), new("★ 9+", 9.0)];

    private static readonly FilterChoice[] RuntimeChoices =
    [
        new("Any length", null),
        new("Up to 30 min", RuntimeBand.UpTo30),
        new("Up to 60 min", RuntimeBand.UpTo60),
        new("Up to 90 min", RuntimeBand.UpTo90),
        new("Up to 120 min", RuntimeBand.UpTo120),
        new("Over 120 min", RuntimeBand.Over120),
    ];

    private bool _quiet;

    public FilterBarViewModel(bool showType = false, bool showDownloaded = false, bool showUnwatched = false)
    {
        ShowType = showType;
        ShowDownloaded = showDownloaded;
        ShowUnwatched = showUnwatched;
        var none = FilterOptions.None;
        Genres = none.Genres;
        ActorNames = none.Actors;
        DirectorNames = none.Directors;
        Decades = none.Decades;
        Languages = none.Languages;
        SelectedType = TypeChoices[0];
        SelectedGenre = Genres[0];
        SelectedDecade = Decades[0];
        SelectedRating = RatingChoices[0];
        SelectedRuntime = RuntimeChoices[0];
        SelectedLanguage = Languages[0];
    }

    /// <summary>Anything typed or picked changed.</summary>
    public event Action? Changed;

    public bool ShowType { get; }

    public bool ShowDownloaded { get; }

    public bool ShowUnwatched { get; }

    public IReadOnlyList<FilterChoice> Types => TypeChoices;

    public IReadOnlyList<FilterChoice> Ratings => RatingChoices;

    public IReadOnlyList<FilterChoice> Runtimes => RuntimeChoices;

    [ObservableProperty]
    public partial IReadOnlyList<FilterChoice> Genres { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> ActorNames { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> DirectorNames { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<FilterChoice> Decades { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<FilterChoice> Languages { get; private set; }

    [ObservableProperty]
    public partial string? Text { get; set; } = "";

    // A list can push null while its entries are replaced; null filters nothing, and Offer puts the pick back.
    [ObservableProperty]
    public partial FilterChoice? SelectedType { get; set; }

    [ObservableProperty]
    public partial FilterChoice? SelectedGenre { get; set; }

    [ObservableProperty]
    public partial string? Actor { get; set; } = "";

    [ObservableProperty]
    public partial string? Director { get; set; } = "";

    [ObservableProperty]
    public partial FilterChoice? SelectedDecade { get; set; }

    [ObservableProperty]
    public partial FilterChoice? SelectedRating { get; set; }

    [ObservableProperty]
    public partial FilterChoice? SelectedRuntime { get; set; }

    [ObservableProperty]
    public partial FilterChoice? SelectedLanguage { get; set; }

    [ObservableProperty]
    public partial bool DownloadedOnly { get; set; }

    [ObservableProperty]
    public partial bool UnwatchedOnly { get; set; }

    /// <summary>The filter as picked. A half-typed name filters nothing until it is a name some title has.</summary>
    public TitleFilter Current => new(
        Text,
        SelectedType?.Value as TitleKind?,
        SelectedGenre?.Value as string,
        Known(ActorNames, Actor),
        Known(DirectorNames, Director),
        SelectedDecade?.Value as int?,
        SelectedRating?.Value as double?,
        SelectedRuntime?.Value as RuntimeBand?,
        SelectedLanguage?.Value as string,
        DownloadedOnly,
        UnwatchedOnly);

    /// <summary>How many filters of the panel are on; the text box is not one.</summary>
    public int ActiveCount
    {
        get
        {
            var filter = Current;
            object?[] picked =
            [
                filter.Kind, filter.Genre, filter.Actor, filter.Director, filter.Decade, filter.MinRating, filter.Runtime,
                filter.Language, filter.DownloadedOnly ? true : null, filter.UnwatchedOnly ? true : null,
            ];
            return picked.Count(value => value is not null);
        }
    }

    public bool HasActive => ActiveCount > 0;

    public string ButtonText => ActiveCount is > 0 and var count
        ? string.Create(CultureInfo.InvariantCulture, $"Filters ({count})")
        : "Filters";

    /// <summary>Takes the options of the titles now listed, keeping what is picked even if no title has it any more.</summary>
    public void Offer(FilterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _quiet = true;
        try
        {
            var genre = SelectedGenre;
            var decade = SelectedDecade;
            var language = SelectedLanguage;
            var actor = Actor;
            var director = Director;

            if (!Genres.SequenceEqual(options.Genres)) Genres = Keeping(options.Genres, genre);
            if (!ActorNames.SequenceEqual(options.Actors)) ActorNames = options.Actors;
            if (!DirectorNames.SequenceEqual(options.Directors)) DirectorNames = options.Directors;
            if (!Decades.SequenceEqual(options.Decades)) Decades = Keeping(options.Decades, decade);
            if (!Languages.SequenceEqual(options.Languages)) Languages = Keeping(options.Languages, language);

            SelectedGenre = genre ?? Genres[0];
            SelectedDecade = decade ?? Decades[0];
            SelectedLanguage = language ?? Languages[0];
            Actor = actor;
            Director = director;
        }
        finally
        {
            _quiet = false;
        }

        RaiseSummary();
    }

    /// <summary>Turns every filter of the panel off; the text stays.</summary>
    [RelayCommand]
    private void Clear()
    {
        _quiet = true;
        SelectedType = Types[0];
        SelectedGenre = Genres[0];
        Actor = "";
        Director = "";
        SelectedDecade = Decades[0];
        SelectedRating = Ratings[0];
        SelectedRuntime = Runtimes[0];
        SelectedLanguage = Languages[0];
        DownloadedOnly = false;
        UnwatchedOnly = false;
        _quiet = false;
        Raise();
    }

    partial void OnTextChanged(string? value) => Raise();

    partial void OnSelectedTypeChanged(FilterChoice? value) => Raise();

    partial void OnSelectedGenreChanged(FilterChoice? value) => Raise();

    partial void OnActorChanged(string? value) => Raise();

    partial void OnDirectorChanged(string? value) => Raise();

    partial void OnSelectedDecadeChanged(FilterChoice? value) => Raise();

    partial void OnSelectedRatingChanged(FilterChoice? value) => Raise();

    partial void OnSelectedRuntimeChanged(FilterChoice? value) => Raise();

    partial void OnSelectedLanguageChanged(FilterChoice? value) => Raise();

    partial void OnDownloadedOnlyChanged(bool value) => Raise();

    partial void OnUnwatchedOnlyChanged(bool value) => Raise();

    private void Raise()
    {
        if (_quiet) return;

        RaiseSummary();
        Changed?.Invoke();
    }

    private void RaiseSummary()
    {
        OnPropertyChanged(nameof(ActiveCount));
        OnPropertyChanged(nameof(HasActive));
        OnPropertyChanged(nameof(ButtonText));
    }

    private static IReadOnlyList<FilterChoice> Keeping(IReadOnlyList<FilterChoice> options, FilterChoice? picked) =>
        picked?.Value is null || options.Contains(picked) ? options : [.. options, picked];

    private static string? Known(IReadOnlyList<string> names, string? typed) =>
        string.IsNullOrWhiteSpace(typed)
            ? null
            : names.FirstOrDefault(n => string.Equals(n, typed.Trim(), StringComparison.OrdinalIgnoreCase));
}
