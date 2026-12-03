using ReelCabin.Core.Players;

namespace ReelCabin.Core.Tests.RealPlayers;

/// <summary>Play from the app: the player opens the file, reports while it plays, and the app sees it pause, end and close.</summary>
public sealed class PlayFlowTests : RealPlayerTests
{
    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task PlaysReportsAndSeesTheViewerPauseAndClose(string player, string version)
    {
        var copy = Open(player, version);
        await using var session = NewSession(copy);

        await session.StartAsync(copy.Video, null, Ct);
        var loaded = await Log.WaitFor<PlaybackEvent.Loaded>(Startup);
        Assert.InRange(loaded.Duration.TotalSeconds, 59, 61);
        await Log.WaitFor<PlaybackEvent.Playing>(Startup);

        // Positions arrive by themselves, which is what saves progress while watching.
        await Log.WaitFor<PlaybackEvent.Position>(TimeSpan.FromSeconds(15), p => p.At > TimeSpan.Zero);

        var before = await PositionS(session);
        await Task.Delay(2000, Ct);
        var after = await PositionS(session);
        Assert.InRange(after - before, 1.0, 3.5);

        await session.PauseAsync(Ct);
        await Log.WaitFor<PlaybackEvent.Paused>(TimeSpan.FromSeconds(10));
        var paused = await PositionS(session);
        await Task.Delay(1500, Ct);
        Assert.InRange(await PositionS(session) - paused, -0.1, 0.3);

        // The player never said it has another file open than the one it was started with.
        Assert.Empty(Log.OfType<PlaybackEvent.FileChanged>());

        await copy.CloseWindowsAsync();
        await Log.WaitFor<PlaybackEvent.Closed>(TimeSpan.FromSeconds(15));
        Assert.Empty(Log.OfType<PlaybackEvent.Failed>());
    }

    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task StartsWhereTheViewerStopped(string player, string version)
    {
        var copy = Open(player, version);
        await using var session = NewSession(copy);

        await session.StartAsync(copy.Video, TimeSpan.FromSeconds(30), Ct);
        await Log.WaitFor<PlaybackEvent.Loaded>(Startup);

        // The first position the player reports is the saved one, give or take the time it took to report.
        var first = await Log.WaitFor<PlaybackEvent.Position>(TimeSpan.FromSeconds(15), p => p.At > TimeSpan.Zero);
        Assert.InRange(first.At.TotalSeconds, 29, 36);
        Assert.DoesNotContain(Log.OfType<PlaybackEvent.Position>(), p => p.At > TimeSpan.Zero && p.At < TimeSpan.FromSeconds(29));
        Assert.Empty(Log.OfType<PlaybackEvent.Failed>());
    }

    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task ReportsTheEndOfTheFile(string player, string version)
    {
        var copy = Open(player, version);
        await using var session = NewSession(copy);

        await session.StartAsync(copy.Video, TimeSpan.FromSeconds(54), Ct);
        await Log.WaitFor<PlaybackEvent.Loaded>(Startup);

        await Log.WaitFor<PlaybackEvent.Ended>(TimeSpan.FromSeconds(25));
        Assert.Empty(Log.OfType<PlaybackEvent.Failed>());
    }
}
