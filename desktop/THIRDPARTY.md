# Third-party binaries — desktop app

Every third-party binary used by the desktop app is built or downloaded at a pinned version and
verified by hash in `desktop/phase0/prepare_binaries.ps1` and again in
`desktop/setup/build-setup.ps1` (CI runs both before publishing and fails on any mismatch). Binaries
are not committed to git; they are placed next to `PiaConfig.exe` in the publish output.

| Binary | Source | Version / commit | SHA-256 | License |
|---|---|---|---|---|
| `tunnel.dll` | https://github.com/amnezia-vpn/amneziawg-windows (built from source) | commit `e90531d15802cb976773f3b63443bc281f738ca3`, Go `go1.25.0` (pinned download `go1.25.0.windows-amd64.zip`, SHA-256 `89efb4f9b30812eee083cc1770fdd2913c14d301064f6454851428f9707d190b`), llvm-mingw 20201020 | `e1ea685c311bb62f72b2a9a1974fd64925b92fd89f76b0f5759c688ff14cc552` | MIT |
| `wintun.dll` | https://www.wintun.net/builds/wintun-0.14.1.zip | 0.14.1 (amd64) | `e5da8447dc2c320edc0fc52fa01885c103de8c118481f683643cacc3220dafce` | see Wintun archive (GPLv2 / WireGuard LLC license text) |
| `ca.rsa.4096.crt` (data file) | https://github.com/pia-foss/manual-connections (`ca.rsa.4096.crt`) | official PIA CA certificate | committed at `desktop/phase0/ca.rsa.4096.crt` (`32e9b1d1433ea97614f2a14c6e358e3f57c0570cc9f6b2ee812699ba696c66ab`) | MIT (PIA manual-connections) |
| `wireproxy-awg.exe` (server health tests, userspace proxy) | https://github.com/artem-russkikh/wireproxy-awg | v1.0.18, commit `84f4795ea76f9c3168a61e478d0fe0e5c3238308` | `3e59b2c518cf2402f8d858caf977205dfa9277703eddb266a34395c93674bbec` | ISC |

The hashes of the files actually used in a CI run are recorded in `desktop/phase1/results/`
(`phase1-results.json` and the report) and in `desktop/setup/results/` (`setup-results.json` and
the report).

Build-time only (not shipped in the app): Inno Setup 6.7.1 (`https://jrsoftware.org/isinfo.php`,
preinstalled on `windows-latest`) compiles `desktop/setup/PiaConfig.iss` into `Setup.exe`;
`desktop/setup/Farsi.isl` is the Unofficial Farsi translation from
`https://github.com/jrsoftware/issrc/blob/main/Files/Languages/Unofficial/Farsi.isl` (Inno Setup
license).
