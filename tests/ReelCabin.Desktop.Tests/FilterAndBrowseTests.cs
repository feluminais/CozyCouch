using Avalonia.Headless.XUnit;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public class FilterAndBrowseTests
{
    private static readonly TitleFacts Crime = new(["Crime"], [], []);
    private static readonly TitleFacts Family = new(["Animation"], [], []);

    private readonly ActivityHub _hub = new();
    private readonly FakeLibrary _library = new();

    private async Task<TitleGridViewModel> Grid()
    {
        var grid = new TitleGridViewModel(TitleKind.Movie, _library, _hub, Posters.None(), new PageActions(_ => { }, _ => { }, _ => { }));
        await grid.RefreshAsync();
        return grid;
    }

    [AvaloniaFact]
    public async Task APanelFilter_NarrowsTheGrid_AndClearingBringsItBack()
    {
        _library.TitleCards.Add(FakeLibrary.Card(1, "Heat") with { Facts = Crime });
        _library.TitleCards.Add(FakeLibrary.Card(2, "Ronin") with { Facts = Crime });
        _library.TitleCards.Add(FakeLibrary.Card(3, "Coco") with { Facts = Family });
        var grid = await Grid();
        Assert.Equal(["Coco", "Heat", "Ronin"], grid.Items.Select(i => i.Name));

        grid.Filter.SelectedGenre = grid.Filter.Genres.Single(g => g.Label == "Crime");

        Assert.Equal(["Heat", "Ronin"], grid.Items.Select(i => i.Name).Order());

        grid.Filter.ClearCommand.Execute(null);
        Assert.Equal(["Coco", "Heat", "Ronin"], grid.Items.Select(i => i.Name));
    }

    [AvaloniaFact]
    public async Task TheSeenSwitch_ListsOnlyTitlesInTheStatePicked_AndAnyListsThemAll()
    {
        _library.TitleCards.Add(FakeLibrary.Card(1, "Seen") with { Watched = true });
        _library.TitleCards.Add(FakeLibrary.Card(2, "New") with { State = new CardState(true, false, false, false, true, false) });
        _library.TitleCards.Add(FakeLibrary.Card(3, "Halfway") with { State = new CardState(true, true, false, false, true, false) });
        _library.TitleCards.Add(FakeLibrary.Card(4, "Some episodes") with { State = new CardState(true, false, true, false, true, false) });
        var grid = await Grid();
        var filter = grid.Filter;
        SeenOption Option(string label) => filter.SeenOptions.Single(o => o.Label == label);

        filter.PickSeenCommand.Execute(Option("Watched"));
        Assert.Equal(["Seen"], grid.Items.Select(i => i.Name));
        Assert.Equal(["Watched"], filter.SeenOptions.Where(o => o.IsSelected).Select(o => o.Label));
        Assert.Equal(1, filter.ActiveCount);

        filter.PickSeenCommand.Execute(Option("Started"));
        Assert.Equal(["Halfway", "Some episodes"], grid.Items.Select(i => i.Name));

        filter.PickSeenCommand.Execute(Option("Unwatched"));
        Assert.Equal(["New"], grid.Items.Select(i => i.Name));

        filter.ClearCommand.Execute(null);
        Assert.Equal(4, grid.Items.Count);
        Assert.Equal(["Any"], filter.SeenOptions.Where(o => o.IsSelected).Select(o => o.Label));
    }

    [AvaloniaFact]
    public async Task Palette_OffersGenresAndPeople_AndOpensTheirPage()
    {
        var opened = new List<BrowseTarget>();
        var search = new FakeSearch
        {
            OnSearch = (_, _) => Task.FromResult(
                new SearchResults([], [], OnlineState.Ok, [new PersonCandidate(7, "Dram Ham", "Acting")])),
        };
        var clock = new ManualClock();
        var palette = new SearchPaletteViewModel(
            search, _library,
            new PaletteActions(_ => { }, (_, _) => { }, () => { }, () => Task.CompletedTask, () => { }, opened.Add),
            _hub, clock, () => { }, facets: new Fixed(new Facet(FacetKind.Genre, "Drama", 3)));

        palette.Query = "dram";
        await Ui.WaitUntil(() => palette.LibraryTask.IsCompleted);
        clock.Advance(SearchPaletteViewModel.OnlineDelay);
        await Ui.WaitUntil(() => palette.Settled.IsCompleted);

        Assert.Equal(["Browse", "Drama", "Online", "Dram Ham"], palette.Rows.Select(r => r.Text));
        Assert.Equal(["Genre · 3", "Person"], palette.Rows.Where(r => r.IsSelectable).Select(r => r.Detail));

        foreach (var row in palette.Rows.Where(r => r.IsSelectable).ToList()) row.OpenCommand.Execute(null);

        Assert.Equal(["Drama", "Dram Ham"], opened.Select(t => t.Name));
    }

    private sealed class Fixed(params Facet[] facets) : IFacetSearch
    {
        public IReadOnlyList<Facet> Find(string query, int limit) => facets;
    }
}
