using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using ReelCabin.Core.Remote;

namespace ReelCabin.Server;

/// <summary>
/// Answers <see cref="Discovery"/> probes while the server listens, so a device on the same network can find it. Anyone
/// can send one, so it answers only neighbours, a few times a second each, with a datagram no bigger than its limit.
/// </summary>
/// <param name="describe">The HTTPS port, the certificate's fingerprint, and the name while a new device is expected.</param>
/// <param name="isLocal">Whether an address is on one of this PC's own networks.</param>
/// <param name="time">The clock.</param>
internal sealed class DiscoveryResponder(
    Func<(int Port, string Fingerprint, string? Name)> describe, Func<IPAddress, bool> isLocal, TimeProvider time) : IAsyncDisposable
{
    private const int RepliesPerSecond = 10;

    // A home has far fewer. Made-up source addresses must not grow the table, and forgetting them all costs nothing.
    private const int MostSources = 256;

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan AdaptersLast = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private readonly Dictionary<IPAddress, (long Started, int Sent)> _sources = [];
    private UdpClient? _socket;
    private Task _listening = Task.CompletedTask;

    /// <summary>The UDP port, or null while not listening.</summary>
    public int? Port => (_socket?.Client.LocalEndPoint as IPEndPoint)?.Port;

    /// <summary>The check for a real network: this PC's adapters, read at most every few seconds.</summary>
    public static Func<IPAddress, bool> OnThisNetwork(TimeProvider time)
    {
        var adapters = Adapters(time);
        return address => LocalNetwork.IsOnSubnet(address, adapters());
    }

    /// <summary>Like <see cref="OnThisNetwork"/>, leaving out networks whose address of this PC's is refused.</summary>
    public static Func<IPAddress, bool> OnAcceptedNetwork(TimeProvider time, Func<IPAddress, bool> refuses)
    {
        var adapters = Adapters(time);
        return address => Answers(address, adapters(), refuses);
    }

    /// <summary>
    /// Whether the sender is on the network of an adapter that isn't refused. Only the sender's own are asked about, since
    /// asking counts as turning something away.
    /// </summary>
    public static bool Answers(IPAddress sender, IReadOnlyList<LocalAdapter> adapters, Func<IPAddress, bool> refuses) =>
        adapters.Any(adapter => LocalNetwork.IsOnSubnet(sender, [adapter]) && !refuses(adapter.Address));

    private static Func<IReadOnlyList<LocalAdapter>> Adapters(TimeProvider time)
    {
        var gate = new Lock();
        IReadOnlyList<LocalAdapter> adapters = [];
        long? read = null;
        return () =>
        {
            lock (gate)
            {
                if (read is not { } at || time.GetElapsedTime(at) >= AdaptersLast)
                {
                    adapters = LocalNetwork.Adapters();
                    read = time.GetTimestamp();
                }

                return adapters;
            }
        };
    }

    /// <returns>The datagram to send back, or null to stay silent.</returns>
    public byte[]? Answer(ReadOnlySpan<byte> datagram, IPEndPoint from)
    {
        if (Discovery.ReadProbe(datagram) is not { } probe || !MayReply(from.Address) || !isLocal(from.Address)) return null;

        var (port, fingerprint, name) = describe();
        if (probe.Fingerprint is { } wanted && !string.Equals(wanted, fingerprint, StringComparison.OrdinalIgnoreCase)) return null;

        return Discovery.Reply(probe.Nonce, port, fingerprint, name);
    }

    /// <returns>False when the port can't be bound. The server works without discovery, so that is no failure of sharing.</returns>
    public bool TryStart(IPAddress bind, int port)
    {
        var socket = new UdpClient(AddressFamily.InterNetwork) { ExclusiveAddressUse = true };
        try
        {
            socket.Client.Bind(new IPEndPoint(bind, port));
        }
        catch (SocketException e)
        {
            socket.Dispose();
            Trace.TraceWarning($"Discovery couldn't start: {e.SocketErrorCode}");
            return false;
        }

        _socket = socket;
        _listening = Task.Run(() => ListenAsync(socket));
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        var socket = _socket;
        _socket = null;
        socket?.Dispose();
        await _listening.ConfigureAwait(false);
    }

    private bool MayReply(IPAddress source)
    {
        lock (_gate)
        {
            var now = time.GetTimestamp();
            if (!_sources.TryGetValue(source, out var seen) || time.GetElapsedTime(seen.Started, now) >= Second)
            {
                if (_sources.Count >= MostSources) _sources.Clear();
                _sources[source] = (now, 1);
                return true;
            }

            if (seen.Sent >= RepliesPerSecond) return false;

            _sources[source] = seen with { Sent = seen.Sent + 1 };
            return true;
        }
    }

    // Ends when the socket is disposed. Nothing awaits it before then, so nothing it meets may escape.
    private async Task ListenAsync(UdpClient socket)
    {
        while (true)
        {
            try
            {
                var received = await socket.ReceiveAsync().ConfigureAwait(false);
                if (Answer(received.Buffer, received.RemoteEndPoint) is { } reply)
                    await socket.SendAsync(reply, received.RemoteEndPoint).ConfigureAwait(false);
            }
            catch (SocketException e) when (_socket == socket && e.SocketErrorCode is SocketError.ConnectionReset
                or SocketError.MessageSize or SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.AccessDenied)
            {
                // Windows reports a reply nobody was there to take on the next receive. One bad datagram or route ends nothing.
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                if (_socket == socket) Trace.TraceWarning($"Discovery stopped: {e.GetType().Name}");
                return;
            }
        }
    }
}
