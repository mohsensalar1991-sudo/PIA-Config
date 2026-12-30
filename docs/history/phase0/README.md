# Phase 0 feasibility harness (desktop app)

This folder holds the Phase 0 experiments from the desktop-app brief (read-only
toward the existing Python app). Nothing here is wired into the existing tool.

Experiments (run on a Windows GitHub Actions runner by `.github/workflows/phase0.yml`
when `desktop/phase0/run-trigger.txt` changes on branch `dev/desktop-app`):

1. `experiment1.py` — PIA token via username/password, serverlist v6/v7, TLS
   verification of the AWG API (port 1338) against `ca.rsa.4096.crt` and the
   server `cn` **before** sending the token, then `add-awg-key` and a test config.
   Never prints or stores the token/private key in committed files.
2. `experiment2.ps1` — watchdog self-test, route/DNS snapshot, then connect using
   `tunnel.dll` built from pinned `amnezia-vpn/amneziawg-windows` commit
   `e90531d15802cb976773f3b63443bc281f738ca3` + `wintun.dll`; verify traffic and
   that routes/DNS return after removing the tunnel.
3. `experiment3.ps1` — connect with `wireproxy-awg` v1.0.18 userspace proxy via
   SOCKS5; verify HTTP request through the proxy and that system routes/DNS are
   unchanged.

Results (sanitized) are written to `desktop/phase0/results/` by the workflow.
The Phase 0 experiments need repository secrets `PIA_USER` and `PIA_PASS` (never logged);
these secrets were removed after the final verification at the user's request.

Phase 0 recovery verification (no credentials needed):

- `verify-phase0.ps1` runs on a clean Windows runner via `.github/workflows/phase0-verify.yml`
  (triggered by `desktop/phase0/verify-trigger.txt` or this script). It verifies the watchdog
  executed as a `SYSTEM` scheduled task on a dummy `PIAConfig` service, the Phase 0.2B in-app
  `PiaConfig.exe watchdog` command in non-interactive SYSTEM context, lease quarantine and ACL
  restriction, two-check unhealthy cleanup with dummy `PIAConfigTunnel` resources, operation
  mutex and duplicate tick serialization, installed-path scheduled-task install/verify/self-remove,
  and the no-tunnel recovery paths with missing, corrupted and stale `state.json` (including a stale
  ifIndex pointing at the physical adapter), CLI disconnect, tray startup recovery and
  preservation of routes, DNS and unrelated services.
- Results are committed to `desktop/phase0/results/phase0-recovery.json` and
  `desktop/phase0/results/PHASE0-RECOVERY-REPORT.md`.
- `PHASE0.1-DESIGN-FA.md` is the accepted Phase 0.1 design (ownership, recovery, task security);
  Phase 0.2B implements its independent watchdog and lease architecture.
- `WATCHDOG-DESIGN.md` is the initial proposed independent watchdog design (superseded in detail
  by Phase 0.1/0.2B).
- `STATE-SCHEMA.md` explains the `state.json` semantic validation rules and the distinction
  between syntactically valid JSON and a semantically valid application state.

Safety: every service created by these scripts starts with `PIAConfig`; the
watchdog only stops/deletes services matching `PIAConfig*`.
