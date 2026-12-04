namespace ReelCabin.Desktop.Tests;

/// <summary>Which picture stands for a player: the size asked for, and the file of a Microsoft Store app's logo.</summary>
public class PlayerIconTests
{
    private static readonly string[] Logos =
    [
        "AppList.png", "AppList.scale-200.png",
        "AppList.targetsize-16.png", "AppList.targetsize-16_altform-unplated.png", "AppList.targetsize-16_altform-lightunplated.png",
        "AppList.targetsize-20.png", "AppList.targetsize-20_altform-unplated.png", "AppList.targetsize-20_altform-lightunplated.png",
        "AppList.targetsize-30.png", "AppList.targetsize-30_altform-unplated.png", "AppList.targetsize-30_altform-lightunplated.png",
        "AppList.targetsize-256.png", "AppList.targetsize-256_altform-unplated.png", "AppList.targetsize-256_altform-lightunplated.png",
        "AppList.targetsize-20_contrast-black.png", "AppListWide.targetsize-20_altform-unplated.png",
    ];

    [Theory]
    [InlineData(1.0, 20)]
    [InlineData(1.25, 25)]
    [InlineData(1.5, 30)]
    [InlineData(1.75, 35)]
    [InlineData(2.0, 40)]
    public void TheIcon_IsAskedFor_AtThePixelsItCoversOnTheScreen(double scaling, int pixels) =>
        Assert.Equal(pixels, PlayerIcons.PixelsAt(scaling));

    [Theory]
    [InlineData(20, false, "AppList.targetsize-20_altform-unplated.png")] // the exact size
    [InlineData(20, true, "AppList.targetsize-20_altform-lightunplated.png")] // the light theme's own
    [InlineData(25, false, "AppList.targetsize-30_altform-unplated.png")] // the next size up
    [InlineData(400, false, "AppList.targetsize-256_altform-unplated.png")] // nothing that large: the largest
    public void AStoreAppsLogo_IsTheUnplatedFile_MadeForTheSize(int pixels, bool light, string expected) =>
        Assert.Equal(expected, StoreAppLogo.Pick(Logos, "AppList", pixels, light));

    [Fact]
    public void AStoreAppsLogo_FallsBack_ToTheOtherThemesFile_ThenThePlainSizes_ThenTheBareFile()
    {
        string[] oneTheme = ["Logo.targetsize-24_altform-unplated.png", "Logo.targetsize-24.png", "Logo.png"];
        string[] plain = ["Logo.targetsize-24.png", "Logo.targetsize-48.png", "Logo.png"];
        string[] bare = ["Logo.scale-200.png", "Logo.png"];

        Assert.Equal("Logo.targetsize-24_altform-unplated.png", StoreAppLogo.Pick(oneTheme, "Logo", 20, lightTheme: true));
        Assert.Equal("Logo.targetsize-24.png", StoreAppLogo.Pick(plain, "Logo", 20, lightTheme: false));
        Assert.Equal("Logo.png", StoreAppLogo.Pick(bare, "Logo", 20, lightTheme: false));
        Assert.Null(StoreAppLogo.Pick(["Other.png"], "Logo", 20, lightTheme: false));
    }
}
