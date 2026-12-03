using ReelCabin.Core.Library;
using ReelCabin.Core.Remote;
using ReelCabin.Core.Tests.Support;

namespace ReelCabin.Core.Tests.Library;

public sealed class FileExtrasTests : IDisposable
{
    private readonly TempLibrary _root = new();
    private readonly TempLibrary _outside = new();

    public void Dispose()
    {
        _root.Dispose();
        _outside.Dispose();
    }

    private static IEnumerable<(string Name, ExtraKind Kind)> Named(IEnumerable<(string Path, ExtraKind Kind)> extras) =>
        extras.Select(extra => (Path.GetFileName(extra.Path), extra.Kind));

    [Fact]
    public void Lists_SubtitlesAndAudioBesideTheVideo()
    {
        var video = _root.File(@"Heat (1995)\Heat (1995).mkv", 16);
        foreach (var name in new[]
                 {
                     "Heat (1995).en.srt", "Heat (1995).ass", "Heat (1995).forced.ssa", "Heat (1995).vtt", "Heat (1995).sub",
                     "Heat (1995).idx", "Heat (1995).sup", "Heat (1995).commentary.mka", "Heat (1995).ac3", "Heat (1995).eac3",
                     "Heat (1995).dts", "Heat (1995).flac", "Heat (1995).aac", "Heat (1995).mp3",
                 })
        {
            _root.File($@"Heat (1995)\{name}", 16);
        }

        Assert.Equal(
            [
                ("Heat (1995).aac", ExtraKind.Audio), ("Heat (1995).ac3", ExtraKind.Audio), ("Heat (1995).ass", ExtraKind.Subtitle),
                ("Heat (1995).commentary.mka", ExtraKind.Audio), ("Heat (1995).dts", ExtraKind.Audio),
                ("Heat (1995).eac3", ExtraKind.Audio), ("Heat (1995).en.srt", ExtraKind.Subtitle),
                ("Heat (1995).flac", ExtraKind.Audio), ("Heat (1995).forced.ssa", ExtraKind.Subtitle),
                ("Heat (1995).idx", ExtraKind.Subtitle), ("Heat (1995).mp3", ExtraKind.Audio),
                ("Heat (1995).sub", ExtraKind.Subtitle), ("Heat (1995).sup", ExtraKind.Subtitle),
                ("Heat (1995).vtt", ExtraKind.Subtitle),
            ],
            Named(FileExtras.Beside(video)));
    }

    [Fact]
    public void Skips_OtherVideosFilesAndFolders()
    {
        var video = _root.File(@"Show\E01.mkv", 16);
        _root.File(@"Show\E01.srt", 16);
        _root.File(@"Show\E01.nfo", 16);
        _root.File(@"Show\E01.mkv.bak", 16);
        _root.File(@"Show\E01 extra.srt", 16);
        _root.File(@"Show\E010.srt", 16);
        _root.File(@"Show\E02.srt", 16);
        _root.File(@"Show\E01.sample.mkv", 16);
        _root.Folder(@"Show\E01.en.srt");
        _root.File(@"Show\Subs\E01.en.srt", 16);
        _root.File("E01.fr.srt", 16);

        Assert.Equal([("E01.srt", ExtraKind.Subtitle)], Named(FileExtras.Beside(video)));
    }

    [Fact]
    public void Skips_FilesReachedThroughALink()
    {
        var video = _root.File("Heat.mkv", 16);
        _root.File("Heat.en.srt", 16);
        var secret = _outside.File("Secret.srt", 16);
        try
        {
            File.CreateSymbolicLink(_root.PathOf("Heat.fr.srt"), secret);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("This account can't make symbolic links.");
        }

        Assert.Equal([("Heat.en.srt", ExtraKind.Subtitle)], Named(FileExtras.Beside(video)));
    }

    [Fact]
    public void AFolderThatIsNotThere_HasNoExtras()
    {
        Assert.Empty(FileExtras.Beside(_root.PathOf(@"Gone\Heat.mkv")));
    }
}
