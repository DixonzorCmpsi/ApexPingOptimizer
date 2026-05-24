using System.Net;
using System.Net.Sockets;

namespace ApexPingOptimizer.Services;

/// <summary>
/// Validates that an IP string is a public unicast address before any ping is sent.
/// Rejects hostnames, IPv6 (Apex datacenters are all v4), private RFC1918 ranges,
/// loopback, link-local, multicast, and CGNAT. This prevents the tool from being
/// repurposed (via a tampered servers.json) as an internal-network ICMP scanner.
/// </summary>
public static class IpGuard
{
    public static bool TryParsePublic(string input, out IPAddress address)
    {
        address = IPAddress.None;
        if (string.IsNullOrWhiteSpace(input)) return false;
        if (!IPAddress.TryParse(input.Trim(), out var ip)) return false;
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        if (IsBlocked(ip)) return false;
        address = ip;
        return true;
    }

    public static bool IsBlocked(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return true;
        var b = ip.GetAddressBytes();

        if (b[0] == 0)   return true;
        if (b[0] == 10)  return true;
        if (b[0] == 127) return true;
        if (b[0] == 169 && b[1] == 254) return true;
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
        if (b[0] == 192 && b[1] == 168) return true;
        if (b[0] == 192 && b[1] == 0   && b[2] == 0)   return true;
        if (b[0] == 192 && b[1] == 0   && b[2] == 2)   return true;
        if (b[0] == 198 && (b[1] == 18 || b[1] == 19)) return true;
        if (b[0] == 198 && b[1] == 51  && b[2] == 100) return true;
        if (b[0] == 203 && b[1] == 0   && b[2] == 113) return true;
        if (b[0] == 100 && b[1] >= 64  && b[1] <= 127) return true;
        if (b[0] >= 224) return true;

        return false;
    }
}
