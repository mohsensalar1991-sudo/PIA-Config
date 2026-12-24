# Changelog

All notable changes to this project are documented here.
Versioning follows [Semantic Versioning](https://semver.org/): `MAJOR.MINOR.PATCH`.
The current version is stored in the `VERSION` file and mirrored by git tag `vX.Y.Z` + GitHub Release.

## [1.1.0] - 2026-12-24

First maintenance release after the full repository audit (all audit findings 1–13 addressed).

### Added
- Real connection verification: `scripts\AWG-Connect.ps1` and the panel now require a running tunnel
  service **and** a real AWG handshake (`awg.exe show`: `latest handshake` / non-zero received bytes),
  falling back to before/after public-IP comparison only when `awg.exe` is unavailable; failed
  connects report the reason.
- Local panel protection: a per-run random `X-PIA-Token` is injected into the served `ui.html`; every
  POST requires a valid `Host`, matching `Origin` (when sent), `Content-Type: application/json` and
  the token header (CSRF / DNS-rebinding protection).
- Certificate pinning for PIA AWG servers: `tools\awg_build_all.py` stores/checks each server's
  self-signed certificate SHA-256 in `AWG\cert-pins.json` (trust-on-first-use) **before** sending the
  account token; new flags `--accept-new-certs` and `--reset-pins`.
- `tools\awg_build_all.py --retry-failed` (retries only failed servers or missing configs), orphan
  `.conf` pruning on `--force`, atomic `.conf` writes, and retries for unexpected responses.
- `tools\test_awg_build_all.py` — offline unit tests (RFC 7748 X25519 vectors + `make_conf` format).
- `scripts\Start-PIA-GUI.ps1` — validated Python detection for the panel; default python.org install
  paths and the `py.exe` launcher are checked and Windows Store stubs are skipped.
- Active GitHub Actions workflows in `.github\workflows\`: CI (Python syntax, offline unit tests,
  PowerShell parse, required-files and broader secret-leak checks) and Release (source zip without
  secrets attached to the GitHub Release).
- `stable/v1.1.0` frozen backup branch for this release.

### Changed
- Repository layout cleaned: the root now holds only the `.cmd` launchers plus `README.md`, `LICENSE`,
  `AGENTS.md`, `VERSION`, `.gitignore`, `.gitattributes`; PowerShell engines moved to `scripts\`,
  documentation moved to `docs\`.
- `.cmd` launchers pass script paths via an environment variable with proper quoting (paths with
  spaces work) and keep the window open on launcher errors.
- `scripts\Setup-AWG.ps1` reports build failures (prints `AWG\build-error.txt` and hints) instead of
  claiming success; `awg_build_all.py` prints clear messages when PIA `account.json` / `data.json`
  cannot be read.
- `Reset-PIA-Defaults.ps1` backs up `settings.json` to `settings.json.bak` and relaunches PIA only if
  it was running (`-NoLaunch` to suppress); the panel calls it with `-NoLaunch`.
- `list_tunnels()` is locale-independent (registry service names + `Get-Service` enum states instead
  of localized `sc.exe` output).
- Public-IP lookups prefer HTTPS (`ipinfo.io`) and only fall back to plain-HTTP `ip-api.com`.
- Documentation: `docs\DEVELOPMENT_WORKFLOW.md` development/release policy, `AGENTS.md` agent
  instructions, corrected stale counts and paths; all docs moved under `docs\` and the root layout is
  documented.

### Fixed
- Removed hardcoded per-user paths (`C:\Users\...`) from the launchers, scripts and notes (portable
  fresh-Windows installs).
- Removed false-positive "connected" status when the tunnel was down or had no handshake;
  `/api/connect` returns `ok: true` only after verification and the status pill shows
  "waiting for handshake" until verified.
- `.gitignore` safety net for any `*.conf`, `*.msi`, `account.json`, plus `AWG/cert-pins.json`.
- Panel UI escapes manifest and status values before `innerHTML`; disconnect takes the state lock;
  message boxes for UAC cancel and no free port.
- `finalize_manifest.py` atomic writes, clear error when the manifest is missing, refreshed
  `generated` timestamp.
- `AWG-Disconnect.ps1` checks the AmneziaWG client before uninstalling; `Setup-AWG.ps1` no longer
  uses `$args`.
- Added the HK 408 entry (`69.33.198.13`) to `TESTED`.

### Verified
- GitHub Actions CI green on the release commit (Python syntax, offline unit tests, PowerShell parse,
  required files, secret scan); release workflow builds and attaches `PIA-Config-v1.1.0.zip`.
- `main` fast-forwarded from the `v1.0.0` baseline through the audited dev branches; the `v1.0.0`
  tag/release and `stable/v1.0.0` backup branch remain untouched.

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
