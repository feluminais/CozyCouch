using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>
/// A page that is one grid of poster cards under a heading: the Watchlist, and the results of a genre, person or decade.
/// A page switches on what it has of a filter bar, a sort list, a way back, a selection and a note.
/// </summary>
public abstract partial class CardPageViewModel : PageViewModel, ICardPage, ISelectionPage
{
    private readonly Action? _back;

    /// <param name="canSelect">Several cards can be selected; the page says what can be done with them.</param>
    /// <param name="back">Returns to the page before this one; null for a page the sidebar opens.</param>
    protected CardPageViewModel(string title, bool canSelect = false, Action? back = null)
        : base(title)
    {
        _back = back;
        Selection = new CardSelection(() => Items!.OfType<PosterCardViewModel>(), canSelect, SelectionEntries);
    }

    /// <summary>What the selection bar offers for the selected cards.</summary>
    protected virtual IReadOnlyList<MenuEntry> SelectionEntries(IReadOnlyList<PosterCardViewModel> cards) => [];

    public BulkObservableCollection<PosterItemViewModel> Items { get; } = new();

    public CardSelection Selection { get; }

    /// <summary>The filter bar, or null.</summary>
    public virtual FilterBarViewModel? Filter => null;

    public bool HasFilter => Filter is not null;

    /// <summary>The names of the sort orders; empty for a page with one order.</summary>
    public virtual IReadOnlyList<string> SortLabels => [];

    public bool HasSort => SortLabels.Count > 0;

    public virtual int SortIndex { get; set; }

    public bool CanGoBack => _back is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    public partial bool IsLoaded { get; protected set; }

    /// <summary>A line above the grid ("Loading from TMDB…"); null when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote), nameof(ShowEmpty))]
    public partial string? Note { get; protected set; }

    public bool HasNote => Note is not null;

    public bool ShowEmpty => IsLoaded && Items.Count == 0 && Note is null;

    public virtual string EmptyTitle => "Nothing matches";

    public virtual string EmptyHint => "";

    public bool HasEmptyHint => EmptyHint.Length > 0;

    public event Action<string?, int>? FocusRequested;

    public override void Closed() => Selection.Clear();

    public async Task AfterEditAsync(IReadOnlyList<PosterItemViewModel> items)
    {
        var from = items.Count > 0 ? items[0] : null;
        var place = from is null ? 0 : Items.IndexOf(from);
        Selection.Clear();
        await RefreshAsync();
        FocusRequested?.Invoke(from?.Key, place);
    }

    /// <summary>Puts these cards on the page, changing as little of the grid as it can.</summary>
    protected void Show(IReadOnlyList<PosterItemViewModel> items)
    {
        if (!PosterCards.SameCards(Items, items))
        {
            CollectionUpdate.Apply(Items, items);
            Selection.Sync();
        }

        OnPropertyChanged(nameof(ShowEmpty));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyHint));
        OnPropertyChanged(nameof(HasEmptyHint));
    }

    [RelayCommand]
    private void Back() => GoBack();

    public override bool GoBack()
    {
        _back?.Invoke();
        return _back is not null;
    }
}
