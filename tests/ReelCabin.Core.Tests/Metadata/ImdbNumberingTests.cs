using ReelCabin.Core.Metadata;

namespace ReelCabin.Core.Tests.Metadata;

public sealed class ImdbNumberingTests
{
    private static readonly DateOnly Today = new(2026, 12, 4);

    private static EpisodeDetails Episode(int number, string name, string? aired) =>
        new(4, number, name, 11, aired is null ? null : DateOnly.Parse(aired, System.Globalization.CultureInfo.InvariantCulture));

    private static ImdbListedEpisode Listed(int number, string title, string? released) =>
        new(number, title, released is null ? null : DateOnly.Parse(released, System.Globalization.CultureInfo.InvariantCulture));

    private static Dictionary<int, ImdbRating> Rated(params int[] numbers) => numbers.ToDictionary(n => n, _ => new ImdbRating(8, 100));

    // SpongeBob SquarePants, season 4: TMDB lists each 11-minute segment, IMDb each half-hour.
    private static SeasonDetails Segments() => new(4,
    [
        Episode(1, "Fear of a Krabby Patty", "2005-05-06"),
        Episode(2, "Shell of a Man", "2005-05-06"),
        Episode(3, "The Lost Mattress", "2005-05-13"),
        Episode(4, "Krabs vs. Plankton", "2005-05-13"),
        Episode(5, "Squid�s Visit", "2005-05-20"),
        Episode(6, "Born to Be Wild", "2005-05-27"),
        Episode(7, "Best Frenemies", "2030-01-01"),
    ]);

    private static IReadOnlyList<ImdbListedEpisode> HalfHours() =>
    [
        Listed(1, "Fear of a Krabby Patty/Shell of a Man", "2005-05-06"),
        Listed(2, "The Lost Mattress/Krabs vs. Plankton", "2005-05-13"),
        Listed(3, "Squid's Visit/To SquarePants or Not to SquarePants", "2005-05-20"),
        Listed(4, "Pet or Pests/Komputer Overload", "2005-05-27"),
        Listed(5, "Gullible Pants/Overbooked", "2005-05-27"),
    ];

    [Fact]
    public void ASeasonTmdbSplitsFurther_NeedsNumbering_UntilItIsNumbered()
    {
        var season = Segments();

        Assert.True(ImdbNumbering.Needed(season, Rated(1, 2, 3), Today));
        Assert.False(ImdbNumbering.Needed(ImdbNumbering.Number(season, HalfHours(), Today), Rated(1, 2, 3), Today));
    }

    [Fact]
    public void ASeasonBothNumberAlike_NeedsNoNumbering()
    {
        var season = new SeasonDetails(1, [Episode(1, "Pilot", "2010-01-01"), Episode(2, "Two", "2010-01-08"), Episode(3, "Three", "2030-01-01")]);

        Assert.False(ImdbNumbering.Needed(season, Rated(1, 2), Today)); // the third has not aired
        Assert.False(ImdbNumbering.Needed(season, Rated(), Today)); // IMDb has nothing to place
    }

    [Fact]
    public void EachSegment_TakesTheHalfHourItsTitleIsPartOf()
    {
        var numbered = ImdbNumbering.Number(Segments(), HalfHours(), Today);

        Assert.Equal([1, 1, 2, 2, 3], numbered.Episodes.Take(5).Select(e => e.ImdbEpisode));
    }

    [Fact]
    public void ASegmentNoTitleMatches_TakesTheOnlyHalfHourOfItsDay_AndNoneWhenTheDayHasTwo()
    {
        var numbered = ImdbNumbering.Number(Segments(), HalfHours(), Today);

        Assert.Equal(0, numbered.Episodes[5].ImdbEpisode); // "Born to Be Wild" aired the day IMDb lists two half-hours
        Assert.Null(numbered.Episodes[6].ImdbEpisode); // not aired: placed once it has

        var single = ImdbNumbering.Number(Segments(), [.. HalfHours().Take(4)], Today);
        Assert.Equal(4, single.Episodes[5].ImdbEpisode);
    }

    [Fact]
    public void AnEpisodeOmdbListsTwice_IsOnePlace_AndTwoEpisodesOfOneDayAreNone()
    {
        var season = new SeasonDetails(9,
        [
            Episode(1, "Sharks vs. Pods", "2016-05-04"), Episode(2, "Plankton's Pet", "2013-01-19"), Episode(3, "CopyBob DittoPants", "2016-05-04"),
            Episode(4, "Safe Deposit Krabs", "2013-01-19"),
        ]);

        var numbered = ImdbNumbering.Number(season,
        [
            Listed(20, "Sharks vs. Pods/CopyBob DittoPants", "2016-05-04"),
            Listed(20, "Sharks vs. Pods/CopyBob DittoPants", "2016-05-04"),
            Listed(8, "Safe Deposit Krabs/Plankton's Pet", "2013-01-19"),
            Listed(21, "Plankton's Pet", "2013-01-19"),
        ], Today);

        Assert.Equal([20, 0, 20, 8], numbered.Episodes.Select(e => e.ImdbEpisode));
    }

    [Fact]
    public void AListAsLongAsTmdbs_KeepsTmdbsNumbers()
    {
        var season = new SeasonDetails(1, [Episode(1, "Pilot", "2010-01-01"), Episode(2, "Two", "2010-01-08")]);

        var numbered = ImdbNumbering.Number(season, [Listed(1, "Episode #1.1", "2010-01-01"), Listed(2, "Episode #1.2", null)], Today);

        Assert.Equal([1, 2], numbered.Episodes.Select(e => e.ImdbEpisode));
    }

    [Fact]
    public void Carry_KeepsTheNumbersOfTheSameEpisodes()
    {
        var before = ImdbNumbering.Number(Segments(), HalfHours(), Today);
        var renamed = Segments() with { Episodes = [.. Segments().Episodes.Select(e => e.Number == 2 ? e with { AirDate = new DateOnly(2005, 6, 1) } : e)] };

        var carried = ImdbNumbering.Carry(renamed, before);

        Assert.Equal([1, null, 2], carried.Episodes.Take(3).Select(e => e.ImdbEpisode)); // episode 2 changed its air date
    }
}
