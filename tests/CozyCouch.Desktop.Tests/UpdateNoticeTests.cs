using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Players;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Tests.Support;
using CozyCouch.Desktop.ViewModels;
using CozyCouch.Desktop.Views;

namespace CozyCouch.Desktop.Tests;

public sealed class UpdateNoticeTests : IDisposable
{
    private static readonly AvailableUpdate Newer = new("0.3.0", "https://github.com/feluminais/CozyCouch/releases/tag/v0.3.0");

    private readonly string _dir = Directory.CreateTempSubdirectory("cozycouch-notice-").FullName;
    private readonly ActivityHub _hub = new();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [AvaloniaFact]
    public void TheStatusBar_NamesTheNewVersion_AndOpensItsPage()
    {
        var opened = new List<string>();
        var bar = new StatusBarViewModel(_hub, opened.Add);
        Assert.Null(bar.UpdateNotice);

        _hub.SetUpdate(Newer);
        Ui.Flush();

        Assert.Equal("New version 0.3.0", bar.UpdateNotice);
        bar.OpenUpdateCommand.Execute(null);
        Assert.Equal([Newer.Url], opened);

        _hub.SetUpdate(null);
        Ui.Flush();
        Assert.Null(bar.UpdateNotice);
    }

    [AvaloniaFact]
    public void ABrowserThatWontOpen_IsLogged_WithTheAddress()
    {
        _hub.SetUpdate(Newer);
        var bar = new StatusBarViewModel(_hub, _ => throw new InvalidOperationException("no browser"));

        bar.OpenUpdateCommand.Execute(null);

        Assert.Contains(_hub.Recent, e => e.Hint is { } hint && hint.Contains(Newer.Url, StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task TheMainWindow_ShowsTheNoticeOnlyWhileThereIsOne()
    {
        await using var stack = new Shell();
        var window = new MainWindow { DataContext = stack.Model };
        window.Show();
        Ui.Flush();
        var segment = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "UpdateSegment");
        Assert.False(segment.IsEffectivelyVisible);

        stack.Stack.Hub.SetUpdate(Newer);
        Ui.Flush();

        Assert.True(segment.IsEffectivelyVisible);
        window.Close();
    }

    [Fact]
    public void TheSwitch_IsOnUntilTurnedOff()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var vm = new SettingsViewModel(store, new PlayerDetector(_ => false, () => [], _hub), _hub,
            () => Task.FromResult<string?>(null), _ => { });
        Assert.True(vm.CheckForUpdates);

        vm.CheckForUpdates = false;

        Assert.False(store.Load().CheckForUpdates);
    }

    private sealed class Shell : IAsyncDisposable
    {
        public ShellStack Stack { get; } = new();

        public MainWindowViewModel Model => (MainWindowViewModel)Stack.Services.GetService(typeof(MainWindowViewModel))!;

        public ValueTask DisposeAsync()
        {
            Stack.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
