using Avalonia.Headless.XUnit;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Players;
using ReelCabin.Core.Settings;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public sealed class GuideViewModelTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("reelcabin-reminder-").FullName;
    private readonly ActivityHub _hub = new();
    private readonly SettingsStore _store;

    public GuideViewModelTests() => _store = new SettingsStore(SettingsPath);

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private GuideViewModel Create() => new(_store,
        new SettingsViewModel(_store, new PlayerDetector(_ => false, () => [], _hub), _hub,
            browsePlayer: () => Task.FromResult<string?>(null), openUrl: _ => { }), _hub);

    private void SetKeys(string? tmdb, string? omdb) => _store.Update(s => s with { TmdbKey = tmdb, OmdbKey = omdb });

    [AvaloniaFact]
    public void Opens_WithNoKey_AndOffersToStopReminding()
    {
        var vm = Create();

        Assert.True(vm.IsOpen);
        Assert.True(vm.CanMute);
    }

    [AvaloniaTheory]
    [InlineData("tmdb", null)]
    [InlineData(null, "omdb")]
    [InlineData("tmdb", "omdb")]
    public void StaysClosed_WithEitherKey(string? tmdb, string? omdb)
    {
        SetKeys(tmdb, omdb);

        Assert.False(Create().IsOpen);
    }

    [AvaloniaFact]
    public void SavingAKey_LeavesItOpen_ForTheSecondOne()
    {
        var vm = Create();

        SetKeys("tmdb", null);

        Assert.True(vm.IsOpen);
        Assert.False(vm.CanMute);
    }

    [AvaloniaFact]
    public void Close_LastsUntilAKeyIsSavedAndRemoved()
    {
        var vm = Create();

        vm.CloseCommand.Execute(null);
        _store.Update(s => s with { UiSizePercent = 110 }); // another setting changing brings nothing back
        Assert.False(vm.IsOpen);

        SetKeys("tmdb", null);
        Assert.False(vm.IsOpen);
        SetKeys(null, null);

        Assert.True(vm.IsOpen);
    }

    [AvaloniaFact]
    public void Close_IsForgottenByTheNextLaunch()
    {
        Create().CloseCommand.Execute(null);

        Assert.True(Create().IsOpen);
    }

    [AvaloniaFact]
    public void Mute_IsSaved_AndSurvivesAKeyComingAndGoing()
    {
        var vm = Create();

        vm.MuteCommand.Execute(null);
        SetKeys("tmdb", null);
        SetKeys(null, null);

        Assert.False(vm.IsOpen);
        Assert.False(Create().IsOpen);
        Assert.True(_store.Load().KeyReminderOff);
    }

    [AvaloniaFact]
    public void Open_ShowsIt_EvenAfterMute_WithoutBringingTheReminderBack()
    {
        var vm = Create();
        vm.MuteCommand.Execute(null);

        vm.OpenCommand.Execute(null);

        Assert.True(vm.IsOpen);
        Assert.False(vm.CanMute);
        Assert.True(_store.Load().KeyReminderOff);
    }

    [AvaloniaFact]
    public void Mute_WithALockedSettingsFile_Closes_AndSaysSo()
    {
        _store.Update(s => s with { UiSizePercent = 110 });
        var vm = Create();
        using var held = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None);

        vm.MuteCommand.Execute(null);

        Assert.False(vm.IsOpen);
        Assert.Contains(_hub.Recent, e => e.Level == ActivityLevel.Error);
    }

    [AvaloniaFact]
    public async Task KeyRemovedOffTheUiThread_OpensItOnTheUiThread()
    {
        SetKeys("tmdb", null);
        var vm = Create();
        var onUiThread = new List<bool>();
        vm.PropertyChanged += (_, _) => onUiThread.Add(Avalonia.Threading.Dispatcher.UIThread.CheckAccess());

        await Task.Run(() => SetKeys(null, null), TestContext.Current.CancellationToken);
        await Ui.WaitUntil(() => vm.IsOpen);

        Assert.All(onUiThread, Assert.True);
    }

    // ---- Pages ----

    [AvaloniaFact]
    public void OpensAtTheKeys_WithNoKey_AndAtTheOverview_WithOne()
    {
        Assert.IsType<GuideKeys>(Create().Current);

        SetKeys("abc", null);
        var guide = Create();

        Assert.IsType<GuideOverview>(guide.Current);
        Assert.True(guide.Groups[0].Entries.Single().IsSelected);
    }

    [AvaloniaFact]
    public void TheSidebar_ListsEveryPageOnce_UnderItsGroup()
    {
        var guide = Create();

        var pages = guide.Groups.SelectMany(g => g.Entries).Select(e => e.Page).ToList();
        Assert.Equal(Enum.GetValues<GuidePage>().Order(), pages.Order());
        Assert.Null(guide.Groups[0].Name);
        Assert.Equal(["Getting started", "Your library", "Matching", "Ratings", "Watching", "Sharing", "Settings"],
            guide.Groups.Skip(1).Select(g => g.Name));
    }

    [AvaloniaFact]
    public void Show_ShowsThePage_AndMarksItsEntry_WithoutOpeningTheGuide()
    {
        SetKeys("abc", null);
        var guide = Create();

        guide.ShowCommand.Execute(GuidePage.FixMatch);

        Assert.Equal("Fix a match", Assert.IsType<GuideArticle>(guide.Current).Title);
        Assert.Equal([GuidePage.FixMatch], guide.Groups.SelectMany(g => g.Entries).Where(e => e.IsSelected).Select(e => e.Page));
        Assert.False(guide.IsOpen);
    }

    [AvaloniaFact]
    public void Links_LeadWhereTheAppCanGo_AndTheRestAreLeftOut()
    {
        var guide = Create();
        var opened = new List<string>();
        guide.Connect(new Dictionary<string, Action> { [MainWindowViewModel.FoldersPage] = () => opened.Add("folders") });

        guide.ShowCommand.Execute(GuidePage.Folders);
        guide.FollowCommand.Execute(Assert.IsType<GuideArticle>(guide.Current).Link);
        guide.ShowCommand.Execute(GuidePage.Watchlist);

        Assert.Equal(["folders"], opened);
        Assert.Null(Assert.IsType<GuideArticle>(guide.Current).Link);
    }

    [AvaloniaFact]
    public void OpenSharing_OpensHowSharingWorks_ForThePort()
    {
        SetKeys("abc", null);
        var guide = Create();

        guide.OpenSharing(50123);

        Assert.True(guide.IsOpen);
        Assert.Equal(50123, Assert.IsType<GuideSharingSafety>(guide.Current).Port);
    }

    [AvaloniaFact]
    public async Task AKeyRemoved_ReopensItAtTheKeys()
    {
        SetKeys("abc", null);
        var guide = Create();
        guide.ShowCommand.Execute(GuidePage.Players);

        SetKeys(null, null);

        Assert.True(guide.IsOpen);
        Assert.IsType<GuideKeys>(guide.Current);
        await guide.PlayersLookup; // the Players page looks for players in the background
    }
}
