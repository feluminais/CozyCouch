using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>A genre or actor under a title's description; <see cref="Open"/> shows its page in Browse.</summary>
/// <param name="Separated">A dot goes before it: it is not the first one.</param>
/// <param name="Role">The actor's character; null for a genre, or when the source gives none.</param>
public sealed record FactLink(string Name, string? Role, bool Separated, IRelayCommand Open)
{
    public bool HasRole => Role is not null;
}

/// <summary>
/// The genres and cast under a title's description. The first-billed names come with the title; the whole cast, with
/// roles, arrives when the source has answered, and replaces them. A page refresh that brings only the names again keeps
/// the whole cast it already has for the same title.
/// </summary>
public sealed partial class TitleFactsBlock(Action<BrowseTarget>? openBrowse) : ObservableObject
{
    /// <summary>How many actors show before "Show all".</summary>
    public const int Shown = 8;

    private (int TmdbId, TitleKind Kind)? _key;
    private IReadOnlyList<CastMember> _names = [];
    private IReadOnlyList<CastMember>? _full;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGenres), nameof(HasAny))]
    public partial IReadOnlyList<FactLink> Genres { get; private set; } = [];

    public bool HasGenres => Genres.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCast), nameof(HasAny))]
    public partial IReadOnlyList<FactLink> Cast { get; private set; } = [];

    public bool HasCast => Cast.Count > 0;

    public bool HasAny => HasGenres || HasCast;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    public partial bool Expanded { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    public partial bool CanExpand { get; private set; }

    private int _count;

    public string ToggleText => Expanded ? "Show less" : $"Show all {_count}";

    /// <summary>What the title itself carries: its genres and first-billed names. Null clears the block.</summary>
    public void ShowFacts(int? tmdbId, TitleKind kind, TitleFacts? facts)
    {
        Keep(tmdbId, kind);
        Genres = (facts?.Genres ?? []).Select((g, i) => new FactLink(g, null, i > 0, new RelayCommand(() => OpenGenre(g)))).ToList();
        _names = facts?.Cast.Select(p => new CastMember(p.Id, p.Name)).ToList() ?? [];
        Rebuild();
    }

    /// <summary>The whole cast the source sent for the title; null keeps what is shown.</summary>
    public void ShowCast(int tmdbId, TitleKind kind, IReadOnlyList<CastMember>? cast)
    {
        if (cast is null || _key != (tmdbId, kind)) return;

        _full = cast;
        Rebuild();
    }

    private void Keep(int? tmdbId, TitleKind kind)
    {
        var key = tmdbId is { } id ? (id, kind) : ((int, TitleKind)?)null;
        if (key == _key) return;

        _key = key;
        _full = null;
        Expanded = false;
    }

    private void Rebuild()
    {
        var all = _full is { Count: > 0 } ? _full : _names;
        _count = all.Count;
        CanExpand = all.Count > Shown;
        if (!CanExpand) Expanded = false;
        OnPropertyChanged(nameof(ToggleText));
        Cast = (Expanded ? all : all.Take(Shown))
            .Select((m, i) => new FactLink(m.Name, m.Role, i > 0, new RelayCommand(() => OpenPerson(m))))
            .ToList();
    }

    [RelayCommand]
    private void Toggle()
    {
        Expanded = !Expanded;
        Rebuild();
    }

    private void OpenGenre(string genre) => openBrowse?.Invoke(BrowseTarget.Of(new Facet(FacetKind.Genre, genre, 0)));

    // The person's page: their titles in the library and, for a TMDB person, what else they acted in. OMDb's made-up
    // ids are negative and mean nothing to TMDB.
    private void OpenPerson(CastMember person) =>
        openBrowse?.Invoke(BrowseTarget.Of(new Facet(FacetKind.Actor, person.Name, 0, Math.Max(person.Id, 0))));
}
