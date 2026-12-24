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
  docs in `docs/`, Python tools in `tools/`, GUI in `GUI/`.
- Stack: Python 3.12 **stdlib only** (`tools/`, `GUI/`), PowerShell 5.1 **ASCII-only** scripts
  (`scripts/`), `.cmd` launchers, Persian RTL docs/UI. No build system, no runtime dependencies.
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
