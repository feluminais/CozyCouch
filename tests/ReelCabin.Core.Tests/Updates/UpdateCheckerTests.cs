using System.Net;
using System.Text;
using ReelCabin.Core.Activity;
using ReelCabin.Core.Settings;
using ReelCabin.Core.Tests.Support;
using ReelCabin.Core.Updates;

namespace ReelCabin.Core.Tests.Updates;

public sealed class UpdateCheckerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("reelcabin-updates-").FullName;
    private readonly ActivityHub _hub = new();
    private readonly FakeClock _clock = new();
    private readonly SettingsStore _settings;
    private readonly Releases _releases = new();

    public UpdateCheckerTests() => _settings = new SettingsStore(Path.Combine(_dir, "settings.json"));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private UpdateChecker Create(string running = "0.2.0-beta") =>
        new(new HttpClient(_releases), _settings, _hub, Path.Combine(_dir, "updates.json"), running, _clock);

    private static string Release(string tag, bool draft = false) =>
        $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"html_url":"https://example.invalid/elsewhere"}""";

    private sealed class Releases : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];

        public string Body { get; set; } = "[]";

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public bool Offline { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request);
            if (Offline) throw new HttpRequestException("offline");

            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") });
        }
    }

    [Theory]
    [InlineData("0.2.0-beta", "v0.2.1-beta")]
    [InlineData("0.2.0-beta", "v0.2.0")]
    [InlineData("0.2.0-beta", "v0.2.0-beta.2")]
    [InlineData("0.2.0-beta", "v0.10.0")]
    [InlineData("0.2.0-alpha", "v0.2.0-beta")]
    [InlineData("0.2.0-beta.2", "v0.2.0-beta.10")]
    [InlineData("0.2.0+abc123", "v0.2.1")]
    public async Task ANewerRelease_IsAnnounced_WithALinkToItsPage(string running, string tag)
    {
        _releases.Body = $"[{Release(tag)}]";
        await using var checker = Create(running);

        await checker.CheckIfDueAsync(Ct);

        Assert.Equal(new AvailableUpdate(tag.TrimStart('v'), $"https://github.com/feluminais/ReelCabin/releases/tag/{tag}"), _hub.Current.Update);
    }

    [Theory]
    [InlineData("0.2.0-beta", "v0.2.0-beta")]
    [InlineData("0.2.0", "v0.2.0-beta")]
    [InlineData("0.3.0", "v0.2.9")]
    [InlineData("2026.11.30-aad2f2d", "v0.3.0")] // a local publish has a dated version
    [InlineData("0.2.0-beta", "nightly")]
    [InlineData("0.2.0-beta", "v0.3.0/../../other")]
    [InlineData("not a version", "v0.3.0")]
    public async Task NothingNewer_AnnouncesNothing(string running, string tag)
    {
        _releases.Body = $"[{Release(tag)}]";
        await using var checker = Create(running);

        await checker.CheckIfDueAsync(Ct);

        Assert.Null(_hub.Current.Update);
    }

    [Fact]
    public async Task TheHighestRelease_Wins_AndDraftsAreSkipped()
    {
        _releases.Body = $"[{Release("v0.3.0")},{Release("v0.9.0", draft: true)},{Release("v0.4.0-beta")},{Release("v0.2.5")}]";
        await using var checker = Create();

        await checker.CheckIfDueAsync(Ct);

        Assert.Equal("0.4.0-beta", _hub.Current.Update?.Version);
    }

    [Fact]
    public async Task GitHubIsAsked_OnceADay_AndTheAnswerOutlivesARestart()
    {
        _releases.Body = $"[{Release("v0.3.0")}]";
        await using (var first = Create())
        {
            await first.CheckIfDueAsync(Ct);
            _clock.Advance(TimeSpan.FromHours(23));
            await first.CheckIfDueAsync(Ct);
        }

        _hub.SetUpdate(null);
        await using var second = Create();
        await second.CheckIfDueAsync(Ct);

        Assert.Single(_releases.Asked);
        Assert.Equal("0.3.0", _hub.Current.Update?.Version);

        _clock.Advance(TimeSpan.FromHours(2));
        await second.CheckIfDueAsync(Ct);

        Assert.Equal(2, _releases.Asked.Count);
    }

    [Fact]
    public async Task TheRequest_SendsNothingAboutThisPc()
    {
        await using var checker = Create();

        await checker.CheckIfDueAsync(Ct);

        var request = Assert.Single(_releases.Asked);
        Assert.Equal("https://api.github.com/repos/feluminais/ReelCabin/releases?per_page=20", request.RequestUri!.AbsoluteUri);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Null(request.Content);
        Assert.Null(request.Headers.Authorization);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK, "[]")]
    [InlineData(false, HttpStatusCode.Forbidden, """{"message":"rate limit"}""")]
    [InlineData(false, HttpStatusCode.OK, "<html>")]
    [InlineData(false, HttpStatusCode.OK, """{"tag_name":"v9.0.0"}""")]
    [InlineData(false, HttpStatusCode.OK, "[null]")]
    public async Task AFailedCheck_IsSilent_AndTriedAgain(bool offline, HttpStatusCode status, string body)
    {
        _releases.Offline = offline;
        _releases.Status = status;
        _releases.Body = body;
        await using var checker = Create();

        await checker.CheckIfDueAsync(Ct);

        Assert.Null(_hub.Current.Update);
        Assert.Empty(_hub.Recent);

        _releases.Offline = false;
        _releases.Status = HttpStatusCode.OK;
        _releases.Body = $"[{Release("v0.3.0")}]";
        _clock.Advance(TimeSpan.FromHours(1));
        await checker.CheckIfDueAsync(Ct);

        // An empty list is an answer, so only the failures ask again within the day.
        Assert.Equal(offline || body != "[]" ? 2 : 1, _releases.Asked.Count);
    }

    [Fact]
    public async Task SwitchedOff_AsksNothing_AndTakesTheNoticeAway()
    {
        _releases.Body = $"[{Release("v0.3.0")}]";
        await using var checker = Create();
        await checker.CheckIfDueAsync(Ct);

        _settings.Update(s => s with { CheckForUpdates = false });
        _clock.Advance(TimeSpan.FromDays(2));
        await checker.CheckIfDueAsync(Ct);

        Assert.Single(_releases.Asked);
        Assert.Null(_hub.Current.Update);
    }

    [Fact]
    public async Task Started_FollowsTheSwitch()
    {
        _releases.Body = $"[{Release("v0.3.0")}]";
        _settings.Update(s => s with { CheckForUpdates = false });
        await using var checker = Create();
        checker.Start();
        await checker.WhenIdleAsync();
        Assert.Empty(_releases.Asked);

        _settings.Update(s => s with { CheckForUpdates = true });
        await checker.WhenIdleAsync();

        Assert.Equal("0.3.0", _hub.Current.Update?.Version);

        _settings.Update(s => s with { CheckForUpdates = false });
        await checker.WhenIdleAsync();

        Assert.Null(_hub.Current.Update);
    }
}
