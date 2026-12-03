using ReelCabin.Core.Activity;
using ReelCabin.Core.Players.MediaControls;
using ReelCabin.Core.Settings;
using Microsoft.Win32;

namespace ReelCabin.Core.Players;

/// <summary>Finds installed media players and picks the one to play with.</summary>
public sealed class PlayerDetector
{
    public const string CustomId = "custom";
    public const string MpvNetId = "mpv.net";
    public const string PotPlayerId = "potplayer";
    public const string KodiId = "kodi";

    private const string MpcHcId = "mpc-hc";

    // Resolve runs at every Play and every title page, so each warning is one entry that leaves when it stops being true.
    private const string NoPlayerKey = "player-none";
    private const string ChosenMissingKey = "player-chosen-missing";

    private sealed record Known(string Id, string Name, string DisplayNamePrefix, string[] ExeNames);

    // Order matters: it is the "first detected" order, and MPC-HC comes first as the default.
    private static readonly Known[] Players =
    [
        new(MpcHcId, "MPC-HC", "MPC-HC", ["mpc-hc64.exe", "mpc-hc.exe"]),
        new("mpc-be", "MPC-BE", "MPC-BE", ["mpc-be64.exe", "mpc-be.exe"]),
        new("mpv", "mpv", "mpv", ["mpv.exe"]),
        new(MpvNetId, "mpv.net", "mpv.net", ["mpvnet.exe"]),
        new("vlc", "VLC", "VLC", ["vlc.exe"]),
        new(PotPlayerId, "PotPlayer", "PotPlayer", ["PotPlayerMini64.exe", "PotPlayerMini.exe"]),
        new(KodiId, "Kodi", "Kodi", ["kodi.exe"]),
    ];

    private readonly Func<string, bool> _fileExists;
    private readonly Func<IEnumerable<(string DisplayName, string? InstallLocation)>> _uninstallEntries;
    private readonly ActivityHub _hub;
    private readonly Func<StoreApp, bool> _storeAppInstalled;

    /// <param name="storeAppInstalled">Whether a Microsoft Store player is installed (default: none is).</param>
    public PlayerDetector(
        Func<string, bool> fileExists,
        Func<IEnumerable<(string DisplayName, string? InstallLocation)>> uninstallEntries,
        ActivityHub hub,
        Func<StoreApp, bool>? storeAppInstalled = null)
    {
        _fileExists = fileExists;
        _uninstallEntries = uninstallEntries;
        _hub = hub;
        _storeAppInstalled = storeAppInstalled ?? (_ => false);
    }

    /// <summary>A detector wired to the real file system, the registry's Uninstall keys and the installed store apps.</summary>
    public static PlayerDetector CreateDefault(ActivityHub hub) =>
        new(File.Exists, ReadUninstallEntries, hub, StoreAppHost.Instance.IsInstalled);

    /// <summary>
    /// Detected players, one per player id: known install paths first, then the registry, then PATH. The Microsoft
    /// Store players come last, so a player the viewer installed is the one picked by default.
    /// </summary>
    public IReadOnlyList<PlayerInfo> Detect()
    {
        var found = new List<PlayerInfo>();

        void Add(string id, string exePath)
        {
            if (found.Any(p => p.Id == id)) return;
            var known = Players.First(p => p.Id == id);
            found.Add(new PlayerInfo(id, known.Name, exePath, TracksProgress: true));
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var localPrograms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        (string Id, string Path)[] knownPaths =
        [
            (MpcHcId, Path.Combine(programFiles, "MPC-HC", "mpc-hc64.exe")),
            (MpcHcId, Path.Combine(programFilesX86, "MPC-HC", "mpc-hc.exe")),
            ("mpc-be", Path.Combine(programFiles, "MPC-BE x64", "mpc-be64.exe")),
            ("mpv", Path.Combine(programFiles, "mpv", "mpv.exe")),
            (MpvNetId, Path.Combine(programFiles, "mpv.net", "mpvnet.exe")),
            (MpvNetId, Path.Combine(localPrograms, "mpv.net", "mpvnet.exe")),
            ("vlc", Path.Combine(programFiles, "VideoLAN", "VLC", "vlc.exe")),
            (PotPlayerId, Path.Combine(programFiles, "DAUM", "PotPlayer", "PotPlayerMini64.exe")),
            (PotPlayerId, Path.Combine(programFilesX86, "DAUM", "PotPlayer", "PotPlayerMini.exe")),
            (KodiId, Path.Combine(programFiles, "Kodi", "kodi.exe")),
        ];
        foreach (var (id, path) in knownPaths)
        {
            if (_fileExists(path)) Add(id, path);
        }

        foreach (var (displayName, installLocation) in _uninstallEntries())
        {
            // The longest prefix wins: "mpv.net" also starts with "mpv".
            var known = Players
                .Where(p => displayName.StartsWith(p.DisplayNamePrefix, StringComparison.OrdinalIgnoreCase))
                .MaxBy(p => p.DisplayNamePrefix.Length);
            if (known is null || string.IsNullOrWhiteSpace(installLocation)) continue;

            foreach (var exe in known.ExeNames)
            {
                var path = Path.Combine(installLocation.Trim().Trim('"'), exe);
                if (!_fileExists(path)) continue;
                Add(known.Id, path);
                break;
            }
        }

        var onPath = FindOnPath("mpv.exe");
        if (onPath is not null) Add("mpv", onPath);

        var players = found.OrderBy(p => Array.FindIndex(Players, k => k.Id == p.Id)).ToList();
        players.AddRange(StoreApp.All.Where(_storeAppInstalled).Select(app => new PlayerInfo(app.Id, app.Name, app.ShellPath, TracksProgress: true)));
        return players;
    }

    /// <summary>Every player a file can be opened in: the detected ones, then the custom program when its path is set and exists.</summary>
    public IReadOnlyList<PlayerInfo> Installed(AppSettings settings)
    {
        var players = Detect().ToList();
        if (Custom(settings) is { } custom) players.Add(custom);
        return players;
    }

    private PlayerInfo? Custom(AppSettings settings) =>
        settings.CustomPlayerPath is { } path && !string.IsNullOrWhiteSpace(path) && _fileExists(path)
            ? new PlayerInfo(CustomId, Path.GetFileNameWithoutExtension(path), path, TracksProgress: false)
            : null;

    /// <summary>
    /// The player to play with, or null when there is none. A missing player is one entry in the activity log however
    /// often this is asked, and the entry leaves once the player is found.
    /// </summary>
    public PlayerInfo? Resolve(AppSettings settings)
    {
        if (settings.DefaultPlayerId == CustomId)
        {
            if (Custom(settings) is { } custom)
            {
                _hub.Resolve(ChosenMissingKey);
                _hub.Resolve(NoPlayerKey);
                return custom;
            }

            _hub.Log(ActivityLevel.Warning, $"Player not found: {settings.CustomPlayerPath ?? "custom player"}", "Choose another player in Settings", ChosenMissingKey);
            return null;
        }

        var detected = Detect();

        var chosen = string.IsNullOrEmpty(settings.DefaultPlayerId) ? null : detected.FirstOrDefault(p => p.Id == settings.DefaultPlayerId);
        if (chosen is null && !string.IsNullOrEmpty(settings.DefaultPlayerId))
        {
            var name = Players.FirstOrDefault(p => p.Id == settings.DefaultPlayerId)?.Name
                ?? StoreApp.ById(settings.DefaultPlayerId)?.Name
                ?? settings.DefaultPlayerId;
            _hub.Log(ActivityLevel.Warning, $"Player not found: {name}", "Choose another player in Settings", ChosenMissingKey);
        }
        else
        {
            _hub.Resolve(ChosenMissingKey);
        }

        var player = chosen ?? detected.FirstOrDefault(p => p.Id == MpcHcId) ?? detected.FirstOrDefault();
        if (player is null)
        {
            _hub.Log(ActivityLevel.Warning, "No media player found", "Install MPC-HC or choose a player in Settings", NoPlayerKey);
        }
        else
        {
            _hub.Resolve(NoPlayerKey);
        }

        return player;
    }

    private string? FindOnPath(string exeName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path)) return null;

        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim('"'), exeName);
                if (_fileExists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
                // A malformed PATH entry is skipped.
            }
        }

        return null;
    }

    private static IEnumerable<(string DisplayName, string? InstallLocation)> ReadUninstallEntries()
    {
        const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        RegistryHive[] hives = [RegistryHive.LocalMachine, RegistryHive.CurrentUser];
        RegistryView[] views = [RegistryView.Registry64, RegistryView.Registry32];

        foreach (var hive in hives)
        {
            foreach (var view in views)
            {
                foreach (var entry in ReadKey(hive, view, uninstall)) yield return entry;
            }
        }
    }

    private static List<(string DisplayName, string? InstallLocation)> ReadKey(RegistryHive hive, RegistryView view, string subKey)
    {
        var entries = new List<(string, string?)>();
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var root = baseKey.OpenSubKey(subKey);
            if (root is null) return entries;

            foreach (var name in root.GetSubKeyNames())
            {
                try
                {
                    using var app = root.OpenSubKey(name);
                    if (app?.GetValue("DisplayName") is string displayName && !string.IsNullOrWhiteSpace(displayName))
                    {
                        entries.Add((displayName, app.GetValue("InstallLocation") as string));
                    }
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
                {
                    // An unreadable entry is skipped.
                }
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // An unreadable hive or view is skipped.
        }

        return entries;
    }
}
