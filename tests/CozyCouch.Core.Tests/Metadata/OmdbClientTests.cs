using System.Net;
using System.Text;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Metadata;
using CozyCouch.Core.Metadata.Omdb;
using CozyCouch.Core.Storage;
using CozyCouch.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Tests.Metadata;

// The response bodies below follow the documented OMDb request shapes (https://www.omdbapi.com/). The rating field
// names (imdbRating, imdbVotes) and the episode list are hand-written until a real key records them.
public sealed class OmdbClientTests : IDisposable
{
    private const string Key = "a1b2c3d4";
    private static readonly CancellationToken Ct = CancellationToken.None;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cozycouch-omdb-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private sealed record Rig(OmdbClient Client, ActivityHub Hub);

    private static Rig Build(HttpMessageHandler handler, string? key = Key, ApiBudget? budget = null)
    {
        var hub = new ActivityHub();
        return new Rig(new OmdbClient(new HttpClient(handler), () => key, hub, budget), hub);
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static StubHandler Answer(string body) => new((_, _) => Json(body));

    private static async Task<MetadataUnavailableException> Unavailable(Func<Task> call) =>
        await Assert.ThrowsAsync<MetadataUnavailableException>(call);

    [Fact]
    public async Task Title_ReadsTheRatingAndTheVotesWithThousandsSeparators()
    {
        var handler = new StubHandler((_, _) => Json("""{"Title":"Dune","imdbRating":"8.1","imdbVotes":"1,234,567","Response":"True"}"""));
        var rig = Build(handler);

        var rating = await rig.Client.GetTitleAsync("tt1160419", Ct);

        Assert.Equal(new ImdbRating(8.1, 1234567), rating);
        Assert.Equal(KeyState.Ok, rig.Hub.Current.RatingsKeyState);
    }

    [Fact]
    public async Task Title_AsksByImdbId_WithTheKey()
    {
        Uri? asked = null;
        var rig = Build(new StubHandler((_, request) =>
        {
            asked = request.RequestUri;
            return Json("""{"imdbRating":"7.0","imdbVotes":"10","Response":"True"}""");
        }));

        await rig.Client.GetTitleAsync("tt0944947", Ct);

        Assert.Equal("www.omdbapi.com", asked!.Host);
        Assert.Contains($"apikey={Key}", asked.Query);
        Assert.Contains("i=tt0944947", asked.Query);
    }

    [Fact]
    public async Task Title_WithNaRating_IsNull_NotZero()
    {
        var rig = Build(Answer("""{"Title":"New","imdbRating":"N/A","imdbVotes":"N/A","Response":"True"}"""));

        Assert.Null(await rig.Client.GetTitleAsync("tt1", Ct));
    }

    [Fact]
    public async Task Title_OmdbDoesNotKnow_IsNull()
    {
        var rig = Build(Answer("""{"Response":"False","Error":"Incorrect IMDb ID."}"""));

        Assert.Null(await rig.Client.GetTitleAsync("tt0", Ct));
    }

    [Fact]
    public async Task InvalidKey_IsKeyRejected_AndSetsTheHubState()
    {
        var rig = Build(Answer("""{"Response":"False","Error":"Invalid API key!"}"""));

        var ex = await Unavailable(() => rig.Client.GetTitleAsync("tt1", Ct));

        Assert.Equal(UnavailableReason.KeyRejected, ex.Reason);
        Assert.Equal(KeyState.Rejected, rig.Hub.Current.RatingsKeyState);
    }

    [Fact]
    public async Task Unauthorized_IsKeyRejected()
    {
        var rig = Build(StubHandler.Status(HttpStatusCode.Unauthorized));

        var ex = await Unavailable(() => rig.Client.GetTitleAsync("tt1", Ct));

        Assert.Equal(UnavailableReason.KeyRejected, ex.Reason);
    }

    [Fact]
    public async Task RequestLimitReached_IsRateLimited()
    {
        var rig = Build(Answer("""{"Response":"False","Error":"Request limit reached!"}"""));

        var ex = await Unavailable(() => rig.Client.GetTitleAsync("tt1", Ct));

        Assert.Equal(UnavailableReason.RateLimited, ex.Reason);
    }

    [Fact]
    public async Task MissingKey_IsNoKey_AndSendsNothing()
    {
        var handler = Answer("{}");
        var rig = Build(handler, key: "  ");

        var ex = await Unavailable(() => rig.Client.GetTitleAsync("tt1", Ct));

        Assert.Equal(UnavailableReason.NoKey, ex.Reason);
        Assert.Equal(0, handler.Calls);
        Assert.Equal(KeyState.Missing, rig.Hub.Current.RatingsKeyState);
    }

    [Fact]
    public async Task Season_ReturnsRatingsByEpisodeNumber_SkippingNa()
    {
        Uri? asked = null;
        var rig = Build(new StubHandler((_, request) =>
        {
            asked = request.RequestUri;
            return Json(
                """
                {"Title":"Show","Season":"1","totalSeasons":"3","Response":"True","Episodes":[
                  {"Title":"One","Released":"2011-04-17","Episode":"1","imdbRating":"9.0","imdbID":"tt1"},
                  {"Title":"Two","Released":"2011-04-24","Episode":"2","imdbRating":"N/A","imdbID":"tt2"},
                  {"Title":"Three","Released":"N/A","Episode":"3","imdbRating":"8.5","imdbID":"tt3"}]}
                """);
        }));

        var ratings = await rig.Client.GetSeasonAsync("tt0944947", 1, Ct);

        Assert.Equal([1, 3], ratings.Keys.Order());
        Assert.Equal(9.0, ratings[1].Value);
        Assert.Equal(8.5, ratings[3].Value);
        Assert.Contains("Season=1", asked!.Query);
        Assert.Contains("i=tt0944947", asked.Query);
    }

    [Fact]
    public async Task Season_OmdbDoesNotKnow_IsEmpty()
    {
        var rig = Build(Answer("""{"Response":"False","Error":"Series or season not found!"}"""));

        Assert.Empty(await rig.Client.GetSeasonAsync("tt1", 9, Ct));
    }

    [Fact]
    public async Task ANetworkFailure_IsOffline_WithoutTheKeyInTheMessageOrLog()
    {
        var rig = Build(new StubHandler((_, request) =>
            throw new HttpRequestException($"Failed: {request.RequestUri}", new IOException($"inner: {request.RequestUri}"))));

        var ex = await Unavailable(() => rig.Client.GetTitleAsync("tt1", Ct));

        Assert.Equal(UnavailableReason.Offline, ex.Reason);
        Assert.DoesNotContain(Key, ex.ToString(), StringComparison.Ordinal);
        foreach (var entry in rig.Hub.Recent) Assert.DoesNotContain(Key, entry.Message + entry.Hint, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryFailure_KeepsTheKeyOutOfTheMessageAndTheLog()
    {
        var failures = new Func<HttpMessageHandler>[]
        {
            () => StubHandler.Status(HttpStatusCode.Unauthorized),
            () => StubHandler.Status(HttpStatusCode.InternalServerError),
            () => Answer("<html>oops</html>"),
            () => Answer("""{"Response":"False","Error":"Invalid API key! apikey=a1b2c3d4"}"""),
        };

        foreach (var handler in failures)
        {
            var rig = Build(handler());
            var ex = await Unavailable(() => rig.Client.GetTitleAsync("tt1", Ct));

            Assert.DoesNotContain(Key, ex.ToString(), StringComparison.Ordinal);
            foreach (var entry in rig.Hub.Recent) Assert.DoesNotContain(Key, entry.Message + entry.Hint, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ARefusedBudget_IsRateLimited_WithoutARequest()
    {
        Directory.CreateDirectory(_dir);
        var clock = new FakeClock();
        var budget = new ApiBudget(new LibraryDatabase(Path.Combine(_dir, "library.db")), clock);
        for (var i = 0; i < ApiBudget.OmdbPerHour; i++) Assert.True(budget.TryTake(ApiService.Omdb));
        var handler = Answer("{}");
        var rig = Build(handler, budget: budget);

        var ex = await Unavailable(() => rig.Client.GetTitleAsync("tt1", Ct));

        Assert.Equal(UnavailableReason.RateLimited, ex.Reason);
        Assert.Equal(clock.GetUtcNow() + TimeSpan.FromHours(1), ex.RetryAt);
        Assert.Equal(0, handler.Calls);
    }
}
