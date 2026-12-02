using ReelCabin.Core.Library;

namespace ReelCabin.Desktop.ViewModels;

/// <summary>A collection on the Collections page: a folder tile with its name, how many titles it holds and some of their posters.</summary>
public sealed class CollectionTileViewModel : PosterItemViewModel
{
    private const int PreviewCount = 4;

    private readonly Action<CollectionTileViewModel> _open;

    private CollectionTileViewModel(TileSource source, IReadOnlyList<PosterCardViewModel> previews, Action<CollectionTileViewModel> open)
        : base(source, $"c{source.Id}", source.Name)
    {
        Id = source.Id;
        Count = source.Count;
        Previews = previews;
        _open = open;
    }

    public int Id { get; }

    public int Count { get; }

    public string CountText => Plural.Of(Count, "title");

    /// <summary>Cards of their own for the first titles that have a poster, so the tile asks for pictures on its own.</summary>
    public IReadOnlyList<PosterCardViewModel> Previews { get; }

    public override bool IsLookingForPoster => Previews.Any(p => p.IsLookingForPoster);

    /// <param name="saved">Its watchlist titles, which count and lend their posters after the library's.</param>
    /// <param name="previous">The tile this collection had before, or null: an unchanged one is kept.</param>
    public static CollectionTileViewModel For(
        CollectionView collection, PosterLoader loader, Action<CollectionTileViewModel> open,
        IReadOnlyList<WatchlistEntry>? saved = null, CollectionTileViewModel? previous = null)
    {
        saved ??= [];
        var shown = collection.Titles.Where(t => t.PosterPath is not null)
            .Select(t => PosterCardViewModel.For(t, loader, _ => { }))
            .Concat(saved.Where(e => e.PosterPath is not null).Select(e => PosterCardViewModel.For(e, loader, _ => { }, _ => { })))
            .Take(PreviewCount).ToList();
        var source = new TileSource(
            collection.Id, collection.Name, collection.Titles.Count + saved.Count, string.Join('|', shown.Select(c => c.PosterPath)));
        if (previous is not null && previous.Source.Equals(source)) return previous;

        var previews = shown;
        foreach (var card in previews)
        {
            if (previous?.Previews.FirstOrDefault(p => p.PosterPath == card.PosterPath) is { } old) card.Inherit(old);
        }

        return new CollectionTileViewModel(source, previews, open);
    }

    public override void RequestPoster()
    {
        foreach (var preview in Previews) preview.RequestPoster();
    }

    public override void CancelPoster()
    {
        foreach (var preview in Previews) preview.CancelPoster();
    }

    protected override void OnOpen() => _open(this);

    private sealed record TileSource(int Id, string Name, int Count, string Posters);
}
