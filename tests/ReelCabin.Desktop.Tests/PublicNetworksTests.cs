using System.Net;
using ReelCabin.Desktop.Sharing;
using ReelCabin.Desktop.Tests.Support;

namespace ReelCabin.Desktop.Tests;

public sealed class PublicNetworksTests
{
    private static readonly IPAddress Public = IPAddress.Parse("192.168.1.20");
    private static readonly IPAddress Home = IPAddress.Parse("10.0.0.2");

    [Fact]
    public void AnswersByAddress_ReadingAtMostEveryFewSeconds()
    {
        var clock = new ManualClock();
        var reads = 0;
        var networks = new PublicNetworks(() =>
        {
            reads++;
            return new HashSet<IPAddress> { Public };
        }, clock);

        Assert.True(networks.Holds(Public));
        Assert.True(networks.Holds(IPAddress.Parse("::ffff:192.168.1.20")));
        Assert.False(networks.Holds(Home));
        Assert.Equal(1, reads);

        clock.Advance(TimeSpan.FromSeconds(6));
        Assert.True(networks.Holds(Public));

        Assert.Equal(2, reads);
    }

    [Fact]
    public void AFailedRead_IsNoAnswer_AndIsTriedAgain()
    {
        var clock = new ManualClock();
        var fail = true;
        var networks = new PublicNetworks(
            () => fail ? throw new UnauthorizedAccessException("No.") : new HashSet<IPAddress>(), clock);

        Assert.Null(networks.Holds(Home));

        fail = false;
        clock.Advance(TimeSpan.FromSeconds(6));
        Assert.False(networks.Holds(Home));
    }

    [Fact]
    public void AReadThatHangs_IsNoAnswer_InsteadOfAHeldConnection()
    {
        using var stuck = new ManualResetEventSlim();
        var networks = new PublicNetworks(() =>
        {
            stuck.Wait();
            return new HashSet<IPAddress>();
        }, new ManualClock(), TimeSpan.FromMilliseconds(50));

        Assert.Null(networks.Holds(Home));
        stuck.Set();
    }
}
