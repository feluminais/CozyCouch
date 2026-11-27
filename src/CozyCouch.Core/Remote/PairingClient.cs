using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography;
using System.Text.Json;
using CozyCouch.Core.Accounts;

namespace CozyCouch.Core.Remote;

/// <summary>
/// Joins a server on the local network with the 6-digit code it shows. There is no certificate to pin yet, so the
/// connection takes whatever the server presents, holds it to that for the rest of the exchange, and trusts nothing
/// until the server has shown, by way of the code, that it saw the same one. This client asks for nothing else.
/// </summary>
public static class PairingClient
{
    private const int MaxReplyBytes = 64 * 1024;

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    // For the whole exchange, which includes the arithmetic at both ends.
    private static readonly TimeSpan ExchangeTimeout = TimeSpan.FromSeconds(30);

    /// <returns>An invite to redeem, with <paramref name="address"/> as the first one to try.</returns>
    /// <param name="address">Host and port with no scheme.</param>
    /// <param name="code">The six digits.</param>
    /// <exception cref="ApiException">
    /// <see cref="ApiErrorCode.WrongCode"/>; <see cref="ApiErrorCode.NotFound"/> when the server shows no code, or no
    /// longer the one this exchange began with; <see cref="ApiErrorCode.Busy"/>.
    /// </exception>
    /// <exception cref="ServerUnreachableException">No usable answer.</exception>
    /// <exception cref="IdentityChangedException">What answered couldn't show it holds the certificate it presented.</exception>
    public static async Task<InvitePayload> PairAsync(string address, string code, CancellationToken ct)
    {
        if (!Uri.TryCreate($"https://{address}/api/v1/", UriKind.Absolute, out var root) || address.Length == 0)
            throw new ServerUnreachableException();

        string? seen = null;
        var changed = false;
        using var handler = new SocketsHttpHandler
        {
            ConnectTimeout = ConnectTimeout,
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            SslOptions = new SslClientAuthenticationOptions
            {
                // Nothing to check it against yet. The tags at the end do that, so a second certificate ends the exchange.
                RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                {
                    if (certificate is null) return false;

                    var presented = Convert.ToHexStringLower(certificate.GetCertHash(HashAlgorithmName.SHA256));
                    var first = Interlocked.CompareExchange(ref seen, presented, null) ?? presented;
                    if (first == presented) return true;

                    changed = true;
                    return false;
                },
            },
        };
        using var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = MaxReplyBytes };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ExchangeTimeout);

        try
        {
            var exchange = await Task.Run(() => new PairingExchange(PairingSide.Device, code), limit.Token);

            var first = await PostAsync<PairRound1Reply>(http, new Uri(root, "pair/round1"), new PairRound1Request(exchange.Round1), limit.Token);
            if (first is not { Session: { } session, Round1: { } theirs }) throw new ServerUnreachableException();

            var mine = await Task.Run(() => exchange.Receive(theirs), limit.Token);
            var second = await PostAsync<PairRound2Reply>(http, new Uri(root, "pair/round2"), new PairRound2Request(session, mine), limit.Token);
            if (second.Round2 is null) throw new ServerUnreachableException();

            await Task.Run(() => exchange.Receive(second.Round2), limit.Token);
            var fingerprint = seen ?? throw new ServerUnreachableException();
            var confirm = new PairConfirmRequest(session, exchange.Tag(PairingSide.Device, session, fingerprint));
            var reply = await PostAsync<PairConfirmReply>(http, new Uri(root, "pair/confirm"), confirm, limit.Token);

            if (reply.Tag is null || !PairingExchange.TagsMatch(reply.Tag, exchange.Tag(PairingSide.Server, session, fingerprint)))
                throw new IdentityChangedException();
            if (reply.Invite is null || !InviteString.TryDecode(reply.Invite, out var invite)) throw new ServerUnreachableException();
            if (!string.Equals(invite.Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase)) throw new IdentityChangedException();

            // The address that just worked goes first.
            string[] addresses = [address, .. invite.Addresses.Where(other => !string.Equals(other, address, StringComparison.OrdinalIgnoreCase))];
            return invite with { Addresses = addresses };
        }
        catch (Exception e) when (e is HttpRequestException or IOException or PairingMessageException or JsonException
            || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            if (changed) throw new IdentityChangedException();

            throw new ServerUnreachableException(e);
        }
    }

    private static async Task<T> PostAsync<T>(HttpClient http, Uri url, object body, CancellationToken ct)
    {
        using var content = JsonContent.Create(body, body.GetType(), options: ApiJson.Options);
        using var response = await http.PostAsync(url, content, ct);

        if (response.StatusCode == HttpStatusCode.OK)
            return await response.Content.ReadFromJsonAsync<T>(ApiJson.Options, ct) ?? throw new ServerUnreachableException();

        // With no code this didn't come from the API.
        var error = await response.Content.ReadFromJsonAsync<ApiErrorBody>(ApiJson.Options, ct);
        throw error is null ? new ServerUnreachableException() : new ApiException(error.Code);
    }
}
