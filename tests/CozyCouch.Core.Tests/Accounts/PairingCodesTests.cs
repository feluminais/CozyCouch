using CozyCouch.Core.Accounts;
using CozyCouch.Core.Tests.Support;

namespace CozyCouch.Core.Tests.Accounts;

public sealed class PairingCodesTests
{
    private readonly FakeClock _time = new();
    private readonly PairingCodes _codes;
    private int _changes;

    public PairingCodesTests()
    {
        _codes = new PairingCodes(_time);
        _codes.Changed += () => _changes++;
    }

    [Fact]
    public void Start_GivesSixDigits_ForThatAccount()
    {
        var ticket = _codes.Start(7);

        Assert.Matches("^[0-9]{6}$", ticket.Code);
        Assert.Equal(7, ticket.UserId);
        Assert.Same(ticket, _codes.Active);
        Assert.Equal(PairingState.Waiting, _codes.StateOf(ticket));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void Ticket_NeverPrintsItsCode()
    {
        var ticket = _codes.Start(7);

        Assert.DoesNotContain(ticket.Code, ticket.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ACode_ExpiresAfterTenMinutes()
    {
        var ticket = _codes.Start(7);
        _time.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.Equal(TimeSpan.FromSeconds(1), _codes.Left(ticket));
        Assert.Same(ticket, _codes.Active);

        _time.Advance(TimeSpan.FromSeconds(1));

        Assert.Null(_codes.Active);
        Assert.Equal(PairingState.Expired, _codes.StateOf(ticket));
        Assert.Equal(TimeSpan.Zero, _codes.Left(ticket));
        Assert.False(_codes.TryRedeem(ticket, matched: true));
    }

    [Fact]
    public void TheThirdWrongTry_KillsTheCode()
    {
        var ticket = _codes.Start(7);

        Assert.False(_codes.TryRedeem(ticket, matched: false));
        Assert.False(_codes.TryRedeem(ticket, matched: false));
        Assert.Same(ticket, _codes.Active);
        Assert.False(_codes.TryRedeem(ticket, matched: false));

        Assert.Null(_codes.Active);
        Assert.Equal(PairingState.TooManyTries, _codes.StateOf(ticket));
        Assert.False(_codes.TryRedeem(ticket, matched: true));
    }

    [Fact]
    public void ACode_WorksOnce()
    {
        var ticket = _codes.Start(7);
        _codes.TryRedeem(ticket, matched: false);

        Assert.True(_codes.TryRedeem(ticket, matched: true));
        Assert.False(_codes.TryRedeem(ticket, matched: true));

        Assert.Equal(PairingState.Paired, _codes.StateOf(ticket));
        Assert.Null(_codes.Active);
    }

    [Fact]
    public void ANewCode_StopsTheOneBefore()
    {
        var first = _codes.Start(7);

        var second = _codes.Start(8);

        Assert.Equal(PairingState.Stopped, _codes.StateOf(first));
        Assert.False(_codes.TryRedeem(first, matched: true));
        Assert.Same(second, _codes.Active);
    }

    [Fact]
    public void Stop_LeavesAnotherCodeAlone()
    {
        var first = _codes.Start(7);
        var second = _codes.Start(7);

        _codes.Stop(first);
        Assert.Same(second, _codes.Active);

        _codes.Stop(second);
        Assert.Null(_codes.Active);
        Assert.Equal(PairingState.Stopped, _codes.StateOf(second));
    }

    [Fact]
    public void StopFor_TakesOnlyThatAccountsCode()
    {
        var ticket = _codes.Start(7);

        _codes.StopFor(8);
        Assert.Same(ticket, _codes.Active);

        _codes.StopFor(7);
        Assert.Null(_codes.Active);
    }

    [Fact]
    public void StopAll_EndsTheActiveCode_AndSaysSoOnce()
    {
        var ticket = _codes.Start(7);

        _codes.StopAll();
        _codes.StopAll();

        Assert.Equal(PairingState.Stopped, _codes.StateOf(ticket));
        Assert.Equal(2, _changes);
    }

    // A used code stays used, whatever comes after.
    [Fact]
    public void Stop_AfterPairing_KeepsPaired()
    {
        var ticket = _codes.Start(7);
        _codes.TryRedeem(ticket, matched: true);

        _codes.Stop(ticket);
        _time.Advance(TimeSpan.FromHours(1));

        Assert.Equal(PairingState.Paired, _codes.StateOf(ticket));
    }
}
