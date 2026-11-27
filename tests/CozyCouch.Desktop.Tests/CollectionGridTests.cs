using Avalonia.Headless.XUnit;
using CozyCouch.Core.Metadata;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Tests;

/// <summary>Collections on the Movies and Shows grids: the tiles, opening one, filtering, and leaving.</summary>
public class CollectionGridTests
{
    private readonly CardWorld _world = new();

    private void Seed()
    {
        _world.Library.TitleCards.Add(FakeLibrary.Card(1, "Alien", poster: "/a.jpg"));
        _world.Library.TitleCards.Add(FakeLibrary.Card(2, "Heat", poster: "/h.jpg"));
        _world.Library.TitleCards.Add(FakeLibrary.Card(3, "Prometheus"));
        _world.Library.TitleCards.Add(FakeLibrary.Card(4, "Alien Earth", TitleKind.Show, poster: "/e.jpg"));
        _world.Library.TitleCards.Add(FakeLibrary.Card(5, "Dark", TitleKind.Show));
        _world.AddCollection(1, "Alien saga", 1, 3, 4);
    }

    [AvaloniaFact]
    public async Task CollectionsComeFirst_AndTheirTitlesLeaveTheGrid()
    {
        Seed();

        var movies = await _world.Grid();

        Assert.Equal(["Alien saga", "Heat"], movies.Names());
        var tile = Assert.IsType<CollectionTileViewModel>(movies.Items[0]);
        Assert.Equal((1, 3, "3 titles"), (tile.Id, tile.Count, tile.CountText));
        Assert.Equal(["/a.jpg", "/e.jpg"], tile.Previews.Select(p => p.PosterPath).Order(StringComparer.Ordinal));
        var shows = await _world.Grid(TitleKind.Show);
        Assert.Equal(["Alien saga", "Dark"], shows.Names());
    }

    [AvaloniaFact]
    public async Task ACollectionIsListed_OnlyOnThePagesItHoldsATitleFor()
    {
        _world.Library.TitleCards.Add(FakeLibrary.Card(1, "Heat"));
        _world.Library.TitleCards.Add(FakeLibrary.Card(2, "Dark", TitleKind.Show));
        _world.AddCollection(1, "Crime", 1);

        Assert.Equal(["Crime"], (await _world.Grid()).Names());
        Assert.Equal(["Dark"], (await _world.Grid(TitleKind.Show)).Names());
    }

    [AvaloniaFact]
    public async Task Opening_ShowsEveryMember_AndBackReturnsTheGridAsItWas()
    {
        Seed();
        var grid = await _world.Grid();
        grid.ScrollOffset = 340;
        var scrolls = new List<double>();
        var focus = new List<(string? Key, int Place)>();
        grid.ScrollRequested += scrolls.Add;
        grid.FocusRequested += (key, place) => focus.Add((key, place));

        grid.Items[0].OpenCommand.Execute(null);

        Assert.True(grid.IsInCollection);
        Assert.Equal("Alien saga", grid.Heading);
        Assert.Equal(["Alien", "Alien Earth", "Prometheus"], grid.Names()); // movies and shows
        Assert.Equal(0, grid.ScrollOffset);

        grid.CloseCollectionCommand.Execute(null);

        Assert.False(grid.IsInCollection);
        Assert.Equal("Movies", grid.Heading);
        Assert.Equal(["Alien saga", "Heat"], grid.Names());
        Assert.Equal(340, grid.ScrollOffset);
        Assert.Equal([0, 340], scrolls);
        Assert.Equal([(null, 0), ("c1", 0)], focus);
    }

    [AvaloniaFact]
    public async Task AMemberOpensItsTitlePage()
    {
        Seed();
        var grid = await _world.Grid();
        grid.OpenCollection(1);

        grid.Card("Alien Earth").OpenCommand.Execute(null);

        Assert.Equal([4], _world.Opened);
    }

    [AvaloniaFact]
    public async Task TheFilter_FindsTitlesInsideCollections_AndCollectionsByName()
    {
        Seed();
        var grid = await _world.Grid();

        grid.FilterText = "prom";
        Assert.Equal(["Prometheus"], grid.Names());

        grid.FilterText = "alien";
        Assert.Equal(["Alien saga", "Alien"], grid.Names()); // the show is the Shows page's to find

        grid.FilterText = "zzz";
        Assert.Empty(grid.Items);
        Assert.Equal("Nothing matches", grid.EmptyTitle);

        grid.FilterText = "";
        Assert.Equal(["Alien saga", "Heat"], grid.Names());
    }

    [AvaloniaFact]
    public async Task TheFilter_InsideACollection_NarrowsIt_AndTheGridsComesBack()
    {
        Seed();
        var grid = await _world.Grid();
        grid.FilterText = "alien";

        grid.OpenCollection(1);
        Assert.Equal("", grid.FilterText);
        Assert.Equal(3, grid.Items.Count);

        grid.FilterText = "earth";
        Assert.Equal(["Alien Earth"], grid.Names());
        grid.FilterText = "zzz";
        Assert.Equal("Nothing matches", grid.EmptyTitle);

        grid.CloseCollection();
        Assert.Equal("alien", grid.FilterText);
        Assert.Equal(["Alien saga", "Alien"], grid.Names());
    }

    [AvaloniaFact]
    public async Task ARefresh_KeepsTheOpenCollection_AndFollowsItsName()
    {
        Seed();
        var grid = await _world.Grid();
        grid.OpenCollection(1);
        var alien = grid.Card("Alien");

        _world.Library.RenameCollection(1, "Xenomorphs");
        await grid.RefreshAsync();

        Assert.Equal("Xenomorphs", grid.Heading);
        Assert.Same(alien, grid.Card("Alien"));
    }

    [AvaloniaFact]
    public async Task ACollectionThatGoes_WhileOpen_LeadsBackToTheGrid()
    {
        Seed();
        var grid = await _world.Grid();
        grid.OpenCollection(1);

        _world.Library.DeleteCollection(1);
        await grid.RefreshAsync();

        Assert.False(grid.IsInCollection);
        Assert.Equal(["Alien", "Heat", "Prometheus"], grid.Names());
    }

    [AvaloniaFact]
    public async Task AnUnchangedLibrary_KeepsTheTilesAndCards()
    {
        Seed();
        var grid = await _world.Grid();
        var before = grid.Items.ToList();
        var resets = 0;
        grid.Items.CollectionChanged += (_, _) => resets++;

        await grid.RefreshAsync();

        Assert.Equal(0, resets);
        Assert.Equal(before, grid.Items);
    }

    [AvaloniaFact]
    public async Task HiddenMembers_ShowOnlyWithShowHidden()
    {
        _world.Library.TitleCards.Add(FakeLibrary.Card(1, "Heat"));
        _world.Library.TitleCards.Add(FakeLibrary.Card(2, "Ronin", hidden: true));
        _world.AddCollection(1, "Crime", 1, 2);
        var grid = await _world.Grid();
        Assert.Equal(1, Assert.IsType<CollectionTileViewModel>(grid.Items[0]).Count);

        grid.ShowHidden = true;
        await Ui.WaitUntil(() => grid.Items[0] is CollectionTileViewModel { Count: 2 });
    }

    [AvaloniaFact]
    public async Task AViewer_SeesNoCollections()
    {
        Seed();
        _world.Capabilities = AppCapabilities.Local with { CanEditLibrary = false };

        var grid = await _world.Grid();

        Assert.Equal(["Alien", "Heat", "Prometheus"], grid.Names());
    }

    [AvaloniaFact]
    public async Task TheHeaderCommands_RenameAndDeleteTheOpenCollection()
    {
        Seed();
        var grid = await _world.Grid();
        grid.OpenCollection(1);
        _world.NameAnswer = "Xenomorphs";

        await grid.RenameCollectionCommand.ExecuteAsync(null);

        Assert.Contains("renamecollection:1:Xenomorphs", _world.Library.Edits);
        Assert.Equal("Xenomorphs", grid.Heading);
        Assert.Equal("Alien saga", _world.NamesAsked[0].Name);

        _world.ConfirmAnswer = false;
        await grid.DeleteCollectionCommand.ExecuteAsync(null);
        Assert.True(grid.IsInCollection);

        _world.ConfirmAnswer = true;
        await grid.DeleteCollectionCommand.ExecuteAsync(null);

        Assert.Contains("deletecollection:1", _world.Library.Edits);
        Assert.False(grid.IsInCollection);
        Assert.Equal("Delete the collection \"Xenomorphs\"? Its titles stay in the library. Files stay on disk.", _world.Confirmations[^1]);
    }

    [AvaloniaFact]
    public async Task ATilesMenu_OpensRenamesAndDeletes()
    {
        Seed();
        var grid = await _world.Grid();
        var menu = grid.Items[0].MenuEntries();

        Assert.Equal(["Open", "-", "Rename", "Delete collection"], menu.Headers());
        await menu.Choose("Open");
        Assert.True(grid.IsInCollection);
    }
}
