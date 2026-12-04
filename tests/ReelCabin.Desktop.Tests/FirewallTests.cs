using ReelCabin.Desktop.Sharing;

namespace ReelCabin.Desktop.Tests;

public sealed class FirewallTests
{
    private const string App = @"C:\Program Files\ReelCabin\ReelCabin.Desktop.exe";
    private const int Private = 2;
    private const int Public = 4;
    private const int Tcp = 6;
    private const int Udp = 17;
    private const int Any = 256;

    private static FirewallState Evaluate(params FirewallRule[] rules) => WindowsFirewall.Evaluate(rules, App, true, true);

    [Fact]
    public void NoRuleForTheApp_IsNoRule()
    {
        var state = Evaluate(new FirewallRule(@"C:\Other\other.exe", true, true, Private | Public, Any));

        Assert.Equal(new FirewallState(FirewallAccess.NoRule, FirewallAccess.NoRule), state);
    }

    [Fact]
    public void WindowsPromptRules_TcpAndUdpOnBothProfiles_AllowBoth()
    {
        var state = Evaluate(
            new FirewallRule(App, true, true, Private | Public, Tcp),
            new FirewallRule(App, true, true, Private | Public, Udp));

        Assert.Equal(new FirewallState(FirewallAccess.Allowed, FirewallAccess.Allowed), state);
    }

    [Fact]
    public void ABlockRule_WinsOverAnAllowRule()
    {
        var state = Evaluate(
            new FirewallRule(App, true, true, Private | Public, Any),
            new FirewallRule(App, true, false, Public, Tcp));

        Assert.Equal(new FirewallState(FirewallAccess.Allowed, FirewallAccess.Blocked), state);
    }

    [Fact]
    public void DisabledAndUdpOnlyRules_DontCount()
    {
        var state = Evaluate(
            new FirewallRule(App, false, true, Private, Any),
            new FirewallRule(App, true, true, Public, Udp));

        Assert.Equal(new FirewallState(FirewallAccess.NoRule, FirewallAccess.NoRule), state);
    }

    [Fact]
    public void TheProgram_MatchesWhateverTheCase_AndThroughEnvironmentVariables()
    {
        Environment.SetEnvironmentVariable("REELCABIN_FIREWALL_TEST", @"C:\Program Files");
        var state = Evaluate(
            new FirewallRule(@"c:\program files\reelcabin\reelcabin.desktop.exe", true, true, Private, Tcp),
            new FirewallRule(@"%REELCABIN_FIREWALL_TEST%\ReelCabin\ReelCabin.Desktop.exe", true, true, Public, Tcp));

        Assert.Equal(new FirewallState(FirewallAccess.Allowed, FirewallAccess.Allowed), state);
    }

    [Fact]
    public void AFirewallTurnedOff_IsOff_WhateverTheRules()
    {
        var state = WindowsFirewall.Evaluate([new FirewallRule(App, true, false, Private | Public, Any)], App, false, true);

        Assert.Equal(new FirewallState(FirewallAccess.Off, FirewallAccess.Blocked), state);
    }
}
