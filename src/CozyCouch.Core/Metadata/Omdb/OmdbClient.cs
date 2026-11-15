using System.Globalization;
using System.Net;
using System.Text.Json;
using CozyCouch.Core.Activity;

namespace CozyCouch.Core.Metadata.Omdb;

/// <summary>
/// The only place the app talks to OMDb, which serves IMDb ratings. Failures become
/// <see cref="MetadataUnavailableException"/>; the OMDb key never reaches a log line or an exception message, and
/// every request is counted against the <see cref="ApiBudget"/>.
/// </summary>
public sealed class OmdbClient : IRatingLookup
{
    public const string BaseUrl = "https://www.omdbapi.com/";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;
    private readonly Func<string?> _keyAccessor;
    private readonly ActivityHub _hub;
    private readonly ApiBudget? _budget;

    public OmdbClient(HttpClient http, Func<string?> keyAccessor, ActivityHub hub, ApiBudget? budget = null)
    {
        _http = http;
        _keyAccessor = keyAccessor;
        _hub = hub;
        _budget = budget;
    }

    public async Task<ImdbRating?> GetTitleAsync(string imdbId, CancellationToken ct)
    {
        var title = await GetAsync<OmdbTitle>([("i", imdbId)], t => t.Response, t => t.Error, ct).ConfigureAwait(false);
        return title is null ? null : RatingOf(title.ImdbRating, title.ImdbVotes);
    }

    public async Task<IReadOnlyDictionary<int, ImdbRating>> GetSeasonAsync(string showImdbId, int season, CancellationToken ct)
    {
        var dto = await GetAsync<OmdbSeason>(
            [("i", showImdbId), ("Season", season.ToString(CultureInfo.InvariantCulture))], s => s.Response, s => s.Error, ct)
            .ConfigureAwait(false);

        var ratings = new Dictionary<int, ImdbRating>();
        foreach (var episode in dto?.Episodes ?? [])
        {
            if (!int.TryParse(episode.Episode, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) continue;
            if (RatingOf(episode.ImdbRating, null) is { } rating) ratings[number] = rating;
        }

        return ratings;
    }

    // Null when OMDb answered "not found" for the id.
    private async Task<T?> GetAsync<T>(IEnumerable<(string Key, string Value)> query, Func<T, string?> response,
        Func<T, string?> error, CancellationToken ct)
        where T : class
    {
        var key = _keyAccessor();
        if (string.IsNullOrWhiteSpace(key))
        {
            _hub.SetRatingsKeyState(KeyState.Missing);
            throw new MetadataUnavailableException(UnavailableReason.NoKey, "No OMDb key is set.");
        }

        if (_budget is not null && !_budget.TryTake(ApiService.Omdb))
        {
            var retryAt = _budget.NextAvailable(ApiService.Omdb);
            _hub.Log(ActivityLevel.Warning, "OMDb request limit reached; IMDb ratings wait until it frees up.");
            throw new MetadataUnavailableException(UnavailableReason.RateLimited, "OMDb request limit reached.", retryAt);
        }

        var pairs = new List<string> { $"apikey={Uri.EscapeDataString(key.Trim())}" };
        pairs.AddRange(query.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
        var uri = new Uri($"{BaseUrl}?{string.Join('&', pairs)}");

        HttpResponseMessage reply;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            reply = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            // No HTTP status means we never reached OMDb. The inner message is dropped on purpose: it can carry the URL.
            _hub.Log(ActivityLevel.Warning, $"OMDb is unreachable ({ex.GetType().Name}).");
            throw new MetadataUnavailableException(UnavailableReason.Offline, "OMDb is unreachable.");
        }

        using (reply)
        {
            if (reply.StatusCode == HttpStatusCode.Unauthorized) throw KeyRejected();

            if (!reply.IsSuccessStatusCode)
            {
                var message = $"OMDb answered {(int)reply.StatusCode}.";
                _hub.Log(ActivityLevel.Warning, message);
                throw new MetadataUnavailableException(UnavailableReason.ServerError, message);
            }

            T? dto;
            try
            {
                var body = await reply.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                dto = JsonSerializer.Deserialize<T>(body, Json) ?? throw new JsonException("Empty response.");
            }
            catch (JsonException)
            {
                _hub.Log(ActivityLevel.Warning, "OMDb sent a response we could not read.");
                throw new MetadataUnavailableException(UnavailableReason.ServerError, "OMDb sent an unreadable response.");
            }

            if (!string.Equals(response(dto), "False", StringComparison.OrdinalIgnoreCase))
            {
                _hub.SetRatingsKeyState(KeyState.Ok);
                return dto;
            }

            var text = error(dto) ?? "";
            if (text.Contains("API key", StringComparison.OrdinalIgnoreCase)) throw KeyRejected();

            if (text.Contains("limit", StringComparison.OrdinalIgnoreCase))
            {
                _hub.Log(ActivityLevel.Warning, "OMDb says its request limit is reached.");
                throw new MetadataUnavailableException(UnavailableReason.RateLimited, "OMDb request limit reached.");
            }

            _hub.SetRatingsKeyState(KeyState.Ok); // OMDb answered for our key: it just doesn't know this id
            return null;
        }
    }

    private MetadataUnavailableException KeyRejected()
    {
        _hub.SetRatingsKeyState(KeyState.Rejected);
        _hub.Log(ActivityLevel.Error, "OMDb rejected the API key.");
        return new MetadataUnavailableException(UnavailableReason.KeyRejected, "OMDb rejected the API key.");
    }

    /// <summary>"N/A" is OMDb's word for no rating; it is "no rating", not a zero.</summary>
    private static ImdbRating? RatingOf(string? rating, string? votes)
    {
        if (!double.TryParse(rating, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value <= 0) return null;

        var count = int.TryParse(votes?.Replace(",", "", StringComparison.Ordinal), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        return new ImdbRating(value, count);
    }
}
