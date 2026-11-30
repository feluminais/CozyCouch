using CozyCouch.Core.Activity;
using CozyCouch.Core.Settings;
using CozyCouch.Core.Storage;
using Dapper;

namespace CozyCouch.Core.Metadata;

/// <summary>
/// Fetches the IMDb ratings of library titles stored before an OMDb key was set, once the owner agreed to it. Each
/// title and each stored season is one OMDb request, made as background work, so it keeps to the request limits and
/// leaves room for what the owner does meanwhile. Over a limit or offline it waits and goes on. Agreeing is stored, so
/// the job carries on after a restart until nothing is missing.
/// </summary>
public sealed class ImdbBackfill(
    MetadataCache cache,
    MetadataRefresher refresher,
    LibraryDatabase db,
    SettingsStore settings,
    ActivityHub hub,
    TimeProvider time) : IDisposable
{
    /// <summary>How long a stalled job waits before it tries again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    // How many answers go by between copies of the ratings into the library's own rows.
    private const int SyncEvery = 25;
    private const string MetaKey = "imdb_backfill";

    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _lifetime = new();
    private Task? _running;

    /// <summary>Raised on a background thread when ratings were copied into the library rows.</summary>
    public event Action? RatingsChanged;

    /// <summary>How many requests the job would make now: library titles and seasons without an IMDb rating looked up.</summary>
    public int Pending() => cache.MissingImdb().Count;

    /// <summary>
    /// A rough time for <paramref name="requests"/> requests, from the background share of OMDb's hourly limit and
    /// the daily one.
    /// </summary>
    public static TimeSpan Estimate(int requests)
    {
        var perHour = (int)(ApiBudget.OmdbPerHour * ApiBudget.BackgroundShare);
        if (requests <= ApiBudget.OmdbPerDay) return TimeSpan.FromHours(Math.Ceiling((double)requests / perHour));

        return TimeSpan.FromDays(Math.Ceiling((double)requests / ApiBudget.OmdbPerDay));
    }

    /// <summary>Remembers that the owner agreed and starts the job, unless it runs already.</summary>
    public void Start()
    {
        using (var connection = db.Open())
            connection.Execute("INSERT OR REPLACE INTO meta(key, value) VALUES (@key, '1')", new { key = MetaKey });

        Run();
    }

    /// <summary>Starts the job when the owner agreed to it before and it has not finished.</summary>
    public void Resume()
    {
        bool agreed;
        using (var connection = db.Open())
            agreed = connection.ExecuteScalar<string?>("SELECT value FROM meta WHERE key = @key", new { key = MetaKey }) is not null;

        if (agreed) Run();
    }

    /// <summary>Ends when the job does; done at once when it is not running. For tests.</summary>
    public Task WhenIdleAsync()
    {
        lock (_gate) return _running ?? Task.CompletedTask;
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private void Run()
    {
        lock (_gate)
        {
            if (_running is { IsCompleted: false }) return;

            _running = Task.Run(() => RunAsync(_lifetime.Token));
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            var first = true;
            while (!ct.IsCancellationRequested)
            {
                if (!settings.Load().HasOmdbKey) return; // the key was removed; agreeing stays for when one is back

                var missing = cache.MissingImdb();
                if (missing.Count == 0)
                {
                    Finish();
                    return;
                }

                if (first) hub.Log(ActivityLevel.Info, $"Fetching IMDb ratings: {missing.Count} to go.");
                first = false;

                if (!await WorkThroughAsync(missing, ct).ConfigureAwait(false))
                    await Task.Delay(RetryAfter, time, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Closing; the stored agreement resumes the job on the next start.
        }
        catch (Exception e)
        {
            hub.Log(ActivityLevel.Error, "IMDb ratings stopped on an error.", e.Message);
        }
    }

    // True when every item was answered; false when OMDb stopped answering and the job should wait.
    private async Task<bool> WorkThroughAsync(IReadOnlyList<(int TmdbId, TitleKind Kind, int? Season)> missing, CancellationToken ct)
    {
        var answered = 0;
        try
        {
            using (ApiBudget.BackgroundScope())
            {
                foreach (var (tmdbId, kind, season) in missing)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!await cache.CompleteImdbAsync(tmdbId, kind, season, ct).ConfigureAwait(false)) return false;

                    if (++answered % SyncEvery == 0) Sync();
                }
            }

            return true;
        }
        finally
        {
            if (answered % SyncEvery != 0) Sync();
        }
    }

    private void Sync()
    {
        refresher.SyncRatings(settings.Load().LeadRating);
        RatingsChanged?.Invoke();
    }

    private void Finish()
    {
        using (var connection = db.Open()) connection.Execute("DELETE FROM meta WHERE key = @key", new { key = MetaKey });

        hub.Log(ActivityLevel.Info, "IMDb ratings are up to date.");
    }
}
