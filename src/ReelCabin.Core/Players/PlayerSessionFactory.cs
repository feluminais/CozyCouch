using ReelCabin.Core.Players.Kodi;
using ReelCabin.Core.Players.MediaControls;
using ReelCabin.Core.Players.MpcHc;
using ReelCabin.Core.Players.Mpv;
using ReelCabin.Core.Players.PotPlayer;
using ReelCabin.Core.Players.Vlc;

namespace ReelCabin.Core.Players;

/// <summary>Picks the session that talks to a player.</summary>
public static class PlayerSessionFactory
{
    /// <summary>
    /// A new, unstarted session for <paramref name="player"/>: MPC-HC and MPC-BE (the same slave protocol), mpv and
    /// mpv.net (the same IPC), VLC, PotPlayer, Kodi, a Microsoft Store player, or launch-only for a custom program. An MPC or a VLC that opens the
    /// file and never connects raises nothing until it closes; <c>PlaybackService</c> then says it reported no progress.
    /// </summary>
    /// <exception cref="ArgumentException">The player id is not one of mpc-hc, mpc-be, mpv, mpv.net, vlc, potplayer, kodi, media-player, movies-tv, custom.</exception>
    public static IPlayerSession Create(PlayerInfo player) => player.Id switch
    {
        "mpc-hc" or "mpc-be" => MpcHcSession.Create(player),
        "mpv" or PlayerDetector.MpvNetId => MpvSession.Create(player),
        "vlc" => VlcSession.Create(player),
        PlayerDetector.PotPlayerId => PotPlayerSession.Create(player),
        PlayerDetector.KodiId => KodiSession.Create(player),
        PlayerDetector.CustomId => LaunchOnlySession.Create(player),
        _ when StoreApp.ById(player.Id) is not null => MediaControlsSession.Create(player),
        _ => throw new ArgumentException($"Unknown player id: {player.Id}", nameof(player)),
    };

    /// <summary>
    /// <see cref="Create(PlayerInfo)"/>, with the library to look a title up in: a Microsoft Store player names a file
    /// the viewer opens in it by its title, never by its path.
    /// </summary>
    public static IPlayerSession Create(PlayerInfo player, Func<string, string?> findByTitle) =>
        StoreApp.ById(player.Id) is null ? Create(player) : MediaControlsSession.Create(player, findByTitle);

    /// <summary>
    /// Whether <see cref="Create(PlayerInfo)"/> gives this player an <see cref="IControllablePlayer"/>: every player it knows but a
    /// custom program.
    /// </summary>
    public static bool CanControl(string playerId) =>
        playerId is "mpc-hc" or "mpc-be" or "mpv" or PlayerDetector.MpvNetId or "vlc" or PlayerDetector.PotPlayerId
            or PlayerDetector.KodiId
        || StoreApp.ById(playerId) is not null;
}
