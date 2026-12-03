using Avalonia.Headless.XUnit;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Library;
using ReelCabin.Core.Metadata;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

/// <summary>A film the show lists as one episode, held in three files: its row, and the rows of its parts.</summary>
public class TitlePartsTests
{
    private readonly ActivityHub _hub = new();
    private readonly FakeLibrary _library = new();
    private readonly Titles _t;

    public TitlePartsTests()
    {
        _hub.SetOnline(true);
        _hub.SetKeyState(KeyState.Ok);
        _t = new Titles(_library, _hub);
    }

    private static FileView Part(int number, int fileId, bool watched = false, double position = 0) =>
        new(fileId, $"Big Score. Part {number}", $"Season 05/Big Score. Part {number}.mkv", false, watched, position, position > 0 ? 1320 : 0, false, false, number);

    // Specials of show 2: E01 in parts (files 31 to 33), E02 in one file (34).
    private async Task<TitleViewModel> Loaded(params FileView[] parts)
    {
        var next = parts.FirstOrDefault(p => !p.Watched) ?? parts[0];
        var film = new EpisodeRow(
            301, 0, 1, "Bender's Big Score", null, 88, false, next.FileId, parts.All(p => p.Watched), next.PositionS, next.DurationS, false, false, parts);
        _library.Details[2] = FakeLibrary.Show(2, "Futurama", FakeLibrary.Season(2, 0, film, FakeLibrary.Episode(302, 0, 2, "The Lost Adventure", 34)));
        var page = _t.Page(2);
        await page.RefreshAsync();
        return page;
    }

    private static List<EpisodeItem> Rows(TitleViewModel page) => [.. page.Rows.OfType<EpisodeItem>()];

    [AvaloniaFact]
    public async Task Parts_AreRowsUnderTheirEpisode_LabelledByPart()
    {
        var page = await Loaded(Part(1, 31), Part(2, 32), Part(3, 33));

        Assert.Equal(["E01", "Part 1", "Part 2", "Part 3", "E02"], Rows(page).Select(r => r.Label));
        Assert.Equal([301, 31, 32, 33, 302], Rows(page).Select(r => r.Id));
        Assert.False(page.ShowFiles);
    }

    [AvaloniaFact]
    public async Task TheEpisodeRow_SaysHowManyPartsAreWatched_AndItsBarRunsOverAllOfThem()
    {
        var page = await Loaded(Part(1, 31, watched: true), Part(2, 32, position: 660), Part(3, 33));

        var film = Rows(page)[0];

        Assert.Equal("1 of 3 watched", film.StatusText);
        Assert.Equal(0.5, film.Progress, 3); // one part and half of the next, of three
        Assert.Equal(32, film.FileId);
        Assert.Equal("Watched", Rows(page)[1].StatusText);
        Assert.Equal("11:00", Rows(page)[2].StatusText);
    }

    [AvaloniaFact]
    public async Task TheEpisodeRow_WithNothingWatched_SaysWhatAnyEpisodeDoes()
    {
        var page = await Loaded(Part(1, 31), Part(2, 32), Part(3, 33));

        Assert.Equal("", Rows(page)[0].StatusText);
        Assert.False(Rows(page)[0].HasProgress);
    }

    [AvaloniaFact]
    public async Task MarkWatched_OnTheEpisode_MarksThePartsNotWatchedYet()
    {
        var page = await Loaded(Part(1, 31, watched: true), Part(2, 32), Part(3, 33));

        await Rows(page)[0].ToggleWatchedCommand.ExecuteAsync(null);

        Assert.Equal(["watched:32:True", "watched:33:True"], _library.Edits);
    }

    [AvaloniaFact]
    public async Task MarkWatched_OnAPart_MarksThatPartOnly()
    {
        var page = await Loaded(Part(1, 31), Part(2, 32), Part(3, 33));

        await Rows(page)[2].ToggleWatchedCommand.ExecuteAsync(null);

        Assert.Equal(["watched:32:True"], _library.Edits);
    }

    [AvaloniaFact]
    public async Task ARefresh_KeepsThePartRows()
    {
        var page = await Loaded(Part(1, 31), Part(2, 32), Part(3, 33));
        var before = Rows(page);

        await page.RefreshAsync();

        Assert.Equal(before, Rows(page));
    }
}
