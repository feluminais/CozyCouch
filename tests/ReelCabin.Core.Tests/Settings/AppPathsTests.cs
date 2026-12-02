namespace ReelCabin.Core.Tests.Settings;

public sealed class AppPathsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;

    [Fact]
    public void FreshInstallUsesTheNewDataFolder()
    {
        Assert.Equal(Path.Combine(_root, "ReelCabin"), AppPaths.ResolveDataDir(_root, null, null));
    }

    [Fact]
    public void UpgradeUsesTheExistingDataFolder()
    {
        var existing = Directory.CreateDirectory(Path.Combine(_root, "CozyCouch")).FullName;

        Assert.Equal(existing, AppPaths.ResolveDataDir(_root, null, null));
    }

    [Fact]
    public void AnExistingNewDataFolderTakesPrecedence()
    {
        Directory.CreateDirectory(Path.Combine(_root, "CozyCouch"));
        var current = Directory.CreateDirectory(Path.Combine(_root, "ReelCabin")).FullName;

        Assert.Equal(current, AppPaths.ResolveDataDir(_root, null, null));
    }

    [Theory]
    [InlineData("new-override", "old-override", "new-override")]
    [InlineData(null, "old-override", "old-override")]
    [InlineData(" ", "old-override", "old-override")]
    public void HonorsBothGenerationsOfDataDirOverride(string? current, string legacy, string expected)
    {
        Assert.Equal(expected, AppPaths.ResolveDataDir(_root, current, legacy));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
