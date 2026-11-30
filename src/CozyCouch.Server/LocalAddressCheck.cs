using System.Net;
using Microsoft.AspNetCore.Connections;

namespace CozyCouch.Server;

/// <summary>Drops a connection by the address of this PC it arrived on, which says which network it came over.</summary>
/// <param name="refuses">Whether to turn away what arrives on an address.</param>
internal sealed class LocalAddressCheck(Func<IPAddress, bool> refuses)
{
    public ConnectionDelegate Wrap(ConnectionDelegate next) => connection =>
    {
        // Listening on every address gives an IPv4 one in its IPv6 form.
        if (connection.LocalEndPoint is IPEndPoint { Address: var local }
            && refuses(local.IsIPv4MappedToIPv6 ? local.MapToIPv4() : local))
        {
            connection.Abort();
            return Task.CompletedTask;
        }

        return next(connection);
    };
}
