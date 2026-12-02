using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Party;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>One person in the session bar.</summary>
/// <param name="StateText">What their player is doing: "Loading", "Ready", "Playing", "Buffering" or "Finished".</param>
public sealed record PartyPerson(string Name, string StateText);

/// <summary>A room on Home that this device can join: "Anna is watching Dune", with Join.</summary>
public sealed partial class PartyRow(PartySummary room, Func<string, Task> join) : ObservableObject
{
    public string Id { get; } = room.Id;

    public string Text { get; } = $"{room.HostName} is watching {room.Title}";

    [RelayCommand]
    private Task JoinAsync() => join(Id);
}

/// <summary>
/// The bar across the top of every page while this app is in a watch-together room: the title, who is in it and what
/// each player is doing, and the host's buttons. Starting and joining go through here from every page, so a reason
/// the session gives reaches the activity log the same way. The session raises Changed on timer, request and network
/// threads; the bar takes what the session says on the UI thread.
/// </summary>
public sealed partial class PartyBarViewModel : ObservableObject, IDisposable
{
    public const string AnyoneText = "Anyone";
    public const string HostOnlyText = "Host only";
    public const string OutOfSyncText = "Out of sync. Reconnecting.";

    private readonly PartySession _session;
    private readonly ILibrary _library;
    private readonly ActivityHub _hub;
    private int _applyQueued;
    private int _entering;
    private bool _disposed;
    private PartyControl _control;

    // The title whose kind was asked for, and whether it is a show; Next episode is for shows.
    private int? _kindOf;
    private bool _isShow;

    public PartyBarViewModel(PartySession session, IPartyService service, ILibrary library, ActivityHub hub)
    {
        _session = session;
        Service = service;
        _library = library;
        _hub = hub;
        session.Changed += OnSessionChanged;
    }

    /// <summary>The rooms this device can see and join.</summary>
    public IPartyService Service { get; }

    /// <summary>This device is in a room.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; private set; }

    /// <summary>The room this device is in; null outside one.</summary>
    [ObservableProperty]
    public partial string? RoomId { get; private set; }

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    /// <summary>Everyone in the room, in the order they joined.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeopleTip))]
    public partial IReadOnlyList<PartyPerson> People { get; private set; } = [];

    /// <summary>The people one per line, for the line of them when it is cut short.</summary>
    public string PeopleTip => string.Join(Environment.NewLine, People.Select(p => $"{p.Name}: {p.StateText}"));

    /// <summary>"Out of sync. Reconnecting.", "Waiting for Anna", or the session's notice; null when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string? StatusText { get; private set; }

    public bool HasStatus => StatusText is not null;

    /// <summary>Who may play, pause and seek: "Anyone" or "Host only".</summary>
    [ObservableProperty]
    public partial string ControlText { get; private set; } = AnyoneText;

    /// <summary>This device is the host, so the control is a button that switches it; a guest sees it as a label.</summary>
    [ObservableProperty]
    public partial bool CanChangeControl { get; private set; }

    /// <summary>The host, before the room has started.</summary>
    [ObservableProperty]
    public partial bool ShowStart { get; private set; }

    /// <summary>The host, while everyone waits for someone.</summary>
    [ObservableProperty]
    public partial bool ShowContinue { get; private set; }

    /// <summary>The host, at the end of an episode of a show.</summary>
    [ObservableProperty]
    public partial bool ShowNextEpisode { get; private set; }

    /// <summary>The server can't be reached: the room's buttons wait until it answers again.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(ContinueCommand), nameof(NextEpisodeCommand), nameof(ToggleControlCommand))]
    public partial bool IsOutOfSync { get; private set; }

    private bool InStep => !IsOutOfSync;

    /// <summary>What the bar says, from the most pressing down: the link to the server, a hold, then the session's notice.</summary>
    public static string? StatusOf(PartyState state, string? notice, bool outOfSync) =>
        outOfSync ? OutOfSyncText
        : state.WaitingFor is { } name ? $"Waiting for {name}"
        : notice;

    /// <summary>
    /// Opens a room on the file with this device as host. Call on the UI thread. A reason it couldn't is logged as a
    /// warning; a start while another start or join is on its way is ignored.
    /// </summary>
    public Task StartRoomAsync(int fileId) => EnterAsync(() => _session.StartAsync(fileId, CancellationToken.None));

    /// <summary>Seats this device in the room, leaving any other. Call on the UI thread; it logs like <see cref="StartRoomAsync"/>.</summary>
    public Task JoinRoomAsync(string id) => EnterAsync(() => _session.JoinAsync(id, CancellationToken.None));

    /// <summary>The rooms this device could join; none while sharing is off or the list can't be had.</summary>
    /// <remarks>Never throws: the status bar speaks for the connection, and a missing row needs no message.</remarks>
    public async Task<IReadOnlyList<PartySummary>> ListRoomsAsync()
    {
        try
        {
            return Service.Available ? await Service.ListAsync(CancellationToken.None) : [];
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceInformation($"The party list couldn't load: {e.Message}");
            return [];
        }
    }

    [RelayCommand(CanExecute = nameof(InStep))]
    private Task StartAsync() => RunAsync(() => _session.SendAsync(PartyCommandKind.Start));

    [RelayCommand(CanExecute = nameof(InStep))]
    private Task ContinueAsync() => RunAsync(() => _session.SendAsync(PartyCommandKind.Continue));

    [RelayCommand(CanExecute = nameof(InStep))]
    private Task NextEpisodeAsync() => RunAsync(() => _session.SendAsync(PartyCommandKind.Next));

    [RelayCommand(CanExecute = nameof(InStep))]
    private Task ToggleControlAsync()
    {
        var other = _control == PartyControl.Anyone ? PartyControl.HostOnly : PartyControl.Anyone;
        return RunAsync(() => _session.SetControlAsync(other));
    }

    /// <summary>Leaves the room; the player plays on.</summary>
    [RelayCommand]
    private Task LeaveAsync() => RunAsync(_session.LeaveAsync);

    public void Dispose()
    {
        _disposed = true;
        _session.Changed -= OnSessionChanged;
    }

    private async Task EnterAsync(Func<Task<string?>> enter)
    {
        if (Interlocked.CompareExchange(ref _entering, 1, 0) != 0) return;

        try
        {
            // Off the UI thread: the session finds the file and starts the player, which can touch a slow drive.
            if (await Task.Run(enter) is { } reason) _hub.Log(ActivityLevel.Warning, reason);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _hub.Log(ActivityLevel.Error, $"Couldn't start playback: {e.Message}");
        }
        finally
        {
            Volatile.Write(ref _entering, 0);
        }
    }

    // The session waits its turn behind a tick, and a viewer's request crosses the network, so this runs on the thread pool.
    // The session handles a server it can't reach (the bar goes out of sync) and a refusal (the room ends); anything else
    // is a fault worth a trace and no more.
    private static async Task RunAsync(Func<Task> act)
    {
        try
        {
            await Task.Run(act);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceWarning($"A party command failed: {e}");
        }
    }

    // On a timer, request or network thread: one apply is posted however many changes come before it runs.
    private void OnSessionChanged()
    {
        if (Interlocked.Exchange(ref _applyQueued, 1) == 1) return;

        Dispatcher.UIThread.Post(() =>
        {
            Volatile.Write(ref _applyQueued, 0);
            Apply();
        });
    }

    private void Apply()
    {
        if (_disposed) return;

        var state = _session.State;
        var outOfSync = _session.OutOfSync;
        var notice = _session.Notice;
        IsVisible = state is not null;
        RoomId = state?.Id;
        if (state is null)
        {
            People = [];
            StatusText = null;
            CanChangeControl = ShowStart = ShowContinue = ShowNextEpisode = IsOutOfSync = false;
            return;
        }

        var host = state.Members.Any(m => m.Id == state.You && m.IsHost);
        Title = state.Title;
        var people = state.Members.Select(m => new PartyPerson(m.Name, StateText(m.State))).ToList();
        if (!People.SequenceEqual(people)) People = people;
        StatusText = StatusOf(state, notice, outOfSync);
        _control = state.Control;
        ControlText = state.Control == PartyControl.HostOnly ? HostOnlyText : AnyoneText;
        CanChangeControl = host;
        ShowStart = host && !state.Started;
        ShowContinue = host && state.Started && state.WaitingFor is not null;
        ShowNextEpisode = host && state.Ended && IsShow(state.TitleId);
        IsOutOfSync = outOfSync;
    }

    // Asked for once a room ends, off the UI thread: a viewer's library answers over the network. A title that can't be
    // read counts as no show until the room next changes, when it is asked for again.
    private bool IsShow(int titleId)
    {
        if (_kindOf == titleId) return _isShow;

        _kindOf = titleId;
        _isShow = false;
        _ = LookUpKindAsync(titleId);
        return false;
    }

    private async Task LookUpKindAsync(int titleId)
    {
        bool show;
        try
        {
            show = await Task.Run(() => _library.Title(titleId)?.Kind == TitleKind.Show);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.TraceInformation($"The party's title couldn't be read: {e.Message}");
            if (_kindOf == titleId) _kindOf = null;
            return;
        }

        if (_kindOf != titleId || !show) return;

        _isShow = true;
        Apply();
    }

    private static string StateText(MemberState state) => state switch
    {
        MemberState.Loading => "Loading",
        MemberState.Ready => "Ready",
        MemberState.Playing => "Playing",
        MemberState.Buffering => "Buffering",
        MemberState.Ended => "Finished",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "A member state the bar has no word for."),
    };
}
