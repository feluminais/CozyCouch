using System.Diagnostics;
using System.Net;

namespace CozyCouch.Desktop.Sharing;

/// <summary>
/// Whether one of this PC's addresses is on a network Windows calls Public, read at most every few seconds. Asked as
/// each connection arrives, so it never waits long: Windows not answering is an answer of its own. Any thread may ask.
/// </summary>
/// <param name="read">The addresses on Public networks now.</param>
/// <param name="time">The clock.</param>
/// <param name="limit">How long a read may take, or null for the usual time.</param>
public sealed class PublicNetworks(Func<IReadOnlySet<IPAddress>> read, TimeProvider time, TimeSpan? limit = null)
{
    private static readonly TimeSpan ReadLasts = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _limit = limit ?? TimeSpan.FromSeconds(2);
    private readonly Lock _gate = new();
    private Task<IReadOnlySet<IPAddress>?>? _reading;
    private long _started;

    /// <returns>Whether the address is on a Public network, or null when Windows won't say.</returns>
    public bool? Holds(IPAddress local)
    {
        Task<IReadOnlySet<IPAddress>?> reading;
        lock (_gate)
        {
            // A read still under way is waited on again: starting another beside a hung one would only pile them up.
            if (_reading is null || (_reading.IsCompleted && time.GetElapsedTime(_started) >= ReadLasts))
            {
                _started = time.GetTimestamp();
                _reading = Task.Run(Read);
            }

            reading = _reading;
        }

        return reading.Wait(_limit) ? reading.GetAwaiter().GetResult()?.Contains(NetworkProfile.Plain(local)) : null;
    }

    private IReadOnlySet<IPAddress>? Read()
    {
        try
        {
            return read();
        }
        catch (Exception e)
        {
            Trace.TraceWarning($"Reading the network profile failed: {e.GetType().Name}");
            return null;
        }
    }
}
