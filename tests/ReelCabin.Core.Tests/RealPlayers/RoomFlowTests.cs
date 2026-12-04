using ReelCabin.Core.Party;
using ReelCabin.Core.Playback;
using ReelCabin.Core.Players;

namespace ReelCabin.Core.Tests.RealPlayers;

/// <summary>
/// Watch together: two members of one room, each with a real player. What a viewer does in one player reaches the
/// other through the room, as it does between two PCs, without the network in between.
/// </summary>
public sealed class RoomFlowTests : RealPlayerTests
{
    /// <summary>Drift over two seconds is what the room corrects, so two players in step are never further apart.</summary>
    private const double InStepS = 2;

    [Theory, MemberData(nameof(PlayerLab.Pairs), MemberType = typeof(PlayerLab))]
    public async Task WhatOneViewerDoesReachesTheOther(string hostPlayer, string hostVersion, string guestPlayer, string guestVersion)
    {
        var hostCopy = Open(hostPlayer, hostVersion);
        var guestCopy = (hostPlayer, hostVersion) == (guestPlayer, guestVersion) ? hostCopy : Open(guestPlayer, guestVersion);
        using var library = new LabLibrary(hostCopy.Video);
        using var rooms = library.NewRooms();
        await using var host = new Member(library, rooms, hostCopy, seatId: 0, "Host", Log);
        await using var guest = new Member(library, rooms, guestCopy, seatId: 7, "Guest", Log);

        Assert.Null(await host.Session.StartAsync(library.FileId, Ct));
        Assert.Null(await guest.Session.JoinAsync(Assert.IsType<PartyState>(host.Session.State).Id, Ct));
        await BothAsync(host, guest, s => s is { Playing: false }, Startup, "open and paused");

        await host.Session.SendAsync(PartyCommandKind.Start);
        await BothAsync(host, guest, s => s is { Playing: true, Position.TotalSeconds: > 0.5 }, TimeSpan.FromSeconds(10), "playing after Start");
        await InStepAsync(host, guest);

        // The room looks at a player twice a second. A pause before it has seen the player play looks to it like a
        // Play that did not take, unless the player says by itself that it played, and not every player does.
        await Log.Until(
            () => Task.FromResult(guest.Session.State?.Members.Count(m => m.State == MemberState.Playing)), n => n == 2, Promptly,
            "members the room has seen playing");

        // The guest pauses in their own player, then plays again.
        await guest.Player.PauseAsync(Ct);
        await Log.Until(() => host.Player.SnapshotAsync(Ct), s => s is { Playing: false }, Promptly, "host paused by the guest's pause");
        await guest.Player.PlayAsync(Ct);
        await Log.Until(() => host.Player.SnapshotAsync(Ct), s => s is { Playing: true }, Promptly, "host playing by the guest's play");

        // The host seeks in their own player.
        var soughtAt = DateTimeOffset.UtcNow;
        await host.Player.SeekAsync(TimeSpan.FromSeconds(30), Ct);
        await Log.Until(() => guest.Player.SnapshotAsync(Ct), s => s is { Position.TotalSeconds: >= 29 }, Promptly, "guest at the host's seek");

        // Nobody fights: five seconds on, both have simply played on from there.
        await Task.Delay(5000, Ct);
        var (hostNow, guestNow) = await InStepAsync(host, guest);
        Assert.InRange(hostNow.Position.TotalSeconds, 33, 39);
        Assert.InRange(guestNow.Position.TotalSeconds, 33, 39);
        Assert.True(hostNow.Playing && guestNow.Playing);
        Assert.False(host.Session.OutOfSync || guest.Session.OutOfSync);
        await TheAppItselfIsAtAsync(hostCopy, soughtAt, 29, 55);
        await TheAppItselfIsAtAsync(guestCopy, soughtAt, 29, 55);
    }

    /// <summary>
    /// The guest pauses the moment their player starts, sooner than the room looks at the player again. The room sees
    /// the player paused before and after, and knows that it played in between because the player said so.
    /// </summary>
    [Theory, MemberData(nameof(PlayerLab.RoomsWithAGuestThatSaysWhenItPlays), MemberType = typeof(PlayerLab))]
    public async Task APauseRightAfterTheRoomStartsHolds(string hostPlayer, string hostVersion, string guestPlayer, string guestVersion)
    {
        var hostCopy = Open(hostPlayer, hostVersion);
        var guestCopy = (hostPlayer, hostVersion) == (guestPlayer, guestVersion) ? hostCopy : Open(guestPlayer, guestVersion);
        using var library = new LabLibrary(hostCopy.Video);
        using var rooms = library.NewRooms();
        await using var host = new Member(library, rooms, hostCopy, seatId: 0, "Host", Log);
        await using var guest = new Member(library, rooms, guestCopy, seatId: 7, "Guest", Log);

        Assert.Null(await host.Session.StartAsync(library.FileId, Ct));
        Assert.Null(await guest.Session.JoinAsync(Assert.IsType<PartyState>(host.Session.State).Id, Ct));
        await BothAsync(host, guest, s => s is { Playing: false }, Startup, "open and paused");

        await host.Session.SendAsync(PartyCommandKind.Start);
        await Log.Until(() => guest.Player.SnapshotAsync(Ct), s => s is { Playing: true }, TimeSpan.FromSeconds(10), "guest playing after Start");
        await guest.Player.PauseAsync(Ct);

        await Log.Until(() => Task.FromResult(guest.Session.State?.Playing), playing => playing == false, Promptly, "room paused by the guest's pause");
        await Log.Until(() => host.Player.SnapshotAsync(Ct), s => s is { Playing: false }, Promptly, "host paused");

        // Nobody plays it again.
        await Task.Delay(3000, Ct);
        Assert.False(Assert.NotNull(await guest.Player.SnapshotAsync(Ct)).Playing);
        Assert.False(Assert.NotNull(await host.Player.SnapshotAsync(Ct)).Playing);
        Assert.False(Assert.IsType<PartyState>(guest.Session.State).Playing);
    }

    private async Task BothAsync(Member host, Member guest, Func<PlayerSnapshot?, bool> passes, TimeSpan timeout, string what)
    {
        await Log.Until(() => host.Player.SnapshotAsync(Ct), passes, timeout, $"host {what}");
        await Log.Until(() => guest.Player.SnapshotAsync(Ct), passes, timeout, $"guest {what}");
    }

    private async Task<(PlayerSnapshot Host, PlayerSnapshot Guest)> InStepAsync(Member host, Member guest)
    {
        var hostNow = Assert.NotNull(await host.Player.SnapshotAsync(Ct));
        var guestNow = Assert.NotNull(await guest.Player.SnapshotAsync(Ct));
        Log.Note($"host at {hostNow.Position.TotalSeconds:0.00} s, guest at {guestNow.Position.TotalSeconds:0.00} s");
        Assert.InRange(Math.Abs(hostNow.Position.TotalSeconds - guestNow.Position.TotalSeconds), 0, InStepS);
        return (hostNow, guestNow);
    }

    /// <summary>One person in the room: their seat, their playback service and the player it started.</summary>
    private sealed class Member : IAsyncDisposable
    {
        private readonly List<IPlayerSession> _players = [];
        private readonly SeatPartyService _service;
        private readonly PlaybackService _playback;

        public Member(LabLibrary library, PartyHub rooms, LabCopy copy, int seatId, string name, EventLog log)
        {
            _service = new SeatPartyService(rooms, seatId, name);
            _playback = library.NewPlayback(copy, log, _players);
            Session = new PartySession(_service, _playback, TimeProvider.System);
        }

        public PartySession Session { get; }

        /// <summary>The player the room opened for this member: what the viewer has in front of them.</summary>
        public IControllablePlayer Player => Assert.IsAssignableFrom<IControllablePlayer>(Assert.Single(_players));

        public async ValueTask DisposeAsync()
        {
            await Session.DisposeAsync();
            await _playback.DisposeAsync();
            _service.Dispose();
        }
    }
}
