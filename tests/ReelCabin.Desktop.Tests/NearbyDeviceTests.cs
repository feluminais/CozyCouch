using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using ReelCabin.Core.Accounts;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;
using ReelCabin.Desktop.Views;
using Microsoft.Extensions.DependencyInjection;
using static ReelCabin.Desktop.Tests.SharingViewModelTests;

namespace ReelCabin.Desktop.Tests;

/// <summary>"Add nearby device" on the Sharing page: the dialog that shows the code a device on the network types.</summary>
public sealed class NearbyDeviceTests
{
    private static PairingCodes Codes(SharingWorld world) => world.Services.GetRequiredService<PairingCodes>();

    private static async Task<(SharingViewModel Page, PersonRow Anna)> OpenAsync(SharingWorld world, OwnerAtDialogs owner, bool sharing = true)
    {
        var page = Build(world, owner);
        world.Accounts.AddPerson("Anna", null);
        if (sharing) await world.Sharing.SetOnAsync(true);
        page.Opened();
        await Ui.WaitUntil(() => page.IsLoaded);
        return (page, page.People.Single(row => row.Name == "Anna"));
    }

    // ---- The step ----

    [AvaloniaFact]
    public void Step_ShowsACodeInTwoHalves_AndCountsDown()
    {
        var clock = new ManualClock();
        var codes = new PairingCodes(clock);
        using var step = new PairingStep(codes, 7, clock);

        var ticket = codes.Active!;
        Assert.Equal(7, ticket.UserId);
        Assert.Equal($"{ticket.Code[..3]} {ticket.Code[3..]}", step.Code);
        Assert.Equal("Expires in 10:00", step.Status);
        Assert.Equal("The code works once.", step.Detail);
        Assert.True(step.IsWaiting);
        Assert.False(step.CanRenew);
        Assert.Equal("Cancel", step.DoneLabel);

        clock.Advance(TimeSpan.FromSeconds(18));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Expires in 9:42", step.Status);
    }

    [AvaloniaFact]
    public void Step_AfterTenMinutes_OffersANewCode()
    {
        var clock = new ManualClock();
        var codes = new PairingCodes(clock);
        using var step = new PairingStep(codes, 7, clock);

        clock.Advance(PairingCodes.Life);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Code expired", step.Status);
        Assert.Equal("A code lasts 10 minutes.", step.Detail);
        Assert.False(step.IsWaiting);
        Assert.True(step.CanRenew);
        Assert.Equal("Done", step.DoneLabel);

        step.RenewCommand.Execute(null);

        Assert.True(step.IsWaiting);
        Assert.False(step.CanRenew);
        Assert.NotNull(codes.Active);
        Assert.Equal("Expires in 10:00", step.Status);
    }

    [AvaloniaFact]
    public void Step_SaysWhatEndedTheCode()
    {
        var codes = new PairingCodes();
        using var step = new PairingStep(codes, 7, TimeProvider.System);

        codes.TryRedeem(codes.Active!, matched: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Code accepted", step.Status);
        Assert.Equal("Finish signing in on the other PC.", step.Detail);
        Assert.False(step.CanRenew);
        Assert.Equal("Done", step.DoneLabel);

        step.RenewCommand.Execute(null);
        var ticket = codes.Active!;
        for (var i = 0; i < PairingCodes.MaxTries; i++) codes.TryRedeem(ticket, matched: false);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Too many wrong tries", step.Status);
        Assert.Equal("A code allows 3 tries.", step.Detail);
        Assert.True(step.CanRenew);

        step.RenewCommand.Execute(null);
        codes.StopAll();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Code cancelled", step.Status);
        Assert.Equal("Sharing stopped, or the account changed.", step.Detail);
        Assert.True(step.CanRenew);
    }

    [AvaloniaFact]
    public void Step_Disposed_StopsItsCodeAndItsTimer()
    {
        var clock = new ManualClock();
        var codes = new PairingCodes(clock);
        var step = new PairingStep(codes, 7, clock);

        step.Dispose();

        Assert.Null(codes.Active);
        Assert.Equal(0, clock.PendingTimers);
    }

    // ---- The page ----

    [AvaloniaFact]
    public async Task NearbyDevice_ShowsACodeForThatPerson_AndClosingStopsIt()
    {
        await using var world = new SharingWorld();
        var owner = new OwnerAtDialogs();
        var (page, anna) = await OpenAsync(world, owner);
        PairingTicket? shown = null;
        owner.InPanel = panel =>
        {
            Assert.IsType<PairingStep>(panel.Step);
            shown = Codes(world).Active;
            return Task.CompletedTask;
        };

        await page.NearbyDeviceCommand.ExecuteAsync(anna);

        Assert.Equal(anna.Id, shown!.UserId);
        Assert.Null(Codes(world).Active);
        Assert.Null(Assert.Single(owner.Panels).Step);
    }

    [AvaloniaFact]
    public async Task NearbyDevice_SharingOff_SaysSo()
    {
        await using var world = new SharingWorld();
        var owner = new OwnerAtDialogs();
        var (page, anna) = await OpenAsync(world, owner, sharing: false);

        await page.NearbyDeviceCommand.ExecuteAsync(anna);

        Assert.Equal("Turn sharing on first.", anna.Message);
        Assert.Empty(owner.Panels);
        Assert.Null(Codes(world).Active);
    }

    [AvaloniaTheory]
    [InlineData("off")]
    [InlineData("disable")]
    [InlineData("remove")]
    public async Task WhatClosesTheWayIn_EndsTheCode(string what)
    {
        await using var world = new SharingWorld();
        var owner = new OwnerAtDialogs();
        var (page, anna) = await OpenAsync(world, owner);
        owner.InPanel = async panel =>
        {
            var step = (PairingStep)panel.Step!;
            if (what == "off") await world.Sharing.SetOnAsync(false);
            else if (what == "disable") world.Accounts.Disable(anna.Id, true);
            else world.Accounts.Remove(anna.Id);
            await Ui.WaitUntil(() => step.Status == "Code cancelled");
        };

        await page.NearbyDeviceCommand.ExecuteAsync(anna);

        Assert.Null(Codes(world).Active);
    }

    [AvaloniaFact]
    public async Task TheInvite_OffersANearbyDeviceInstead_WhileSharingIsOn()
    {
        await using var world = new SharingWorld();
        world.SetSharing(s => s with { PublicAddress = "media.example.org" });
        var owner = new OwnerAtDialogs();
        var (page, anna) = await OpenAsync(world, owner);
        owner.InPanel = panel =>
        {
            var invite = Assert.IsType<InviteStep>(panel.Step);
            Assert.True(invite.HasNearby);

            invite.NearbyCommand.Execute(null);

            Assert.IsType<PairingStep>(panel.Step);
            Assert.Equal(anna.Id, Codes(world).Active!.UserId);
            return Task.CompletedTask;
        };

        await page.NewInviteCommand.ExecuteAsync(anna);

        Assert.Single(owner.Panels);
        Assert.Null(Codes(world).Active);
    }

    [AvaloniaFact]
    public async Task TheInvite_SharingOff_OffersNoNearbyDevice()
    {
        await using var world = new SharingWorld();
        world.SetSharing(s => s with { PublicAddress = "media.example.org" });
        var owner = new OwnerAtDialogs();
        var (page, anna) = await OpenAsync(world, owner, sharing: false);
        bool? offered = null;
        owner.InPanel = panel =>
        {
            offered = ((InviteStep)panel.Step!).HasNearby;
            return Task.CompletedTask;
        };

        await page.NewInviteCommand.ExecuteAsync(anna);

        Assert.False(offered);
    }

    [AvaloniaFact]
    public async Task AWrongCode_IsInTheActivity()
    {
        await using var world = new SharingWorld();
        var (page, anna) = await OpenAsync(world, new OwnerAtDialogs());
        world.Services.GetRequiredService<SharingLog>().Add(SharingEvent.WrongPairingCode, anna.Id, "192.168.1.44");

        await page.RefreshAsync();

        Assert.Contains(page.Activity, line => line.Text == "Wrong pairing code from 192.168.1.44");
    }

    // ---- The dialog ----

    [AvaloniaFact]
    public async Task Dialog_FocusStaysOnAShownButton_AsTheCodeEndsAndRenews()
    {
        var clock = new ManualClock();
        var codes = new PairingCodes(clock);
        var panel = new SharingPanel();
        using var step = new PairingStep(codes, 7, clock);
        panel.Step = step;
        var owner = new Window { Width = 800, Height = 600 };
        owner.Show();
        var dialog = new SharingDialog(panel);
        var shown = dialog.ShowDialog(owner);
        Settle(dialog);
        Assert.Equal("Cancel", Focused(dialog).Content);

        clock.Advance(PairingCodes.Life);
        Settle(dialog);
        Assert.True(Focused(dialog).IsEffectivelyVisible);

        step.RenewCommand.Execute(null);
        Settle(dialog);
        Assert.True(Focused(dialog).IsEffectivelyVisible);
        Assert.Equal("Cancel", Focused(dialog).Content);

        dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Ui.WaitUntil(() => shown.IsCompleted);
        owner.Close();
    }

    private static Button Focused(Window window) => Assert.IsType<Button>(window.FocusManager!.GetFocusedElement());

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
