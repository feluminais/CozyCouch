using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ReelCabin.Core.Remote;

/// <summary>One IPv4 address of this PC and what is known about the adapter that holds it.</summary>
/// <param name="Id">Windows' id of the adapter, a GUID in braces.</param>
/// <param name="HasGateway">A router sits on this network.</param>
/// <param name="IsPhysical">Ethernet or Wi-Fi by type. A virtual adapter can claim the same, but rarely has a gateway.</param>
public sealed record LocalAdapter(string Id, IPAddress Address, IPAddress Mask, bool HasGateway, bool IsPhysical);

/// <summary>The networks this PC is on. IPv4 only: discovery broadcasts, which IPv6 doesn't have.</summary>
public static class LocalNetwork
{
    /// <summary>Every address of every adapter that is up, loopback and tunnels aside. Empty when Windows won't say.</summary>
    public static IReadOnlyList<LocalAdapter> Adapters()
    {
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces().Where(IsInUse).SelectMany(AddressesOf)];
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    /// <summary>Where a datagram for everyone on the adapter's network goes.</summary>
    public static IPAddress Broadcast(LocalAdapter adapter)
    {
        var address = adapter.Address.GetAddressBytes();
        var mask = adapter.Mask.GetAddressBytes();
        return new IPAddress([.. address.Select((part, i) => (byte)(part | ~mask[i]))]);
    }

    /// <summary>Whether the caller is on one of these networks, and so not somewhere out on the internet.</summary>
    public static bool IsOnSubnet(IPAddress remote, IReadOnlyList<LocalAdapter> adapters)
    {
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        if (remote.AddressFamily != AddressFamily.InterNetwork) return false;

        var caller = remote.GetAddressBytes();
        return adapters.Any(adapter =>
        {
            var address = adapter.Address.GetAddressBytes();
            var mask = adapter.Mask.GetAddressBytes();
            // An adapter with no mask would otherwise take the whole internet for its network.
            return mask.Any(part => part != 0) && caller.Select((part, i) => (part & mask[i]) == (address[i] & mask[i])).All(same => same);
        });
    }

    /// <summary>Whether an address is of a kind the internet doesn't route: this PC, a home or office network, a link.</summary>
    public static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily != AddressFamily.InterNetwork) return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;

        return address.GetAddressBytes() is [10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..] or [169, 254, ..];
    }

    /// <summary>The addresses another device on a router's network can connect to.</summary>
    public static IReadOnlyList<string> Reachable(IReadOnlyList<LocalAdapter> adapters) =>
        [.. adapters.Where(a => a is { IsPhysical: true, HasGateway: true }).Select(a => a.Address.ToString()).Distinct(StringComparer.Ordinal)];

    private static bool IsInUse(NetworkInterface adapter) =>
        adapter.OperationalStatus == OperationalStatus.Up
        && adapter.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel);

    private static IEnumerable<LocalAdapter> AddressesOf(NetworkInterface adapter)
    {
        var properties = adapter.GetIPProperties();
        var gateway = properties.GatewayAddresses.Any(g =>
            g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
        var physical = adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
            or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Wireless80211;

        return properties.UnicastAddresses
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => new LocalAdapter(adapter.Id, a.Address, a.IPv4Mask, gateway, physical));
    }
}
