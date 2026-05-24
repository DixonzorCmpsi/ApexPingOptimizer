using System.Net.NetworkInformation;
using ApexPingOptimizer.Models;

namespace ApexPingOptimizer.Services;

public sealed class PingScanner
{
    private const int PingsPerServer = 5;
    private const int TimeoutMs = 1500;
    private static readonly byte[] Payload = new byte[32];

    public async Task ScanAsync(IEnumerable<Server> servers, IProgress<Server>? progress = null, CancellationToken ct = default)
    {
        var tasks = servers.Select(s => ScanOneAsync(s, progress, ct));
        await Task.WhenAll(tasks);
    }

    public async Task ScanOneAsync(Server server, IProgress<Server>? progress = null, CancellationToken ct = default)
    {
        if (!IpGuard.TryParsePublic(server.Ip, out var addr))
        {
            server.MinPing = null;
            server.AvgPing = null;
            server.Jitter  = null;
            server.LossPct = 100;
            server.Status  = "Rejected (not a public IPv4)";
            progress?.Report(server);
            return;
        }

        server.Status = "Pinging…";
        progress?.Report(server);

        var samples = new List<long>(PingsPerServer);
        int lost = 0;

        using var ping = new Ping();
        for (int i = 0; i < PingsPerServer; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var reply = await ping.SendPingAsync(addr, TimeoutMs, Payload).WaitAsync(ct);
                if (reply.Status == IPStatus.Success) samples.Add(reply.RoundtripTime);
                else lost++;
            }
            catch
            {
                lost++;
            }

            if (i < PingsPerServer - 1) await Task.Delay(120, ct);
        }

        if (samples.Count == 0)
        {
            server.MinPing = null;
            server.AvgPing = null;
            server.Jitter  = null;
            server.LossPct = 100;
            server.Status  = "Unreachable";
        }
        else
        {
            server.MinPing = (int)samples.Min();
            server.AvgPing = (int)samples.Average();
            server.Jitter  = (int)(samples.Max() - samples.Min());
            server.LossPct = (int)Math.Round(100.0 * lost / PingsPerServer);
            server.Status  = $"{server.AvgPing} ms · jitter {server.Jitter}ms · loss {server.LossPct}%";
        }

        progress?.Report(server);
    }
}
