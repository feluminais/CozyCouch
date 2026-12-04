namespace ReelCabin.Core.Tests.Settings;

public sealed class AppPathsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;

    [Fact]
    public void FreshInstallUsesTheNewDataFolder()
    {
        Assert.Equal(Path.Combine(_root, "ReelCabin"), AppPaths.ResolveDataDir(_root, null));
    }

    [Fact]
    public void UpgradeUsesTheExistingDataFolder()
    {
        var existing = Directory.CreateDirectory(Path.Combine(_root, "CozyCouch")).FullName;

        Assert.Equal(existing, AppPaths.ResolveDataDir(_root, null));
    }

    [Fact]
    public void AnExistingNewDataFolderTakesPrecedence()
    {
        Directory.CreateDirectory(Path.Combine(_root, "CozyCouch"));
        var current = Directory.CreateDirectory(Path.Combine(_root, "ReelCabin")).FullName;

        Assert.Equal(current, AppPaths.ResolveDataDir(_root, null));
    }

    [Theory]
    [InlineData("override", "override")]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    public void TheOverride_WinsWhenSet(string? dataDirOverride, string? expected)
    {
        Assert.Equal(expected ?? Path.Combine(_root, "ReelCabin"), AppPaths.ResolveDataDir(_root, dataDirOverride));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
