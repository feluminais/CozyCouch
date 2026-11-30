using Avalonia.Headless.XUnit;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Players;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Tests;

public sealed class KeyGuideViewModelTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cozycouch-reminder-").FullName;
    private readonly ActivityHub _hub = new();
    private readonly SettingsStore _store;

    public KeyGuideViewModelTests() => _store = new SettingsStore(SettingsPath);

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private KeyGuideViewModel Create() => new(_store,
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
}
