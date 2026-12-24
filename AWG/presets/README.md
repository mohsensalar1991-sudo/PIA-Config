# AWG presets (generated — NOT stored in git)

Three ready-to-use presets used by `AWG-Greenland.cmd`, `AWG-US-Texas.cmd`, `AWG-US-California.cmd`
and `scripts\AWG-Connect.ps1 -Name <name>`:

| Preset file | Region (`region_id`) | Tested server (2026-12-24) |
|---|---|---|
| `Greenland.conf` | `greenland` | 91.90.120.131 (ok) |
| `US-Texas.conf` | `us_south_west` | 181.214.93.24 (ok, Dallas) |
| `US-California.conf` | `us_california` | 136.144.33.12 (ok, Los Angeles) |

## How to create them

They are copies of the primary config of each region in `AWG\manifest.json` (`regions[].primary`,
which prefers a `tested == ok` server). Normally `scripts\Setup-AWG.ps1` creates them automatically after
`tools\awg_build_all.py`. Manually:

```powershell
# after running tools\awg_build_all.py
Copy-Item AWG\configs\greenland-91_90_120_131.conf      AWG\presets\Greenland.conf
Copy-Item AWG\configs\us_south_west-181_214_93_24.conf  AWG\presets\US-Texas.conf
Copy-Item AWG\configs\us_california-136_144_33_12.conf  AWG\presets\US-California.conf
```

The tunnel name (Windows service) is `AmneziaWGTunnel$<conf file base name>`.
The `.conf` files contain private keys and are excluded from git (`.gitignore`).
