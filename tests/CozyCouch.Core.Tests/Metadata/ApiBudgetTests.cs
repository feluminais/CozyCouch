using CozyCouch.Core.Metadata;
using CozyCouch.Core.Storage;
using CozyCouch.Core.Tests.Support;
using Microsoft.Data.Sqlite;

namespace CozyCouch.Core.Tests.Metadata;

public sealed class ApiBudgetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cozycouch-budget-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly LibraryDatabase _db;
    private readonly ApiBudget _budget;

    public ApiBudgetTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new LibraryDatabase(Path.Combine(_dir, "library.db"));
        _budget = new ApiBudget(_db, _clock);
    }

    public void Dispose()
    {
        // Pooled connections keep the file locked on Windows.
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private int Take(ApiService service, int count) => Enumerable.Range(0, count).Count(_ => _budget.TryTake(service));

    [Fact]
    public void Omdb_AllowsAnHourlyAllowance_ThenRefuses_AndSaysWhenItFrees()
    {
        var first = _clock.GetUtcNow();

        Assert.Equal(ApiBudget.OmdbPerHour, Take(ApiService.Omdb, ApiBudget.OmdbPerHour));

        Assert.False(_budget.TryTake(ApiService.Omdb));
        Assert.Equal(first + TimeSpan.FromHours(1), _budget.NextAvailable(ApiService.Omdb));
    }

    [Fact]
    public void Omdb_AllowsAgainOnceTheHourHasPassed()
    {
        Take(ApiService.Omdb, ApiBudget.OmdbPerHour);

        _clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));

        Assert.True(_budget.TryTake(ApiService.Omdb));
        Assert.Null(_budget.NextAvailable(ApiService.Omdb));
    }

    [Fact]
    public void Omdb_DailyCap_IsARollingWindow()
    {
        var first = _clock.GetUtcNow();
        var taken = 0;
        for (var hour = 0; hour < 6; hour++)
        {
            taken += Take(ApiService.Omdb, ApiBudget.OmdbPerHour);
            _clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        }

        Assert.Equal(ApiBudget.OmdbPerDay, taken);

        // Within the same 24 hours the daily cap holds even though the hour is free.
        Assert.False(_budget.TryTake(ApiService.Omdb));
        Assert.Equal(first + TimeSpan.FromHours(24), _budget.NextAvailable(ApiService.Omdb));

        _clock.Advance(TimeSpan.FromHours(18));
        Assert.True(_budget.TryTake(ApiService.Omdb));
    }

    [Fact]
    public void Tmdb_AllowsItsHourlyAllowance()
    {
        Assert.Equal(ApiBudget.TmdbPerHour, Take(ApiService.Tmdb, ApiBudget.TmdbPerHour));

        Assert.False(_budget.TryTake(ApiService.Tmdb));
    }

    [Fact]
    public void TheServicesAreCountedSeparately()
    {
        Take(ApiService.Omdb, ApiBudget.OmdbPerHour);

        Assert.True(_budget.TryTake(ApiService.Tmdb));
    }

    [Fact]
    public void BackgroundRequests_StopAt80PercentOfTheHour_ButForegroundOnesGoOn()
    {
        var limit = (int)(ApiBudget.OmdbPerHour * ApiBudget.BackgroundShare);

        using (ApiBudget.BackgroundScope())
        {
            Assert.Equal(limit, Take(ApiService.Omdb, ApiBudget.OmdbPerHour));
            Assert.False(_budget.TryTake(ApiService.Omdb));
        }

        Assert.True(_budget.TryTake(ApiService.Omdb));
    }

    [Fact]
    public void ANewBudgetOverTheSameDatabase_SeesEarlierUsage()
    {
        Take(ApiService.Omdb, ApiBudget.OmdbPerHour);

        var restarted = new ApiBudget(_db, _clock);

        Assert.False(restarted.TryTake(ApiService.Omdb));
    }

    [Fact]
    public void UsageOlderThanADay_DoesNotCount_AndIsForgotten()
    {
        Take(ApiService.Omdb, ApiBudget.OmdbPerHour);
        _clock.Advance(TimeSpan.FromHours(25));

        Assert.True(_budget.TryTake(ApiService.Omdb));

        using var connection = _db.Open();
        Assert.Equal(1, Dapper.SqlMapper.ExecuteScalar<int>(connection, "SELECT COUNT(*) FROM api_usage"));
    }

    [Fact]
    public async Task TwoCallersCannotBothTakeTheLastSlot()
    {
        Take(ApiService.Omdb, ApiBudget.OmdbPerHour - 1);
        var other = new ApiBudget(_db, _clock);

        var results = await Task.WhenAll(
            Task.Run(() => _budget.TryTake(ApiService.Omdb)),
            Task.Run(() => other.TryTake(ApiService.Omdb)));

        Assert.Equal(1, results.Count(taken => taken));
    }

    [Fact]
    public void BackgroundWork_LeavesAShareOfTheDailyLimit_ForWhatThePersonAsksFor()
    {
        var perHour = (int)(ApiBudget.OmdbPerHour * ApiBudget.BackgroundShare);
        var perDay = (int)(ApiBudget.OmdbPerDay * ApiBudget.BackgroundShare);
        var first = _clock.GetUtcNow();
        var taken = 0;
        using (ApiBudget.BackgroundScope())
        {
            // Hour after hour a scan takes all it may. The daily share stops it long before the day's allowance is gone.
            for (var hour = 0; hour < 12; hour++)
            {
                taken += Take(ApiService.Omdb, perHour + 5);
                _clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
            }

            Assert.Equal(perDay, taken);
            Assert.False(_budget.TryTake(ApiService.Omdb));
            Assert.Equal(first + TimeSpan.FromHours(24), _budget.NextAvailable(ApiService.Omdb));
        }

        // A search, a Fix match or a rating the person opens still has requests today.
        Assert.Null(_budget.NextAvailable(ApiService.Omdb));
        Assert.True(_budget.TryTake(ApiService.Omdb));
    }

    [Fact]
    public void NextAvailable_ForBackgroundWork_IsMeasuredAgainstItsShare()
    {
        var first = _clock.GetUtcNow();
        Take(ApiService.Tmdb, (int)(ApiBudget.TmdbPerHour * ApiBudget.BackgroundShare));

        using (ApiBudget.BackgroundScope())
        {
            Assert.False(_budget.TryTake(ApiService.Tmdb));
            Assert.Equal(first + TimeSpan.FromHours(1), _budget.NextAvailable(ApiService.Tmdb));
        }

        Assert.Null(_budget.NextAvailable(ApiService.Tmdb)); // the person's own requests still fit
    }
}
