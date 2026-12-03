using ReelCabin.Core.Playback;
using ReelCabin.Core.Players;

namespace ReelCabin.Core.Tests.RealPlayers;

/// <summary>
/// Play from the app, through the playback service and a library on disk: the film starts where its saved progress
/// says, progress is saved while it plays and when the player closes, and the film counts as watched at the end.
/// </summary>
public sealed class ProgressFlowTests : RealPlayerTests
{
    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task ResumesFromSavedProgressAndSavesWhileWatching(string player, string version)
    {
        var copy = Open(player, version);
        using var library = new LabLibrary(copy.Video);
        await using var playback = library.NewPlayback(copy, Log);
        library.Progress.Save(LabLibrary.Owner, library.FileId, positionS: 30, durationS: 60);

        await playback.PlayAsync(library.FileId, fromStart: false, Ct);

        // Saved every few seconds while the player runs, from where the last viewing stopped.
        var (running, _) = await Log.Until(
            () => Task.FromResult(library.Saved), p => p is { PositionS: > 31 }, Startup, "progress saved while playing");
        Assert.InRange(running!.PositionS, 31, 45);
        Assert.False(running.Watched);

        await playback.StopAsync(closePlayer: true, Ct);
        var stopped = library.Saved;
        Assert.NotNull(stopped);
        Assert.InRange(stopped.PositionS, running.PositionS, 50);
        Assert.False(stopped.Watched);
        Assert.Empty(copy.Running());
    }

    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task SavesWhereTheViewerClosedThePlayer(string player, string version)
    {
        var copy = Open(player, version);
        using var library = new LabLibrary(copy.Video);
        var made = new List<IPlayerSession>();
        await using var playback = library.NewPlayback(copy, Log, made);
        library.Progress.Save(LabLibrary.Owner, library.FileId, positionS: 10, durationS: 60);

        await playback.PlayAsync(library.FileId, fromStart: false, Ct);
        await Log.Until(() => Task.FromResult(playback.CurrentPlayer), name => name is not null, Startup, "player followed");
        await Task.Delay(6000, Ct);

        // The six seconds count only while the film runs, and a key that reaches the player's window pauses it.
        var running = await Assert.IsAssignableFrom<IControllablePlayer>(Assert.Single(made)).SnapshotAsync(Ct);
        Assert.True(running is { Playing: true }, "Something paused the player during the test. Was a key pressed while its window had the focus?");

        await copy.CloseWindowsAsync();
        await Log.Until(() => Task.FromResult(playback.CurrentPlayer), name => name is null, TimeSpan.FromSeconds(15), "player gone");

        var saved = library.Saved;
        Assert.NotNull(saved);
        Assert.InRange(saved.PositionS, 13, 25);
        Assert.False(saved.Watched);
    }

    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task CountsTheFilmAsWatchedAtItsEnd(string player, string version)
    {
        var copy = Open(player, version);
        using var library = new LabLibrary(copy.Video);
        await using var playback = library.NewPlayback(copy, Log);
        library.Progress.Save(LabLibrary.Owner, library.FileId, positionS: 50, durationS: 60);

        await playback.PlayAsync(library.FileId, fromStart: false, Ct);

        await Log.Until(() => Task.FromResult(library.Saved), p => p is { Watched: true }, Startup, "watched");
    }
}
