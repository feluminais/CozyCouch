using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Metadata.Tmdb;
using CozyCouch.Core.Party;
using CozyCouch.Core.Playback;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace CozyCouch.Desktop.Tests;

public sealed class CompositionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cozycouch-composition-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private DataPaths Paths => new(Path.Combine(_dir, "library.db"), Path.Combine(_dir, "settings.json"), Path.Combine(_dir, "images"));

    [Fact]
    public async Task Composition_ResolvesTheShell_WithoutStartingAnything()
    {
        var services = Composition.Build(Paths);
        await using var _ = services;

        Assert.NotNull(services.GetRequiredService<MainWindowViewModel>());
        Assert.NotNull(services.GetRequiredService<AppHost>());
        Assert.NotNull(services.GetRequiredService<MainWindowViewModel>().Guide);
        Assert.NotNull(services.GetRequiredService<CozyCouch.Core.Updates.UpdateChecker>());
        Assert.True(services.GetRequiredService<SettingsViewModel>().CanOpenKeyGuide);
        Assert.True(services.GetRequiredService<ISearchService>().CanRefresh); // or the Refresh button never shows
        Assert.NotNull(services.GetRequiredService<IPlaybackService>());

        // Everyone reads through one cache, which has the one TMDB client behind it, so request pacing holds app-wide.
        Assert.Same(services.GetRequiredService<MetadataCache>(), services.GetRequiredService<IMetadataProvider>());
        Assert.Same(services.GetRequiredService<TmdbClient>(), services.GetRequiredService<TmdbClient>());
        Assert.Same(services.GetRequiredService<LocalLibrary>(), services.GetRequiredService<ILibrary>());

        // Building and resolving opens nothing: the database is created by AppHost.Start, in the background.
        Assert.False(File.Exists(Paths.Database));
    }

    [Fact]
    public async Task Composition_WatchTogether_GoesThroughThisPcsOwnRooms()
    {
        var services = Composition.Build(Paths);
        await using var _ = services;

        var parties = Assert.IsType<LocalPartyService>(services.GetRequiredService<IPartyService>());
        Assert.False(parties.Available); // sharing is off
        Assert.NotNull(services.GetRequiredService<PartySession>());
        var bar = services.GetRequiredService<PartyBarViewModel>();
        Assert.Same(bar, services.GetRequiredService<MainWindowViewModel>().Party);
        Assert.Same(bar, services.GetRequiredService<TitleServices>().Party);
        Assert.Same(services.GetRequiredService<PartyHub>(), services.GetRequiredService<PartyHub>());
    }
    // A settings file can turn corrupt while the app runs, and the next read would then quietly go on with defaults.
    [Fact]
    public async Task ASettingsFileThatTurnsCorrupt_IsSaidInTheActivityLog_WithWhereItIsKept()
    {
        var services = Composition.Build(Paths);
        await using var _ = services;
        var settings = services.GetRequiredService<SettingsStore>();
        settings.Save(new AppSettings { TmdbKey = "k-123" });
        await File.WriteAllTextAsync(Paths.Settings, "{ \"tmdbKey\": \"k-123\",", TestContext.Current.CancellationToken);

        Assert.Null(settings.Load().TmdbKey);

        var entry = Assert.Single(services.GetRequiredService<ActivityHub>().Recent);
        Assert.Equal((ActivityLevel.Warning, "Settings were reset"), (entry.Level, entry.Message));
        Assert.Equal(
            $"Couldn't read the settings file. Default settings are in use. Enter your keys and choices again in Settings. The old file is kept as settings.json.bad in {_dir}.",
            entry.Hint);
        Assert.True(File.Exists(Paths.Settings + ".bad"));
    }
}
