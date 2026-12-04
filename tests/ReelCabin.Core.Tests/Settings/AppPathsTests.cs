namespace ReelCabin.Core.Tests.Settings;

public sealed class AppPathsTests
{
    [Theory]
    [InlineData("override", "override")]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    public void UsesTheOverrideOrTheDefaultFolder(string? dataDirOverride, string? expected)
    {
        var localAppData = Path.GetTempPath();
        Assert.Equal(expected ?? Path.Combine(localAppData, "ReelCabin"), AppPaths.ResolveDataDir(localAppData, dataDirOverride));
    }
}
