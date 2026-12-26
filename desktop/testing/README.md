# Desktop-agent test helpers

Run these scripts from an elevated Windows PowerShell window. They contain ASCII only and
mask IPv4/IPv6 addresses, usernames and personal profile paths in everything they write.

## Before/after snapshot and comparison

```powershell
.\desktop\testing\network-snapshot.ps1 -OutputPath C:\temp\before.json
# run the manual scenario here
.\desktop\testing\network-snapshot.ps1 -OutputPath C:\temp\after.json
.\desktop\testing\network-compare.ps1 -Before C:\temp\before.json -After C:\temp\after.json -ReportPath C:\temp\diff.json
```

`network-snapshot.ps1` captures adapters (including hidden), IPv4/IPv6 routes, DNS servers and
all services. IPv4/IPv6 values are replaced by stable SHA-256 tokens (`ip-xxxxxxxx`), MAC
addresses by `mac-<masked>`, and `C:\Users\<name>` / the current username by placeholders, so
before/after equality checks still work without exposing personal values.

`network-compare.ps1` exits 0 only when adapters, routes, DNS and services are all unchanged.

## Holding a mutex (A18 and contention tests)

```powershell
.\desktop\testing\hold-mutex.ps1 -Mutex Operation -Seconds 30 -ReadyFile C:\temp\op.lock
```

`-Mutex` accepts `Operation`, `Watchdog` or `Lease`. Start it in a second elevated window before
triggering the tray Exit or disconnect flow. It prints `LOCKED ...` / `RELEASED ...`.

## Safety watchdog (test tunnel removal)

```powershell
.\desktop\testing\tunnel-safety-watchdog.ps1 -DelaySec 60 -LogPath C:\temp\safety.log
```

Start it before installing a test tunnel. After `DelaySec` it removes only the exact
`PIAConfigTunnel` service and the exact `PIAConfigTunnel` adapter (no wildcard, no other
services/adapters/tasks/files). Confirm the watchdog works before using a real tunnel.
