using CozyCouch.Desktop.Sharing;

namespace CozyCouch.Desktop.Tests;

public sealed class NetworkProfileTests
{
    private static readonly Guid Router = Guid.NewGuid();
    private static readonly Guid Virtual = Guid.NewGuid();

    [Theory]
    [InlineData(true, true, true)]
    // A router with its internet cable out: Windows blocks a Public network just the same.
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void ANetworkWithARouter_WarnsWhenPublic(bool isPublic, bool internet, bool warns) =>
        Assert.Equal(warns, NetworkProfile.Warns([(Router, isPublic, internet)], new HashSet<Guid> { Router }));

    // Virtual adapters are Public, have no router and reach nothing.
    [Fact]
    public void AVirtualNetwork_DoesNotWarn() =>
        Assert.False(NetworkProfile.Warns([(Virtual, true, false), (Router, false, true)], new HashSet<Guid> { Router }));

    [Fact]
    public void InternetOverAnythingPublic_Warns() =>
        Assert.True(NetworkProfile.Warns([(Virtual, true, true)], new HashSet<Guid>()));

    [Fact]
    public void ReadingThisPcsNetworks_Works() => _ = NetworkProfile.IsPublic();

    [Fact]
    public void ReadingThisPcsPublicAddresses_Works() => _ = NetworkProfile.PublicAddresses();

    [Fact]
    public void TheAddresses_OfPublicAdapters_ComeWithoutScopeOrMapping()
    {
        var scoped = System.Net.IPAddress.Parse("fe80::1%7");
        var mapped = System.Net.IPAddress.Parse("::ffff:192.168.1.20");
        var home = System.Net.IPAddress.Parse("192.168.0.5");

        var found = NetworkProfile.AddressesOn(new HashSet<Guid> { Router }, [(Router, [scoped, mapped]), (Virtual, [home])]);

        Assert.Equal(
            new HashSet<System.Net.IPAddress> { System.Net.IPAddress.Parse("fe80::1"), System.Net.IPAddress.Parse("192.168.1.20") },
            found);
    }
}
