using ReelCabin.Core.Metadata;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public sealed class TitleFactsBlockTests
{
    private readonly List<BrowseTarget> _opened = [];
    private readonly TitleFactsBlock _block;

    public TitleFactsBlockTests() => _block = new TitleFactsBlock(_opened.Add);

    private static TitleFacts Facts(int actors, params string[] genres) =>
        new(genres, Enumerable.Range(1, actors).Select(i => new PersonRef(i, $"Actor {i}")).ToList(), []);

    private static List<CastMember> Cast(int count) =>
        Enumerable.Range(1, count).Select(i => new CastMember(i, $"Actor {i}", $"Role {i}")).ToList();

    [Fact]
    public void TheFirstBilledNames_ShowUntilTheWholeCastArrives()
    {
        _block.ShowFacts(949, TitleKind.Movie, Facts(5, "Crime", "Drama"));

        Assert.Equal(["Crime", "Drama"], _block.Genres.Select(g => g.Name));
        Assert.Equal([false, true], _block.Genres.Select(g => g.Separated));
        Assert.Equal(5, _block.Cast.Count);
        Assert.All(_block.Cast, c => Assert.False(c.HasRole));
        Assert.False(_block.CanExpand);
    }

    [Fact]
    public void ALongCast_ShowsTheFirstEight_AndExpandsToAll()
    {
        _block.ShowFacts(949, TitleKind.Movie, Facts(3));
        _block.ShowCast(949, TitleKind.Movie, Cast(64));

        Assert.Equal(TitleFactsBlock.Shown, _block.Cast.Count);
        Assert.Equal("Role 1", _block.Cast[0].Role);
        Assert.Equal("Show all 64", _block.ToggleText);

        _block.ToggleCommand.Execute(null);
        Assert.Equal(64, _block.Cast.Count);
        Assert.Equal("Show less", _block.ToggleText);

        _block.ToggleCommand.Execute(null);
        Assert.Equal(TitleFactsBlock.Shown, _block.Cast.Count);
    }

    [Fact]
    public void ARefreshOfTheSameTitle_KeepsTheWholeCast_AndItsExpansion()
    {
        _block.ShowFacts(949, TitleKind.Movie, Facts(3));
        _block.ShowCast(949, TitleKind.Movie, Cast(20));
        _block.ToggleCommand.Execute(null);

        _block.ShowFacts(949, TitleKind.Movie, Facts(3));

        Assert.Equal(20, _block.Cast.Count);
        Assert.True(_block.Expanded);
    }

    [Fact]
    public void AnotherTitle_DropsTheCastOfTheLast_AndALateAnswerForItIsIgnored()
    {
        _block.ShowFacts(949, TitleKind.Movie, Facts(3));
        _block.ShowCast(949, TitleKind.Movie, Cast(20));

        _block.ShowFacts(1399, TitleKind.Show, Facts(2));
        _block.ShowCast(949, TitleKind.Movie, Cast(30));

        Assert.Equal(2, _block.Cast.Count);
        Assert.False(_block.Expanded);
    }

    [Fact]
    public void NothingKnown_ShowsNothing()
    {
        _block.ShowFacts(949, TitleKind.Movie, null);

        Assert.False(_block.HasAny);
    }

    [Fact]
    public void Names_OpenTheirBrowsePage_WithTmdbsPersonIdOnly()
    {
        _block.ShowFacts(949, TitleKind.Movie, Facts(0, "Crime"));
        _block.ShowCast(949, TitleKind.Movie, [new CastMember(1158, "Al Pacino", "Vincent Hanna"), new CastMember(-77, "Omdb Name")]);

        _block.Genres[0].Open.Execute(null);
        _block.Cast[0].Open.Execute(null);
        _block.Cast[1].Open.Execute(null);

        Assert.Equal(["Crime", "Al Pacino", "Omdb Name"], _opened.Select(t => t.Name));
        Assert.Equal([0, 1158, 0], _opened.Select(t => t.PersonId));
        Assert.True(_opened[1].Acting);
    }
}
