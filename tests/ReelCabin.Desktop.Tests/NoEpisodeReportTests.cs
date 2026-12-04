using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Desktop.Tests.Support;

namespace ReelCabin.Desktop.Tests;

/// <summary>The Activity line for a show whose files have no episode.</summary>
public class NoEpisodeReportTests
{
    private readonly ActivityHub _hub = new();
    private readonly FakeLibrary _library = new();
    private readonly NoEpisodeReport _report;

    public NoEpisodeReportTests() => _report = new NoEpisodeReport(_library, _hub);

    private string[] Lines() => [.. _hub.Recent.Select(e => e.Message)];

    [Fact]
    public void EachShow_GetsOneLine_WithItsCountAndALinkToTheShow()
    {
        _library.LooseFiles = [new ShowLooseFiles(2, "Futurama", 16), new ShowLooseFiles(7, "Lost", 1)];

        _report.Update();
        _report.Update();

        Assert.Equal(["Futurama: 16 files have no episode", "Lost: 1 file has no episode"], Lines());
        var entry = _hub.Recent[0];
        Assert.Equal(ActivityLevel.Info, entry.Level);
        Assert.Equal(new ActivityLink("Go to show", "title:2"), Assert.Single(entry.Links!));
    }

    [Fact]
    public void TheLine_FollowsTheCount_AndLeavesAtZero()
    {
        _library.LooseFiles = [new ShowLooseFiles(2, "Futurama", 16), new ShowLooseFiles(7, "Lost", 1)];
        _report.Update();

        _library.LooseFiles = [new ShowLooseFiles(2, "Futurama", 15)];
        _report.Update();

        Assert.Equal(["Futurama: 15 files have no episode"], Lines());

        _library.LooseFiles = [];
        _report.Update();

        Assert.Empty(Lines());
    }

    [Fact]
    public void NothingIsWritten_WhileFilesWaitForIdentification()
    {
        _library.LooseFiles = [new ShowLooseFiles(2, "Futurama", 3)];
        _hub.SetPendingIdentification(5);

        _report.Update();
        Assert.Empty(Lines());

        _hub.SetPendingIdentification(0);
        _report.Update();
        Assert.Equal(["Futurama: 3 files have no episode"], Lines());
    }

    [Fact]
    public void ALibraryThatCannotBeRead_IsSaidOnce_AndTheLineLeavesWhenItCanAgain()
    {
        _library.LooseFiles = null;

        _report.Update();
        _report.Update();

        Assert.Equal(["Couldn't count the files with no episode."], Lines());

        _library.LooseFiles = [];
        _report.Update();

        Assert.Empty(Lines());
    }
}
