namespace CozyCouch.Core.Metadata;

public enum UnavailableReason { Offline, NoKey, KeyRejected, ServerError, RateLimited }

/// <summary>
/// The metadata source could not answer. Messages never contain the API key or the request URL.
/// </summary>
/// <param name="retryAt">For <see cref="UnavailableReason.RateLimited"/>: when a request would next be allowed, if known.</param>
public sealed class MetadataUnavailableException(UnavailableReason reason, string? message = null, DateTimeOffset? retryAt = null)
    : Exception(message ?? $"Metadata unavailable: {reason}.")
{
    public UnavailableReason Reason { get; } = reason;

    public DateTimeOffset? RetryAt { get; } = retryAt;
}
