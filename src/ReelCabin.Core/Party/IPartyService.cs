namespace ReelCabin.Core.Party;

/// <summary>
/// The watch-together rooms of the sharing server, as this device reaches them: in-process on the sharing PC
/// (<see cref="LocalPartyService"/>), over the API for a viewer (<c>RemotePartyService</c>). A room that doesn't exist,
/// or whose file this device can't reach, answers null.
/// </summary>
public interface IPartyService
{
    /// <summary>A room changed, or the connection came back after changes may have gone unheard. On a background thread.</summary>
    event Action? Changed;

    /// <summary>False on the sharing PC while sharing is off.</summary>
    bool Available { get; }

    Task<IReadOnlyList<PartySummary>> ListAsync(CancellationToken ct);

    /// <summary>Opens a room on the file with this device as its host, after taking it out of any other room.</summary>
    Task<PartyState?> CreateAsync(int fileId, CancellationToken ct);

    Task<PartyState?> GetAsync(string id, CancellationToken ct);

    Task<PartyDetails?> GetDetailsAsync(string id, long? activityVersion, CancellationToken ct);

    /// <summary>Seats this device in the room, after taking it out of any other room.</summary>
    Task<PartyState?> JoinAsync(string id, CancellationToken ct);

    Task LeaveAsync(string id, CancellationToken ct);

    /// <returns>The room's state, whether or not the command took.</returns>
    Task<PartyState?> CommandAsync(string id, PartyCommand command, CancellationToken ct);

    Task<PartyState?> SetControlAsync(string id, PartyControl control, CancellationToken ct);

    Task<PartyState?> ModerateAsync(string id, int targetId, PartyModeration action, CancellationToken ct);

    Task<PartyState?> ReportAsync(string id, PartyStatus status, CancellationToken ct);
}
