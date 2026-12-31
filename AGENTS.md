# AGENTS.md — instructions for agents working on PIA-Config

PiaConfig is a Windows desktop app (C# / WPF on .NET 10 LTS) under `desktop/`, distributed as a
self-contained win-x64 build and installed with `Setup.exe`. **Read `docs/PROJECT_CONTEXT.md`
first** (context, version, branches, limits and document index), then `DEVELOPMENT_WORKFLOW.md`
(development and release workflow), `docs/TEAM.md` (roles and limits), `desktop/README.md`,
`desktop/GUIDE.md`, `desktop/THIRDPARTY.md` and the design documents in `desktop/design/` before
making changes.

## Team roles and fixed coder rules

- Roles and decision limits are in `docs/TEAM.md`: the owner decides; Claude is the guardian
  (management, roadmap, report/code review, no coding, daily limit); freeMilk is the only coder,
  GitHub tests, no access to the user's Windows; the desktop agent does real testing and
  independent review only. All reports are committed in `docs/reports/` with commit, CI, build,
  SHA-256 and untested items. Merge and stable release only with owner permission.
- Fixed coder rules: change the connection core only when the task explicitly requires it; follow
  the RTL/non-mirroring rules; never weaken tests to pass; never mark unverified work as done;
  update `docs/BUGS.md`, `docs/ARCHITECTURE.md` and `docs/CHANGELOG.md` with every code change;
  record a recovery point (base commit and clean tree) before changes; commit a task report in
  `docs/reports/` with commit, CI, build, SHA-256 and untested items.
- **Version bump rule:** every user-visible change bumps the app version (`Version` in
  `PiaConfig.csproj`, `app.manifest`, `PiaConfig.iss` and version literals in tests) in the same
  commit, so About shows the update and the hot-update manifest carries the new version/commit.
  Never ship visible changes with an unchanged version.

## Branch and release rules

- **Working branch:** `dev/desktop-app`. Never commit directly to `main`, stable branches or tags.
- **Protected refs:** leave `main`, every `stable/*` branch and all existing tags untouched. Do not
  rewrite history on them.
- **No merge, tag or release without owner permission.** Do not merge into `main`, create a tag, or
  create a GitHub Release unless the owner explicitly asks for it.
- **Commit message style:** `feat:`, `fix:`, `docs:`, `chore:`, `test:`, `refactor:` in English, with
  a short imperative subject; each logical change in its own commit.
- **Approval gate:** stop at the end of each requested item and report; do not start later phases
  unless the owner asks.
- **Development workflow:** follow `DEVELOPMENT_WORKFLOW.md` (recovery point before changes, work
  only in `dev/*`, no tag or release before v2.0.0, pre-releases and stable releases per that
  document, never delete or rewrite stable tags/releases, no force push, update
  `docs/BUGS.md`, `docs/ARCHITECTURE.md` and CHANGELOG with every code change).

## Layout and stack

- `desktop/src/PiaConfig/` — the app: WPF UI, the tunnel core, and the same EXE hosting the tunnel
  service with the `/service` switch. The app runs with Administrator rights.
- `desktop/tests/PiaConfig.Tests/` — offline unit tests (no NuGet packages).
- `desktop/setup/` — `Setup.exe` Inno Setup script, build script, installer tests and results.
- `desktop/build/` — build and verification helpers (third-party binaries, CA, verify-phase0,
  watchdog helper and verification results); `desktop/testing/` — manual test helpers, phase 4
  scripts and real-Windows test reports.
- `desktop/design/` — design reference and handoff.
- `docs/` — current project documents (`PROJECT_CONTEXT.md`, `ARCHITECTURE.md`, `BUGS.md`,
  `TESTING.md`, `AUDIT.md`, `USER-GUIDE-FA.md`, `BYPASS-FEASIBILITY.md`) and `docs/history/` for
  old reports, design plans and historical setup/phase0 documents; `DEVELOPMENT_WORKFLOW.md` is
  the development and release policy.
- `desktop/tools/` — build-time helper for the app icon.
- The repo root holds `README.md`, `LICENSE`, `AGENTS.md`, `DEVELOPMENT_WORKFLOW.md`, `docs/`,
  `.gitignore`, `.gitattributes`, `.github/` and `desktop/`.
- Do not introduce a new dependency, package, framework or build tool unless the task needs it; when
  a third-party asset or binary is added, record its source URL, pinned version/commit, SHA-256 and
  license in `desktop/THIRDPARTY.md` and check hashes in CI/build.
- Keep the connection core unchanged unless the task explicitly changes it.

## Security and secrets

- No password, token, private key, `.conf` or `account.json` in git, logs or reports. Never print the
  PIA token or password.
- In the installed app the PIA password/token are stored encrypted with Windows DPAPI and readable
  only by Administrators and SYSTEM. The temporary `session.conf` is readable only by Administrators
  and SYSTEM and is deleted after disconnect. The PIA password is only ever entered by the user.
- Generated or secret files (`*.conf`, `*.msi`, `account.json`, `manifest.json|csv`,
  `build-progress.json`, `cert-pins.json`) must never be committed; CI checks this.

## Tunnel behaviour and test safety

- The app runs the tunnel with `Table = off` and manages routes (`0.0.0.0/1`, `128.0.0.0/1`, an
  endpoint `/32` via the physical gateway), IPv6 block routes and DNS on the Wintun adapter itself,
  cleaning everything up on disconnect and on crash recovery. No kill-switch firewall is enabled.
- **Test tunnel safety (mandatory):** before installing any test tunnel, create an independent
  watchdog (for example a SYSTEM Scheduled Task) that removes it after about 60 seconds, test the
  watchdog first without a real tunnel, touch only services created with the `PIAConfig` prefix,
  never other VPNs, and write the result to a local file. Never run a real tunnel test unless the task
  allows it.
- **Verification honesty:** state clearly what was run and what was not. Anything that needs a real
  Windows tunnel is tested on Windows (CI `windows-latest` or manually), never reported as working
  from code reading alone. Never weaken tests to make a change pass.
- **Feature flags:** features that are not implemented in the core stay behind `FeatureFlags` in
  `settings.json`, disabled by default, with a "coming soon" indicator and tooltip; a flag must be on
  **and** the implementation present in code for a feature to be active. New experimental UI windows
  stay behind a flag beside the current window until they reach parity.

## Unified UI style (standing rule)

- Every PiaConfig window, dialog, menu and message box uses the shared `UiTheme` palette, bundled
  Vazirmatn font and control styles; never mix in system `MessageBox.Show` or ad-hoc colours.
- Complete RTL (`FlowDirection=RightToLeft`) in all windows, dialogs and menus. All UI text is
  Persian and contains no ZWNJ, Arabic diacritics or Arabic letter forms (use Persian ی and ک); mixed
  Latin/number values are wrapped with `MainLogic.Ltr`.
- **RTL never mirrors content:** RTL mirrors only layout. Icons, flags, images, paths, charts,
  numbers and Latin text must never be horizontally mirrored or flipped. Every icon uses the
  central `IconPath` control and every flag uses `FlagIcon` (both apply `NoMirror`); charts use
  `NoMirror` too. Never use a bare `Path` or `Image` for an icon/flag. Button order is fixed by text:
  the topbar panel button is leftmost, with layout and theme buttons to its right; the title bar
  keeps minimize, maximize, close with close rightmost.
- The title bar keeps the standard Windows button order (minimize, maximize, close with close
  rightmost); the app version is read from the app (`AppPaths.Version`), never hard-coded in UI.
- Text and layout must not clip at Windows display scaling 100%, 125% and 150%.
- Do not copy fake data or JavaScript from design reference HTML files into the app.
