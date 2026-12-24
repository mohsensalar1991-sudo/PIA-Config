# Development & Release Workflow

Permanent policy for all future work in this repository — every chat, agent or developer.
Established: 2026-12-24 · Initial baseline: `v1.0.0` (commit `9cf613e`) · Current stable: `v1.1.0` · Branch: `main`

Related documents: `docs/SECURITY.md` (secrets and key handling), `docs/TECHNICAL-MANIFEST.md` (full architecture
and rebuild-from-scratch notes), `docs/CHANGELOG.md` + `VERSION` (release conventions), `docs/PROGRESS.md`
(stage checkpoint), `docs/github-workflows/` (CI and release workflow reference copies; active in `.github/workflows/`).

---

## 0. Project context (why this workflow is shaped this way)

- Windows 10/11 x64 utility: Python 3.12 stdlib only (`tools/`, `GUI/`), PowerShell 5.1 ASCII-only
  scripts (`scripts/*.ps1`), `.cmd` launchers in the repo root, Persian RTL docs/UI
  (`docs/Guide.html`, `GUI/ui.html`).
- **No build system and no runtime dependencies.** A deliverable is a source snapshot (zip) plus
  documentation; the only binary is the third-party AmneziaWG MSI, downloaded and SHA-256 checked by
  `scripts/Setup-AWG.ps1` (not committed).
- **Secrets are never committed** (see `docs/SECURITY.md` and `.gitignore`): `*.conf` (WireGuard private
  keys), `account.json` (PIA token), `AWG/manifest.json|csv`, `AWG/build-progress.json`,
  `installer/*.msi`, runtime temp files.
- Existing stable release at policy creation: **`v1.0.0`** — tag `v1.0.0` (annotated on GitHub, commit
  `9cf613e`), GitHub Release with notes, and a frozen backup branch `stable/v1.0.0` at the same commit.
- The project is tested manually on Windows (handshake via `awg.exe show`, exit IP via `ip-api.com`);
  automated checks are limited to Python syntax, PowerShell parsing, required-files and secret-leak
  checks (see `docs/github-workflows/ci.yml`).

---

## 1. Backup & Recovery

### Protected baseline

| Ref | Purpose | Rule |
|---|---|---|
| tag + Release `v1.1.0` | Current stable release | Never move, rewrite or delete |
| branch `stable/v1.1.0` | Frozen backup of the v1.1.0 commit | Never commit to it; never delete or force-push |
| tag + Release `v1.0.0` | Original baseline (commit `9cf613e`) | Never move, rewrite or delete |
| branch `stable/v1.0.0` | Frozen backup of the v1.0.0 commit (`9cf613e`) | Never commit to it; never delete or force-push |

### Before any work starts

1. `git fetch --all --tags`
2. Confirm `git status` is clean and `main` matches `origin/main`.
3. Record the baseline commit SHA (in the task report / chat).
4. Confirm the stable refs above are intact (`v1.0.0` still resolves to `9cf613e`; the latest stable tag/release is untouched).

### Recovery procedures

- **Whole project back to stable:** `git checkout v1.1.0` (or download `Source code (zip)` from the
  `v1.1.0` Release; the older `v1.0.0` Release remains available too). Configs are not stored in git — after checkout/restore run `Setup.cmd` (or
  `python tools\awg_build_all.py --workers 16` as Administrator) on Windows to regenerate
  `AWG\configs\*.conf`, `AWG\presets\*.conf` and the manifests.
- **Undo a change on production:** `git revert <sha>` on `main` — never rewrite `main` history and
  never force-push `main`, tags or backup branches.
- **During development:** dev branches are disposable; reset/switch/delete them freely.
- **Local generated state** (`AWG\configs\`, `AWG\presets\`, manifests): ignored by git and rebuilt
  from PIA's `data.json` + `account.json`; they contain private keys, so any manual backup copies
  must stay out of git and out of public chats.
- **Never overwrite or delete an existing stable release, tag or backup branch.** Every new release is
  additive; old versions stay downloadable.

---

## 2. Branch Strategy

- **`main`** — production/stable. Receives only:
  - documentation/policy commits (like this setup), and
  - an approved, tested dev branch merged **only after the user's explicit release approval**.
- **`stable/v1.1.0`** — frozen backup branch of the current stable release; read-only.
- **`stable/v1.0.0`** — frozen backup branch of the original baseline; read-only.
- **`dev/<short-topic>`** — all new changes and fixes. Created from `main` (e.g.
  `dev/portable-paths`, `dev/connect-detection`). One topic per branch.
  - Push the branch to `origin` early so work is never only on one device.
  - Never merge an unfinished dev branch into `main`.
  - Keep `main` and the latest stable release untouched while developing.
- **Commits:** small, regular, clear and descriptive, following the existing style seen in
  `git log` — `feat:`, `fix:`, `docs:`, `chore:` (English, lowercase prefix, short imperative
  subject; body when context is needed).
- **No force pushes** to `main`, tags or `stable/*` branches; no history rewriting on production refs.

---

## 3. Testable Builds & Pre-releases

After each meaningful development stage on a dev branch:

1. **Run the checks that apply to the change:**
   - Python syntax: `python -m py_compile tools/awg_build_all.py tools/finalize_manifest.py GUI/PIA-GUI.py`
   - PowerShell parse (Windows, or CI): parser check from `docs/github-workflows/ci.yml`
   - Secret scan: no `*.conf` (except `AWG/example.conf.template`), no `account.json`, no `*.msi`,
     no `manifest.json|csv`, no `build-progress.json` staged/committed
   - State plainly in the report what was verified and what still needs a manual Windows test.
2. **Publish a GitHub Pre-release from the dev branch:**
   - Tag format: `vX.Y.Z-rc.N` (or `vX.Y.Z-dev.N`) — semver pre-release, e.g. `v1.1.0-rc.1`.
   - On GitHub: **Set as a pre-release** (never a normal release during development).
   - Attach a downloadable source zip built from the tag, excluding secrets and `.git`:
     no `*.conf`, `AWG/manifest.*`, `AWG/build-progress.json`, `installer/*.msi`, `account.json`.
     GitHub's automatic source archives are acceptable when no custom asset can be built; the
     `release.yml` template in `docs/github-workflows/` produces the zip when enabled.
   - The release title/notes clearly state the version and development status and carry a brief
     summary of changes.
3. **Report to the user** after each pre-release:
   - direct download link (and/or `freemilk` file link),
   - short summary of what changed,
   - what was tested and what should be tested on Windows.
4. **If GitHub Pre-releases are unsuitable** (e.g. token/workflow limitations), attach/upload the zip
   elsewhere (for example the shared `freemilk-uploads` repository) and give the direct link.
5. **CI:** the workflows live as templates in `docs/github-workflows/ci.yml` and
   `release.yml` until copied to `.github/workflows/`. Enable them when the token/connector allows
   it; never remove the local checks above.

---

## 4. Testing & Approval Loop

- Development is iterative: change → commit on `dev/<topic>` → checks → pre-release `rc.N+1` →
  report → feedback → repeat.
- **All changes stay isolated** in the dev branch and pre-releases until the user explicitly approves
  the final result.
- **Never merge into `main`, create an official (non-pre-release) release, or deploy to production
  without the user's explicit permission.**
- A dev branch may be discarded at any time with no effect on `main`, existing tags or releases.

---

## 5. Final Release (only after explicit user approval)

1. Re-run final checks on the approved commit (Python syntax, PowerShell parse, secret scan, and any
   manual Windows smoke test agreed with the user).
2. Update `VERSION` to `X.Y.Z`, add a new `docs/CHANGELOG.md` section (never edit/remove older entries),
   and update affected docs (`README.md`, `docs/Guide.html`, `docs/TECHNICAL-MANIFEST.md`, `docs/PROGRESS.md`) as
   the project's conventions require.
3. Merge the approved dev branch into `main` (normal merge or fast-forward; no force push) and push
   `main` to `origin`.
4. Create the tag `vX.Y.Z` on `main` and push it.
5. Publish the official GitHub Release (not pre-release) with notes and downloadable assets
   (source zip without secrets; the `release.yml` workflow attaches `PIA-Config-vX.Y.Z.zip`).
   Follow the existing versioning convention: `VERSION` + `docs/CHANGELOG.md` + tag `vX.Y.Z` +
   GitHub Release.
6. Preserve all older tags and releases untouched.
7. Report to the user: release link, assets, version, and summary of changes.

---

## 6. Permanent Repository Rules

- Read this file at the start of any task in this repository; the workflow stays active for all
  future development.
- Respect the existing architecture and stack: Python 3.12 stdlib only (no new dependencies unless
  the user asks), PowerShell 5.1-compatible ASCII-only scripts, `.cmd` launchers, Persian RTL
  docs/UI, existing folder layout (`scripts/`, `docs/`, `AWG/`, `GUI/`, `tools/`, `installer/`,
  `legacy-pia-client/`, `.github/workflows/`, `docs/github-workflows/`).
- Keep the root clean: only the `.cmd` launchers plus `README.md`, `LICENSE`, `AGENTS.md`, `VERSION`,
  `.gitignore`, `.gitattributes` live at the repo root; PowerShell engines go in `scripts/`, docs in `docs/`.
- Follow `docs/SECURITY.md`: never commit secrets or generated configs; never print the PIA token.
- Keep documentation accurate when behavior changes; update `docs/TECHNICAL-MANIFEST.md` /
  `docs/PROGRESS.md` as the project expects.
- Never modify or delete existing stable tags, releases or backup branches; never rewrite history on
  production refs.
- Changes to this policy itself are deliberate: make them in their own commit with a `docs:` message
  explaining why.
