using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Party;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;
using CozyCouch.Desktop.Views;

namespace CozyCouch.Desktop.Tests;

public class PartyBarViewModelTests
{
    private readonly ActivityHub _hub = new();
    private readonly FakeLibrary _library = new();
    private readonly PartyWorld _w;

    public PartyBarViewModelTests() => _w = new PartyWorld(_hub, _library);

    private PartyBarViewModel Bar => _w.Bar;

    private async Task HostAsync(Func<PartyState, PartyState>? state = null)
    {
        _w.Parties.Room = state is null ? PartyWorld.Room() : state(PartyWorld.Room());
        await Bar.StartRoomAsync(10);
        await Ui.WaitUntil(() => Bar.IsVisible);
    }

    private async Task GuestAsync(Func<PartyState, PartyState>? state = null)
    {
        _w.Parties.Room = state is null ? PartyWorld.Room(host: false) : state(PartyWorld.Room(host: false));
        await Bar.JoinRoomAsync("r1");
        await Ui.WaitUntil(() => Bar.IsVisible);
    }

    private async Task ChangeAsync(Func<PartyState, PartyState> change, Func<bool> until)
    {
        await _w.Parties.ChangeAsync(change);
        await Ui.WaitUntil(until);
    }

    private (bool Start, bool Continue, bool Next, bool Control) Buttons() =>
        (Bar.ShowStart, Bar.ShowContinue, Bar.ShowNextEpisode, Bar.CanChangeControl);

    [AvaloniaFact]
    public async Task Bar_ShowsOnlyInASession_WithTheTitleAndWhoIsIn()
    {
        Assert.False(Bar.IsVisible);

        await HostAsync();

        Assert.Equal("Dune", Bar.Title);
        Assert.Equal([new PartyPerson("Owner", "Ready"), new PartyPerson("Anna", "Loading")], Bar.People);
        Assert.Null(Bar.StatusText);
        Assert.Contains("create 10", _w.Parties.Calls);
    }

    [AvaloniaTheory]
    [InlineData(MemberState.Loading, "Loading")]
    [InlineData(MemberState.Ready, "Ready")]
    [InlineData(MemberState.Playing, "Playing")]
    [InlineData(MemberState.Buffering, "Buffering")]
    [InlineData(MemberState.Ended, "Finished")]
    public async Task MemberStates_ReadAsWords(MemberState state, string text)
    {
        await HostAsync(s => s with { Members = [s.Members[0] with { State = state }] });

        Assert.Equal(text, Assert.Single(Bar.People).StateText);
    }

    [AvaloniaFact]
    public async Task Host_BeforeStart_HasStartAndTheControlButton()
    {
        await HostAsync();

        Assert.Equal((true, false, false, true), Buttons());
        Assert.Equal("Anyone", Bar.ControlText);
    }

    [AvaloniaFact]
    public async Task Host_DuringAHold_HasContinue()
    {
        await HostAsync(s => s with { Started = true, Playing = true });
        Assert.Equal((false, false, false, true), Buttons());

        await ChangeAsync(s => s with { Playing = false, WaitingFor = "Anna" }, () => Bar.ShowContinue);

        Assert.Equal((false, true, false, true), Buttons());
        Assert.Equal("Waiting for Anna", Bar.StatusText);
    }

    [AvaloniaFact]
    public async Task Host_AtTheEndOfAnEpisode_HasNextEpisode()
    {
        _library.Details[1] = FakeLibrary.Show(1, "Dark", FakeLibrary.Season(1, 1, FakeLibrary.Episode(101, 1, 1, "Secrets", 10)));
        await HostAsync(s => s with { Started = true, Playing = true });

        await ChangeAsync(s => s with { Playing = false, Ended = true }, () => Bar.ShowNextEpisode);

        Assert.Equal((false, false, true, true), Buttons());
    }

    [AvaloniaFact]
    public async Task Host_AtTheEndOfAMovie_HasNoNextEpisode()
    {
        _library.Details[1] = FakeLibrary.Movie(1, "Dune");
        await HostAsync(s => s with { Started = true, Playing = true });

        await ChangeAsync(s => s with { Playing = false, Ended = true, Members = [s.Members[0] with { State = MemberState.Ended }] },
            () => Bar.People[0].StateText == "Finished");
        await Task.Delay(50); // the title's kind is looked up off the UI thread
        Ui.Flush();

        Assert.Equal((false, false, false, true), Buttons());
    }

    [AvaloniaFact]
    public async Task GuestSeesControlAsText()
    {
        _library.Details[1] = FakeLibrary.Show(1, "Dark", FakeLibrary.Season(1, 1, FakeLibrary.Episode(101, 1, 1, "Secrets", 10)));
        await GuestAsync(s => s with { Control = PartyControl.HostOnly });

        Assert.Equal((false, false, false, false), Buttons());
        Assert.Equal("Host only", Bar.ControlText);

        // Whatever the room does, a guest has no host button.
        await ChangeAsync(s => s with { Started = true, WaitingFor = "Anna" }, () => Bar.StatusText == "Waiting for Anna");
        Assert.Equal((false, false, false, false), Buttons());
        await ChangeAsync(s => s with { WaitingFor = null, Ended = true }, () => Bar.StatusText is null);
        await Task.Delay(50);
        Ui.Flush();
        Assert.Equal((false, false, false, false), Buttons());
    }

    [AvaloniaFact]
    public async Task TheHostRoleComingHere_BringsTheHostsButtons()
    {
        await GuestAsync();

        // Anna left, and this device was in longest.
        await ChangeAsync(s => s with { Members = [s.Members[0] with { IsHost = true }] }, () => Bar.CanChangeControl);

        Assert.Equal((true, false, false, true), Buttons());
        Assert.Equal([new PartyPerson("Owner", "Ready")], Bar.People);
    }

    [AvaloniaFact]
    public async Task Leave_HidesTheBar()
    {
        await HostAsync();

        await Bar.LeaveCommand.ExecuteAsync(null);
        await Ui.WaitUntil(() => !Bar.IsVisible);

        Assert.Contains("leave r1", _w.Parties.Calls);
        Assert.Null(_w.Session.State);
        Assert.Empty(Bar.People);
        Assert.Equal((false, false, false, false), Buttons());
    }

    [AvaloniaFact]
    public async Task TheRoomGoing_HidesTheBar()
    {
        await HostAsync();

        _w.Parties.Room = null;
        await _w.Parties.RaiseChangedAsync();

        await Ui.WaitUntil(() => !Bar.IsVisible);
    }

    [Fact]
    public void StatusText_PrefersOutOfSync_ThenWaiting_ThenTheNotice()
    {
        const string Notice = "Only the host can control playback";
        var waiting = PartyWorld.Room() with { WaitingFor = "Anna" };
        var calm = PartyWorld.Room();

        Assert.Equal("Out of sync. Reconnecting.", PartyBarViewModel.StatusOf(waiting, Notice, outOfSync: true));
        Assert.Equal("Waiting for Anna", PartyBarViewModel.StatusOf(waiting, Notice, outOfSync: false));
        Assert.Equal(Notice, PartyBarViewModel.StatusOf(calm, Notice, outOfSync: false));
        Assert.Null(PartyBarViewModel.StatusOf(calm, null, outOfSync: false));
    }

    [AvaloniaFact]
    public async Task OutOfSync_SaysSo_AndTheHostsButtonsWait()
    {
        await HostAsync();
        Assert.True(Bar.StartCommand.CanExecute(null));

        _w.Parties.Unreachable = true;
        await _w.Parties.RaiseChangedAsync();
        await Ui.WaitUntil(() => Bar.StatusText == "Out of sync. Reconnecting.");

        Assert.True(Bar.IsVisible);
        Assert.False(Bar.StartCommand.CanExecute(null));
        Assert.False(Bar.ToggleControlCommand.CanExecute(null));
        Assert.True(Bar.LeaveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task HostButtons_SendTheirCommands()
    {
        await HostAsync();

        await Bar.StartCommand.ExecuteAsync(null);
        await Bar.ContinueCommand.ExecuteAsync(null);
        await Bar.NextEpisodeCommand.ExecuteAsync(null);
        await Bar.ToggleControlCommand.ExecuteAsync(null);

        Assert.Equal(["command Start", "command Continue", "command Next", "control HostOnly"],
            _w.Parties.Calls.Where(c => c.StartsWith("command", StringComparison.Ordinal) || c.StartsWith("control", StringComparison.Ordinal)));
    }

    [AvaloniaFact]
    public async Task ToggleControl_SwitchesToTheOtherOne()
    {
        await HostAsync(s => s with { Control = PartyControl.HostOnly });
        Assert.Equal("Host only", Bar.ControlText);

        await Bar.ToggleControlCommand.ExecuteAsync(null);

        Assert.Contains("control Anyone", _w.Parties.Calls);
    }

    [AvaloniaFact]
    public async Task ACommandThatCantReachTheServer_LeavesTheBarOutOfSync()
    {
        await HostAsync();
        _w.Parties.Unreachable = true;

        await Bar.StartCommand.ExecuteAsync(null);

        await Ui.WaitUntil(() => Bar.StatusText == "Out of sync. Reconnecting.");
        Assert.True(Bar.IsVisible);
    }

    [AvaloniaFact]
    public async Task Refused_LogsTheReasonAsAWarning_AndShowsNoBar()
    {
        _w.Playback.CanControlChosenPlayer = false;

        await Bar.StartRoomAsync(10);
        Ui.Flush();

        var entry = Assert.Single(_hub.Recent);
        Assert.Equal((ActivityLevel.Warning, PartySession.ChoosePlayerReason), (entry.Level, entry.Message));
        Assert.False(Bar.IsVisible);
    }

    [AvaloniaFact]
    public async Task ARoomThatIsGone_EntersNothing_AndLogsNothing()
    {
        _w.Parties.Room = null;

        await Bar.JoinRoomAsync("r1");
        Ui.Flush();

        Assert.Empty(_hub.Recent);
        Assert.False(Bar.IsVisible);
    }

    [AvaloniaFact]
    public async Task ASecondStart_WhileTheFirstIsEntering_IsIgnored()
    {
        _w.Parties.Room = PartyWorld.Room();
        var gate = new TaskCompletionSource<Core.Players.IControllablePlayer?>();
        _w.Playback.ControlledGate = gate.Task;

        var first = Bar.StartRoomAsync(10);
        await Ui.WaitUntil(() => _w.Playback.ControlledPlays.Count == 1);
        await Bar.StartRoomAsync(10);
        gate.SetResult(_w.Playback.ControlledPlayer);
        await first;

        Assert.Single(_w.Parties.Calls, c => c.StartsWith("create", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task Changed_AfterTheBarIsDisposed_ChangesNothing()
    {
        await HostAsync();
        Bar.Dispose();

        await _w.Session.LeaveAsync();
        await Task.Delay(50);
        Ui.Flush();

        Assert.True(Bar.IsVisible);
    }

    [AvaloniaFact]
    public async Task View_TakesNoSpaceWhenHidden()
    {
        var view = new PartyBar { DataContext = Bar };
        var window = new Window { Width = 500, Height = 300, Content = new DockPanel { LastChildFill = false, Children = { view } } };
        DockPanel.SetDock(view, Dock.Top);
        window.Show();
        Ui.Flush();
        Assert.Equal(0, view.Bounds.Height);

        await HostAsync();
        Ui.Flush();

        Assert.True(view.Bounds.Height > 0);
        var buttons = view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content).ToList();
        Assert.Equal(["Start", "Anyone", "Leave"], buttons);
        window.Close();
    }

    [AvaloniaFact]
    public async Task View_AGuestsControlIsALabel()
    {
        var view = new PartyBar { DataContext = Bar };
        var window = new Window { Width = 500, Height = 300, Content = view };
        window.Show();

        await GuestAsync();
        Ui.Flush();

        var buttons = view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content).ToList();
        Assert.Equal(["Leave"], buttons);
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == "Anyone");
        window.Close();
    }

    [AvaloniaFact]
    public void View_WithNoBar_TakesNoSpace()
    {
        var view = new PartyBar { DataContext = null };
        var window = new Window { Width = 500, Height = 300, Content = new DockPanel { LastChildFill = false, Children = { view } } };
        DockPanel.SetDock(view, Dock.Top);
        window.Show();
        Ui.Flush();

        Assert.Equal(0, view.Bounds.Height);
        window.Close();
    }
}
