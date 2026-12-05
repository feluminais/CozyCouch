using System.Globalization;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

/// <summary>A rating typed on the episode graph or the Edited ratings list.</summary>
public sealed class RatingInputTests
{
    [Theory]
    [InlineData("en-US", "6,25", 6.3)]
    [InlineData("en-US", "6.25", 6.3)]
    [InlineData("uk-UA", "6,25", 6.3)]
    [InlineData("uk-UA", "6.25", 6.3)]
    [InlineData("en-US", " 10 ", 10.0)]
    [InlineData("en-US", "1,000", 1.0)]
    [InlineData("en-US", "11", null)]
    [InlineData("en-US", "0,5", null)]
    [InlineData("en-US", "6,2,5", null)]
    [InlineData("en-US", "", null)]
    public void ARating_TakesACommaOrAPoint_WhateverTheCulture(string culture, string typed, double? expected)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            Assert.Equal(expected, EpisodeGraphViewModel.ParseRating(typed));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
