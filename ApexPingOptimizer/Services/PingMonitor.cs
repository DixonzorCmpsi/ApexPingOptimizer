using System.Net;
using System.Net.NetworkInformation;

namespace ApexPingOptimizer.Services;

public sealed class PingMonitor : IDisposable
{
    private readonly IPAddress _host;
    private readonly Action<int?> _onSample;
    private CancellationTokenSource? _cts;

    private PingMonitor(IPAddress host, Action<int?> onSample)
    {
        _host = host;
        _onSample = onSample;
    }

    public static PingMonitor? TryCreate(string ip, Action<int?> onSample)
        => IpGuard.TryParsePublic(ip, out var addr) ? new PingMonitor(addr, onSample) : null;

    public void Start()
    {
        Stop();
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    public void Stop()
    {
        var cts = _cts;
        _cts = null;
        if (cts is null) return;
        try { cts.Cancel(); } catch { }
        cts.Dispose();
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var ping = new Ping();
        var payload = new byte[32];
        while (!ct.IsCancellationRequested)
        {
            int? sample = null;
            try
            {
                var reply = await ping.SendPingAsync(_host, 1500, payload).WaitAsync(ct);
                if (reply.Status == IPStatus.Success) sample = (int)reply.RoundtripTime;
            }
            catch (OperationCanceledException) { return; }
            catch { sample = null; }

            _onSample(sample);

            try { await Task.Delay(1000, ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    public void Dispose() => Stop();
}
