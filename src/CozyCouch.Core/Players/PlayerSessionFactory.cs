using CozyCouch.Core.Players.MpcHc;
using CozyCouch.Core.Players.Mpv;
using CozyCouch.Core.Players.Vlc;

namespace CozyCouch.Core.Players;

/// <summary>Picks the session that talks to a player.</summary>
public static class PlayerSessionFactory
{
    /// <summary>
    /// A new, unstarted session for <paramref name="player"/>: MPC-HC and MPC-BE (the same slave protocol), mpv, VLC,
    /// or launch-only for a custom program. An MPC or a VLC that opens the file and never connects raises nothing
    /// until it closes; <c>PlaybackService</c> then says it reported no progress.
    /// </summary>
    /// <exception cref="ArgumentException">The player id is not one of mpc-hc, mpc-be, mpv, vlc, custom.</exception>
    public static IPlayerSession Create(PlayerInfo player) => player.Id switch
    {
        "mpc-hc" or "mpc-be" => MpcHcSession.Create(player),
        "mpv" => MpvSession.Create(player),
        "vlc" => VlcSession.Create(player),
        PlayerDetector.CustomId => LaunchOnlySession.Create(player),
        _ => throw new ArgumentException($"Unknown player id: {player.Id}", nameof(player)),
    };

    /// <summary>Whether <see cref="Create"/> gives this player an <see cref="IControllablePlayer"/>: MPC-HC, MPC-BE, mpv and VLC.</summary>
    public static bool CanControl(string playerId) => playerId is "mpc-hc" or "mpc-be" or "mpv" or "vlc";
}
