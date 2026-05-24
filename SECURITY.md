# Security model

This tool runs as **Administrator** and writes to `HKLM`. That makes it a privileged process, which makes its inputs security-sensitive. This file documents the threat model and the chokepoints that enforce it.

## Threat model

| # | Threat | Mitigation |
|---|---|---|
| T1 | A non-admin process running as the user swaps the backup file in `%LOCALAPPDATA%`, then tricks the user (or themselves) into clicking **Revert**, gaining arbitrary admin-level HKLM writes. | `RegistryGuard` + DPAPI |
| T2 | Same swap, but on `servers.json` next to the .exe — to weaponize the tool as an internal-network ICMP scanner (10.0/8, 192.168/16, 127.0/8, link-local). | `IpGuard` |
| T3 | A bad JSON entry crashes the WPF process via `async void` event handlers. | `AsyncCommand` + global `DispatcherUnhandledException` |
| T4 | A pathologically large `servers.json` hangs startup. | 256 KB hard cap in `MainWindow.LoadServers` |
| T5 | The tool gets repurposed by an attacker to write *anything* into HKLM by editing the backup, even within the allowed paths — e.g. writing nonsense values to disable network throttling permanently. | DPAPI integrity (tampered file fails to decrypt; whitelisted paths only) |

## Chokepoints

There are five files where security-relevant decisions live. Read these, not the whole codebase, to verify safety:

### 1. `Services/RegistryGuard.cs`
The **only** place that calls `RegistryKey.SetValue` / `DeleteValue` / `OpenSubKey` for our managed paths. Hardcoded allowlists:

- **Paths**: `SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile`, `SOFTWARE\Policies\Microsoft\Windows\Psched`, and `SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{GUID}` (regex-matched).
- **Value names**: `TcpAckFrequency`, `TCPNoDelay`, `TcpDelAckTicks`, `NetworkThrottlingIndex`, `SystemResponsiveness`, `NonBestEffortLimit` — and nothing else.
- **Kinds**: `DWord` only.

Any write/read/delete outside this set raises `InvalidOperationException`. **`NetworkTweaks` does not call `RegistryKey` directly anywhere.**

### 2. `Services/SecureStore.cs`
Backup file is encrypted with **Windows DPAPI**, scoped to `DataProtectionScope.CurrentUser` and keyed with an app-specific entropy string. Tampering or replacement by another user's process produces `CryptographicException` on decrypt, which `SecureStore.Load` rethrows as `InvalidDataException` — Revert refuses to proceed.

### 3. `Services/IpGuard.cs`
`TryParsePublic(string)` is the **only** way IP strings enter the ping path. Rejects everything except parseable public IPv4: blocks `0.0.0.0/8`, `10.0.0.0/8`, `127.0.0.0/8`, `169.254.0.0/16`, `172.16.0.0/12`, `192.168.0.0/16`, `192.0.0.0/24`, `192.0.2.0/24`, `198.18.0.0/15`, `198.51.100.0/24`, `203.0.113.0/24`, `100.64.0.0/10` (CGNAT), all multicast/reserved (`224.0.0.0/3`).

`PingScanner` and `PingMonitor.TryCreate` both go through this. There is no path from a string in `servers.json` to a `Ping.SendPingAsync` call that doesn't pass `IpGuard`.

### 4. `Services/AsyncCommand.cs`
All UI event handlers that do async work are dispatched through `AsyncCommand.Run`. Exceptions are caught and surfaced to the status bar — they never escape to the WPF dispatcher.

### 5. `App.xaml.cs` global handlers
Final safety net: `DispatcherUnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` all hooked. The first marks the exception as handled so the app stays alive.

## What we explicitly do NOT do

- **No network egress** except ICMP pings to whitelisted public IPs.
- **No traffic routing, proxy, packet shaping, or kernel components.** Nothing for EAC to flag.
- **No telemetry, no auto-update, no account, no remote config.** The only file we read on startup is `servers.json` (co-located, size-capped, schema-validated).
- **No registry writes outside the allowlist.** Even if the backup file is forged.
- **No file writes outside** `%LOCALAPPDATA%\ApexPingOptimizer\` and stdout/stderr.

## Build supply chain

NuGet dependencies are pinned in `ApexPingOptimizer.csproj`:

- `System.Management` 8.0.0 (Microsoft, transitively used by WMI lookups — currently unused in code; can be removed if you wish)
- `System.Security.Cryptography.ProtectedData` 8.0.0 (Microsoft)

Both are first-party Microsoft packages. Verify with `dotnet list package --include-transitive`.

## Reporting

Found something? Open an issue, or PR a patch.
