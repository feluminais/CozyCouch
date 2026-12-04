using Avalonia.Headless.XUnit;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Settings;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Tests;

public sealed class ListLooksTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("reelcabin-list-looks-").FullName;
    private readonly FakeLibrary _library = new();
    private readonly ActivityHub _hub = new();

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private ListViewModel List(ListKind kind, ListLooks looks) =>
        new(kind, _library, _hub, Posters.None(), new PageActions(_ => { }, _ => { }, _ => { }), looks: looks);

    [AvaloniaFact]
    public void ANewList_ShowsRows()
    {
        var list = List(ListKind.RecentlyAdded, new ListLooks(new SettingsStore(SettingsPath)));

        Assert.Equal(ListLook.List, list.Look);
        Assert.True(list.ShowRows);
        Assert.False(list.ShowTiles);
    }

    [AvaloniaFact]
    public void Tiles_AreKeptInSettings_ForThatListOnly()
    {
        var list = List(ListKind.ContinueWatching, new ListLooks(new SettingsStore(SettingsPath)));

        list.ShowAsTilesCommand.Execute(null);

        Assert.True(list.ShowTiles);
        var saved = new SettingsStore(SettingsPath).Load();
        Assert.Equal(ListLook.Tiles, saved.ContinueWatchingLook);
        Assert.Equal(ListLook.List, saved.RecentlyAddedLook);

        var looks = new ListLooks(new SettingsStore(SettingsPath));
        Assert.True(List(ListKind.ContinueWatching, looks).ShowTiles);
        Assert.True(List(ListKind.RecentlyAdded, looks).ShowRows);
    }

    [AvaloniaFact]
    public void BackToList_IsKeptToo()
    {
        var looks = new ListLooks(new SettingsStore(SettingsPath));
        var list = List(ListKind.RecentlyAdded, looks);
        list.ShowAsTilesCommand.Execute(null);

        list.ShowAsListCommand.Execute(null);

        Assert.Equal(ListLook.List, new SettingsStore(SettingsPath).Load().RecentlyAddedLook);
        Assert.True(List(ListKind.RecentlyAdded, looks).ShowRows);
    }

    [AvaloniaFact]
    public void WithoutAStore_TheChoiceLastsForTheRun()
    {
        var looks = new ListLooks();
        List(ListKind.RecentlyAdded, looks).ShowAsTilesCommand.Execute(null);

        Assert.True(List(ListKind.RecentlyAdded, looks).ShowTiles);
    }
}
