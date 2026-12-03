using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ReelCabin.Core.Accounts;
using ReelCabin.Core.Remote;
using ReelCabin.Core.Storage;

namespace ReelCabin.Server.Tests;

/// <summary>files/{id}/extras: the subtitle and audio files beside a video, listed and served.</summary>
public sealed class ExtrasEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class World : IAsyncDisposable
    {
        private World(ServerFixture fixture) => Fixture = fixture;

        public ServerFixture Fixture { get; }

        public LibraryFolder Open { get; private set; } = null!;

        public int File { get; private set; }

        public int ForbiddenFile { get; private set; }

        public IssuedDevice Phone { get; private set; } = null!;

        public static async Task<World> StartAsync()
        {
            var fixture = await ServerFixture.StartTestHostAsync();
            var world = new World(fixture) { Open = fixture.AddFolder("open") };
            var closed = fixture.AddFolder("closed");
            world.File = await fixture.AddFileAsync(world.Open, "Heat (1995).mkv", fixture.Movie("Heat", 101));
            world.ForbiddenFile = await fixture.AddFileAsync(closed, "Ronin (1998).mkv", fixture.Movie("Ronin", 102));
            await System.IO.File.WriteAllTextAsync(Path.Combine(closed.Path, "Ronin (1998).srt"), "secret", Ct);
            world.Phone = fixture.Devices.Issue(fixture.NewPerson("Sam", [world.Open.Id]).Id, "Phone", "198.51.100.1");
            return world;
        }

        public async Task<byte[]> PutAsync(string name, int length)
        {
            byte[] bytes = [.. Enumerable.Range(0, length).Select(i => (byte)(i % 251))];
            await System.IO.File.WriteAllBytesAsync(Path.Combine(Open.Path, name), bytes, Ct);
            return bytes;
        }

        public Task<HttpResponseMessage> GetAsync(string route, string? range = null)
        {
            var request = Fixture.Request("GET", route, Phone.Token);
            if (range is not null) request.Headers.TryAddWithoutValidation("Range", range);
            return Fixture.Client.SendAsync(request, Ct);
        }

        public ValueTask DisposeAsync() => Fixture.DisposeAsync();
    }

    private static async Task AssertNotFoundAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ApiErrorCode.NotFound, await ServerFixture.CodeOf(response));
    }

    [Fact]
    public async Task Lists_ExtrasByNumber_WithKindNameAndSize()
    {
        await using var world = await World.StartAsync();
        await world.PutAsync("Heat (1995).en.srt", 300);
        await world.PutAsync("Heat (1995).commentary.mka", 5000);
        await world.PutAsync("Heat (1995).nfo", 10);

        var reply = await (await world.GetAsync($"/api/v1/files/{world.File}/extras")).Content.ReadFromJsonAsync<ExtraReply[]>(ApiJson.Options, Ct);

        Assert.Equal(
            [new ExtraReply(0, ExtraKind.Audio, "Heat (1995).commentary.mka", 5000), new ExtraReply(1, ExtraKind.Subtitle, "Heat (1995).en.srt", 300)],
            reply!);
    }

    [Fact]
    public async Task UnreachableVideo_404()
    {
        await using var world = await World.StartAsync();

        await AssertNotFoundAsync(await world.GetAsync($"/api/v1/files/{world.ForbiddenFile}/extras"));
        await AssertNotFoundAsync(await world.GetAsync($"/api/v1/files/{world.ForbiddenFile}/extras/0"));
        await AssertNotFoundAsync(await world.GetAsync("/api/v1/files/999/extras"));
    }

    [Fact]
    public async Task NOutOfRange_404()
    {
        await using var world = await World.StartAsync();
        await world.PutAsync("Heat (1995).srt", 10);

        Assert.Equal(HttpStatusCode.OK, (await world.GetAsync($"/api/v1/files/{world.File}/extras/0")).StatusCode);
        await AssertNotFoundAsync(await world.GetAsync($"/api/v1/files/{world.File}/extras/1"));
        await AssertNotFoundAsync(await world.GetAsync($"/api/v1/files/{world.File}/extras/-1"));
    }

    [Fact]
    public async Task ServesRanges()
    {
        await using var world = await World.StartAsync();
        var bytes = await world.PutAsync("Heat (1995).ac3", 4096);

        var whole = await world.GetAsync($"/api/v1/files/{world.File}/extras/0");
        var part = await world.GetAsync($"/api/v1/files/{world.File}/extras/0", "bytes=1000-1999");

        Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
        Assert.Contains("bytes", whole.Headers.AcceptRanges);
        Assert.Equal(bytes, await whole.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
        Assert.Equal(new ContentRangeHeaderValue(1000, 1999, 4096), part.Content.Headers.ContentRange);
        Assert.Equal(bytes[1000..2000], await part.Content.ReadAsByteArrayAsync(Ct));
    }
}
