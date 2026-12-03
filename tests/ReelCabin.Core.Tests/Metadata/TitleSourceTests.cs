using ReelCabin.Core.Metadata;

namespace ReelCabin.Core.Tests.Metadata;

public sealed class TitleSourceTests
{
    private static TitleDetails Title(int key, TitleSource from = TitleSource.None) =>
        new(key, TitleKind.Movie, "Heat", 1995, null, null, null, null, 170, [], From: from);

    [Fact]
    public void ATitleStoredBeforeSourcesWereRecorded_IsOmdbsWhenItsKeyIsAnImdbNumber_ElseTmdbs()
    {
        Assert.True(Title(-113277).AnsweredBy(TitleSource.Omdb));
        Assert.False(Title(-113277).AnsweredBy(TitleSource.Tmdb));
        Assert.True(Title(949).AnsweredBy(TitleSource.Tmdb));
        Assert.False(Title(949).AnsweredBy(TitleSource.Omdb));
    }

    [Fact]
    public void ARecordedSource_WinsOverTheKey()
    {
        Assert.True(Title(-113277, TitleSource.Tmdb).AnsweredBy(TitleSource.Tmdb));
        Assert.False(Title(-113277, TitleSource.Tmdb).AnsweredBy(TitleSource.Omdb));
        Assert.True(Title(949, TitleSource.Tmdb | TitleSource.Omdb).AnsweredBy(TitleSource.Omdb));
    }

    [Fact]
    public void ASeasonStoredBeforeSourcesWereRecorded_FollowsItsShowsKey()
    {
        var season = new SeasonDetails(1, []);

        Assert.True(season.AnsweredBy(TitleSource.Omdb, showKey: -944947));
        Assert.True(season.AnsweredBy(TitleSource.Tmdb, showKey: 1399));
        Assert.True((season with { From = TitleSource.Tmdb }).AnsweredBy(TitleSource.Tmdb, showKey: -944947));
        Assert.False((season with { From = TitleSource.Tmdb }).AnsweredBy(TitleSource.Omdb, showKey: -944947));
    }
}
