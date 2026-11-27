using System.Net;
using System.Net.Sockets;
using CozyCouch.Core.Remote;
using Microsoft.Extensions.Time.Testing;

namespace CozyCouch.Server.Tests;

public sealed class DiscoveryResponderTests
{
    private static readonly string Print = new('a', 64);
    private static readonly IPEndPoint Neighbour = new(IPAddress.Parse("192.168.1.77"), 50000);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _time = new();
    private string? _name = "Anna's library";

    [Fact]
    public async Task Answers_LocalProbe()
    {
        await using var responder = Responder();

        var reply = Discovery.ReadReply(responder.Answer(Discovery.Probe("n1", null), Neighbour));

        Assert.Equal(("n1", 5000, Print, "Anna's library"), (reply!.Nonce, reply.Port, reply.Fingerprint, reply.Name));
    }

    [Fact]
    public async Task Ignores_OffSubnet()
    {
        await using var responder = Responder(isLocal: _ => false);

        Assert.Null(responder.Answer(Discovery.Probe("n1", null), Neighbour));
    }

    [Fact]
    public async Task Ignores_WhatIsNotAProbe()
    {
        await using var responder = Responder();

        Assert.Null(responder.Answer("hello"u8, Neighbour));
        Assert.Null(responder.Answer(Discovery.Reply("n1", 5000, Print, null), Neighbour));
    }

    [Fact]
    public async Task OtherFingerprint_Silent()
    {
        await using var responder = Responder();

        Assert.Null(responder.Answer(Discovery.Probe("n1", new string('b', 64)), Neighbour));
        Assert.NotNull(responder.Answer(Discovery.Probe("n2", Print.ToUpperInvariant()), Neighbour));
    }

    [Fact]
    public async Task NoName_WithoutActiveCode()
    {
        _name = null;
        await using var responder = Responder();

        Assert.Null(Discovery.ReadReply(responder.Answer(Discovery.Probe("n1", null), Neighbour))!.Name);
    }

    [Fact]
    public async Task Flood_AtMostTenPerSecondPerSource()
    {
        await using var responder = Responder();
        var probe = Discovery.Probe("n1", null);

        Assert.Equal(10, Enumerable.Range(0, 25).Count(_ => responder.Answer(probe, Neighbour) is not null));
        // Another port is the same source.
        Assert.Null(responder.Answer(probe, new IPEndPoint(Neighbour.Address, 50001)));
        Assert.NotNull(responder.Answer(probe, new IPEndPoint(IPAddress.Parse("192.168.1.78"), 50000)));

        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.NotNull(responder.Answer(probe, Neighbour));
    }

    [Fact]
    public async Task Socket_AnswersAProbe()
    {
        await using var responder = Responder(isLocal: IPAddress.IsLoopback);
        Assert.True(responder.TryStart(IPAddress.Loopback, 0));

        Assert.Equal("n1", (await AskAsync(responder.Port!.Value, "n1")).Nonce);
    }

    [Fact]
    public async Task SurvivesUnreachableReply()
    {
        await using var responder = Responder(isLocal: IPAddress.IsLoopback);
        Assert.True(responder.TryStart(IPAddress.Loopback, 0));

        // The asker is gone before the reply lands, which Windows reports back to the replying socket.
        for (var i = 0; i < 3; i++)
        {
            using var gone = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            await gone.SendAsync(Discovery.Probe("gone", null), new IPEndPoint(IPAddress.Loopback, responder.Port!.Value), Ct);
        }

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("n1", (await AskAsync(responder.Port!.Value, "n1")).Nonce);
    }

    [Fact]
    public async Task Stop_ClosesTheSocket()
    {
        var responder = Responder();
        Assert.True(responder.TryStart(IPAddress.Loopback, 0));
        var port = responder.Port!.Value;

        await responder.DisposeAsync();

        Assert.Null(responder.Port);
        using var taker = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
    }

    [Fact]
    public async Task TryStart_PortTaken_False()
    {
        using var holder = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        await using var responder = Responder();

        Assert.False(responder.TryStart(IPAddress.Loopback, ((IPEndPoint)holder.Client.LocalEndPoint!).Port));
        Assert.Null(responder.Port);
    }

    private static async Task<DiscoveryReply> AskAsync(int port, string nonce)
    {
        using var asker = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        await asker.SendAsync(Discovery.Probe(nonce, null), new IPEndPoint(IPAddress.Loopback, port), limit.Token);
        return Discovery.ReadReply((await asker.ReceiveAsync(limit.Token)).Buffer)!;
    }

    private DiscoveryResponder Responder(Func<IPAddress, bool>? isLocal = null) =>
        new(() => (5000, Print, _name), isLocal ?? (_ => true), _time);
}
