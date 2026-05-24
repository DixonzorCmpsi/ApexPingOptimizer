using System.IO;
using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace ApexPingOptimizer.Services;

/// <summary>
/// Applies a fixed set of well-known Windows registry tweaks that reduce latency for
/// UDP-based games like Apex Legends. Every write goes through <see cref="RegistryGuard"/>,
/// which enforces an allowlist of (path, name, kind) — so even an attacker who can drop
/// a malicious backup file cannot reach arbitrary registry locations.
///
/// The backup file is encrypted with DPAPI (Windows per-user data protection) so it
/// cannot be silently swapped or modified by another process.
/// </summary>
public sealed class NetworkTweaks
{
    public static readonly string BackupPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ApexPingOptimizer",
        "tweak_backup.dat");

    public sealed class TweakEntry
    {
        public string Path { get; set; } = "";
        public string Name { get; set; } = "";
        public RegistryValueKind Kind { get; set; }
        public int? OriginalValue { get; set; }
        public bool DidNotExist { get; set; }
    }

    public sealed class TweakReport
    {
        public List<TweakEntry> Entries { get; set; } = new();
        public DateTime AppliedAt { get; set; }
        public string MachineName { get; set; } = Environment.MachineName;
        public int Version { get; set; } = 1;
    }

    public bool HasBackup => File.Exists(BackupPath);

    public List<string> Apply()
    {
        var report = new TweakReport { AppliedAt = DateTime.UtcNow };
        var notes  = new List<string>();

        foreach (var guid in GetActiveAdapterGuids())
        {
            var subkey = $@"{RegistryGuard.TcpipInterfaces}\{guid}";
            BackupAndSet(report, subkey, "TcpAckFrequency", 1);
            BackupAndSet(report, subkey, "TCPNoDelay",      1);
            BackupAndSet(report, subkey, "TcpDelAckTicks",  0);
            notes.Add($"  Adapter {guid}: TcpAckFrequency=1, TCPNoDelay=1, TcpDelAckTicks=0");
        }

        BackupAndSet(report, RegistryGuard.MultimediaProfile, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF));
        BackupAndSet(report, RegistryGuard.MultimediaProfile, "SystemResponsiveness",   0);
        notes.Add("  Multimedia: NetworkThrottlingIndex=0xFFFFFFFF, SystemResponsiveness=0");

        BackupAndSet(report, RegistryGuard.PschedRoot, "NonBestEffortLimit", 0);
        notes.Add("  QoS Psched: NonBestEffortLimit=0");

        SecureStore.Save(BackupPath, report);
        return notes;
    }

    public List<string> Revert()
    {
        var report = SecureStore.Load<TweakReport>(BackupPath)
            ?? throw new InvalidOperationException("No backup found — nothing to revert.");

        var notes = new List<string>();
        foreach (var entry in report.Entries)
        {
            if (!RegistryGuard.IsAllowed(entry.Path, entry.Name, entry.Kind))
            {
                notes.Add($"  ⚠ skipped {entry.Path}\\{entry.Name} — outside whitelist");
                continue;
            }

            if (entry.DidNotExist)
            {
                RegistryGuard.SafeDelete(entry.Path, entry.Name);
                notes.Add($"  {entry.Path}\\{entry.Name} → deleted (didn't exist originally)");
            }
            else if (entry.OriginalValue is int v)
            {
                RegistryGuard.SafeSet(entry.Path, entry.Name, v, entry.Kind);
                notes.Add($"  {entry.Path}\\{entry.Name} → {v}");
            }
        }

        SecureStore.Delete(BackupPath);
        return notes;
    }

    private static void BackupAndSet(TweakReport report, string path, string name, int value)
    {
        var existing = RegistryGuard.SafeRead(path, name, RegistryValueKind.DWord);
        int? original = existing switch
        {
            int i  => i,
            long l => unchecked((int)l),
            null   => null,
            _      => null,
        };

        report.Entries.Add(new TweakEntry
        {
            Path          = path,
            Name          = name,
            Kind          = RegistryValueKind.DWord,
            OriginalValue = original,
            DidNotExist   = existing is null,
        });

        RegistryGuard.SafeSet(path, name, value, RegistryValueKind.DWord);
    }

    private static IEnumerable<string> GetActiveAdapterGuids()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            if (nic.GetIPProperties().UnicastAddresses.Count == 0) continue;
            yield return nic.Id;
        }
    }
}
