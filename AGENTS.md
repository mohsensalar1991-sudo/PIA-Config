# AGENTS.md — instructions for agents working on PIA-Config

Permanent development & release policy: **[docs/DEVELOPMENT_WORKFLOW.md](docs/DEVELOPMENT_WORKFLOW.md)**.
Read it in full before making any change to this repository.

## Rules at a glance

- **Production branch:** `main`. Do not commit feature work directly to `main`; it only receives
  approved merges and documentation/policy commits.
- **Development:** work on a `dev/<short-topic>` branch created from `main`. Keep `main`, existing
  tags and the frozen backup branch `stable/v1.0.0` untouched until the user explicitly approves.
- **Pre-releases:** after each meaningful stage, tag a GitHub Pre-release (`vX.Y.Z-rc.N`) with a
  downloadable source zip that contains no secrets, and report the link plus a short summary of
  changes.
- **Approval gate:** never merge into `main`, create an official stable release, or deploy without
  the user's explicit permission. Final releases follow `docs/DEVELOPMENT_WORKFLOW.md` §5
  (`VERSION` + `docs/CHANGELOG.md` + tag `vX.Y.Z` + GitHub Release).
- **Backup & recovery:** current stable is tag `v1.1.0` / branch `stable/v1.1.0`; the original
  baseline tag `v1.0.0` / commit `9cf613e` / branch `stable/v1.0.0` stays preserved. Never delete or
  overwrite stable releases, tags or backups; never rewrite `main` history.

## Project constraints (existing conventions to respect)

- **Root layout:** the repo root holds only the `.cmd` launchers plus `README.md`, `LICENSE`,
  `AGENTS.md`, `VERSION`, `.gitignore`, `.gitattributes`. PowerShell engines live in `scripts/`,
  docs in `docs/`, Python tools in `tools/`, GUI in `GUI/`. The Windows desktop app (branch
  `dev/desktop-app`) lives under `desktop/`; the root layout rule still applies to the v1.1.0 files.
- Stack: Python 3.12 **stdlib only** (`tools/`, `GUI/`), PowerShell 5.1 **ASCII-only** scripts
  (`scripts/`), `.cmd` launchers, Persian RTL docs/UI. No build system, no runtime dependencies.
  Exception: `desktop/` is the C#/WPF desktop app (see below).
- Secrets are never committed: `*.conf` (WireGuard private keys), `account.json` (PIA token),
  `AWG/manifest.json|csv`, `AWG/build-progress.json`, `installer/*.msi` — see `docs/SECURITY.md`.
  Never print the token.
- Reference docs: `docs/TECHNICAL-MANIFEST.md` (architecture, rebuild from scratch, known facts),
  `docs/PROGRESS.md` (checkpoint), `docs/CHANGELOG.md` + `VERSION` (release conventions),
  `docs/github-workflows/` (workflow reference copies; active in `.github/workflows/`),
  `docs/Guide.html` (Persian user guide).
- Platform target: Windows 10/11 x64. Runtime checks that need Windows (AmneziaWG service, PIA
  client, PowerShell scripts) are manual; state clearly what was and wasn't verified.
- Commit message style (see `git log`): `feat:`, `fix:`, `docs:`, `chore:` in English, short
  imperative subject.

## Windows desktop app (branch `dev/desktop-app`)

- **Scope:** the desktop app (built phase by phase from `PIA-Config/AGENT-BRIEF-desktop-app.md`)
  lives under `desktop/` on branch `dev/desktop-app`. The existing Python/PowerShell v1.1.0 app on
  `main` stays untouched; these rules do not change anything for it.
- **Stack:** C# with WPF on the latest .NET LTS, published self-contained for win-x64 (no Python,
  .NET runtime, AmneziaWG or PIA client requirement on the user's machine). The same EXE runs as
  the tunnel service with the `/service` switch. The app runs with Administrator rights. The
  stdlib-only / PowerShell-ASCII / "no build system" rules apply to the v1.1.0 app, not to `desktop/`.
- **Third-party binaries:** `tunnel.dll` is built from source from the official
  `amnezia-vpn/amneziawg-windows` repository at a pinned commit, together with `wintun.dll` (or
  whatever that commit requires). Every third-party binary's source URL, pinned version/commit,
  SHA-256 and license is recorded in `desktop/THIRDPARTY.md`, and its hash is checked in CI/build.
- **Secrets:** no password, token, private key, `.conf` or `account.json` in git, logs or reports.
  In the installed app the PIA password/token are stored encrypted with Windows DPAPI and readable
  only by Administrators and SYSTEM; the temporary `.conf` is readable only by Administrators and
  SYSTEM and is deleted after disconnect. `diagnose` output and logs never contain the token,
  password or private key. The PIA password is only ever entered by the user.
- **Tunnel control (Phase 0 finding):** the embeddable `tunnel.dll` service in amneziawg-windows
  does not bind its UDP socket to the physical default route and does not apply `DNS =` itself.
  The app therefore runs the tunnel with `Table = off` and manages routes (`0.0.0.0/1`,
  `128.0.0.0/1`, an endpoint `/32` via the physical gateway) and DNS on the Wintun adapter itself,
  cleaning all of it up on disconnect and on crash recovery. No kill-switch firewall is enabled.
- **Test tunnel safety (mandatory):** before installing any test tunnel, create an independent
  watchdog (for example a SYSTEM Scheduled Task) that removes it after about 60 seconds, test the
  watchdog first without a real tunnel, touch only services created with the `PIAConfig` prefix,
  never other VPNs, and write the result to a local file.
- **Verification honesty:** state clearly what was run and what was not. Anything that needs a
  real Windows tunnel is tested on Windows (CI `windows-latest` or manually), never reported as
  working from code reading alone.
- **Unified UI style (standing rule):** every PiaConfig window, dialog, menu and message box uses
  the shared `UiTheme` palette, bundled Vazirmatn font and control styles; never mix in system
  `MessageBox.Show` or ad-hoc colours. All UI text is Persian and contains no ZWNJ, Arabic
  diacritics or Arabic letter forms (use Persian ی and ک); mixed Latin/number values are wrapped
  with `MainLogic.Ltr`. The title bar keeps the standard Windows button order (minimize,
  maximize, close with close rightmost).
- **Approval gate:** stop at the end of each phase and report; later phases only start after the
  user's approval. No merge into `main` and no release without explicit permission.
