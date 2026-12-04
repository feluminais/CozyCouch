using ReelCabin.Core.Activity;
using ReelCabin.Core.Storage;

namespace ReelCabin.Core.Metadata;

/// <summary>
/// Stores the episodes of every regular season a library show has but the library does not, such as the seasons the
/// files skip, so they are listed as having no file. It reads the seasons from the show's stored details and fetches
/// only the seasons, one show at a time and as background requests. It stops when the source cannot be asked at all
/// and carries on at the next run.
/// </summary>
public sealed class SeasonsBackfill(MetadataCache cache, TitleStore titles, ActivityHub hub)
{
    private readonly Lock _gate = new();
    private Task<int>? _running;

    /// <summary>One run at a time: a call made while one is going gets that run.</summary>
    /// <returns>How many shows got seasons.</returns>
    public Task<int> RunAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            if (_running is { IsCompleted: false }) return _running;

            return _running = Task.Run(() => FetchAsync(ct), ct);
        }
    }

    private async Task<int> FetchAsync(CancellationToken ct)
    {
        using var background = ApiBudget.BackgroundScope();
        var done = 0;
        foreach (var (titleId, key) in titles.KeyedShows())
        {
            if (cache.Stored(key, TitleKind.Show) is not { } show) continue;

            var held = titles.StoredSeasons(titleId);
            var missing = show.SeasonNumbers.Where(n => n > 0 && !held.Contains(n)).ToList();
            var added = false;
            foreach (var number in missing)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var season = await cache.GetSeasonAsync(key, number, ct).ConfigureAwait(false);
                    if (season.Episodes.Count == 0) continue; // announced, with no episodes listed yet

                    titles.UpsertEpisodes(titleId, season);
                    added = true;
                }
                catch (MetadataUnavailableException e) when (e.Reason == UnavailableReason.ServerError)
                {
                    // This one season, for instance because the source dropped it. The others can still be fetched.
                    hub.Log(ActivityLevel.Warning, $"Couldn't load season {number} of {show.Name}.", e.Message);
                }
                catch (MetadataUnavailableException)
                {
                    return added ? done + 1 : done;
                }
            }

            if (added) done++;
        }

        return done;
    }
}
