# GitHub Actions workflows

Active copies live in `.github/workflows/ci.yml` and `.github/workflows/release.yml`.
The files in this folder are the reference copies — update both when changing a workflow.

- `ci.yml` — on push to `main` / `dev/**` and on PRs: Python syntax check, offline unit tests
  (`tools/test_awg_build_all.py`: X25519 vectors + config format), PowerShell syntax check,
  required-files check, secret-leak check (`*.conf`, `*.msi`, `account.json`, manifests).
- `release.yml` — on tag push `v*`: builds a source zip (no `.conf` / `.msi` / `account.json` /
  manifests) and attaches it to the GitHub Release.

If a connector token cannot write `.github/workflows/`, create or update the files from the GitHub
web UI (Repo → Add file → Create new file, path `.github/workflows/<name>.yml`).
