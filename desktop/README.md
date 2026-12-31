# PiaConfig desktop app (Windows) — Phase 1 core + Phase 2 UI + Phase 3 installer

The Windows desktop app is built phase by phase from `PIA-Config/AGENT-BRIEF-desktop-app.md` on
branch `dev/desktop-app`. Phase 1 is the core (command line). Phase 2 adds the WPF interface
milestone by milestone: the tray icon and quick menu are done, and the main window (login,
status and public IP, country list with search, filter, favorites, health tests, speed test and
server list refresh) is in place. Phase 3 adds `Setup.exe` with a clean uninstaller.

The app is presented as **PiaConfig**, an unofficial client; it is not affiliated with or
endorsed by Private Internet Access. Persian install/user guide: `desktop/GUIDE.md`.

## Layout

- `desktop/src/PiaConfig/` — the app (C#, .NET 10 LTS, self-contained win-x64 publish). The same
  EXE hosts the tunnel service with `/service <conf> <name>`.
- `desktop/tests/PiaConfig.Tests/` — offline unit tests (no NuGet packages).
- `desktop/setup/` — `Setup.exe` Inno Setup script (`PiaConfig.iss`), build script, installer
  tests and Farsi language file; see `desktop/setup/README.md`.
- `desktop/build/` — build and verification helpers: `prepare_binaries.ps1`, `ca.rsa.4096.crt`,
  `verify-phase0.ps1`, `compose_recovery_report.py`, `watchdog.ps1`, `verify-trigger.txt` and
  its verification results.
- `desktop/testing/` — manual test helpers, phase 4 scripts and real-Windows test reports.
- `desktop/design/` — design reference `PiaConfig-Design-v6_1.html` and handoff documents.
- `desktop/tools/` — build-time app icon helper.
- `desktop/THIRDPARTY.md` — third-party binaries, pinned versions and hashes.
- `docs/` — project documents and `docs/history/` for old reports and plans.

## Setup and uninstall

`desktop/setup/build-setup.ps1` builds one `Setup.exe` from the self-contained publish plus the
pinned `tunnel.dll`, `wintun.dll`, `wireproxy-awg.exe` and `ca.rsa.4096.crt` (Inno Setup 6, a
build-time tool only). It installs to `%ProgramFiles%\PiaConfig` with a Start Menu shortcut, an
optional desktop shortcut and a standard uninstall entry (`PiaConfig`). Setup contains no
credentials, PDBs or builder account info.

The uninstaller stops the app, disconnects/removes the `PIAConfigTunnel` service and adapter
(using the app's `disconnect` plus a fallback that touches only `PIAConfigTunnel`), deletes
`session.conf`, asks whether to delete or keep `%ProgramData%\PiaConfig` and removes installed
files, shortcuts and registry. In silent mode data is kept unless `/DELETEDATA=1` is passed.

`Setup.exe` is not code-signed; SmartScreen may warn, so the SHA-256 in `setup-artifact.json`
(published next to `Setup.exe` in the `PiaConfig-Setup` artifact) must be checked before running
(details in `desktop/GUIDE.md` and `desktop/setup/README.md`).

## Tray interface

Run `PiaConfig.exe` with no arguments (the bundled manifest requests Administrator rights; when
started from Explorer the console window is hidden automatically). The main window opens on
startup (and a second launch signals the running instance to show its window instead of silently
exiting). The notification-area icon has a quick menu in Persian RTL:

- connection status (region and exit IP when connected, plus the server name),
- Connect (to the last successfully connected region, remembered in `settings.json`; before any
  connection the item opens the main window to choose a server),
- Disconnect (removes the tunnel and restores routes/DNS),
- **Favorites (per-server entries in `settings.json` keyed by region + server CN; legacy region ids
  are migrated; edited in the main window),
- Open main window (Mini Home: connection status, quick connect, server name; cards view; panel
  with servers, account, settings and events),
- Exit (asks whether to disconnect the tunnel; if the disconnect is incomplete the app stays open
  and shows what remains).

Connect/disconnect run on a background task with clear error dialogs and themed notifications
(green light for connection, red for disconnect); the tray icon is tinted for the current state
(ready orange, connected green, user-disconnected gray, connecting blinking orange). The menu and
icon are busy while an operation runs. CLI commands below remain available for scripting and
diagnostics.

## Tunnel monitoring

While the tray app is running and a tunnel is connected, it is monitored continuously:

- every 4 seconds the tray checks that the tunnel service and connection state are still up;
- every ~12 seconds (and immediately after a network change or resume from Sleep) a public-IP
  probe through the default route checks that traffic really goes through the tunnel (an IP equal
  to the pre-connect baseline, an unexpected exit IP, or a failed request counts as a failure);
  a failed probe alone no longer disconnects: the monitor also checks the tunnel data path
  (HTTP/DNS through the tunnel) and reads the AmneziaWG UAPI statistics (latest handshake,
  received/sent bytes), keeps the tunnel and lease heartbeat while data flows or a handshake is
  fresh, and only treats the server as dead after at least two failed probes and a 12-second
  observation window with no data path, no rx/tx progress and no new handshake;
- `NetworkChange` events and `PowerModeChanged` resume from sleep schedule an immediate check;
- on a detected drop the app logs it, notifies the user, removes the dead tunnel and reconnects to
  another server of the same region (the previous server is excluded from the first 3 candidates;
  a single-server region falls back to that server);
- if reconnecting fails, the app runs the full disconnect cleanup so the routes, DNS and normal
  internet are restored, turns monitoring off, and tells the user (tray notification and message)
  whether the cleanup succeeded completely or something remains to check with `diagnose`;
- a clean external disconnect (for example `PiaConfig.exe disconnect` while the tray is open)
  removes the state file and stops monitoring instead of reconnecting behind the user's back;
- at app startup, if a tunnel state, service or temporary config remains from a crash or reboot
  while the tunnel is not actually up, the app cleans it up automatically; leftover health-test
  temporary configs (which contain generated private keys) are also deleted at startup and before
  each health-test run.

Monitoring starts for connections made from the tray, for a tunnel already connected when the app
starts, and for a connection made by the CLI while the tray is running. It does not run when the
tray app is closed. Real-tunnel auto-reconnect could not be re-tested after the PIA test secrets
were removed; the decision logic and candidate selection are covered by unit tests and the build
and Setup smoke tests. The CI workflows that needed the PIA test secrets were removed later;
real-tunnel tests are manual runs on Windows with the safety watchdog.

## Main window

The single XAML/MVVM window (design reference `desktop/design/PiaConfig-Design-v6_1.html`) is the
only interface since 0.10.0; the old code-built window and its `featureFlags.newUi` switch were
removed. Only one main window is open at a time, and existing `settings.json` values (favorites,
last server, theme, card layout and saved positions) keep loading unchanged.

- **Mini Home (312x312):** centered PiaConfig title and status word in the same state colour, power
  button, server name, connection timer, app version bottom-left, and quick connect to the last
  connected server (when still available, otherwise the lowest-latency tested server; disabled with
  an explanation when neither exists). «توقف موقت» stays disabled with «به زودی».
- **Cards view (380x744):** the cards arrow expands the window to protection, selected server,
  recent servers, public IP, live traffic and favorites cards (the six most recent servers are kept;
  favorites and recent tiles sit in six columns with twelve favorite slots; recent servers are
  recorded from successful connections). Cards can be reordered, hidden and reset from Settings, and the height
  follows the visible cards (744 by default, down to 360, clamped to the screen for high display
  scaling). The cards arrow collapses back to Mini Home. The selected view mode, card layout,
  always-on-top state and window position are saved in `settings.json`; the panel always starts
  closed.
- **Panel (1020x744):** the «پنل» button opens the panel beside the cards with the server, account,
  settings and events tabs. The servers page provides a virtualized continuous list and a country
  tree view, search, country/status/favorites/fast/stream/recent/top-20-low-latency filters and clear
  filters, name/latency/speed sorting, connect/favorite/ping/speed row actions, standard multi-select
  and keyboard navigation (Ctrl/Shift click, arrows, Home/End, PageUp/PageDown, Space, Esc, Ctrl+A),
  background health tests (default, all and current filtered list) with progress and cancel, single and group speed tests with 5/10/15/25 MB
  size options and cancel, server list refresh with last-updated text, and favorite/recent
  persistence. The account page signs in with a username/password or the PIA client session, shows
  token expiry, renews the session and logs out with the existing DPAPI credential and token store.
  The events page shows up to 150 important events newest first in one scrollable virtualized list
  and copies them, refreshes, deletes one event, removes events
  older than 24 hours or clears all important events while keeping other log lines. The settings
  page has appearance/cards, connection, bypass, general, usage, data and about tabs: theme
  selection (auto/light/dark), always-on-top, card order/visibility, default speed test size,
  daily/weekly/monthly traffic usage statistics with reset, backup/restore/reset of settings and
  data (keeping credentials and token), a diagnostic report saved as JSON, a global connect and
  disconnect hotkey (default `Ctrl+Alt+Q`), taskbar progress for health and speed tests, start with
  Windows as a Task Scheduler task, start in tray, close to tray, the tray click action
  (open window or toggle connection), notification and notification sound toggles, update
  checking, opening the bundled Persian guide and opening the data folder work, while all
  unimplemented feature-flagged items are shown as disabled rows
  with badges and reasons. Dialogs and tray notifications use the selected light/dark palette;
  every window, dialog and menu uses the bundled Vazirmatn font (SIL OFL, see `THIRDPARTY.md`) and
  the shared `UiTheme` styles (system `MessageBox` is replaced by `AppDialog`). Persian UI strings
  contain no half-spaces, diacritics or Arabic letter forms.
- Tray click, close to tray, single-instance show and saved window position work for the window.
  Ctrl+F focuses server search and F5 refreshes the server list; right-clicking a server row offers
  copy IP, copy name, connect and favorite actions.

- **Login:** username/password form that validates against the PIA token endpoint and stores the
  password with the existing DPAPI store (the password and token are never shown or logged;
  the saved username is shown as the login state). If the standard token host is unreachable, the
  app tries the official PIA fallback endpoints automatically (see “Login endpoints” below). The
  «ورود با نشست PIA» button imports the token from a signed-in PIA desktop client on the same
  machine, so login also works without any network request. «خروج از حساب» clears the stored
  credentials and cached token.
- **Connect / disconnect:** the power button and quick connect use the selected or last server; the
  panel's server rows connect to that server. «قطع اتصال» removes the tunnel. Before login the
  connect controls are disabled with a hint; failed connections show the specific underlying error
  (TLS, timeout, route, ...) and the log path.
- **Server list:** every AWG server of every region from serverlist v7 (with the cached copy
  fallback and a note when the cached list is used), showing country flags, server names, health
  status (untested / healthy / failed), in-tunnel latency, measured speed and favorite stars. The
  list refreshes in the background at app start and from the refresh button in the servers page;
  the page shows the last successful fetch time (local time). While refreshing the window stays
  usable and keeps the current list; on network error the last good cached copy is used and a clear
  message is shown. The cache (`serverlist-v7.json` plus `.meta.json` with the fetch time) lives in
  `%ProgramData%\PiaConfig`.
- **Search, filter and favorites:** search by region id, name, country, server IP or cn; filter
  chips and a «فقط علاقه‌مندی‌ها» filter; the star adds/removes that server (region + server CN, not
  IP) in `settings.json`, also used by the tray's Favorites submenu. Legacy region favorites are
  migrated to all current servers of that region.
- **Server health tests:** «تست پیش‌فرض» tests favorite servers plus one server per country;
  «تست همه» tests every AWG server after a confirmation. Tests run with a limited
  concurrency (4) through a per-test userspace `wireproxy-awg.exe` SOCKS5 proxy (no system route or
  DNS changes), with a progress bar and «لغو تست». A server is healthy when the WireGuard handshake
  and an HTTP request through the proxy succeed; latency is the in-tunnel HTTP request time (not
  ICMP ping). Sorting puts healthy servers first by latency, then untested, then failed. Results are
  kept in `server-health.json`; a failed server becomes testable again (untested) after 30 minutes
  and is then included in the default test set again. The test configs are temporary files in
  `%ProgramData%\PiaConfig\health` and are deleted after each test.
- **Speed test:** choose the download size per server (5, 20, 50 or 100 MB, or a custom value
  from 1 to 500 MB) and select one server (normal click) or several servers (Ctrl+click or the row
  action). The page shows the approximate data usage before the test and asks for confirmation for
  multi-server runs. The selected connected server is tested through the current tunnel; other
  servers and multi-server runs are tested sequentially through a temporary userspace
  `wireproxy-awg.exe` tunnel so the current connection is not disconnected. «لغو تست سرعت» cancels
  the run. Latency is a real HTTP request through the tunnel (not ICMP). Download sources are
  Cloudflare's public speed endpoint and the public Hetzner and OVH test files, with fallbacks and a
  per-source timeout proportional to the selected size; failures report the exact source/HTTP/timeout
  reason and do not remove the server or mark it permanently failed. Older results remain in
  `server-health.json`; measured download speed is shown per server. The public test endpoints are
  used for user-initiated single downloads within their published testing purpose (no Ookla/Speedtest
  proprietary API or scraping is used).
- **Status and traffic:** connection status, public IP, tunnel exit IP, live traffic and the
  reminder that kill-switch is off refresh in the background; the window never blocks while
  refreshing.
- **Events:** important app events (login, connect/disconnect, reconnects, errors) are shown in
  Persian and can be copied, filtered or cleared.

The main window keeps the standard Windows title button order (minimize, maximize, close at the far
right), a custom title bar and the bundled Vazirmatn font (SIL OFL, see `THIRDPARTY.md`); every
window, dialog, toast and menu shares the light/dark `UiTheme` styles (system `MessageBox` is
replaced by `AppDialog`).

## Login endpoints

Login requests race several endpoints in parallel and use the first decisive answer (a token, or
an explicit “invalid username or password”): the standard `www.privateinternetaccess.com` token
endpoint (direct, plus the Windows system proxy when one is configured), the official PIA fallback
domain `piaproxy.net` (`www.piaproxy.net` and `apiv2.piaproxy.net`, trying each resolved address
with a short timeout), and the `meta` servers listed in the cached serverlist v7. Meta requests
connect to the server IP using the serverlist `cn` as SNI/Host, verify the certificate against the
bundled `ca.rsa.4096.crt` and `cn` **before** sending the credentials, and try ports 443 and 8080.
Each endpoint's failure reason is logged (never credentials or tokens), and the final error
includes a short summary of the failed endpoints.

«ورود با نشست PIA» in the main window reads `C:\Program Files\Private Internet Access\data\account.json`
(Administrator-only, as the app already runs elevated), takes the `username` and `token` of a
signed-in PIA desktop client, and stores the token with DPAPI (the same 20-hour token cache as a
normal login). No password is stored in that case; when the cached token expires the user signs in
again or imports the session again.

## Commands

Run elevated (Administrator):

- `PiaConfig.exe` (no arguments) — run the tray interface.
- `PiaConfig.exe login` — asks for PIA username and password, checks them against the PIA token
  endpoint, and stores the password encrypted with Windows DPAPI (current-user scope). The token
  is also cached encrypted with DPAPI (for up to 20 hours) and reused to avoid PIA's token
  endpoint rate limit; it is never printed or logged.
- `PiaConfig.exe servers` — lists regions that have AWG servers (serverlist v7, with the last
  good copy cached).
- `PiaConfig.exe connect <region>` — connects to the first working AWG server of `<region>`
  (up to 3 tries). Builds the config at connect time, installs the manual-start service
  `PIAConfigTunnel`, verifies handshake/traffic, and restores everything on failure.
- `PiaConfig.exe disconnect` — stops and deletes the tunnel, removes the routes/DNS/temp config
  it added, verifies the baseline is restored, and says explicitly if anything remains.
- `PiaConfig.exe status` — shows connection state (exit code 0 when connected, 2 when not).
- `PiaConfig.exe diagnose` — prints a JSON diagnostic report (versions, binaries/hashes, service,
  adapter, routes, DNS, other VPN adapters, IPv6 routes, state, last errors). No secrets.

Exit codes: `0` success; `1` error; `2` usage error or `status` when disconnected.

## Design (Phase 0 findings, option B)

The embeddable `tunnel.dll` service in `amneziawg-windows` does not bind its UDP socket to the
physical default route and does not apply `DNS =` from the config. The app therefore writes the
config with `Table = off` and manages the network itself:

- endpoint `/32` route via the current physical gateway (installed before the tunnel service starts
  so the first handshake packets cannot loop back into tunnel routes),
- `0.0.0.0/1` and `128.0.0.0/1` routes via the Wintun adapter (no `0.0.0.0/0`, so the tunnel
  service does not enable its kill-switch firewall rules),
- `::/1` and `8000::/1` IPv6 blackhole routes on the Wintun adapter while connected (leak
  protection: they override any physical IPv6 default route; link-local and multicast routes stay
  on their own interfaces),
- DNS servers on the tunnel adapter, with interface metric 1,
- full cleanup and baseline verification on disconnect and crash recovery (including the IPv6
  block routes; leftover ones count as route residue and are retried).

The HTTP layer prefers IPv4 (the tunnel is IPv4-only), so a machine with broken IPv6 does not time
out on API or verification requests and the speed test does not measure the physical IPv6 path.
Token and server-list requests fall back to the Windows system proxy if the direct request fails.
Connect verification (25 s) reaches a public-IP service through the tunnel using several IPv4
providers and accepts a changed exit IP as proof of handshake/traffic; extra HTTP/DNS checks are
diagnostic warnings rather than hard failures. If the public-IP probe itself fails, the tunnel is
still accepted (with an «exit IP unverified» warning) when the UAPI statistics show a handshake
from this connection and received data, or when the HTTP/DNS data path through the tunnel works;
without that evidence the attempt still fails and cleans up. Service/adapter existence and wait
loops use native Windows queries (SCM and `NetworkInterface`) instead of repeated PowerShell
processes. Connect and disconnect log per-stage timings (`PC-3200`/`PC-4200`).

Without a kill-switch, if the tunnel drops, traffic may go out directly; `connect` and `status`
say so. PIA has no IPv6; while connected the app blocks IPv6 with `::/1` and `8000::/1` routes on
the tunnel adapter so global IPv6 traffic cannot bypass the tunnel (the IPv4-only tunnel drops
it). If those routes cannot be installed, an IPv6 default route on another adapter is reported
as a possible leak (`PC-3101`); full IPv6 tunnel support is not implemented.

The intentional-exit lease update acquires the operation mutex first; if the mutex is not
acquired the lease file is left unchanged (A18).

Secrets: password in DPAPI, temp `session.conf` readable only by Administrators and SYSTEM and
deleted on disconnect. `%ProgramData%\PiaConfig` holds credentials, state, cache, logs (rotating)
and the temporary config; ACL restricted to Administrators and SYSTEM (re-applied even if the
directory already existed). Health-test temporary configs under `%ProgramData%\PiaConfig\health`
have the same ACL and are deleted after each run and on startup/uninstall.

## Build and test

```powershell
dotnet publish desktop/src/PiaConfig/PiaConfig.csproj -c Release -r win-x64 --self-contained true -o publish
# tunnel.dll + wintun.dll are built and wireproxy-awg.exe is downloaded by desktop/build/prepare_binaries.ps1;
# it pins Go 1.25.0 (official zip SHA-256 verified) and fails unless tunnel.dll, wintun.dll and wireproxy hashes match desktop/THIRDPARTY.md
dotnet run --project desktop/tests/PiaConfig.Tests/PiaConfig.Tests.csproj -c Release
```

CI: `.github/workflows/desktop-build.yml` (build + unit tests + native network integration +
screenshots + tray smoke), `.github/workflows/desktop-setup-build.yml` (Setup.exe build +
clean-runner install/uninstall smoke), `.github/workflows/phase0-verify.yml` (no-secret
verification using `desktop/build/verify-phase0.ps1`), `.github/workflows/ci.yml` (syntax,
Phase 4 dry-run, safety smoke, required files and secret-file checks) and
`.github/workflows/make-icon.yml` (app icon generation). The workflows that needed the PIA test
secrets (`PIA_USER`/`PIA_PASS`) were removed after the final verification at the user's request;
real-tunnel checks now require manual runs on Windows with the safety watchdog.

Test hook: the integration test sets `PIACONFIG_TEST_ENDPOINT_OVERRIDE` (for example
`192.0.2.1:1338`) to simulate a dead endpoint without changing any user-facing option.
