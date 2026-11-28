using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace CozyCouch.Core.Remote;

/// <param name="Address">Host and port with no scheme, as in <see cref="ServerEndpoint.Addresses"/>.</param>
/// <param name="Name">Null unless the server is waiting for a new device.</param>
public sealed record FoundServer(string Address, string Fingerprint, string? Name, int Api);

/// <summary>Looks for servers on the local network.</summary>
public interface IServerFinder
{
    /// <summary>
    /// Whoever answers, one entry per certificate. Nothing here proves who answered: only the certificate pin of a later
    /// connection does. Empty when nobody does, or when there is no network to ask on.
    /// </summary>
    /// <param name="fingerprint">Asks for this server alone, or for every server when null.</param>
    Task<IReadOnlyList<FoundServer>> FindAsync(string? fingerprint, CancellationToken ct);
}

/// <summary>Broadcasts <see cref="Discovery"/> probes and gathers the replies.</summary>
/// <param name="targets">Where to send, or null for the broadcast address of every network this PC is on.</param>
/// <param name="window">How long to listen, or null for two seconds.</param>
public sealed class ServerFinder(Func<IReadOnlyList<IPEndPoint>>? targets = null, TimeSpan? window = null) : IServerFinder
{
    // A datagram can be lost, so the question goes out more than once across the window.
    private const int Sends = 3;
    private const int NonceBytes = 16;

    // Far more than a home has. Anyone on the network can reply with made-up certificates without end.
    private const int MostServers = 32;

    private static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(2);

    private readonly Func<IReadOnlyList<IPEndPoint>> _targets = targets ?? Broadcasts;
    private readonly TimeSpan _window = window ?? DefaultWindow;

    public async Task<IReadOnlyList<FoundServer>> FindAsync(string? fingerprint, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Reading the adapters takes Windows a moment, and the caller may be the UI thread.
        var to = await Task.Run(_targets, ct);
        if (to.Count == 0) return [];

        UdpClient socket;
        try
        {
            socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        }
        catch (SocketException)
        {
            return [];
        }

        using (socket)
        {
            var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(NonceBytes));
            using var over = CancellationTokenSource.CreateLinkedTokenSource(ct);
            over.CancelAfter(_window);

            var asking = AskAsync(socket, to, Discovery.Probe(nonce, fingerprint), over.Token);
            var found = await ListenAsync(socket, nonce, fingerprint, over.Token);
            await asking;
            ct.ThrowIfCancellationRequested();
            return found;
        }
    }

    private static IReadOnlyList<IPEndPoint> Broadcasts() =>
        [.. LocalNetwork.Adapters().Select(a => new IPEndPoint(LocalNetwork.Broadcast(a), Discovery.Port)).Distinct()];

    private static async Task<IReadOnlyList<FoundServer>> ListenAsync(UdpClient socket, string nonce, string? wanted, CancellationToken ct)
    {
        var found = new Dictionary<string, FoundServer>(StringComparer.OrdinalIgnoreCase);
        while (!ct.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await socket.ReceiveAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException e) when (e.SocketErrorCode is SocketError.ConnectionReset or SocketError.MessageSize)
            {
                // Windows reports an earlier send nobody listened for, or an oversize datagram, on the next receive.
                continue;
            }
            catch (SocketException)
            {
                break;
            }

            if (Discovery.ReadReply(received.Buffer) is not { } reply || reply.Nonce != nonce) continue;
            if (wanted is not null && !string.Equals(reply.Fingerprint, wanted, StringComparison.OrdinalIgnoreCase)) continue;

            // A server reached over two networks answers on both. The reply that carries its name is the one to keep.
            var known = found.GetValueOrDefault(reply.Fingerprint);
            if (known is null ? found.Count >= MostServers : known.Name is not null || reply.Name is null) continue;

            var address = string.Create(CultureInfo.InvariantCulture, $"{received.RemoteEndPoint.Address}:{reply.Port}");
            found[reply.Fingerprint] = new FoundServer(address, reply.Fingerprint.ToLowerInvariant(), reply.Name, reply.Api);
        }

        return [.. found.Values];
    }

    private async Task AskAsync(UdpClient socket, IReadOnlyList<IPEndPoint> to, byte[] probe, CancellationToken ct)
    {
        try
        {
            for (var sent = 0; sent < Sends; sent++)
            {
                foreach (var target in to)
                {
                    try
                    {
                        await socket.SendAsync(probe, target, ct);
                    }
                    catch (Exception e) when (e is SocketException or NotSupportedException or ArgumentException)
                    {
                        // One network that can't be sent to, such as an adapter just unplugged, says nothing about the rest.
                    }
                }

                await Task.Delay(_window / Sends, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // The window closed.
        }
    }
}
