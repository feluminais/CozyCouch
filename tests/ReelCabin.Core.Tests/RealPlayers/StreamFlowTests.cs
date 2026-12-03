using ReelCabin.Core.Players;
using ReelCabin.Core.Players.MediaControls;

namespace ReelCabin.Core.Tests.RealPlayers;

/// <summary>
/// Play a film of a shared library: the player gets an address on this PC in place of a file, as a viewer's app
/// hands it out, and is driven there the way watch together drives a guest's player.
/// </summary>
public sealed class StreamFlowTests : RealPlayerTests
{
    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task PlaysAStreamFromWhereTheViewerStoppedAndSeeksInIt(string player, string version)
    {
        var copy = Open(player, version);
        using var stream = new LabStreamServer(copy.Video);
        await using var session = NewSession(copy);

        await session.StartAsync(stream.Url, TimeSpan.FromSeconds(20), paused: true, Ct);

        if (StoreApp.ById(copy.Id) is { } app)
        {
            // Windows hands a store app files only, and the viewer is told so.
            var failed = await Log.WaitFor<PlaybackEvent.Failed>(Startup);
            Assert.Equal($"{app.Name} can only play files on this PC", failed.Message);
            return;
        }

        var loaded = await Log.WaitFor<PlaybackEvent.Loaded>(Startup);
        Assert.InRange(loaded.Duration.TotalSeconds, 59, 61);
        var (opened, _) = await Log.Until(
            () => session.SnapshotAsync(Ct), s => s is { Playing: false, Position.TotalSeconds: >= 19 }, Startup, "paused at 20 s");
        Assert.InRange(opened!.Value.Position.TotalSeconds, 19, 22);

        await session.PlayAsync(Ct);
        await Log.Until(() => session.SnapshotAsync(Ct), s => s is { Playing: true, Position.TotalSeconds: >= 21 }, TimeSpan.FromSeconds(5), "position runs");

        await session.SeekAsync(TimeSpan.FromSeconds(45), Ct);
        var (sought, _) = await Log.Until(
            () => session.SnapshotAsync(Ct), s => s is { Position.TotalSeconds: >= 44 }, Promptly, "at 45 s after Seek");
        Assert.InRange(sought!.Value.Position.TotalSeconds, 44, 48);

        await session.SeekAsync(TimeSpan.FromSeconds(5), Ct);
        var (back, _) = await Log.Until(
            () => session.SnapshotAsync(Ct), s => s is { Position.TotalSeconds: <= 8 }, Promptly, "at 5 s after Seek");
        Assert.InRange(back!.Value.Position.TotalSeconds, 4, 8);
        await Log.Until(() => session.SnapshotAsync(Ct), s => s is { Playing: true, Position.TotalSeconds: >= 8 }, TimeSpan.FromSeconds(8), "plays on");

        // The player named the address as the app gave it, so the app knows which film this is.
        Assert.Empty(Log.OfType<PlaybackEvent.FileChanged>());
        Assert.Empty(Log.OfType<PlaybackEvent.Failed>());
    }
}
