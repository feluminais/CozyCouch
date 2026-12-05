using ReelCabin.Core.Library;
using ReelCabin.Core.Party;
using ReelCabin.Core.Remote;
using ReelCabin.Core.Storage;

namespace ReelCabin.Server.Tests.ClientTests;

/// <summary>A viewer's side of watching together, against the real server on a real TLS socket.</summary>
public sealed class RemotePartyServiceTests
{
    private static readonly TimeSpan Within = TimeSpan.FromSeconds(30);

    private static readonly PartyGuest Owner = new(new PartySeat(0, LibraryDatabase.OwnerId, "Owner"), Viewer.Owner);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EachCall_MapsToItsRoute()
    {
        await using var live = await LiveServer.StartAsync(Ct);
        var (film, _) = await live.AddFilmAsync("Heat (1995).mkv", 1024);
        using var client = live.NewClient();
        using var parties = new RemotePartyService(client, new ConnectionMonitor(client));
        var me = live.Phone.Device.Id;

        var created = await parties.CreateAsync(film, Ct);
        Assert.NotNull(created);
        Assert.Equal((film, me), (created.FileId, created.You));
        Assert.True(Assert.Single(created.Members).IsHost);

        Assert.Equal(created.Id, Assert.Single(await parties.ListAsync(Ct)).Id);
        Assert.Equal(created.Seq, (await parties.GetAsync(created.Id, Ct))?.Seq);
        Assert.Equal(MemberState.Ready, Assert.Single((await parties.ReportAsync(created.Id, new PartyStatus(MemberState.Ready, 0), Ct))!.Members).State);
        Assert.Equal(PartyControl.HostOnly, (await parties.SetControlAsync(created.Id, PartyControl.HostOnly, Ct))?.Control);
        Assert.True((await parties.CommandAsync(created.Id, new PartyCommand(PartyCommandKind.Start, null, null), Ct))?.Started);

        var details = await parties.GetDetailsAsync(created.Id, null, Ct);
        Assert.NotNull(details);
        Assert.NotEmpty(details.Activity!);
        Assert.Null((await parties.GetDetailsAsync(created.Id, details.ActivityVersion, Ct))!.Activity);

        await parties.LeaveAsync(created.Id, Ct);
        Assert.Empty(live.Fixture.Parties.List(Viewer.Owner));

        var owners = live.Fixture.Parties.Create(Owner, film)!;
        var joined = await parties.JoinAsync(owners.Id, Ct);
        Assert.Equal([0, me], joined!.Members.Select(m => m.Id));
        Assert.Equal(me, joined.You);
        Assert.Null(await parties.ModerateAsync(owners.Id, 0, PartyModeration.Block, Ct));
        Assert.Equal(me, (await parties.GetAsync(owners.Id, Ct))?.You);
    }

    [Fact]
    public async Task Answer404_IsNull()
    {
        await using var live = await LiveServer.StartAsync(Ct);
        using var client = live.NewClient();
        using var parties = new RemotePartyService(client, new ConnectionMonitor(client));

        Assert.Null(await parties.CreateAsync(9_999, Ct));
        Assert.Null(await parties.GetAsync("gone", Ct));
        Assert.Null(await parties.GetDetailsAsync("gone", null, Ct));
        Assert.Null(await parties.ModerateAsync("gone", 0, PartyModeration.Block, Ct));
        Assert.Null(await parties.JoinAsync("gone", Ct));
        Assert.Null(await parties.CommandAsync("gone", new PartyCommand(PartyCommandKind.Pause, null, 1), Ct));
        Assert.Null(await parties.SetControlAsync("gone", PartyControl.Anyone, Ct));
        Assert.Null(await parties.ReportAsync("gone", new PartyStatus(MemberState.Ready, null), Ct));
        Assert.Empty(await parties.ListAsync(Ct));
    }

    [Fact]
    public async Task PartyChangedEvent_RaisesChanged()
    {
        await using var live = await LiveServer.StartAsync(Ct);
        var (film, _) = await live.AddFilmAsync("Heat (1995).mkv", 1024);
        ConnectionMonitor monitor = null!;
        using var client = new ApiClient(
            new ServerEndpoint("Library", [$"127.0.0.1:{live.Port}"], live.Fingerprint), () => live.Phone.Token, happened => monitor.Report(happened));
        monitor = new ConnectionMonitor(client);
        using var parties = new RemotePartyService(client, monitor);
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.Changed += () =>
        {
            if (monitor.State == ConnectionState.Connected) connected.TrySetResult();
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var running = monitor.RunAsync(stop.Token);
        await connected.Task.WaitAsync(Within, Ct);

        var heard = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        parties.Changed += () => heard.TrySetResult();
        live.Fixture.Parties.Create(Owner, film);

        await heard.Task.WaitAsync(Within, Ct);
        await stop.CancelAsync();
        await running.WaitAsync(Within, Ct);
    }
}
