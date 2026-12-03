namespace ReelCabin.Desktop.Tests;

/// <summary>The folder "Open in File Explorer" opens for several files.</summary>
public class FileExplorerTests
{
    [Theory]
    [InlineData(new[] { @"D:\Shows\Lost\Season 1\a.mkv", @"D:\Shows\Lost\Season 2\b.mkv" }, @"D:\Shows\Lost")]
    [InlineData(new[] { @"D:\Shows\Lost\a.mkv", @"D:\Shows\Lost\b.mkv" }, @"D:\Shows\Lost")]
    [InlineData(new[] { @"D:\Shows\Lost\a.mkv", @"D:\Shows\Lost 2\b.mkv" }, @"D:\Shows")]
    [InlineData(new[] { @"D:\a.mkv", @"D:\Shows\b.mkv" }, @"D:\")]
    [InlineData(new[] { @"D:\Lost\a.mkv", @"E:\Lost\b.mkv" }, @"D:\Lost")]
    public void CommonFolder_IsTheDeepestOneHoldingEveryFile_OrTheFirstFilesWhenNoneDoes(string[] paths, string expected) =>
        Assert.Equal(expected, FileExplorer.CommonFolder(paths));
}
