using ReelCabin.Core.Activity;
using ReelCabin.Core.Metadata;
using ReelCabin.Core.Tests.Support;

namespace ReelCabin.Core.Tests.Metadata;

public sealed class CustomPostersTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "reelcabin-posters-" + Guid.NewGuid().ToString("N"));
    private readonly Connectivity _connectivity = new(_ => Task.FromResult(false), TimeProvider.System, new ActivityHub());
    private readonly StubHandler _handler = StubHandler.Status(System.Net.HttpStatusCode.OK);
    private readonly HttpClient _http;

    public CustomPostersTests() => _http = new HttpClient(_handler);

    public void Dispose()
    {
        _http.Dispose();
        _connectivity.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CustomPosters Posters => new(Path.Combine(_dir, "posters"));

    private ImageCache Cache(CustomPosters? custom) => new(_http, _connectivity, Path.Combine(_dir, "images"), custom: custom);

    [Fact]
    public void Save_KeepsTheBytesUnderANewName()
    {
        var first = Posters.Save([1, 2]);
        var second = Posters.Save([1, 2]);

        Assert.NotEqual(first, second); // random, so a name can't be worked out from the picture
        Assert.True(CustomPosters.IsCustom(first));
        Assert.Equal([1, 2], File.ReadAllBytes(Posters.PathOf(first)!));
        Assert.Empty(Directory.GetFiles(Path.Combine(_dir, "posters"), "*.tmp"));
    }

    [Theory]
    [InlineData("/abc.png")]
    [InlineData("/customposter.png")]
    [InlineData("/customposter0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("/customposter0123456789abcdef0123456789abcdef.png\n")]
    [InlineData("/../customposter0123456789abcdef0123456789abcdef.png")]
    [InlineData("customposter0123456789abcdef0123456789abcdef.png")]
    public void OtherNames_AreNotCustom(string path)
    {
        Assert.False(CustomPosters.IsCustom(path));
        Assert.Null(Posters.PathOf(path));
    }

    [Fact]
    public async Task TheImageCache_ServesACopyAtEveryWidth_WithoutADownload()
    {
        var name = Posters.Save([7]);
        var cache = Cache(Posters);

        foreach (var width in new[] { 300, 342, 780 })
        {
            Assert.True(cache.Has(name, width));
            Assert.Equal(Posters.PathOf(name), await cache.GetAsync(name, width, Ct));
        }

        Posters.Delete(name);
        Assert.False(cache.Has(name, 342));
        Assert.Null(await cache.GetAsync(name, 342, Ct));
        Assert.Equal(0, _handler.Calls);
    }

    [Fact]
    public async Task AnImageCacheWithoutCopies_NeverAsksTmdbForOne()
    {
        var name = Posters.Save([7]);

        Assert.Null(await Cache(null).GetAsync(name, 342, Ct));
        Assert.Equal(0, _handler.Calls);
    }
}
