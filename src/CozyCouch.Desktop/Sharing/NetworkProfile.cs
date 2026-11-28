using System.Runtime.InteropServices;
using CozyCouch.Core.Remote;

namespace CozyCouch.Desktop.Sharing;

/// <summary>Reads how Windows has classed this PC's connection, through the Network List Manager.</summary>
public static class NetworkProfile
{
    private const int PublicCategory = 0; // NLM_NETWORK_CATEGORY_PUBLIC

    private static readonly Guid NetworkListManager = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");

    /// <summary>Whether a network that devices could connect over is Public, where Windows blocks them.</summary>
    public static bool IsPublic()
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

        var routed = LocalNetwork.Adapters()
            .Where(a => a is { IsPhysical: true, HasGateway: true })
            .Select(a => Guid.TryParse(a.Id, out var id) ? id : Guid.Empty)
            .ToHashSet();
        return Warns(connections, routed);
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
