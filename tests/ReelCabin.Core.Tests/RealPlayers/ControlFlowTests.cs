using ReelCabin.Core.Players;

namespace ReelCabin.Core.Tests.RealPlayers;

/// <summary>Watch together drives the player: it opens a file paused, and plays, pauses and seeks it on command.</summary>
public sealed class ControlFlowTests : RealPlayerTests
{
    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task OpensPausedAtTheStart(string player, string version)
    {
        var copy = Open(player, version);
        await using var session = NewSession(copy);

        await session.StartAsync(copy.Video, null, paused: true, Ct);
        await Log.WaitFor<PlaybackEvent.Loaded>(Startup);
        var (snapshot, _) = await Log.Until(() => session.SnapshotAsync(Ct), s => s is not null, Startup, "first snapshot");

        Assert.False(snapshot!.Value.Playing);
        await Task.Delay(2000, Ct);
        var later = await session.SnapshotAsync(Ct);
        Assert.NotNull(later);
        Assert.False(later.Value.Playing);
        Assert.InRange(later.Value.Position.TotalSeconds, 0, 0.5);
    }

    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task OpensPausedWhereTheRoomIs(string player, string version)
    {
        var copy = Open(player, version);
        await using var session = NewSession(copy);

        await session.StartAsync(copy.Video, TimeSpan.FromSeconds(20), paused: true, Ct);
        await Log.WaitFor<PlaybackEvent.Loaded>(Startup);

        var (snapshot, _) = await Log.Until(
            () => session.SnapshotAsync(Ct), s => s is { Position.TotalSeconds: >= 19 }, Startup, "paused at 20 s");
        Assert.False(snapshot!.Value.Playing);
        Assert.InRange(snapshot.Value.Position.TotalSeconds, 19, 21);
    }

    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task PlaysPausesAndSeeksOnCommand(string player, string version)
    {
        var copy = Open(player, version);
        await using var session = NewSession(copy);
        await session.StartAsync(copy.Video, null, paused: true, Ct);
        await Log.WaitFor<PlaybackEvent.Loaded>(Startup);
        await Log.Until(() => session.SnapshotAsync(Ct), s => s is { Playing: false }, Startup, "paused after opening");

        await session.PlayAsync(Ct);
        await Log.Until(() => session.SnapshotAsync(Ct), s => s is { Playing: true }, Promptly, "playing after Play");
        var (moving, _) = await Log.Until(
            () => session.SnapshotAsync(Ct), s => s is { Position.TotalSeconds: >= 1 }, TimeSpan.FromSeconds(5), "position runs");
        Assert.True(moving!.Value.Playing);

        var soughtAt = DateTimeOffset.UtcNow;
        await session.SeekAsync(TimeSpan.FromSeconds(40), Ct);
        var (sought, _) = await Log.Until(
            () => session.SnapshotAsync(Ct), s => s is { Position.TotalSeconds: >= 39 }, Promptly, "at 40 s after Seek");
        Assert.InRange(sought!.Value.Position.TotalSeconds, 39, 43);
        Assert.True(sought.Value.Playing);
        await TheAppItselfIsAtAsync(copy, soughtAt, 39, 57);

        await session.PauseAsync(Ct);
        var (paused, _) = await Log.Until(() => session.SnapshotAsync(Ct), s => s is { Playing: false }, Promptly, "paused after Pause");
        await Task.Delay(1500, Ct);
        var still = await session.SnapshotAsync(Ct);
        Assert.NotNull(still);
        Assert.InRange(still.Value.Position.TotalSeconds - paused!.Value.Position.TotalSeconds, -0.1, 0.3);

        // A seek while paused moves the picture and leaves the player paused: a late joiner lands like this.
        var backAt = DateTimeOffset.UtcNow;
        await session.SeekAsync(TimeSpan.FromSeconds(10), Ct);
        var (back, _) = await Log.Until(
            () => session.SnapshotAsync(Ct), s => s is { Position.TotalSeconds: <= 12 }, Promptly, "at 10 s after Seek while paused");
        Assert.InRange(back!.Value.Position.TotalSeconds, 9, 12);
        Assert.False(back.Value.Playing);

        await session.PlayAsync(Ct);
        await Log.Until(() => session.SnapshotAsync(Ct), s => s is { Playing: true }, Promptly, "playing again");
        await TheAppItselfIsAtAsync(copy, backAt, 9, 30);
        Assert.Empty(Log.OfType<PlaybackEvent.Failed>());
    }
}
