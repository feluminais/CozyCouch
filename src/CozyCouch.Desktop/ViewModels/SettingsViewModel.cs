using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Playback;
using CozyCouch.Core.Players;
using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// Settings: the TMDB key, the player, and About with the TMDB attribution. Saving the key writes settings.json;
/// <see cref="SettingsStore.Changed"/> is what restarts identification. The key is never logged or put in a message.
/// A viewer has no key to enter and no outside players to follow, and gets an account section instead. A PC on its own
/// library gets the way to a server.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    public const string HelpUrl = "https://www.themoviedb.org/settings/api";
    public const string TmdbSignUpUrl = "https://www.themoviedb.org/signup";
    public const string OmdbHelpUrl = "https://www.omdbapi.com/apikey.aspx";
    public const string Attribution = "This product uses the TMDB API but is not endorsed or certified by TMDB.";

    private readonly SettingsStore _settings;
    private readonly PlayerDetector _detector;
    private readonly ActivityHub _hub;
    private readonly Func<Task<string?>> _browsePlayer;
    private readonly Action<string> _openUrl;
    private readonly Func<Task<string?>>? _connectToServer;
    private readonly BackgroundQuery _query;
    private readonly ImdbOffer? _imdbOffer;

    // Told of every save of a key field, also one that left the key as it was: a rejected key is then tried again.
    private readonly Action? _keySaved;
    private readonly Action? _openKeyGuide;
    private const string UnreadableMessage = "Settings weren't saved because they couldn't be read. Restart CozyCouch and try again.";

    private bool _applying;
    private bool _readFailed;

    public SettingsViewModel(
        SettingsStore settings,
        PlayerDetector detector,
        ActivityHub hub,
        Func<Task<string?>> browsePlayer,
        Action<string> openUrl,
        AppCapabilities? capabilities = null,
        AccountViewModel? account = null,
        Func<Task<string?>>? connectToServer = null,
        ImdbOffer? imdbOffer = null,
        Action? openKeyGuide = null,
        EditedRatingsViewModel? editedRatings = null,
        Action? keySaved = null)
        : base("Settings")
    {
        _keySaved = keySaved;
        _imdbOffer = imdbOffer;
        _openKeyGuide = openKeyGuide;
        _settings = settings;
        _detector = detector;
        _hub = hub;
        _browsePlayer = browsePlayer;
        _openUrl = openUrl;
        _connectToServer = connectToServer;
        ShowsOwnerParts = (capabilities ?? AppCapabilities.Local).Connection is null;
        Account = account;
        EditedRatings = editedRatings;
        _query = new BackgroundQuery(hub, "the players");
        var saved = settings.Load();
        TmdbKey = saved.TmdbKey ?? "";
        OmdbKey = saved.OmdbKey ?? "";
        _savedKeys = (saved.HasTmdbKey, saved.HasOmdbKey);
        _applying = true; // showing the saved choices must not save them again
        try
        {
            ImdbRatings = saved.RatingSource == RatingSource.Imdb;
            TmdbRatingsOn = saved.Ratings.Tmdb;
            ImdbRatingsOn = saved.Ratings.Imdb;
            ContinueWatchingRatings = saved.Ratings.ContinueWatching;
            RecentlyAddedRatings = saved.Ratings.RecentlyAdded;
            MovieRatings = saved.Ratings.Movies;
            ShowsRatings = saved.Ratings.Shows;
            TmdbIconOn = saved.Ratings.TmdbIcon;
            ImdbIconOn = saved.Ratings.ImdbIcon;
            FollowOtherPlayers = saved.FollowOtherPlayers;
            MpcPort = saved.MpcWebPort.ToString(CultureInfo.InvariantCulture);
            VlcPort = saved.VlcWebPort.ToString(CultureInfo.InvariantCulture);
            VlcPassword = saved.VlcWebPassword ?? "";
            SelectedUiSize = UiSizeOptions.FirstOrDefault(o => o.Percent == saved.UiSizePercent)
                ?? UiSizeOptions.First(o => o.Percent == 100);
            SelectedPosterSize = PosterSizeOptions.First(o => o.Size == saved.PosterSize);
            GrowWithWindow = saved.GrowWithWindow;
            ScrollLongText = saved.ScrollLongText;
            CheckForUpdates = saved.CheckForUpdates;
        }
        finally
        {
            _applying = false;
        }
    }

    private bool ShowsOwnerParts { get; }

    public EditedRatingsViewModel? EditedRatings { get; }

    public bool HasEditedRatings => EditedRatings is not null;

    /// <summary>The page shows the list of edited ratings in place of the settings.</summary>
    [ObservableProperty]
    public partial bool ShowsEditedRatings { get; set; }

    [RelayCommand]
    private void ShowGeneral() => ShowsEditedRatings = false;

    [RelayCommand]
    private void ShowEditedRatings() => ShowsEditedRatings = HasEditedRatings;

    partial void OnShowsEditedRatingsChanged(bool value)
    {
        if (value && EditedRatings is { } ratings) _ = ratings.LoadAsync();
    }

    // ---- Account and server ----

    /// <summary>A viewer's account section; null on a PC that shows its own library.</summary>
    public AccountViewModel? Account { get; }

    public bool ShowAccount => Account is not null;

    public bool CanConnectToServer => _connectToServer is not null;

    /// <summary>Why the switch to a server didn't happen; null when it went ahead.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConnectMessage))]
    public partial string? ConnectMessage { get; private set; }

    public bool HasConnectMessage => ConnectMessage is not null;

    [RelayCommand]
    private async Task ConnectToServerAsync()
    {
        if (_connectToServer is { } connect) ConnectMessage = await connect();
    }

    // ---- TMDB key ----

    /// <summary>TMDB answers a viewer through the owner's key.</summary>
    public bool ShowTmdbKey => ShowsOwnerParts;

    [ObservableProperty]
    public partial string TmdbKey { get; set; } = "";

    /// <summary>The key is shown as dots until this is on.</summary>
    [ObservableProperty]
    public partial bool ShowKey { get; set; }

    /// <summary>"Saved", "Key removed" or why saving failed; empty while the user edits.</summary>
    [ObservableProperty]
    public partial string KeyStatus { get; private set; } = "";

    public string HelpLinkText => "Get a free key";

    public string HelpLinkUrl => HelpUrl;

    partial void OnTmdbKeyChanged(string value) => KeyStatus = "";

    [RelayCommand]
    private void SaveKey()
    {
        var key = TmdbKey.Trim();
        var saved = Update(s => s with { TmdbKey = key.Length == 0 ? null : key });

        TmdbKey = key;
        KeyStatus = KeyStatusAfter(key, saved);
        ReadSavedKeys();
        if (saved) _keySaved?.Invoke();
    }

    [RelayCommand]
    private void OpenHelpLink() => OpenInBrowser(HelpUrl);

    [RelayCommand]
    private void OpenTmdbSignUp() => OpenInBrowser(TmdbSignUpUrl);

    // ---- Key guide ----

    public bool CanOpenKeyGuide => ShowsOwnerParts && _openKeyGuide is not null;

    /// <summary>The guide's closing button: skipping while no key is saved, done once one is.</summary>
    public string KeyGuideCloseText => _savedKeys is (false, false) ? "Skip for now" : "Done";

    [RelayCommand]
    private void OpenKeyGuide() => _openKeyGuide?.Invoke();

    private string KeyStatusAfter(string key, bool saved) => _readFailed ? UnreadableMessage
        : !saved ? "Couldn't save the key. See the activity panel."
        : key.Length == 0 ? "Key removed"
        : "Saved";

    private void OpenInBrowser(string url)
    {
        try
        {
            _openUrl(url);
        }
        catch (Exception e)
        {
            _hub.Log(ActivityLevel.Warning, $"Couldn't open the browser: {e.Message}", $"Open {url} yourself.");
        }
    }

    // ---- Ratings ----

    // Whether a TMDB and an OMDb key are saved; what was typed and not saved yet doesn't count.
    private (bool Tmdb, bool Omdb) _savedKeys;

    /// <summary>
    /// The sources are a choice only with both keys, which one shows first included; with one, that key's rating is
    /// shown. A viewer sees the owner's choice.
    /// </summary>
    public bool ShowRatingSource => ShowsOwnerParts && _savedKeys is (true, true);

    /// <summary>IMDb's rating is shown first, where a title has one, instead of TMDB's.</summary>
    [ObservableProperty]
    public partial bool ImdbRatings { get; set; }

    partial void OnImdbRatingsChanged(bool value)
    {
        if (!_applying) Update(s => s with { RatingSource = value ? RatingSource.Imdb : RatingSource.Tmdb });
    }

    // ---- Which ratings are shown ----

    /// <summary>The order matters only while both sources are shown.</summary>
    public bool ShowRatingOrder => ShowRatingSource && TmdbRatingsOn && ImdbRatingsOn;

    public string RatingPlacesTitle => "Show ratings in";

    /// <summary>An icon is a choice while its source's ratings can show: with one key, that key's source.</summary>
    public bool ShowTmdbIconSwitch => !ShowsOwnerParts || (_savedKeys is (true, true) ? TmdbRatingsOn : _savedKeys is not (false, true));

    public bool ShowImdbIconSwitch => !ShowsOwnerParts || (_savedKeys is (true, true) ? ImdbRatingsOn : _savedKeys is not (true, false));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRatingOrder), nameof(ShowTmdbIconSwitch))]
    public partial bool TmdbRatingsOn { get; set; }

    partial void OnTmdbRatingsOnChanged(bool value) => SaveRatings(r => r with { Tmdb = value });

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRatingOrder), nameof(ShowImdbIconSwitch))]
    public partial bool ImdbRatingsOn { get; set; }

    partial void OnImdbRatingsOnChanged(bool value) => SaveRatings(r => r with { Imdb = value });

    [ObservableProperty]
    public partial bool ContinueWatchingRatings { get; set; }

    partial void OnContinueWatchingRatingsChanged(bool value) => SaveRatings(r => r with { ContinueWatching = value });

    [ObservableProperty]
    public partial bool RecentlyAddedRatings { get; set; }

    partial void OnRecentlyAddedRatingsChanged(bool value) => SaveRatings(r => r with { RecentlyAdded = value });

    [ObservableProperty]
    public partial bool MovieRatings { get; set; }

    partial void OnMovieRatingsChanged(bool value) => SaveRatings(r => r with { Movies = value });

    [ObservableProperty]
    public partial bool ShowsRatings { get; set; }

    partial void OnShowsRatingsChanged(bool value) => SaveRatings(r => r with { Shows = value });

    [ObservableProperty]
    public partial bool TmdbIconOn { get; set; }

    partial void OnTmdbIconOnChanged(bool value) => SaveRatings(r => r with { TmdbIcon = value });

    [ObservableProperty]
    public partial bool ImdbIconOn { get; set; }

    partial void OnImdbIconOnChanged(bool value) => SaveRatings(r => r with { ImdbIcon = value });

    private void SaveRatings(Func<RatingVisibility, RatingVisibility> change)
    {
        if (!_applying) Update(s => s with { Ratings = change(s.Ratings) });
    }

    /// <summary>OMDb answers a viewer through the owner's key.</summary>
    public bool ShowOmdbKey => ShowsOwnerParts;

    [ObservableProperty]
    public partial string OmdbKey { get; set; } = "";

    /// <summary>"Saved", "Key removed" or why saving failed; empty while the user edits.</summary>
    [ObservableProperty]
    public partial string OmdbKeyStatus { get; private set; } = "";

    public string OmdbHelpLinkText => "Get a free key";

    partial void OnOmdbKeyChanged(string value) => OmdbKeyStatus = "";

    [RelayCommand]
    private void SaveOmdbKey()
    {
        var key = OmdbKey.Trim();
        var hadKey = _savedKeys.Omdb;
        var saved = Update(s => s with { OmdbKey = key.Length == 0 ? null : key });

        OmdbKey = key;
        OmdbKeyStatus = KeyStatusAfter(key, saved);
        ReadSavedKeys();
        if (saved) _keySaved?.Invoke();
        if (saved && !hadKey && _savedKeys is (true, true)) _ = OfferImdbRatingsAsync();
    }

    private void ReadSavedKeys()
    {
        try
        {
            var current = _settings.Load();
            _savedKeys = (current.HasTmdbKey, current.HasOmdbKey);
        }
        catch (SettingsUnreadableException)
        {
            return; // Update said so already
        }

        OnPropertyChanged(nameof(ShowRatingSource));
        OnPropertyChanged(nameof(ShowRatingOrder));
        OnPropertyChanged(nameof(ShowTmdbIconSwitch));
        OnPropertyChanged(nameof(ShowImdbIconSwitch));
        OnPropertyChanged(nameof(ShowImdbCredit));
        OnPropertyChanged(nameof(KeyGuideCloseText));
    }

    // A first OMDb key next to a TMDB key: the titles already stored have no IMDb rating, and fetching them all costs a
    // request each. Saying yes starts that now; otherwise it starts after the next identification run.
    private async Task OfferImdbRatingsAsync()
    {
        if (_imdbOffer is not { } offer) return;

        try
        {
            var pending = await Task.Run(offer.Pending);
            if (pending == 0) return;

            var requests = pending == 1 ? "1 request" : $"{pending.ToString("N0", CultureInfo.InvariantCulture)} requests";
            if (await offer.Ask("Fetch IMDb ratings for your library?",
                    $"That's {requests} to OMDb. They run in the background and take {Duration(ImdbBackfill.Estimate(pending))}."))
            {
                offer.Start();
            }
        }
        catch (Exception e)
        {
            _hub.Log(ActivityLevel.Error, $"Couldn't fetch IMDb ratings: {e.Message}");
        }
    }

    private static string Duration(TimeSpan time) =>
        time.TotalHours < 24
            ? time.TotalHours <= 1 ? "up to an hour" : $"about {time.TotalHours.ToString("0", CultureInfo.InvariantCulture)} hours"
            : $"about {time.TotalDays.ToString("0", CultureInfo.InvariantCulture)} days";

    [RelayCommand]
    private void OpenOmdbHelp() => OpenInBrowser(OmdbHelpUrl);

    public bool ShowImdbCredit => _savedKeys.Omdb;

    public string ImdbCredit => "Ratings from IMDb via OMDb.";

    // ---- Player ----

    public string BrowseLabel => "Other program…";

    /// <summary>The players found on this PC, MPC-HC first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PlayerInfo> Players { get; private set; } = [];

    /// <summary>The detected player in use; null when a program from the browse dialog is, or none was found.</summary>
    [ObservableProperty]
    public partial PlayerInfo? SelectedPlayer { get; set; }

    /// <summary>"Using MPC-HC", or why there is no player.</summary>
    [ObservableProperty]
    public partial string InUse { get; private set; } = "";

    /// <summary>The path of the player in use.</summary>
    [ObservableProperty]
    public partial string InUseDetail { get; private set; } = "";

    partial void OnSelectedPlayerChanged(PlayerInfo? value)
    {
        if (_applying || value is null) return;

        if (Update(s => s with { DefaultPlayerId = value.Id })) _ = LoadPlayersAsync();
    }

    [RelayCommand]
    private async Task BrowsePlayerAsync()
    {
        string? path;
        try
        {
            path = await _browsePlayer();
        }
        catch (Exception e)
        {
            _hub.Log(ActivityLevel.Warning, $"Couldn't open the file picker: {e.Message}");
            return;
        }

        if (string.IsNullOrWhiteSpace(path)) return;

        if (Update(s => s with { DefaultPlayerId = PlayerDetector.CustomId, CustomPlayerPath = path })) await LoadPlayersAsync();
    }

    /// <summary>
    /// Finds the players and which one is in use. Not part of <see cref="PageViewModel.RefreshAsync"/>: that runs on
    /// every library change, and working out the player in use logs a warning while there is none.
    /// </summary>
    public Task LoadPlayersAsync() => _query.RunAsync(ReadPlayers, data =>
    {
        _applying = true; // showing the saved choice must not save it again
        try
        {
            Players = data.Detected;
            SelectedPlayer = data.InUse is { Id: not PlayerDetector.CustomId } chosen
                ? data.Detected.FirstOrDefault(p => p.Id == chosen.Id)
                : null;
            InUse = data.InUse is null ? "No player found. Install MPC-HC, or choose a program." : $"Using {data.InUse.Name}";
            InUseDetail = data.InUse?.ExePath ?? "";
        }
        finally
        {
            _applying = false;
        }
    });

    public override void Opened()
    {
        _ = LoadPlayersAsync(); // a player may have been installed since
        if (ShowsEditedRatings && EditedRatings is { } ratings) _ = ratings.LoadAsync();
    }

    public override void Closed() => EditedRatings?.Stop();

    // Thread pool: detection reads the registry and probes install folders, which can be slow.
    private PlayersData ReadPlayers() => new(_detector.Detect(), _detector.Resolve(_settings.Load()));

    private sealed record PlayersData(IReadOnlyList<PlayerInfo> Detected, PlayerInfo? InUse);

    // ---- Players opened outside the app ----

    /// <summary>Following a player needs a library file on this PC.</summary>
    public bool ShowOtherPlayers => ShowsOwnerParts;

    public string FollowTitle => "Other players";

    public string FollowLabel => "Follow players I open myself";

    public string MpvHint => "mpv: add this line to mpv.conf, then restart mpv.";

    public string MpvLine => @"input-ipc-server=\\.\pipe\" + PlayerWatcher.MpvPipeName;

    public string MpcHint => "MPC-HC and MPC-BE: enable Options › Player › Web interface, then enter its port.";

    public string VlcHint => "VLC: in all settings, enable Interface › Main interfaces › Web and set a Lua password. Enter the port and password here.";

    [ObservableProperty]
    public partial bool FollowOtherPlayers { get; set; }

    [ObservableProperty]
    public partial string MpcPort { get; set; } = "";

    [ObservableProperty]
    public partial string VlcPort { get; set; } = "";

    [ObservableProperty]
    public partial string VlcPassword { get; set; } = "";

    /// <summary>"Saved", or why the VLC port or password was not saved; empty while the user edits.</summary>
    [ObservableProperty]
    public partial string FollowStatus { get; private set; } = "";

    partial void OnFollowOtherPlayersChanged(bool value)
    {
        if (!_applying) Update(s => s with { FollowOtherPlayers = value });
    }

    partial void OnMpcPortChanged(string value) => FollowStatus = "";

    partial void OnVlcPortChanged(string value) => FollowStatus = "";

    partial void OnVlcPasswordChanged(string value) => FollowStatus = "";

    [RelayCommand]
    private void SaveMpc()
    {
        if (!TryReadPort(MpcPort, out var port)) return;

        var saved = Update(s => s with { MpcWebPort = port });
        MpcPort = port.ToString(CultureInfo.InvariantCulture);
        FollowStatus = SaveStatus(saved);
    }

    private bool TryReadPort(string text, out int port)
    {
        if (PortNumber.TryRead(text, out port)) return true;

        FollowStatus = PortNumber.Problem;
        return false;
    }

    private string SaveStatus(bool saved) => _readFailed ? UnreadableMessage : saved ? "Saved" : "Couldn't save. See the activity panel.";

    [RelayCommand]
    private void SaveVlc()
    {
        if (!TryReadPort(VlcPort, out var port)) return;

        var password = VlcPassword.Trim();
        var saved = Update(s => s with { VlcWebPort = port, VlcWebPassword = password.Length == 0 ? null : password });
        VlcPort = port.ToString(CultureInfo.InvariantCulture);
        VlcPassword = password;
        FollowStatus = SaveStatus(saved);
    }

    // ---- Display ----

    public string DisplayTitle => "Display";

    public string GrowLabel => "Grow with window";

    public string GrowHint => "Text and posters get bigger when the window is wide.";

    /// <summary>The size of text and controls. Saving it resizes the app at once (Sizing.UiSizeController).</summary>
    public IReadOnlyList<UiSizeOption> UiSizeOptions { get; } =
        Sizing.UiSizes.UiSizeChoices.Select(p => new UiSizeOption(p, $"{p}%")).ToList();

    public IReadOnlyList<PosterSizeOption> PosterSizeOptions { get; } =
    [
        new(PosterSize.Small, "Small"),
        new(PosterSize.Medium, "Medium"),
        new(PosterSize.Large, "Large"),
    ];

    [ObservableProperty]
    public partial UiSizeOption? SelectedUiSize { get; set; }

    [ObservableProperty]
    public partial PosterSizeOption? SelectedPosterSize { get; set; }

    [ObservableProperty]
    public partial bool GrowWithWindow { get; set; }

    partial void OnSelectedUiSizeChanged(UiSizeOption? value)
    {
        if (!_applying && value is not null) Update(s => s with { UiSizePercent = value.Percent });
    }

    partial void OnSelectedPosterSizeChanged(PosterSizeOption? value)
    {
        if (!_applying && value is not null) Update(s => s with { PosterSize = value.Size });
    }

    public string ScrollLabel => "Scroll long text";

    [ObservableProperty]
    public partial bool ScrollLongText { get; set; }

    partial void OnScrollLongTextChanged(bool value)
    {
        if (!_applying) Update(s => s with { ScrollLongText = value });
    }

    partial void OnGrowWithWindowChanged(bool value)
    {
        if (!_applying) Update(s => s with { GrowWithWindow = value });
    }

    // ---- About ----

    public string AppName => "CozyCouch";

    public string Version { get; } = $"Version {AppVersion.Running}";

    /// <summary>Stands in for the TMDB logo.</summary>
    public string TmdbMark => "TMDB";

    public string TmdbAttribution => Attribution;

    /// <summary>Ask GitHub once a day whether a newer release exists.</summary>
    [ObservableProperty]
    public partial bool CheckForUpdates { get; set; }

    partial void OnCheckForUpdatesChanged(bool value)
    {
        if (!_applying) Update(s => s with { CheckForUpdates = value });
    }

    // ---- Saving ----

    // Reads the file again, so a change made elsewhere is kept. False when the file can't be read (then nothing is
    // written: saving defaults over it would lose the key) or can't be written.
    private bool Update(Func<AppSettings, AppSettings> change)
    {
        _readFailed = false;
        try
        {
            _settings.Update(change);
            return true;
        }
        catch (SettingsUnreadableException e)
        {
            _readFailed = true;
            _hub.Log(ActivityLevel.Error, $"Couldn't read settings: {e.Message}", "Close any program that has settings.json open, then restart CozyCouch.");
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _hub.Log(ActivityLevel.Error, $"Couldn't save settings: {e.Message}", "Make sure you can write to the CozyCouch data folder.");
            return false;
        }
    }
}

/// <summary>What saving a first OMDb key next to a TMDB key offers: IMDb ratings for the titles stored without one.</summary>
/// <param name="Pending">How many OMDb requests that takes.</param>
/// <param name="Ask">Asks a question with an explanation under it; true to go ahead.</param>
/// <param name="Start">Starts fetching in the background.</param>
public sealed record ImdbOffer(Func<int> Pending, Func<string, string, Task<bool>> Ask, Action Start);

public sealed record UiSizeOption(int Percent, string Label);

public sealed record PosterSizeOption(PosterSize Size, string Label);
