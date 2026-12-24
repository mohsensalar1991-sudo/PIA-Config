# Changelog

All notable changes to this project are documented here.
Versioning follows [Semantic Versioning](https://semver.org/): `MAJOR.MINOR.PATCH`.
The current version is stored in the `VERSION` file and mirrored by git tag `vX.Y.Z` + GitHub Release.

## [1.0.0] - 2026-12-24

### Added
- AmneziaWG (AWG) based connection to PIA servers on Windows, using the user's own PIA account
  (token read from PIA `data\account.json`, key registered via `https://<server>:1338/add-awg-key`).
- `tools\awg_build_all.py` — builds `.conf` for every AWG server of every PIA region
  (215 regions / 542 configs) with resume support and a `TESTED` map.
- `tools\finalize_manifest.py` — re-applies the `TESTED` map to `manifest.json` / `manifest.csv` / `build-progress.json`.
- `AWG-Connect.ps1`, `AWG-Disconnect.ps1` and one-click `AWG-*.cmd` presets
  (US-Texas, US-California, Greenland, Disconnect).
- `GUI\PIA-GUI.py` + `GUI\ui.html` + `PIA-GUI.cmd` — local RTL Persian web control panel
  (`http://127.0.0.1:8765`): status (connected/not, IP, city, ISP), quick presets, 215-region list
  with search + tested/untested filter, connect, disconnect / restore, reset PIA settings, quit.
  Self-elevates (UAC), idle auto-exit after 45 min, child processes run with `CREATE_NO_WINDOW`
  (no flashing CMD windows).
- `Setup.cmd` + `Setup-AWG.ps1` — one-click fresh-Windows setup (install AmneziaWG, build configs, create presets).
- `legacy-pia-client\` — archived earlier approach (PIA client + OpenVPN/TCP over Shadowsocks proxy) and
  `Reset-Defaults.cmd` / `Reset-PIA-Defaults.ps1` (restore PIA defaults: WireGuard/UDP, no proxy, US Washington DC).
- `docs/github-workflows/` — CI + release workflow templates (copy to `.github/workflows/` — see its README).
- Documentation: `Guide.html` (Persian RTL user guide), `TECHNICAL-MANIFEST.md` (full technical manifest),
  `PROGRESS.md` (stage checkpoint file), `README.md`, `SECURITY.md`.
- Repository hygiene: `.gitignore` (never commits `.conf` private keys, token files, generated manifests).

### Verified
- Working handshakes/traffic on 2026-12-24: `us_south_west` 181.214.93.24 (Dallas, 181.214.93.146),
  `us_california` 136.144.33.12 (Los Angeles, 136.144.33.55), `greenland` 91.90.120.131 / .143 (Tasiilaq).
- Known failing servers: `greenland` 91.90.120.134 (no handshake), `us_california` 147.90.21.4 (no handshake)
  and 136.144.33.2 (API SSL EOF, no config); `hk` 69.33.198.13 (API HTTP 408).

### Notes
- Windows PIA client 3.8.0 ships vanilla WireGuard-NT and has no AmneziaWG; OpenVPN/TCP over Shadowsocks
  was unreliable on this ISP. AWG on UDP 1338 is the working path.
- `.conf` files and the account token are intentionally excluded from git (see `SECURITY.md`).
