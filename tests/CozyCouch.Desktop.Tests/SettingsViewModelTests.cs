using Avalonia.Headless.XUnit;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Players;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace CozyCouch.Desktop.Tests;

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cozycouch-settings-").FullName;
    private readonly ActivityHub _hub = new();
    private readonly List<string> _opened = [];
    private readonly HashSet<string> _existingFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string DisplayName, string? InstallLocation)> _installed = [];
    private string? _browsed;

    private static string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SettingsStore Store => new(Path.Combine(_dir, "settings.json"));

    private PlayerDetector Detector => new(path => _existingFiles.Contains(path), () => _installed, _hub);

    private SettingsViewModel Create(SettingsStore? store = null) => new(
        store ?? Store, Detector, _hub,
        browsePlayer: () => Task.FromResult(_browsed),
        openUrl: _opened.Add);

    private static async Task LoadAsync(SettingsViewModel vm)
    {
        await vm.LoadPlayersAsync();
        Ui.Flush();
    }

    // A fake provider that is "no key" until the settings file holds one, and counts what it was asked.
    private sealed class KeyGatedProvider(Func<AppSettings> settings) : IMetadataProvider
    {
        public int Searches;

        public Task<IReadOnlyList<SearchCandidate>> SearchAsync(string title, int? year, TitleKind kind, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(settings().TmdbKey)) throw new MetadataUnavailableException(UnavailableReason.NoKey);
            Interlocked.Increment(ref Searches);
            return Task.FromResult<IReadOnlyList<SearchCandidate>>([]);
        }

        public Task<IReadOnlyList<SearchCandidate>> SearchAnyAsync(string query, CancellationToken ct) => throw new NotSupportedException();

        public Task<(int TmdbId, TitleKind Kind)?> FindByImdbIdAsync(string imdbId, CancellationToken ct) =>
            Task.FromResult<(int TmdbId, TitleKind Kind)?>(null);

        public Task<TitleDetails> GetTitleAsync(int tmdbId, TitleKind kind, CancellationToken ct) => throw new NotSupportedException();

        public Task<SeasonDetails> GetSeasonAsync(int showTmdbId, int season, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public void RatingSource_ShowsTheSavedChoice_WithoutSavingIt()
    {
        var store = Store;
        store.Save(new AppSettings { RatingSource = RatingSource.Imdb, OmdbKey = "abc" });
        var changes = 0;
        store.Changed += _ => changes++;

        var vm = Create(store);

        Assert.True(vm.ImdbRatings);
        Assert.Equal("abc", vm.OmdbKey);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void TurningOnImdbRatings_SavesWhichRatingIsShownFirst()
    {
        var store = Store;
        var vm = Create(store);
        Assert.True(vm.ShowOmdbKey); // the OMDb key is there with or without the choice

        vm.ImdbRatings = true;

        Assert.Equal(RatingSource.Imdb, store.Load().RatingSource);

        vm.ImdbRatings = false;

        Assert.Equal(RatingSource.Tmdb, store.Load().RatingSource);
    }

    [Fact]
    public void TheRatingChoice_ShowsOnlyOnceBothKeysAreSaved()
    {
        var vm = Create();
        Assert.False(vm.ShowRatingSource);

        vm.TmdbKey = "tmdb";
        vm.SaveKeyCommand.Execute(null);
        Assert.False(vm.ShowRatingSource);

        vm.OmdbKey = "omdb";
        Assert.False(vm.ShowRatingSource); // typed, not saved
        vm.SaveOmdbKeyCommand.Execute(null);
        Assert.True(vm.ShowRatingSource);

        vm.TmdbKey = "";
        vm.SaveKeyCommand.Execute(null);
        Assert.False(vm.ShowRatingSource);
    }

    [Fact]
    public void ScrollLongText_LoadsAndSaves()
    {
        var store = Store;
        var vm = Create(store);
        Assert.True(vm.ScrollLongText);

        vm.ScrollLongText = false;

        Assert.False(store.Load().ScrollLongText);
        Assert.False(Create(store).ScrollLongText);
    }

    [Fact]
    public void TheRatingSwitches_ShowWhatIsSaved()
    {
        var store = Store;
        store.Save(new AppSettings
        {
            Ratings = new RatingVisibility { Imdb = false, ContinueWatching = false, Movies = false },
        });

        var vm = Create(store);

        Assert.Equal(
            (true, false, false, true, false, true),
            (vm.TmdbRatingsOn, vm.ImdbRatingsOn, vm.ContinueWatchingRatings, vm.RecentlyAddedRatings, vm.MovieRatings, vm.ShowsRatings));
    }

    [Fact]
    public void EachRatingSwitch_SavesItsOwnChoice()
    {
        var store = Store;
        var vm = Create(store);

        vm.TmdbRatingsOn = false;
        Assert.Equal(new RatingVisibility { Tmdb = false }, store.Load().Ratings);
        vm.TmdbRatingsOn = true;

        vm.ImdbRatingsOn = false;
        Assert.Equal(new RatingVisibility { Imdb = false }, store.Load().Ratings);
        vm.ImdbRatingsOn = true;

        vm.ContinueWatchingRatings = false;
        Assert.Equal(new RatingVisibility { ContinueWatching = false }, store.Load().Ratings);
        vm.ContinueWatchingRatings = true;

        vm.RecentlyAddedRatings = false;
        Assert.Equal(new RatingVisibility { RecentlyAdded = false }, store.Load().Ratings);
        vm.RecentlyAddedRatings = true;

        vm.MovieRatings = false;
        Assert.Equal(new RatingVisibility { Movies = false }, store.Load().Ratings);
        vm.MovieRatings = true;

        vm.ShowsRatings = false;
        Assert.Equal(new RatingVisibility { Shows = false }, store.Load().Ratings);
    }

    [Fact]
    public void TheIconSwitches_LoadAndSaveTheirOwnChoice()
    {
        var store = Store;
        store.Save(new AppSettings { Ratings = new RatingVisibility { TmdbIcon = false } });
        var vm = Create(store);
        Assert.Equal((false, true), (vm.TmdbIconOn, vm.ImdbIconOn));

        vm.TmdbIconOn = true;
        vm.ImdbIconOn = false;

        Assert.Equal(new RatingVisibility { ImdbIcon = false }, store.Load().Ratings);
    }

    [Theory]
    [InlineData("t", null, true, false)]
    [InlineData(null, "o", false, true)]
    [InlineData("t", "o", true, true)]
    [InlineData(null, null, true, true)]
    public void AnIconSwitch_ShowsForEachSourceTheKeysBring(string? tmdb, string? omdb, bool tmdbSwitch, bool imdbSwitch)
    {
        var store = Store;
        store.Save(new AppSettings { TmdbKey = tmdb, OmdbKey = omdb });

        var vm = Create(store);

        Assert.Equal((tmdbSwitch, imdbSwitch), (vm.ShowTmdbIconSwitch, vm.ShowImdbIconSwitch));
    }

    [Fact]
    public void AnIconSwitch_GoesWithItsSourcesRatings()
    {
        var store = Store;
        store.Save(new AppSettings { TmdbKey = "tmdb", OmdbKey = "omdb" });
        var vm = Create(store);
        var told = new List<string?>();
        vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        vm.TmdbRatingsOn = false;
        Assert.Equal((false, true), (vm.ShowTmdbIconSwitch, vm.ShowImdbIconSwitch));
        vm.ImdbRatingsOn = false;
        Assert.Equal((false, false), (vm.ShowTmdbIconSwitch, vm.ShowImdbIconSwitch));
        Assert.Contains(nameof(vm.ShowTmdbIconSwitch), told);
        Assert.Contains(nameof(vm.ShowImdbIconSwitch), told);

        vm.OmdbKey = "";
        vm.SaveOmdbKeyCommand.Execute(null);
        Assert.Equal((true, false), (vm.ShowTmdbIconSwitch, vm.ShowImdbIconSwitch));
    }

    [Fact]
    public void TheRatingOrder_IsAChoiceOnlyWhileBothSourcesAreOn()
    {
        var store = Store;
        store.Save(new AppSettings { TmdbKey = "tmdb", OmdbKey = "omdb" });
        var vm = Create(store);
        var told = new List<string?>();
        vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Assert.True(vm.ShowRatingOrder);

        vm.ImdbRatingsOn = false;
        Assert.False(vm.ShowRatingOrder);
        Assert.Contains(nameof(vm.ShowRatingOrder), told);

        vm.ImdbRatingsOn = true;
        Assert.True(vm.ShowRatingOrder);

        vm.OmdbKey = "";
        vm.SaveOmdbKeyCommand.Execute(null);
        Assert.False(vm.ShowRatingOrder);
    }

    [AvaloniaFact]
    public async Task AFirstOmdbKey_NextToATmdbKey_OffersTheMissingImdbRatings()
    {
        var store = Store;
        store.Save(new AppSettings { TmdbKey = "tmdb" });
        var asked = new List<(string Question, string Detail)>();
        var started = new TaskCompletionSource();
        var vm = new SettingsViewModel(store, Detector, _hub, () => Task.FromResult(_browsed), _opened.Add,
            imdbOffer: new ImdbOffer(() => 300, (question, detail) =>
            {
                asked.Add((question, detail));
                return Task.FromResult(true);
            }, () => started.SetResult()));

        vm.OmdbKey = "omdb";
        vm.SaveOmdbKeyCommand.Execute(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        var (question, detail) = Assert.Single(asked);
        Assert.Equal("Fetch IMDb ratings for your library?", question);
        Assert.Equal("That's 300 requests to OMDb. They run in the background and take about 3 hours.", detail);

        vm.OmdbKey = "other";
        vm.SaveOmdbKeyCommand.Execute(null); // a changed key is no first key: nothing is asked again
        Ui.Flush();
        Assert.Single(asked);
    }

    [AvaloniaFact]
    public void AnOmdbKey_WithoutATmdbKey_AsksNothing()
    {
        var asked = 0;
        var vm = new SettingsViewModel(Store, Detector, _hub, () => Task.FromResult(_browsed), _opened.Add,
            imdbOffer: new ImdbOffer(() => 300, (_, _) => { asked++; return Task.FromResult(true); }, () => { }));

        vm.OmdbKey = "omdb";
        vm.SaveOmdbKeyCommand.Execute(null);
        Ui.Flush();

        Assert.Equal(0, asked);
    }

    [Fact]
    public void SaveOmdbKey_TrimsStoresAndReportsTheResult()
    {
        var store = Store;
        var vm = Create(store);

        vm.OmdbKey = "  abc123  ";
        vm.SaveOmdbKeyCommand.Execute(null);

        Assert.Equal("abc123", store.Load().OmdbKey);
        Assert.Equal("abc123", vm.OmdbKey);
        Assert.Equal("Saved", vm.OmdbKeyStatus);

        vm.OmdbKey = "";
        vm.SaveOmdbKeyCommand.Execute(null);

        Assert.Null(store.Load().OmdbKey);
        Assert.Equal("Key removed", vm.OmdbKeyStatus);
    }

    [Fact]
    public void EditingTheOmdbKey_ClearsItsStatus()
    {
        var vm = Create();
        vm.OmdbKey = "abc";
        vm.SaveOmdbKeyCommand.Execute(null);

        vm.OmdbKey = "abcd";

        Assert.Equal("", vm.OmdbKeyStatus);
    }

    [Fact]
    public void TheOmdbHelpLink_OpensOmdbsKeyPage()
    {
        var vm = Create();

        vm.OpenOmdbHelpCommand.Execute(null);

        Assert.Equal(["https://www.omdbapi.com/apikey.aspx"], _opened);
    }

    [Fact]
    public void TheIMDbCredit_IsShownWhileAnOmdbKeyIsSaved()
    {
        var vm = Create();
        Assert.False(vm.ShowImdbCredit);

        vm.OmdbKey = "omdb";
        vm.SaveOmdbKeyCommand.Execute(null);

        Assert.True(vm.ShowImdbCredit);
        Assert.Equal("Ratings from IMDb via OMDb.", vm.ImdbCredit);
    }

    [Fact]
    public void FollowOtherPlayers_ShowsTheSavedChoices_WithoutSavingThem()
    {
        var store = Store;
        store.Save(new AppSettings { FollowOtherPlayers = false, VlcWebPort = 9090, VlcWebPassword = "secret" });
        var changes = 0;
        store.Changed += _ => changes++;

        var vm = Create(store);

        Assert.False(vm.FollowOtherPlayers);
        Assert.Equal("9090", vm.VlcPort);
        Assert.Equal("secret", vm.VlcPassword);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Display_ShowsTheSavedSizes_WithoutSavingThem()
    {
        var store = Store;
        store.Save(new AppSettings { UiSizePercent = 130, PosterSize = PosterSize.Large, GrowWithWindow = false });
        var changes = 0;
        store.Changed += _ => changes++;

        var vm = Create(store);

        Assert.Equal(130, vm.SelectedUiSize?.Percent);
        Assert.Equal(PosterSize.Large, vm.SelectedPosterSize?.Size);
        Assert.False(vm.GrowWithWindow);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void EachDisplayChoiceAndToggle_IsSaved()
    {
        var vm = Create();

        vm.SelectedUiSize = vm.UiSizeOptions.Single(o => o.Percent == 115);
        vm.SelectedPosterSize = vm.PosterSizeOptions.Single(o => o.Size == PosterSize.Small);
        vm.GrowWithWindow = false;
        vm.FollowOtherPlayers = false;

        var saved = Store.Load();
        Assert.Equal(115, saved.UiSizePercent);
        Assert.Equal(PosterSize.Small, saved.PosterSize);
        Assert.False(saved.GrowWithWindow);
        Assert.False(saved.FollowOtherPlayers);
    }

    [Fact]
    public void SaveVlc_StoresThePortAndPassword()
    {
        var vm = Create();
        vm.VlcPort = " 9090 ";
        vm.VlcPassword = " secret ";

        vm.SaveVlcCommand.Execute(null);

        var saved = Store.Load();
        Assert.Equal(9090, saved.VlcWebPort);
        Assert.Equal("secret", saved.VlcWebPassword);
        Assert.Equal("Saved", vm.FollowStatus);
        Assert.Equal("9090", vm.VlcPort);
    }

    [Fact]
    public void SaveMpc_StoresThePort_AndLeavesVlcAlone()
    {
        var store = Store;
        store.Save(new AppSettings { VlcWebPort = 9090, VlcWebPassword = "secret" });
        var vm = Create(store);
        Assert.Equal("13579", vm.MpcPort);
        vm.MpcPort = " 13580 ";

        vm.SaveMpcCommand.Execute(null);

        var saved = Store.Load();
        Assert.Equal(13580, saved.MpcWebPort);
        Assert.Equal(9090, saved.VlcWebPort);
        Assert.Equal("secret", saved.VlcWebPassword);
        Assert.Equal("Saved", vm.FollowStatus);
    }

    [Fact]
    public void SaveVlc_EmptyPassword_ClearsIt()
    {
        var store = Store;
        store.Save(new AppSettings { VlcWebPassword = "secret" });
        var vm = Create(store);
        vm.VlcPassword = "";

        vm.SaveVlcCommand.Execute(null);

        Assert.Null(Store.Load().VlcWebPassword);
    }

    [Theory]
    [InlineData(false, "abc")]
    [InlineData(false, "0")]
    [InlineData(false, "70000")]
    [InlineData(true, "abc")]
    [InlineData(true, "0")]
    [InlineData(true, "70000")]
    [InlineData(true, "-5")]
    public void SaveFollowPort_BadPort_SavesNothingAndSaysSo(bool vlc, string port)
    {
        var vm = Create();
        if (vlc)
        {
            vm.VlcPort = port;
            vm.VlcPassword = "secret";
            vm.SaveVlcCommand.Execute(null);
        }
        else
        {
            vm.MpcPort = port;
            vm.SaveMpcCommand.Execute(null);
        }

        var saved = Store.Load();
        Assert.Equal(13579, saved.MpcWebPort);
        Assert.Equal(8080, saved.VlcWebPort);
        Assert.Null(saved.VlcWebPassword);
        Assert.Equal("The port is a number from 1 to 65535.", vm.FollowStatus);
    }

    [Fact]
    public void FollowStatus_ClearsWhileTheUserEdits()
    {
        var vm = Create();
        vm.SaveVlcCommand.Execute(null);
        Assert.Equal("Saved", vm.FollowStatus);

        vm.VlcPassword = "x";

        Assert.Equal("", vm.FollowStatus);
    }

    [AvaloniaFact]
    public async Task TmdbKey_SaveTriggersIdentification()
    {
        KeyGatedProvider? provider = null;
        using var stack = new ShellStack(services => services.AddSingleton<IMetadataProvider>(sp =>
            provider = new KeyGatedProvider(sp.GetRequiredService<SettingsStore>().Load)));
        var root = stack.MakeLibrary("Movies", "Heat (1995).mkv");
        await stack.Actions.AddAsync(root); // scans and tries to identify: no key, so it waits
        await stack.Actions.WhenIdleAsync();
        var identification = stack.Services.GetRequiredService<CozyCouch.Core.Identification.IdentificationService>();
        identification.Start(); // listens for a new key, as AppHost does
        await identification.WhenIdleAsync();
        Assert.NotNull(provider);
        Assert.Equal(0, provider.Searches);

        var vm = new SettingsViewModel(stack.Settings, Detector, stack.Hub, () => Task.FromResult<string?>(null), _ => { });
        vm.TmdbKey = "  abc123  ";
        vm.SaveKeyCommand.Execute(null);
        await identification.WhenIdleAsync();

        Assert.Equal("abc123", stack.Settings.Load().TmdbKey);
        Assert.True(provider.Searches > 0, "saving the key should have restarted identification");
    }

    [AvaloniaFact]
    public void TmdbKey_Save_KeepsOtherSettings_AndEmptyRemovesTheKey()
    {
        var store = Store;
        store.Save(new AppSettings { TmdbKey = "old", DefaultPlayerId = "vlc", FfprobePath = @"C:\tools\ffprobe.exe" });
        var vm = Create(store);
        Assert.Equal("old", vm.TmdbKey);

        vm.TmdbKey = "new";
        vm.SaveKeyCommand.Execute(null);
        var saved = store.Load();
        Assert.Equal("new", saved.TmdbKey);
        Assert.Equal("vlc", saved.DefaultPlayerId);
        Assert.Equal(@"C:\tools\ffprobe.exe", saved.FfprobePath);
        Assert.Equal("Saved", vm.KeyStatus);

        vm.TmdbKey = "   ";
        vm.SaveKeyCommand.Execute(null);
        Assert.Null(store.Load().TmdbKey);
        Assert.Equal("Key removed", vm.KeyStatus);
    }

    [AvaloniaFact]
    public void Saving_WhenTheSettingsFileCannotBeRead_SavesNothing_AndSaysSo()
    {
        var store = Store;
        store.Save(new AppSettings { TmdbKey = "old", DefaultPlayerId = "vlc" });
        var vm = Create(store);

        using (new FileStream(Path.Combine(_dir, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.Delete))
        {
            vm.TmdbKey = "new";
            vm.SaveKeyCommand.Execute(null);
        }

        Assert.Equal("Settings weren't saved because they couldn't be read. Restart CozyCouch and try again.", vm.KeyStatus);
        var entry = _hub.Recent[^1];
        Assert.Equal(ActivityLevel.Error, entry.Level);
        Assert.StartsWith("Couldn't read settings: ", entry.Message);
        Assert.Equal("Close any program that has settings.json open, then restart CozyCouch.", entry.Hint);
        Assert.Equal(new AppSettings { TmdbKey = "old", DefaultPlayerId = "vlc" }, store.Load());
    }

    [AvaloniaFact]
    public async Task PlayerPicker_ListsDetected_AndBrowse()
    {
        _existingFiles.Add(Path.Combine(ProgramFiles, "MPC-HC", "mpc-hc64.exe"));
        _existingFiles.Add(Path.Combine(ProgramFiles, "mpv", "mpv.exe"));
        var store = Store;
        var vm = Create(store);

        await LoadAsync(vm);

        Assert.Equal(["MPC-HC", "mpv"], vm.Players.Select(p => p.Name));
        Assert.Equal("MPC-HC", vm.SelectedPlayer?.Name); // the default when nothing was chosen
        Assert.Equal("Using MPC-HC", vm.InUse);
        Assert.Equal("Other program…", vm.BrowseLabel);

        // Choosing a detected player saves it.
        vm.SelectedPlayer = vm.Players[1];
        Assert.Equal("mpv", store.Load().DefaultPlayerId);
        await Ui.WaitUntil(() => vm.InUse == "Using mpv");

        // Browsing to a program makes it the custom player.
        _existingFiles.Add(@"D:\Tools\Player\fancy.exe");
        _browsed = @"D:\Tools\Player\fancy.exe";
        await vm.BrowsePlayerCommand.ExecuteAsync(null);
        await Ui.WaitUntil(() => vm.InUse == "Using fancy");

        var saved = store.Load();
        Assert.Equal(PlayerDetector.CustomId, saved.DefaultPlayerId);
        Assert.Equal(@"D:\Tools\Player\fancy.exe", saved.CustomPlayerPath);
        Assert.Null(vm.SelectedPlayer);
        Assert.Equal(@"D:\Tools\Player\fancy.exe", vm.InUseDetail);
    }

    [AvaloniaFact]
    public async Task PlayerPicker_CancelledBrowse_ChangesNothing()
    {
        _existingFiles.Add(Path.Combine(ProgramFiles, "MPC-HC", "mpc-hc64.exe"));
        var store = Store;
        var vm = Create(store);
        await LoadAsync(vm);

        _browsed = null;
        await vm.BrowsePlayerCommand.ExecuteAsync(null);

        Assert.Null(store.Load().DefaultPlayerId);
        Assert.Equal("Using MPC-HC", vm.InUse);
    }

    [AvaloniaFact]
    public async Task PlayerPicker_NoPlayerFound_SaysSo()
    {
        var vm = Create();

        await LoadAsync(vm);

        Assert.Empty(vm.Players);
        Assert.Null(vm.SelectedPlayer);
        Assert.StartsWith("No player found", vm.InUse);
    }

    [Fact]
    public void KeyGuideClose_SaysDone_OnlyWhileAKeyIsSaved()
    {
        var vm = Create();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.OmdbKey = "omdb";
        Assert.Equal("Skip for now", vm.KeyGuideCloseText); // typed is not saved

        vm.SaveOmdbKeyCommand.Execute(null);

        Assert.Equal("Done", vm.KeyGuideCloseText);
        Assert.Contains(nameof(SettingsViewModel.KeyGuideCloseText), changed);

        vm.OmdbKey = "";
        vm.SaveOmdbKeyCommand.Execute(null);

        Assert.Equal("Skip for now", vm.KeyGuideCloseText);
    }

    [AvaloniaFact]
    public void TheSetupGuideLink_OpensTheGuide_WhereThereIsOne()
    {
        var opened = 0;
        var vm = new SettingsViewModel(Store, Detector, _hub, () => Task.FromResult(_browsed), _opened.Add,
            openKeyGuide: () => opened++);

        Assert.True(vm.CanOpenKeyGuide);
        vm.OpenKeyGuideCommand.Execute(null);

        Assert.Equal(1, opened);
        Assert.False(Create().CanOpenKeyGuide);
    }

    [AvaloniaFact]
    public void SavingAKeyField_AlsoWithTheKeyUnchanged_AsksForTheKeyToBeTriedAgain()
    {
        Store.Save(new AppSettings { TmdbKey = "same", OmdbKey = "same-too" });
        var saved = 0;
        var vm = new SettingsViewModel(Store, Detector, _hub, () => Task.FromResult(_browsed), _opened.Add, keySaved: () => saved++);

        vm.SaveKeyCommand.Execute(null); // a key OMDb or TMDB rejected earlier may work now
        Assert.Equal(1, saved);

        vm.SaveOmdbKeyCommand.Execute(null);
        Assert.Equal(2, saved);
    }
}
