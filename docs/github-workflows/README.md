# GitHub Actions workflows (templates)

The Composio GitHub connection used to create this repo has **no `workflow` scope**, so files cannot be
written into `.github/workflows/` through the API (GitHub answers 404 for that path).

Templates are kept here instead:
- `ci.yml` — on push to `main` / PR: python syntax check, PowerShell syntax check, required files check, secret-leak check.
- `release.yml` — on tag push `v*`: builds a source zip (no `.conf`) and attaches it to a GitHub Release.

## Enable them (30 seconds, from the GitHub web UI)
1. Repo → **Add file → Create new file**
2. Filename: `.github/workflows/ci.yml` → paste `docs/github-workflows/ci.yml` → Commit.
3. Repeat for `.github/workflows/release.yml` with `docs/github-workflows/release.yml`.

(Or push from a local clone with a Personal Access Token that has the `workflow` scope.)
