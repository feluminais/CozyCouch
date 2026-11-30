using System.Text.Json.Serialization;
using CozyCouch.Core.Remote;

namespace CozyCouch.Core.Settings;

public sealed record AppSettings
{
    public string? TmdbKey { get; init; }

    /// <summary>Which rating is shown first when both keys are set. With one key, that key's rating is (<see cref="LeadRating"/>).</summary>
    public RatingSource RatingSource { get; init; } = RatingSource.Tmdb;

    /// <summary>
    /// The OMDb API key. With a TMDB key as well it adds IMDb ratings; on its own, titles, posters and episodes come
    /// from OMDb too.
    /// </summary>
    public string? OmdbKey { get; init; }

    [JsonIgnore]
    public bool HasTmdbKey => !string.IsNullOrWhiteSpace(TmdbKey);

    [JsonIgnore]
    public bool HasOmdbKey => !string.IsNullOrWhiteSpace(OmdbKey);

    /// <summary>The key titles are found with: TMDB's when it is set, else OMDb's; null when neither is.</summary>
    [JsonIgnore]
    public string? TitleKey => HasTmdbKey ? TmdbKey!.Trim() : HasOmdbKey ? OmdbKey!.Trim() : null;

    /// <summary>The rating shown first: the chosen one with both keys, IMDb's with only an OMDb key, TMDB's otherwise.</summary>
    [JsonIgnore]
    public RatingSource LeadRating => HasTmdbKey && HasOmdbKey ? RatingSource
        : HasOmdbKey ? RatingSource.Imdb
        : RatingSource.Tmdb;

    /// <summary>The card that says no key is saved was told not to come back.</summary>
    public bool KeyReminderOff { get; init; }

    /// <summary>The key guide has opened by itself once.</summary>
    public bool KeyGuideShown { get; init; }

    /// <summary>Ask GitHub once a day whether a newer release exists.</summary>
    public bool CheckForUpdates { get; init; } = true;

    public string? DefaultPlayerId { get; init; }

    public string? CustomPlayerPath { get; init; }

    /// <summary>
    /// Follow an mpv, VLC or MPC-HC the viewer started without CozyCouch, when it was set up to listen (mpv's
    /// <c>input-ipc-server</c>, the web interface of the others), and record the progress of the library files it plays.
    /// </summary>
    public bool FollowOtherPlayers { get; init; } = true;

    /// <summary>The port of the web interface of the viewer's own MPC-HC or MPC-BE (their default).</summary>
    public int MpcWebPort { get; init; } = 13579;

    /// <summary>The port of the web interface of the viewer's own VLC.</summary>
    public int VlcWebPort { get; init; } = 8080;

    /// <summary>The password of the web interface of the viewer's own VLC; VLC asks for one, and without it VLC is not followed.</summary>
    public string? VlcWebPassword { get; init; }

    /// <summary>Full path to ffprobe.exe; null looks "ffprobe" up on PATH.</summary>
    public string? FfprobePath { get; init; }

    /// <summary>The size of text and controls, in percent of the default, on top of Windows' own display scaling.</summary>
    public int UiSizePercent { get; init; } = 100;

    /// <summary>The size of the poster cards in the grids and Home rows.</summary>
    public PosterSize PosterSize { get; init; } = PosterSize.Medium;

    /// <summary>Text and posters step up in a wide window (UiSizes in the desktop app); off keeps the chosen sizes at every width.</summary>
    public bool GrowWithWindow { get; init; } = true;

    public SharingSettings Sharing { get; init; } = new();

    /// <summary>Whose library this PC shows. Unset until someone chooses; a PC that already has a library then stays local.</summary>
    public AppMode Mode { get; init; }

    /// <summary>The server this PC connects to as a viewer, or null if it has never joined one.</summary>
    public StoredConnection? Connection { get; init; }
}

public sealed record SharingSettings
{
    /// <summary>Sharing came up the last time it was asked to, so startup brings it back.</summary>
    public bool On { get; init; }

    public int Port { get; init; } = 47880;

    /// <summary>The name people see; null is "&lt;Windows user&gt;'s library".</summary>
    public string? ServerName { get; init; }

    /// <summary>What reaches this PC from the internet: a host name or address, with a port if the router forwards a different one.</summary>
    public string? PublicAddress { get; init; }

    /// <summary>What reaches this PC from the home network, in the same form. Invites try it first.</summary>
    public string? HomeAddress { get; init; }

    public bool StartWithWindows { get; init; }

    /// <summary>Accept connections that arrive over a network Windows calls Public.</summary>
    public bool AllowPublicNetworks { get; init; }
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<AppMode>))]
public enum AppMode
{
    Unset,
    ThisPc,
    Server,
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RatingSource>))]
public enum RatingSource
{
    Tmdb,
    Imdb,
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PosterSize>))]
public enum PosterSize
{
    Small,
    Medium,
    Large,
}
