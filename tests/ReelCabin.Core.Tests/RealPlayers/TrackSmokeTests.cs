using System.Collections.Concurrent;
using ReelCabin.Core.Players;
using ReelCabin.Core.Players.MpcHc;

namespace ReelCabin.Core.Tests.RealPlayers;

public sealed class TrackSmokeTests : RealPlayerTests
{
    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task Mpc_SelectsAudioAndSubtitlesBeforePlaying(string id, string version)
    {
        var copy = Open(id, version);
        Assert.SkipUnless(id is "mpc-hc" or "mpc-be", "This check reads the MPC track lists.");
        var file = Environment.GetEnvironmentVariable("REELCABIN_TRACK_FIXTURE")!;
        var messages = new ConcurrentDictionary<uint, string>();
        using var transport = new MessageWindow();
        transport.CopyDataReceived += (cmd, value) => messages[cmd] = value;
        await using var session = new MpcHcSession(copy.Player, () => transport, PlayerProcess.Start)
        {
            StartTracks = new PlaybackTracks("ja", "en"),
        };
        session.Event += Log.Add;
        await session.StartAsync(file, null, Ct);
        await Log.WaitFor<PlaybackEvent.Loaded>(Startup);
        await Log.WaitFor<PlaybackEvent.Playing>(Startup);

        var hwnd = (nint)long.Parse(messages[MpcApi.CMD_CONNECT], System.Globalization.CultureInfo.InvariantCulture);
        transport.Send(hwnd, MpcApi.CMD_GETAUDIOTRACKS, "");
        transport.Send(hwnd, MpcApi.CMD_GETSUBTITLETRACKS, "");
        Assert.EndsWith("|1", messages[MpcApi.CMD_LISTAUDIOTRACKS], StringComparison.Ordinal);
        Assert.EndsWith("|0", messages[MpcApi.CMD_LISTSUBTITLETRACKS], StringComparison.Ordinal);
    }

    [Theory, MemberData(nameof(PlayerLab.Copies), MemberType = typeof(PlayerLab))]
    public async Task Player_StartsWithTrackPreferences(string id, string version)
    {
        var copy = Open(id, version);
        var file = Environment.GetEnvironmentVariable("REELCABIN_TRACK_FIXTURE")!;
        await using var session = PlayerSessionFactory.Create(copy.Player, new PlaybackTracks("ja", PlaybackTracks.Off));
        session.Event += Log.Add;
        await session.StartAsync(file, null, Ct);
        await Log.WaitFor<PlaybackEvent.Loaded>(Startup);
        await Log.WaitFor<PlaybackEvent.Playing>(Startup);
        Assert.Empty(Log.OfType<PlaybackEvent.Failed>());
    }
}
