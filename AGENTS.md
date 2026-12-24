# AGENTS.md — instructions for agents working on PIA-Config

Permanent development & release policy: **[DEVELOPMENT_WORKFLOW.md](DEVELOPMENT_WORKFLOW.md)**.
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
  the user's explicit permission. Final releases follow `DEVELOPMENT_WORKFLOW.md` §5
  (`VERSION` + `CHANGELOG.md` + tag `vX.Y.Z` + GitHub Release).
- **Backup & recovery:** stable baseline is tag `v1.0.0` / commit `9cf613e` / branch `stable/v1.0.0`.
  Never delete or overwrite stable releases, tags or backups; never rewrite `main` history.

## Project constraints (existing conventions to respect)

- Stack: Python 3.12 **stdlib only** (`tools/`, `GUI/`), PowerShell 5.1 **ASCII-only** scripts,
  `.cmd` launchers, Persian RTL docs/UI. No build system, no runtime dependencies.
- Secrets are never committed: `*.conf` (WireGuard private keys), `account.json` (PIA token),
  `AWG/manifest.json|csv`, `AWG/build-progress.json`, `installer/*.msi` — see `SECURITY.md`.
  Never print the token.
- Reference docs: `TECHNICAL-MANIFEST.md` (architecture, rebuild from scratch, known facts),
  `PROGRESS.md` (checkpoint), `CHANGELOG.md` + `VERSION` (release conventions),
  `docs/github-workflows/` (CI/release templates), `Guide.html` (Persian user guide).
- Platform target: Windows 10/11 x64. Runtime checks that need Windows (AmneziaWG service, PIA
  client, PowerShell scripts) are manual; state clearly what was and wasn't verified.
- Commit message style (see `git log`): `feat:`, `fix:`, `docs:`, `chore:` in English, short
  imperative subject.
