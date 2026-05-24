using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ApexPingOptimizer.Services;

/// <summary>
/// The ONLY place in this codebase that writes to the registry. Every operation goes
/// through <see cref="SafeSet"/> or <see cref="SafeDelete"/>, which check the (path, name)
/// pair against a hardcoded whitelist. This means even if any persisted state file
/// (backup, config) is tampered with, the worst it can do is request a write to one of
/// the values listed below — the same values the app would set itself.
/// </summary>
public static partial class RegistryGuard
{
    public const string MultimediaProfile = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
    public const string PschedRoot        = @"SOFTWARE\Policies\Microsoft\Windows\Psched";
    public const string TcpipInterfaces   = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";

    private static readonly HashSet<string> AllowedFixedPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        MultimediaProfile,
        PschedRoot,
    };

    private static readonly HashSet<string> AllowedValueNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "TcpAckFrequency",
        "TCPNoDelay",
        "TcpDelAckTicks",
        "NetworkThrottlingIndex",
        "SystemResponsiveness",
        "NonBestEffortLimit",
    };

    private static readonly HashSet<RegistryValueKind> AllowedKinds = new()
    {
        RegistryValueKind.DWord,
    };

    [GeneratedRegex(@"^SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces\\\{[0-9A-Fa-f-]{36}\}$")]
    private static partial Regex TcpipInterfaceRegex();

    public static bool IsAllowed(string path, string name, RegistryValueKind kind)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(name)) return false;
        if (!AllowedValueNames.Contains(name)) return false;
        if (!AllowedKinds.Contains(kind)) return false;
        if (AllowedFixedPaths.Contains(path)) return true;
        if (TcpipInterfaceRegex().IsMatch(path)) return true;
        return false;
    }

    public static object? SafeRead(string path, string name, RegistryValueKind kind)
    {
        if (!IsAllowed(path, name, kind))
            throw new InvalidOperationException($"RegistryGuard: read of {path}\\{name} rejected (not whitelisted).");
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key  = hive.OpenSubKey(path, writable: false);
        return key?.GetValue(name);
    }

    public static void SafeSet(string path, string name, int value, RegistryValueKind kind)
    {
        if (!IsAllowed(path, name, kind))
            throw new InvalidOperationException($"RegistryGuard: write of {path}\\{name} rejected (not whitelisted).");
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key  = hive.CreateSubKey(path, writable: true)
            ?? throw new InvalidOperationException($"RegistryGuard: could not open {path}.");
        key.SetValue(name, value, kind);
    }

    public static void SafeDelete(string path, string name)
    {
        if (!AllowedValueNames.Contains(name))
            throw new InvalidOperationException($"RegistryGuard: delete of {name} rejected (not whitelisted).");
        if (!AllowedFixedPaths.Contains(path) && !TcpipInterfaceRegex().IsMatch(path))
            throw new InvalidOperationException($"RegistryGuard: delete in {path} rejected (not whitelisted).");
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key  = hive.OpenSubKey(path, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
