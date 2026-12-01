using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Stramp.Remote;

/// <summary>Finds the address a phone on the same network should use to reach this computer.</summary>
/// <remarks>
/// Only IPv4 addresses of interfaces that are up are considered. Interfaces with a default gateway come
/// first, since virtual adapters (Hyper-V, WSL, VirtualBox host-only) usually have none, and private-range
/// addresses come before public ones. Link-local addresses are left out: a phone cannot reach them.
/// </remarks>
public static class RemoteAddresses
{
    public static IReadOnlyList<IPAddress> FindLanAddresses()
    {
        var found = new List<(IPAddress Address, int Rank)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up
                || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            var properties = nic.GetIPProperties();
            var hasGateway = properties.GatewayAddresses.Any(gateway =>
                gateway.Address.AddressFamily == AddressFamily.InterNetwork
                && !gateway.Address.Equals(IPAddress.Any));
            foreach (var unicast in properties.UnicastAddresses)
            {
                var address = unicast.Address;
                if (address.AddressFamily != AddressFamily.InterNetwork
                    || IPAddress.IsLoopback(address) || IsLinkLocal(address))
                    continue;

                found.Add((address, (hasGateway ? 0 : 2) + (IsPrivate(address) ? 0 : 1)));
            }
        }

        return found.OrderBy(entry => entry.Rank).Select(entry => entry.Address).Distinct().ToList();
    }

    private static bool IsLinkLocal(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 169 && bytes[1] == 254;
    }

    private static bool IsPrivate(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
               || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
               || (bytes[0] == 192 && bytes[1] == 168);
    }
}
