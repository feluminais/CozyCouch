using System.Net;
using ReelCabin.Core.Accounts;
using ReelCabin.Core.Remote;

namespace ReelCabin.Server.Tests;

/// <summary>files/{id}/download: the stream's bytes, for an account allowed to keep a copy.</summary>
public sealed class DownloadEndpointTests
{
    private const int Size = 4096;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class World : IAsyncDisposable
    {
        private World(ServerFixture fixture) => Fixture = fixture;

        public ServerFixture Fixture { get; }

        public Account Sam { get; private set; } = null!;

        public IssuedDevice Phone { get; private set; } = null!;

        public int File { get; private set; }

        public byte[] Bytes { get; } = [.. Enumerable.Range(0, Size).Select(i => (byte)(i % 251))];

        public static async Task<World> StartAsync()
        {
            var fixture = await ServerFixture.StartTestHostAsync();
            var world = new World(fixture);
            var folder = fixture.AddFolder("films");
            world.File = await fixture.AddFileAsync(folder, "Heat (1995).mkv", fixture.Movie("Heat", 101));
            await System.IO.File.WriteAllBytesAsync(Path.Combine(folder.Path, "Heat (1995).mkv"), world.Bytes, Ct);
            world.Sam = fixture.NewPerson("Sam");
            world.Phone = fixture.Devices.Issue(world.Sam.Id, "Phone", "198.51.100.1");
            return world;
        }

        public Task<HttpResponseMessage> DownloadAsync(string? range = null)
        {
            var request = Fixture.Request("GET", $"/api/v1/files/{File}/download", Phone.Token);
            if (range is not null) request.Headers.TryAddWithoutValidation("Range", range);
            return Fixture.Client.SendAsync(request, Ct);
        }

        public ValueTask DisposeAsync() => Fixture.DisposeAsync();
    }

    [Fact]
    public async Task Off_403DownloadsOff()
    {
        await using var world = await World.StartAsync();
        world.Fixture.Service.SetCanDownload(world.Sam.Id, false);

        var response = await world.DownloadAsync();

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ApiErrorCode.DownloadsOff, await ServerFixture.CodeOf(response));
        Assert.Empty(world.Fixture.Streams.Current);
    }

    [Fact]
    public async Task On_ServesTheFile()
    {
        await using var world = await World.StartAsync();
        var stream = await world.Fixture.Client.SendAsync(
            world.Fixture.Request("GET", $"/api/v1/files/{world.File}/stream", world.Phone.Token), Ct);

        var whole = await world.DownloadAsync();
        var part = await world.DownloadAsync("bytes=100-199");

        Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
        Assert.Equal(world.Bytes, await whole.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(stream.Headers.ETag, whole.Headers.ETag);
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal(world.Bytes[100..200], await part.Content.ReadAsByteArrayAsync(Ct));
    }

    [Fact]
    public async Task ShowsAsADownloadInWatchingNow()
    {
        await using var world = await World.StartAsync();

        using var watching = await world.Fixture.Client.SendAsync(
            world.Fixture.Request("GET", $"/api/v1/files/{world.File}/stream", world.Phone.Token), Ct);
        using var downloading = await world.DownloadAsync("bytes=0-99");

        // A row of its own beside the playback of the same file, and one more toward the account's limit.
        Assert.Equal(2, world.Fixture.Streams.Current.Count);
        var download = Assert.Single(world.Fixture.Streams.Current, session => session.IsDownload);
        Assert.Equal(world.Sam.Id, download.UserId);
        Assert.Equal("Heat", download.Title);
    }
}
