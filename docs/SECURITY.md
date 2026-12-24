# Security Policy

This is a **private, personal** project. Treat everything here as sensitive.

## Secrets — never commit
The following contain secrets and are ignored by `.gitignore`:

| Item | Why |
|---|---|
| `AWG\configs\*.conf`, `AWG\presets\*.conf`, any `.conf` | each file contains a WireGuard **private key** |
| `C:\Program Files\Private Internet Access\data\account.json` | PIA account **token** + OpenVPN credentials (lives outside this repo; never copy it here) |
| `AWG\build-progress.json`, `AWG\manifest.json`, `AWG\manifest.csv` | generated data containing per-key `peer_ip` / registration details |
| `%TEMP%\awg-*`, `%TEMP%\pia-*` result files | runtime logs |

`AWG\example.conf.template` shows the format with placeholders only.

## How to handle configs
- Configs are **regenerated** on demand: `python tools\awg_build_all.py --workers 16` (needs Administrator
  to read `account.json`, and PIA to be logged in on the machine).
- If a `.conf` leaks: it only allows using the VPN under your account until the server drops the key.
  To invalidate, change your PIA password (kills the account token) and/or rebuild configs for new keys.
- Do not upload `.conf` files to public repos, chats, or pastebins.

## Scripts
- `awg_build_all.py` connects to PIA AWG servers on TCP 1338. PIA servers use self-signed certificates,
  so chain verification is disabled; instead the script **pins each server's certificate SHA-256
  fingerprint** per `ip:port` in `AWG\cert-pins.json` (trust-on-first-use) and checks it **before**
  sending the account token. A changed certificate aborts that server until you rerun with
  `--accept-new-certs` (or `--reset-pins` with `--force` to start over). The token is sent as a query
  parameter (`?pt=...`) per the endpoint contract and is never printed.
- The local web panel (`GUI\PIA-GUI.py`) only listens on `127.0.0.1`. It validates the `Host` header,
  requires `Content-Type: application/json`, a matching `Origin` (when sent) and a random per-run
  `X-PIA-Token` header on every POST — guarding against CSRF and DNS rebinding.
- PowerShell scripts in this repo are ASCII-only on purpose (PowerShell 5.1 mis-decodes UTF-8 without BOM).
- All elevated actions go through UAC; nothing installs a permanent background task.

## Reporting
Private project — no public issue tracker needed. Keep notes in `docs/PROGRESS.md` / `docs/TECHNICAL-MANIFEST.md`.
