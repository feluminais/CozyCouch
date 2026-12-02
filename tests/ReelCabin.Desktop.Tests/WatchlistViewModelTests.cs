using Avalonia.Headless.XUnit;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public class WatchlistViewModelTests
{
    private readonly ActivityHub _hub = new();
    private readonly FakeLibrary _library = new();
    private readonly FakeWatchlist _watchlist = new();
    private readonly FakeSearch _search = new();
    private readonly List<int> _opened = [];
    private readonly List<(int TmdbId, TitleKind Kind)> _online = [];

    private WatchlistViewModel Watchlist() =>
        new(_watchlist, _hub, Posters.None(), _opened.Add, (id, kind) => _online.Add((id, kind)));

    private BrowseViewModel Browse(BrowseTarget target) =>
        new(target, Services(), null, _opened.Add, (id, kind) => _online.Add((id, kind)), () => { });

    private TitleServices Services() => new(
        _library, _search, _hub, Posters.None(), new PlaybackLauncher(new FakePlayback(), _hub, _ => Task.FromResult<bool?>(false)),
        () => null, _ => Task.FromResult(false), _ => Task.FromResult(false), () => Task.CompletedTask)
    {
        Watchlist = _watchlist,
    };

    [AvaloniaFact]
    public async Task Watchlist_MarksDownloadedTitles_AndOpensTheRightPage()
    {
        _watchlist.Listed.Add(FakeWatchlist.Entry(1, "Here", libraryId: 7));
        _watchlist.Listed.Add(FakeWatchlist.Entry(2, "Away", TitleKind.Show));
        var page = Watchlist();

        await page.RefreshAsync();
        foreach (var card in page.Items) card.OpenCommand.Execute(null);

        Assert.Equal(["Downloaded · 2000 · Movie", "2000 · Show"], page.Items.Cast<PosterCardViewModel>().Select(i => i.Subtitle));
        Assert.Equal([7], _opened);
        Assert.Equal([(2, TitleKind.Show)], _online);
    }

    [AvaloniaFact]
    public async Task Watchlist_FiltersAtOnce_AndSaysWhenNothingMatches()
    {
        _watchlist.Listed.Add(FakeWatchlist.Entry(1, "Heat", genres: "Crime"));
        _watchlist.Listed.Add(FakeWatchlist.Entry(2, "Coco", genres: "Animation"));
        var page = Watchlist();
        await page.RefreshAsync();
        Assert.Equal(["Any genre", "Animation", "Crime"], page.Filter.Genres.Select(g => g.Label));

        page.Filter.SelectedGenre = page.Filter.Genres[2];

        Assert.Equal(["Heat"], page.Items.Select(i => i.Name));
        Assert.Equal("Filters (1)", page.Filter.ButtonText);

        page.Filter.Text = "co";
        Assert.True(page.ShowEmpty);
        Assert.Equal("Nothing matches", page.EmptyTitle);

        page.Filter.ClearCommand.Execute(null);
        Assert.Equal(["Coco"], page.Items.Select(i => i.Name));
    }

    [AvaloniaFact]
    public async Task Watchlist_KeepsAPickedFilter_WhenTheOptionsChange()
    {
        _watchlist.Listed.Add(FakeWatchlist.Entry(1, "Heat", genres: "Crime"));
        _watchlist.Listed.Add(FakeWatchlist.Entry(2, "Coco", genres: "Animation"));
        var page = Watchlist();
        await page.RefreshAsync();
        page.Filter.SelectedGenre = page.Filter.Genres.Single(g => g.Label == "Crime");

        _watchlist.Remove(1, TitleKind.Movie);
        await page.RefreshAsync();

        Assert.Equal("Crime", page.Filter.Current.Genre);
        Assert.Empty(page.Items);
    }

    [AvaloniaFact]
    public async Task Watchlist_RemovesFromTheCardMenu()
    {
        _watchlist.Listed.Add(FakeWatchlist.Entry(1, "Heat"));
        var page = Watchlist();
        await page.RefreshAsync();

        var remove = page.Items[0].MenuEntries().Single(e => e.Header == WatchlistViewModel.RemoveEntry);
        await remove.Run!();

        Assert.Empty(_watchlist.Entries());
    }

    [AvaloniaFact]
    public async Task Browse_ListsTheLibrary_ThenTheWatchlist_ThenTmdb_WithoutRepeats()
    {
        var facts = new TitleFacts([], [new PersonRef(5, "Ann")], []);
        _library.TitleCards.Add(FakeLibrary.Card(1, "Owned") with { Facts = facts, TmdbId = 100 });
        _library.Recent.Add(_library.TitleCards[0]);
        _watchlist.Listed.Add(FakeWatchlist.Entry(200, "Saved") with { Facts = facts });
        _search.Credits = new PersonCredits([Candidate(100, "Owned"), Candidate(200, "Saved"), Candidate(300, "Other")], []);
        var page = Browse(BrowseTarget.Of(new Facet(FacetKind.Actor, "Ann", 2, 5)));

        await page.RefreshAsync();
        await page.CreditsTask;

        Assert.Equal(["Owned", "Saved", "Other"], page.Items.Select(i => i.Name));
        Assert.Equal("Watchlist · 2000 · Movie", ((PosterCardViewModel)page.Items[1]).Subtitle);
        Assert.Null(page.Note);
    }

    [AvaloniaFact]
    public async Task Browse_SaysWhenTmdbCannotBeReached()
    {
        var page = Browse(BrowseTarget.Of(new PersonCandidate(5, "Ann", "Acting")));

        await page.RefreshAsync();
        await page.CreditsTask;

        Assert.Equal(BrowseViewModel.UnavailableNote, page.Note);
        Assert.False(page.ShowEmpty);
    }

    [AvaloniaTheory]
    [InlineData(UnavailableReason.RateLimited, "TMDB request limit reached. Try again later.")]
    [InlineData(UnavailableReason.KeyRejected, "TMDB rejected the key. Check it in Settings.")]
    [InlineData(UnavailableReason.NoKey, "Add a TMDB key in Settings")]
    [InlineData(UnavailableReason.ServerError, "TMDB isn't answering. Try again later.")]
    public async Task Browse_SaysWhyTmdbGaveNoCredits(UnavailableReason reason, string note)
    {
        _search.Problem = new MetadataProblem(reason, ApiService.Tmdb);
        var page = Browse(BrowseTarget.Of(new PersonCandidate(5, "Ann", "Acting")));

        await page.RefreshAsync();
        await page.CreditsTask;

        Assert.Equal(note, page.Note);
    }

    private static SearchCandidate Candidate(int id, string name) =>
        new(id, TitleKind.Movie, name, null, 2000, 1, null, null, null);
}
