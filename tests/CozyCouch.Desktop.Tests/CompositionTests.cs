using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Metadata.Tmdb;
using CozyCouch.Core.Playback;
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
        Assert.NotNull(services.GetRequiredService<MainWindowViewModel>().KeyReminder);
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
}
