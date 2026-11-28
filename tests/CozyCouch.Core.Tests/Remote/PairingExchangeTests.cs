using CozyCouch.Core.Remote;

namespace CozyCouch.Core.Tests.Remote;

public sealed class PairingExchangeTests
{
    private const string Session = "s1";
    private static readonly string Print = new('a', 64);

    [Fact]
    public void TheSameCode_GivesMatchingTags()
    {
        var (device, server) = Exchange("481516", "481516");

        foreach (var side in new[] { PairingSide.Device, PairingSide.Server })
            Assert.True(PairingExchange.TagsMatch(device.Tag(side, Session, Print), server.Tag(side, Session, Print.ToUpperInvariant())));
    }

    [Fact]
    public void AnotherCode_GivesOtherTags()
    {
        var (device, server) = Exchange("481516", "481517");

        Assert.False(PairingExchange.TagsMatch(device.Tag(PairingSide.Device, Session, Print), server.Tag(PairingSide.Device, Session, Print)));
    }

    // A relay in the middle shows the device its own certificate, so the two ends tag different fingerprints.
    [Fact]
    public void AnotherCertificate_Session_OrSide_GivesAnotherTag()
    {
        var (device, server) = Exchange("481516", "481516");
        var tag = device.Tag(PairingSide.Device, Session, Print);

        Assert.False(PairingExchange.TagsMatch(tag, server.Tag(PairingSide.Device, Session, new string('b', 64))));
        Assert.False(PairingExchange.TagsMatch(tag, server.Tag(PairingSide.Device, "s2", Print)));
        Assert.False(PairingExchange.TagsMatch(tag, server.Tag(PairingSide.Server, Session, Print)));
    }

    [Fact]
    public void NoTag_BeforeTheExchangeIsDone() =>
        Assert.Throws<InvalidOperationException>(() => new PairingExchange(PairingSide.Device, "481516").Tag(PairingSide.Device, Session, Print));

    [Theory]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("AA==")]
    [InlineData("AQ==")]
    public void ABadNumberInRound1_IsRefused(string number)
    {
        var server = new PairingExchange(PairingSide.Server, "481516");
        var round = new PairingExchange(PairingSide.Device, "481516").Round1;

        Assert.Throws<PairingMessageException>(() => server.Receive(round with { Gx2 = number }));
    }

    [Fact]
    public void MissingOrOversizedParts_AreRefused()
    {
        var server = new PairingExchange(PairingSide.Server, "481516");
        var round = new PairingExchange(PairingSide.Device, "481516").Round1;
        var huge = Convert.ToBase64String(Enumerable.Repeat((byte)0x7f, 4096).ToArray());

        Assert.Throws<PairingMessageException>(() => server.Receive(round with { Gx1 = null! }));
        Assert.Throws<PairingMessageException>(() => server.Receive(round with { Proof1 = null! }));
        Assert.Throws<PairingMessageException>(() => server.Receive(round with { Proof1 = [round.Proof1[0]] }));
        Assert.Throws<PairingMessageException>(() => server.Receive(round with { Proof2 = [round.Proof2[0], null!] }));
        Assert.Throws<PairingMessageException>(() => server.Receive(round with { Proof2 = [round.Proof2[0], huge] }));
    }

    [Fact]
    public void AForgedRound2_IsRefused()
    {
        var device = new PairingExchange(PairingSide.Device, "481516");
        var server = new PairingExchange(PairingSide.Server, "481516");
        var fromDevice = device.Receive(server.Round1);
        server.Receive(device.Round1);

        Assert.Throws<PairingMessageException>(() => server.Receive(fromDevice with { A = server.Round1.Gx1 }));
    }

    private static (PairingExchange Device, PairingExchange Server) Exchange(string deviceCode, string serverCode)
    {
        var device = new PairingExchange(PairingSide.Device, deviceCode);
        var server = new PairingExchange(PairingSide.Server, serverCode);
        var fromServer = server.Receive(device.Round1);
        var fromDevice = device.Receive(server.Round1);
        server.Receive(fromDevice);
        device.Receive(fromServer);
        return (device, server);
    }
}
