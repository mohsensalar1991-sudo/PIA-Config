# AWG configs (generated — NOT stored in git)

This folder holds the generated AmneziaWG configs, one file per AWG server:

```
AWG\configs\<region_id>-<server_ip with dots replaced by underscores>.conf
```

Examples:
- `us_south_west-181_214_93_24.conf`
- `us_california-136_144_33_12.conf`
- `greenland-91_90_120_131.conf`

## Why are they not in the repository?

Each `.conf` contains a **WireGuard private key** that is registered with a PIA AWG server
(`add-awg-key`). That is a credential: it is ignored by `.gitignore` on purpose (see `docs/SECURITY.md`).

## How to (re)generate them

Prerequisite: PIA client installed and logged in on this machine (token in
`C:\Program Files\Private Internet Access\data\account.json`), Python 3.12, Administrator.

```powershell
python tools\awg_build_all.py --workers 16        # resume-friendly; skips regions already in AWG\build-progress.json
python tools\awg_build_all.py --workers 16 --force   # rebuild everything (use after PIA rotates servers)
python tools\finalize_manifest.py                  # re-apply the TESTED map to manifest.json / manifest.csv
```

Output: one `.conf` per server (542 files at 2026-12-24), plus `AWG\manifest.json`, `AWG\manifest.csv`,
`AWG\build-progress.json`. See `AWG\example.conf.template` for the exact format.

The `TESTED` map at the top of `tools\awg_build_all.py` records which servers were tested
(`ok` / `failed`) — see `manifest.csv` columns `tested` and `test_note`.
