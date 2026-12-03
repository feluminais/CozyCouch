using Avalonia.Headless.XUnit;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Settings;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

/// <summary>The episode graph's source picker: Auto, TMDB, IMDb from OMDb, and the IMDb pack.</summary>
public class EpisodeGraphSourceTests
{
    private readonly ActivityHub _hub = new();
    private readonly Titles _t;

    public EpisodeGraphSourceTests()
    {
        _hub.SetOnline(true);
        _hub.SetKeyState(KeyState.Ok);
        _t = new Titles(new FakeLibrary(), _hub);
    }

    // Episode 1: both sources, IMDb's from the pack. Episode 2: both, IMDb's from OMDb. Episode 3: TMDB only.
    private void AddSeason(RatingSource lead = RatingSource.Tmdb)
    {
        EpisodeDetails Episode(int number, double tmdb, double? imdb, ImdbOrigin? from)
        {
            var pick = RatingProjection.Pick(tmdb, imdb, lead)!.Value;
            return new EpisodeDetails(1, number, $"Episode {number}", 45, new DateOnly(2020, 1, number), Rating: pick.Value,
                TmdbRating: tmdb, RatingFrom: pick.Source, ImdbRating: imdb, ImdbFrom: from);
        }

        _t.Search.Seasons[(2190, 1)] = new SeasonDetails(1,
        [
            Episode(1, 7.0, 8.0, ImdbOrigin.File),
            Episode(2, 6.0, 9.0, ImdbOrigin.Omdb),
            Episode(3, 5.0, null, null),
        ]);
    }

    private EpisodeGraphViewModel Graph(
        RatingSource lead = RatingSource.Tmdb, GridSources? sources = null, RatingVisibility? ratings = null,
        Action<GridRatings>? open = null, Action<GridRatings>? save = null) =>
        new(2190, [1], _t.Search, (_, _) => Task.FromResult<string?>(null), library: true, ratings, _hub, "South Park")
        {
            LeadRating = lead,
            Sources = sources ?? GridSources.All,
            OpenSourceSettings = open,
            SaveSource = save,
        };

    private static double?[] Cells(EpisodeGraphViewModel graph) => graph.Seasons[0].Episodes.Select(e => e.Rating).ToArray();

    [AvaloniaFact]
    public async Task EachSource_ShowsOnlyItsOwnScores_AndSaysWhyACellIsEmpty()
    {
        AddSeason();
        var graph = Graph();
        await graph.LoadAsync();

        Assert.Equal([7.0, 6.0, 5.0], Cells(graph));

        graph.Source = GridRatings.Tmdb;
        Assert.Equal([7.0, 6.0, 5.0], Cells(graph));

        graph.Source = GridRatings.Imdb;
        Assert.Equal([null, 9.0, null], Cells(graph));
        Assert.Equal("No IMDb rating from OMDb", graph.Seasons[0].Episodes[0].RatingNote);

        graph.Source = GridRatings.ImdbPack;
        Assert.Equal([8.0, null, null], Cells(graph));
        Assert.Equal("Not in the IMDb pack", graph.Seasons[0].Episodes[1].RatingNote);

        // Empty cells of one source are not missing ratings: Auto still has a score for every episode.
        Assert.Empty(graph.MissingRatings);
        Assert.Empty(_hub.Recent);
    }

    [AvaloniaFact]
    public async Task Auto_MarksACellThatFellBackToTheOtherSource()
    {
        AddSeason(RatingSource.Imdb);
        var graph = Graph(RatingSource.Imdb);
        await graph.LoadAsync();

        Assert.Equal([8.0, 9.0, 5.0], Cells(graph));
        Assert.Equal([false, false, true], graph.Seasons[0].Episodes.Select(e => e.IsFallback));
        Assert.Equal("From TMDB", graph.FallbackLegend);

        graph.Source = GridRatings.Tmdb;
        Assert.All(graph.Seasons[0].Episodes, e => Assert.False(e.IsFallback));
        Assert.Null(graph.FallbackLegend);
    }

    [AvaloniaFact]
    public async Task TheHoverCard_SaysWhereEachScoreCameFrom()
    {
        AddSeason();
        var graph = Graph();
        await graph.LoadAsync();

        graph.Card.Show(graph.Seasons[0].Episodes[0]);
        Assert.Equal(["TMDB API", "IMDb pack"], graph.Card.Ratings.Select(r => r.Origin));

        graph.Card.Show(graph.Seasons[0].Episodes[1]);
        Assert.Equal(["TMDB API", "OMDb API"], graph.Card.Ratings.Select(r => r.Origin));
        Assert.Equal("Edited", CardRating.OriginOf(new RatingPick(8, RatingSource.Imdb, IsEdited: true), imdbFromFile: true));
    }

    [AvaloniaFact]
    public async Task ASourceThisPcHasNotSetUp_OpensSettings_AndKeepsTheCellsAsTheyWere()
    {
        AddSeason();
        var opened = new List<GridRatings>();
        var saved = new List<GridRatings>();
        var graph = Graph(sources: new GridSources(Tmdb: true, Omdb: true, Pack: false), open: opened.Add, save: saved.Add);
        await graph.LoadAsync();

        var pack = graph.SourceOptions.Single(o => o.Value == GridRatings.ImdbPack);
        Assert.False(pack.IsAvailable);
        Assert.Equal("Download the IMDb pack in Settings", pack.Tip);
        graph.PickSourceCommand.Execute(pack);

        Assert.Equal([GridRatings.ImdbPack], opened);
        Assert.Equal(GridRatings.Auto, graph.Source);
        Assert.Empty(saved);

        graph.PickSourceCommand.Execute(graph.SourceOptions.Single(o => o.Value == GridRatings.Imdb));
        Assert.Equal(GridRatings.Imdb, graph.Source);
        Assert.Equal([GridRatings.Imdb], saved);
        Assert.True(graph.SourceOptions.Single(o => o.Value == GridRatings.Imdb).IsSelected);
    }

    [AvaloniaFact]
    public async Task ASavedSourceThatIsNoLongerSetUp_ShowsAuto()
    {
        AddSeason();
        var graph = Graph(sources: new GridSources(Tmdb: true, Omdb: false, Pack: false));
        graph.Source = GridRatings.ImdbPack;
        await graph.LoadAsync();

        Assert.Equal(GridRatings.Auto, graph.ShownSource);
        Assert.Equal([7.0, 6.0, 5.0], Cells(graph));

        graph.Follow(GridSources.All, GridRatings.ImdbPack, dataRevision: 0); // the pack was downloaded meanwhile
        Assert.Equal([8.0, null, null], Cells(graph));
    }

    // A show keyed by its IMDb number was found through OMDb; TMDB answers for it once a TMDB key found it there.
    [AvaloniaTheory]
    [InlineData(TitleSource.Tmdb, new[] { "Auto", "IMDb", "TMDB", "IMDb pack" })]
    [InlineData(TitleSource.Omdb, new[] { "Auto", "IMDb", "IMDb pack" })]
    [InlineData(TitleSource.None, new[] { "Auto", "IMDb", "IMDb pack" })]
    public async Task AShowKeyedByItsImdbNumber_IsOfferedTmdb_OnceTmdbAnswersItsSeasons(TitleSource from, string[] offered)
    {
        _t.Search.Seasons[(-944947, 1)] = new SeasonDetails(1,
            [new EpisodeDetails(1, 1, "Winter Is Coming", 60, new DateOnly(2011, 4, 17), Rating: 8.0, TmdbRating: 8.0, RatingFrom: RatingSource.Tmdb)])
        {
            From = from,
        };
        var graph = new EpisodeGraphViewModel(-944947, [1], _t.Search, (_, _) => Task.FromResult<string?>(null), library: true, hub: _hub);

        Assert.Equal(["Auto", "IMDb", "IMDb pack"], graph.SourceOptions.Select(o => o.Label));
        await graph.LoadAsync();

        Assert.Equal(offered, graph.SourceOptions.Select(o => o.Label));
    }

    [AvaloniaTheory]
    [InlineData(true, true, new[] { "Auto", "IMDb", "TMDB", "IMDb pack" }, true)]
    [InlineData(false, true, new[] { "Auto", "IMDb", "IMDb pack" }, true)]
    [InlineData(true, false, new[] { "Auto", "TMDB" }, false)]
    public void ASourceTurnedOff_IsNotOffered(bool tmdb, bool imdb, string[] offered, bool picker)
    {
        var graph = Graph(ratings: new RatingVisibility { Tmdb = tmdb, Imdb = imdb });

        Assert.Equal(offered, graph.SourceOptions.Select(o => o.Label));
        Assert.Equal(picker, graph.ShowSourcePicker);
    }

    [AvaloniaFact]
    public async Task StoredRatingsThatChanged_LoadTheSeasonsAgain_AndTheMissingCountFollows()
    {
        _t.Search.Seasons[(2190, 1)] = new SeasonDetails(1, [new EpisodeDetails(1, 1, "Cartman", 22, new DateOnly(1997, 8, 13), Rating: 8.0)]);
        var graph = Graph(RatingSource.Imdb, ratings: RatingVisibility.All with { Tmdb = false },
            sources: new GridSources(Tmdb: true, Omdb: false, Pack: true));
        graph.Follow(new GridSources(Tmdb: true, Omdb: false, Pack: true), GridRatings.Auto, dataRevision: 1);
        await graph.LoadAsync();
        var entry = Assert.Single(_hub.Recent);
        Assert.Equal("The IMDb pack has no rating.", entry.Hint);

        // The pack loaded and gave the episode its score.
        _t.Search.Seasons[(2190, 1)] = new SeasonDetails(1,
            [new EpisodeDetails(1, 1, "Cartman", 22, new DateOnly(1997, 8, 13), ImdbRating: 8.6, ImdbFrom: ImdbOrigin.File)]);
        _t.Search.SeasonRequests.Clear();
        graph.Follow(new GridSources(Tmdb: true, Omdb: false, Pack: true), GridRatings.Auto, dataRevision: 2);
        await Ui.WaitUntil(() => !graph.IsLoading && graph.Seasons[0].Episodes[0].Rating is not null);

        Assert.Equal([(2190, 1)], _t.Search.SeasonRequests);
        Assert.Equal(8.6, graph.Seasons[0].Episodes[0].Rating);
        Assert.Empty(graph.MissingRatings);
        Assert.Empty(_hub.Recent);

        graph.Follow(new GridSources(Tmdb: true, Omdb: false, Pack: true), GridRatings.Auto, dataRevision: 2);
        Assert.Single(_t.Search.SeasonRequests); // the same data: nothing to load
    }
}
