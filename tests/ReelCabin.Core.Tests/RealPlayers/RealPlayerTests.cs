using ReelCabin.Core.Players;

namespace ReelCabin.Core.Tests.RealPlayers;

/// <summary>What the real-player test classes share: the builds a test opened are ended when it is over, pass or fail.</summary>
[Trait("Category", PlayerLab.Category)]
[Collection(PlayerLab.Collection)]
public abstract class RealPlayerTests : IDisposable
{
    /// <summary>For a player to start and open the file. A first start of a fresh build is slower than later ones.</summary>
    protected static readonly TimeSpan Startup = TimeSpan.FromSeconds(30);

    /// <summary>
    /// For a command to show in the player: watch together promises that play, pause and seek reach everyone
    /// within about two seconds.
    /// </summary>
    protected static readonly TimeSpan Promptly = TimeSpan.FromSeconds(2);

    private readonly List<LabCopy> _opened = [];

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected EventLog Log { get; } = new();

    protected LabCopy Open(string player, string version)
    {
        var copy = PlayerLab.Open(player, version);
        _opened.Add(copy);
        return copy;
    }

    /// <summary>A session for the build, as the app makes it, reporting into <see cref="Log"/>.</summary>
    protected IControllablePlayer NewSession(LabCopy copy)
    {
        var session = Assert.IsAssignableFrom<IControllablePlayer>(PlayerSessionFactory.Create(copy.Player));
        session.Event += Log.Add;
        return session;
    }

    protected static async Task<double> PositionS(IPlayerSession session) =>
        (await session.GetPositionAsync(Ct))?.TotalSeconds ?? double.NaN;

    public void Dispose()
    {
        foreach (var copy in _opened) copy.KillLeftovers();
        GC.SuppressFinalize(this);
    }
}
