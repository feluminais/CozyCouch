using Avalonia.Headless.XUnit;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Tests;

public sealed class KeyReminderViewModelTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cozycouch-reminder-").FullName;
    private readonly ActivityHub _hub = new();
    private readonly SettingsStore _store;
    private int _guides;

    public KeyReminderViewModelTests() => _store = new SettingsStore(SettingsPath);

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private KeyReminderViewModel Create() => new(_store, () =>
    {
        _guides++;
        return Task.CompletedTask;
    }, _hub);

    private void SetKeys(string? tmdb, string? omdb) => _store.Update(s => s with { TmdbKey = tmdb, OmdbKey = omdb });

    [AvaloniaFact]
    public void CardShows_WithNoKey()
    {
        Assert.True(Create().IsCardShown);
    }

    [AvaloniaTheory]
    [InlineData("tmdb", null)]
    [InlineData(null, "omdb")]
    [InlineData("tmdb", "omdb")]
    public void CardHidden_WithEitherKey(string? tmdb, string? omdb)
    {
        SetKeys(tmdb, omdb);

        Assert.False(Create().IsCardShown);
    }

    [AvaloniaFact]
    public void Close_HidesUntilAKeyIsSavedAndRemoved()
    {
        var vm = Create();

        vm.CloseCommand.Execute(null);
        _store.Update(s => s with { UiSizePercent = 110 }); // another setting changing brings nothing back
        Assert.False(vm.IsCardShown);

        SetKeys("tmdb", null);
        Assert.False(vm.IsCardShown);
        SetKeys(null, null);

        Assert.True(vm.IsCardShown);
    }

    [AvaloniaFact]
    public void Close_IsForgottenByTheNextLaunch()
    {
        Create().CloseCommand.Execute(null);

        Assert.True(Create().IsCardShown);
    }

    [AvaloniaFact]
    public void Mute_IsSaved_AndSurvivesAKeyComingAndGoing()
    {
        var vm = Create();

        vm.MuteCommand.Execute(null);
        SetKeys("tmdb", null);
        SetKeys(null, null);

        Assert.False(vm.IsCardShown);
        Assert.False(Create().IsCardShown);
        Assert.True(_store.Load().KeyReminderOff);
    }

    [AvaloniaFact]
    public void Mute_WithALockedSettingsFile_HidesTheCard_AndSaysSo()
    {
        _store.Update(s => s with { UiSizePercent = 110 });
        var vm = Create();
        using var held = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None);

        vm.MuteCommand.Execute(null);

        Assert.False(vm.IsCardShown);
        Assert.Contains(_hub.Recent, e => e.Level == ActivityLevel.Error);
    }

    [AvaloniaFact]
    public async Task FirstLaunch_OpensTheGuideOnce()
    {
        await Create().OpenOnFirstLaunchAsync();
        await Create().OpenOnFirstLaunchAsync();

        Assert.Equal(1, _guides);
        Assert.True(_store.Load().KeyGuideShown);
    }

    [AvaloniaFact]
    public async Task FirstLaunch_WithAKey_OpensNothing()
    {
        SetKeys(null, "omdb");

        await Create().OpenOnFirstLaunchAsync();

        Assert.Equal(0, _guides);
    }

    [AvaloniaFact]
    public async Task SetUp_OpensTheGuide_EveryTime()
    {
        var vm = Create();

        await vm.SetUpCommand.ExecuteAsync(null);
        await vm.SetUpCommand.ExecuteAsync(null);

        Assert.Equal(2, _guides);
    }

    [AvaloniaFact]
    public async Task KeySavedOffTheUiThread_HidesTheCard()
    {
        var vm = Create();
        var onUiThread = new List<bool>();
        vm.PropertyChanged += (_, _) => onUiThread.Add(Avalonia.Threading.Dispatcher.UIThread.CheckAccess());

        await Task.Run(() => SetKeys("tmdb", null), TestContext.Current.CancellationToken);
        await Ui.WaitUntil(() => !vm.IsCardShown);

        Assert.All(onUiThread, Assert.True);
    }
}
