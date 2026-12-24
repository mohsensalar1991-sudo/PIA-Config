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
- `awg_build_all.py` connects to PIA AWG servers on TCP 1338 with `ssl` verification **disabled**
  (PIA servers use self-signed certificates). It only sends a freshly generated public key + the account token;
  it never prints the token.
- PowerShell scripts in this repo are ASCII-only on purpose (PowerShell 5.1 mis-decodes UTF-8 without BOM).
- All elevated actions go through UAC; nothing installs a permanent background task.

## Reporting
Private project — no public issue tracker needed. Keep notes in `PROGRESS.md` / `TECHNICAL-MANIFEST.md`.
