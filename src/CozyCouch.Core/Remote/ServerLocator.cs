using System.Diagnostics;
using CozyCouch.Core.Settings;

namespace CozyCouch.Core.Remote;

/// <summary>Where a client turns when none of a server's saved addresses works.</summary>
public interface IServerLocator
{
    /// <summary>Addresses the server may be at now. Nothing proves any of them: the certificate pin decides.</summary>
    Task<IReadOnlyList<string>> LocateAsync(CancellationToken ct);

    /// <summary>One of those addresses answered with the pinned certificate, so it is worth keeping.</summary>
    void Reached(string address);
}

/// <summary>Looks for one server on the local network, by its certificate's fingerprint.</summary>
/// <param name="finder">What searches.</param>
/// <param name="fingerprint">The server's.</param>
/// <param name="reached">Told an address that worked, on whichever thread found out.</param>
/// <param name="time">The clock, or null for the real one.</param>
public sealed class ServerLocator(IServerFinder finder, string fingerprint, Action<string> reached, TimeProvider? time = null) : IServerLocator
{
    // Requests fail in bunches while a server is away, and one search answers them all.
    private static readonly TimeSpan Rest = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private Task<IReadOnlyList<FoundServer>>? _search;
    private long _searchedAt;

    public async Task<IReadOnlyList<string>> LocateAsync(CancellationToken ct)
    {
        Task<IReadOnlyList<FoundServer>> search;
        lock (_gate)
        {
            if (_search is null || (_search.IsCompleted && _time.GetElapsedTime(_searchedAt) >= Rest))
            {
                // Shared, so no one caller's giving up ends it. A search ends by itself after its window.
                _search = Task.Run(() => finder.FindAsync(fingerprint, CancellationToken.None), CancellationToken.None);
                _searchedAt = _time.GetTimestamp();
            }

            search = _search;
        }

        var found = await search.WaitAsync(ct).ConfigureAwait(false);
        return [.. found.Select(server => server.Address)];
    }

    public void Reached(string address)
    {
        try
        {
            reached(address);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not saved: the next start searches again.
            Trace.TraceWarning($"Saving the server's address failed: {e.GetType().Name}");
        }
    }
}

/// <summary>The saved server's addresses, as they change.</summary>
public static class ConnectionAddresses
{
    // Enough for a home address, a public one and a few the router has handed out since.
    private const int Most = 8;

    /// <summary>
    /// Puts an address first among the saved server's. Nothing else about the connection changes, and nothing at all
    /// when the saved server is another one.
    /// </summary>
    public static void Remember(SettingsStore settings, string fingerprint, string address)
    {
        if (!IsNews(settings.Load().Connection)) return;

        // Decided again inside the update: a sign-out may have been saved meanwhile.
        settings.Update(s => !IsNews(s.Connection) ? s : s with
        {
            Connection = s.Connection! with
            {
                Endpoint = s.Connection.Endpoint with
                {
                    Addresses =
                    [
                        .. new[] { address }
                            .Concat(s.Connection.Endpoint.Addresses.Where(other => !string.Equals(other, address, StringComparison.OrdinalIgnoreCase)))
                            .Take(Most),
                    ],
                },
            },
        });

        bool IsNews(StoredConnection? saved) =>
            saved?.Endpoint is { Addresses: { } addresses } endpoint
            && string.Equals(endpoint.Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase)
            && (addresses.Count == 0 || !string.Equals(addresses[0], address, StringComparison.OrdinalIgnoreCase));
    }
}
