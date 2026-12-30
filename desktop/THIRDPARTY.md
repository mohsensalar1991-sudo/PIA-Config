# Third-party binaries — desktop app

Every third-party binary used by the desktop app is built or downloaded at a pinned version and
verified by hash in `desktop/build/prepare_binaries.ps1` and again in
`desktop/setup/build-setup.ps1` (CI runs both before publishing and fails on any mismatch). Binaries
are not committed to git; they are placed next to `PiaConfig.exe` in the publish output.

| Binary | Source | Version / commit | SHA-256 | License |
|---|---|---|---|---|
| `tunnel.dll` | https://github.com/amnezia-vpn/amneziawg-windows (built from source) | commit `e90531d15802cb976773f3b63443bc281f738ca3`, Go `go1.25.0` (pinned download `go1.25.0.windows-amd64.zip`, SHA-256 `89efb4f9b30812eee083cc1770fdd2913c14d301064f6454851428f9707d190b`), llvm-mingw 20201020 | `e1ea685c311bb62f72b2a9a1974fd64925b92fd89f76b0f5759c688ff14cc552` | MIT |
| `wintun.dll` | https://www.wintun.net/builds/wintun-0.14.1.zip | 0.14.1 (amd64) | `e5da8447dc2c320edc0fc52fa01885c103de8c118481f683643cacc3220dafce` | see Wintun archive (GPLv2 / WireGuard LLC license text) |
| `ca.rsa.4096.crt` (data file) | https://github.com/pia-foss/manual-connections (`ca.rsa.4096.crt`) | official PIA CA certificate | committed at `desktop/build/ca.rsa.4096.crt` (`32e9b1d1433ea97614f2a14c6e358e3f57c0570cc9f6b2ee812699ba696c66ab`) | MIT (PIA manual-connections) |
| `wireproxy-awg.exe` (server health tests, userspace proxy) | https://github.com/artem-russkikh/wireproxy-awg | v1.0.18, commit `84f4795ea76f9c3168a61e478d0fe0e5c3238308` | `3e59b2c518cf2402f8d858caf977205dfa9277703eddb266a34395c93674bbec` | ISC |

The hashes of the files actually used in a CI run are printed in the workflow logs and recorded in
the `setup-artifact.json` next to `Setup.exe` in the `PiaConfig-Setup` artifact (version, size,
SHA-256 of `Setup.exe` and binaries). Historical 0.3.0 and 0.7.0 setup reports are in
`docs/history/setup/`.

Bundled UI font (committed in `desktop/src/PiaConfig/Fonts/` and compiled into the app as WPF
resources; not a separate binary next to the EXE):

| File | Source | Version | SHA-256 | License |
|---|---|---|---|---|
| `Vazirmatn-Regular.ttf` | https://github.com/rastikerdar/vazirmatn (`fonts/ttf/Vazirmatn-Regular.ttf`) | v33.003 | `b69fd4c680b8f3f225feabcc655a2c585d97627b8f5f5c0f9985e894069f3a56` | SIL OFL 1.1 |
| `Vazirmatn-Medium.ttf` | https://github.com/rastikerdar/vazirmatn (`fonts/ttf/Vazirmatn-Medium.ttf`) | v33.003 | `b986623e4ddef10755e04be39f8ea7bcb1dc08bfe8dd0aa6af395736f256ad4a` | SIL OFL 1.1 |
| `Vazirmatn-Bold.ttf` | https://github.com/rastikerdar/vazirmatn (`fonts/ttf/Vazirmatn-Bold.ttf`) | v33.003 | `f635fdbea28f265de395ba83b4b1570dcf2f58d13c65469e61903b1c2d2ae723` | SIL OFL 1.1 |
| `OFL.txt` | https://github.com/rastikerdar/vazirmatn (`OFL.txt`) | v33.003 | `17e355067c8284f47743a1ee3b1ef7ff684ff0601eda357f9353b10b3016ab31` | SIL OFL 1.1 |

Bundled country flags (committed in `desktop/src/PiaConfig/Flags/` and compiled into the app as
WPF resources; 119 country codes + `neutral.png`):

| Files | Source | Version / commit | SHA-256 | License |
|---|---|---|---|---|
| `Flags/*.png` (119 country codes + `neutral.png`) | https://github.com/catamphetamine/country-flag-icons | version/commit not recorded (files added by the owner; commits `247a851` to `1243ebe`) | committed in `desktop/src/PiaConfig/Flags/` | MIT |

The flag PNGs in `desktop/src/PiaConfig/Flags/` come from
`https://github.com/catamphetamine/country-flag-icons` (MIT). The complete license text below is
copied from the `LICENSE` file in that repository (master branch):

```
(The MIT License)

Copyright (c) 2020 @catamphetamine <purecatamphetamine@gmail.com>

Permission is hereby granted, free of charge, to any person obtaining
a copy of this software and associated documentation files (the
'Software'), to deal in the Software without restriction, including
without limitation the rights to use, copy, modify, merge, publish,
distribute, sublicense, and/or sell copies of the Software, and to
permit persons to whom the Software is furnished to do so, subject to
the following conditions:

The above copyright notice and this permission notice shall be
included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED 'AS IS', WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

Build-time only (not shipped in the app): Inno Setup 6.7.1 (`https://jrsoftware.org/isinfo.php`,
preinstalled on `windows-latest`) compiles `desktop/setup/PiaConfig.iss` into `Setup.exe`;
`desktop/setup/Farsi.isl` is the Unofficial Farsi translation from
`https://github.com/jrsoftware/issrc/blob/main/Files/Languages/Unofficial/Farsi.isl` (Inno Setup
license).
