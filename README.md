# Apex Ping Optimizer

A small Windows tool for Apex Legends players who want lower, more stable ping.

It does three things:

1. **Scans every Apex datacenter** and tells you which one gives you the lowest ping, jitter, and packet loss.
2. **Applies safe Windows network tweaks** (disable delayed-ACK, Nagle's algorithm, multimedia throttling, and Windows' default 20% QoS bandwidth reservation) — with a one-click revert that restores the originals exactly.
3. **Monitors your live ping** to the selected server with a real-time graph, so you can see jitter spikes as they happen.

It does **not** route, proxy, or otherwise touch your game traffic. Nothing it does should be visible to Easy Anti-Cheat. There are no servers to host, no accounts to create, no subscription.

---

## Download & run

1. Grab `ApexPingOptimizer.exe` from the [Releases](../../releases) page.
2. Right-click → **Run as administrator**. The tweaks edit `HKLM` registry keys, so admin is required.
3. Windows SmartScreen will warn you that the .exe is not signed by a known publisher. Click **More info → Run anyway**. (Code-signing certs cost ~$200/yr; this is a free, open-source tool, so the .exe is unsigned. The source is here — you can build it yourself if you'd rather not trust the binary.)

## Using it

**Find your best datacenter**
- Click **Scan all**. It pings every known Apex datacenter five times.
- The result columns: Min · Avg · Jitter · Loss. Sort by Avg to find your best option.
- In Apex Legends, set your datacenter manually (Data Center screen on the title menu) to match.

**Apply the Windows tweaks**
- Click **Apply tweaks**. Originals are saved to `%LOCALAPPDATA%\ApexPingOptimizer\tweak_backup.json`.
- Click **Revert** any time to restore.
- A reboot makes the changes fully take effect.

**Watch your ping live**
- Click any server in the list. The live ping panel at the bottom starts pinging it once per second and graphs the last ~90 seconds.

## What exactly does "Apply tweaks" change?

Every setting below has been used by latency-focused gaming community guides for years. Each one is reversible.

| Setting | Where | What it does |
|---|---|---|
| `TcpAckFrequency = 1` | `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{adapter}` | Disables delayed TCP ACKs for that adapter |
| `TCPNoDelay = 1` | same | Disables Nagle's algorithm |
| `TcpDelAckTicks = 0` | same | Sets the delayed-ACK timer to zero |
| `NetworkThrottlingIndex = 0xFFFFFFFF` | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile` | Disables Windows' multimedia network throttling |
| `SystemResponsiveness = 0` | same | Gives gaming threads more of the CPU vs multimedia |
| `NonBestEffortLimit = 0` | `HKLM\SOFTWARE\Policies\Microsoft\Windows\Psched` | Removes the 20% QoS bandwidth reservation |

The tool snapshots the **exact original value** of each key (or notes if it didn't exist) before changing it, and restores or deletes accordingly on Revert.

## What it does NOT do

- It does **not** install drivers, services, or kernel modules.
- It does **not** route, proxy, tunnel, or "shape" your game traffic.
- It does **not** modify Apex Legends files or memory.
- It does **not** require an account or send any data anywhere.
- It does **not** disable Easy Anti-Cheat.

Tools that *do* reroute traffic (ExitLag, kernel packet shapers, "AI-driven path selection" optimizers) can sometimes help with bad ISP routes, but they also carry a real ban risk — Respawn/EA can flag your account if their patterns look like a third-party network injector. This tool deliberately stays away from that category.

## Adding a datacenter

Apex's server list changes over time. `servers.json` (next to the .exe) is plain text — add an entry like:

```json
{ "region": "EU-West", "name": "Frankfurt", "ip": "1.2.3.4" }
```

To find the IP your client is currently using: open Apex, go to the Data Center screen on the title menu — the IP is shown next to each entry. PRs welcome.

## Build from source

```powershell
# Requires .NET 8 SDK (https://aka.ms/dotnet/download)
git clone https://github.com/<your-username>/ping-optimizer
cd ping-optimizer
dotnet publish ApexPingOptimizer/ApexPingOptimizer.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true
```

Output ends up at `ApexPingOptimizer/bin/Release/net8.0-windows/win-x64/publish/ApexPingOptimizer.exe`.

## Security

This tool runs as Administrator and writes to `HKLM`, which makes its inputs security-sensitive. We pass every registry write through a hardcoded whitelist (`RegistryGuard`), DPAPI-encrypt the backup file so it can't be silently tampered (`SecureStore`), and reject any non-public IPv4 in `servers.json` so the tool can't be repurposed as an internal-network scanner (`IpGuard`). Full threat model and chokepoints in [SECURITY.md](SECURITY.md).

## License

MIT — see [LICENSE](LICENSE).

## Disclaimer

This is community software. No warranty. Apex Legends is a trademark of Electronic Arts / Respawn Entertainment; this project is not affiliated with either. The included server list is community-reported and can decay as EA changes infrastructure.
