using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using ReelCabin.Core.Remote;

namespace ReelCabin.Desktop.Sharing;

/// <summary>Reads how Windows has classed this PC's connection, through the Network List Manager.</summary>
public static class NetworkProfile
{
    private const int PublicCategory = 0; // NLM_NETWORK_CATEGORY_PUBLIC

    private static readonly Guid NetworkListManager = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");

    /// <summary>Whether a network that devices could connect over is Public, where Windows blocks them.</summary>
    public static bool IsPublic()
    {
        var routed = LocalNetwork.Adapters()
            .Where(a => a is { IsPhysical: true, HasGateway: true })
            .Select(a => Guid.TryParse(a.Id, out var id) ? id : Guid.Empty)
            .ToHashSet();
        return Warns(Connections(), routed);
    }

    /// <summary>The addresses of this PC that are on a network Windows calls Public. Throws when Windows won't say.</summary>
    public static IReadOnlySet<IPAddress> PublicAddresses()
    {
        var open = Connections().Where(c => c.Public).Select(c => c.Adapter).ToHashSet();
        var adapters = NetworkInterface.GetAllNetworkInterfaces()
            .Select(a => (Guid.TryParse(a.Id, out var id) ? id : Guid.Empty,
                (IReadOnlyList<IPAddress>)[.. a.GetIPProperties().UnicastAddresses.Select(u => u.Address)]));
        return AddressesOn(open, adapters);
    }

    /// <summary>The addresses of the adapters named, each in its <see cref="Plain"/> form.</summary>
    public static IReadOnlySet<IPAddress> AddressesOn(
        IReadOnlySet<Guid> named, IEnumerable<(Guid Adapter, IReadOnlyList<IPAddress> Addresses)> adapters) =>
        adapters.Where(a => named.Contains(a.Adapter)).SelectMany(a => a.Addresses).Select(Plain).ToHashSet();

    /// <summary>An address as it compares: IPv4 as IPv4, and IPv6 without the number of the adapter it came through.</summary>
    public static IPAddress Plain(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4()
        : address.AddressFamily == AddressFamily.InterNetworkV6 ? new IPAddress(address.GetAddressBytes())
        : address;

    private static List<(Guid Adapter, bool Public, bool Internet)> Connections()
    {
        dynamic manager = Activator.CreateInstance(Type.GetTypeFromCLSID(NetworkListManager, throwOnError: true)!)!;
        var connections = new List<(Guid Adapter, bool Public, bool Internet)>();
        foreach (object connection in manager.GetNetworkConnections())
        {
            dynamic network = ((dynamic)connection).GetNetwork();
            // Late binding can't return a GUID, so the adapter's id is read through the interface.
            connections.Add((((INetworkConnection)connection).GetAdapterId(), (int)network.GetCategory() == PublicCategory,
                (bool)network.IsConnectedToInternet));
        }

        return connections;
    }

    /// <summary>
    /// A Public network matters when it reaches the internet or has a router, with or without internet. Virtual
    /// adapters are Public with neither, and warning about those would be wrong.
    /// </summary>
    /// <param name="connections">Each connected adapter, whether its network is Public and whether it reaches the internet.</param>
    /// <param name="routed">The physical adapters with a router.</param>
    public static bool Warns(IEnumerable<(Guid Adapter, bool Public, bool Internet)> connections, IReadOnlySet<Guid> routed) =>
        connections.Any(c => c.Public && (c.Internet || routed.Contains(c.Adapter)));

    // netlistmgr.h, up to the one method used. The order is the interface's own, so none can be left out.
    [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetworkConnection
    {
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object GetNetwork();

        bool IsConnectedToInternet { [return: MarshalAs(UnmanagedType.VariantBool)] get; }

        bool IsConnected { [return: MarshalAs(UnmanagedType.VariantBool)] get; }

        int GetConnectivity();

        Guid GetConnectionId();

        Guid GetAdapterId();
    }
}
