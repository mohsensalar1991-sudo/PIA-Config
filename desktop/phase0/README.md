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
Requires repository secrets `PIA_USER` and `PIA_PASS` (never logged).

Safety: every service created by these scripts starts with `PIAConfig`; the
watchdog only stops/deletes services matching `PIAConfig*`.
