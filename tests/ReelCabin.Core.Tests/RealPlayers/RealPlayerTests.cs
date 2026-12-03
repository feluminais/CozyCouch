using ReelCabin.Core.Players;
using ReelCabin.Core.Players.MediaControls;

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
    private readonly List<OutOfTheWay> _aside = [];

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected EventLog Log { get; } = new();

    protected LabCopy Open(string player, string version)
    {
        var copy = PlayerLab.Open(player, version);
        _opened.Add(copy);
        if (StoreApp.ById(copy.Id) is { } app) _aside.Add(new OutOfTheWay(app));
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

    /// <summary>
    /// For a store app, waits until the app has told Windows where it is since <paramref name="since"/> and checks
    /// that position. Between two such moments a session reckons the position itself, so its snapshot right after a
    /// seek says where the session sent the app, not where the app went. Other players answer every snapshot themselves.
    /// </summary>
    protected async Task TheAppItselfIsAtAsync(LabCopy copy, DateTimeOffset since, double fromS, double toS)
    {
        if (StoreApp.ById(copy.Id) is not { } app) return;

        var (state, _) = await Log.Until(
            () => WindowsMediaControls.Shared.ReadAsync(app.AppId, Ct),
            s => s is not null && s.Update > since.UtcTicks,
            TimeSpan.FromSeconds(15),
            $"{app.Name}'s own position");
        Assert.InRange(state!.Position.TotalSeconds, fromS, toS);
    }

    public void Dispose()
    {
        foreach (var copy in _opened) copy.KillLeftovers();
        foreach (var aside in _aside) aside.Dispose();
        GC.SuppressFinalize(this);
    }
}
