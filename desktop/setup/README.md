# Setup.exe — installer and uninstaller

`Setup.exe` installs the self-contained desktop app and its bundled binaries into
`%ProgramFiles%\PiaConfig` on Windows 10/11 x64. It is built by
`desktop/setup/build-setup.ps1` with [Inno Setup 6](https://jrsoftware.org/isinfo.php)
(build-time tool only, preinstalled on `windows-latest`; it is not part of the app).

## What the package contains

- the self-contained win-x64 publish of `PiaConfig.exe` (no Python, .NET runtime, AmneziaWG or
  PIA client required on the target machine),
- `tunnel.dll`, `wintun.dll`, `wireproxy-awg.exe` and `ca.rsa.4096.crt` (same pinned files as
  `desktop/THIRDPARTY.md`),
- no debug symbols (`*.pdb`), no PIA account credentials, tokens, `.conf` files or other secrets.

## Install

- Requires Administrator (UAC) and 64-bit Windows 10/11. Installs to `{autopf}\PiaConfig` in
  64-bit mode, creates a Start Menu shortcut (desktop shortcut is an unchecked optional task),
  and registers an uninstall entry in Settings → Apps (`DisplayName`: `PiaConfig`,
  `Publisher`: `PiaConfig`).
- The tunnel service (`PIAConfigTunnel`) is still created on demand at connect time with manual
  start; the installer does not pre-install or start a tunnel.
- Re-running `Setup.exe` upgrades the files in place: it first stops the tray app and, if a tunnel
  or service exists, runs the installed app's `disconnect` to remove the tunnel before replacing
  files. User data in `%ProgramData%\PiaConfig` is kept.
- The installer UI uses the Unofficial Farsi translation of Inno Setup (`Farsi.isl`, from
  `https://github.com/jrsoftware/issrc/blob/main/Files/Languages/Unofficial/Farsi.isl`,
  distributed under the Inno Setup license).

## Uninstall

- Starts from Settings → Apps (or `unins000.exe` in the install folder). The uninstaller:
  1. closes any running `PiaConfig.exe` (tray and tunnel service process),
  2. runs `PiaConfig.exe disconnect` if a tunnel state, temporary config or `PIAConfigTunnel`
     service exists, so the service, Wintun adapter, routes and DNS are removed with the app's
     tested cleanup; then falls back to `sc stop/delete PIAConfigTunnel` and removing only the
     `PIAConfigTunnel` adapter if anything is left,
  3. always deletes the temporary `session.conf` and the health-test temporary configs directory
     (`%ProgramData%\PiaConfig\health`, which holds generated private keys),
  4. in the interactive uninstaller asks whether to delete or keep `%ProgramData%\PiaConfig`
     (username, DPAPI-encrypted password/token, settings, server list cache, logs): Yes deletes
     it, No keeps it (default), Cancel aborts the uninstall,
  5. removes the installed files, shortcuts and uninstall registry entry.
- Silent uninstall switches (used by the automated tests):
  `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART` keeps data; add `/DELETEDATA=1` to delete
  `%ProgramData%\PiaConfig`.

## Branding and SmartScreen

- The product is presented as **PiaConfig**, an unofficial client: the installer welcome and
  finish text, the main window header and the installation metadata state that it is not
  affiliated with or endorsed by Private Internet Access. The publisher/company metadata is
  `PiaConfig` only; no builder account, email, URL or personal path is embedded in the package.
- `Setup.exe` is not code-signed. Windows SmartScreen may show "Windows protected your PC" when
  it is downloaded from the internet; the user should compare its SHA-256 with the published
  value first, then choose **More info → Run anyway** if it matches.
- Unsigned Inno Setup installers are sometimes flagged as a false positive by Windows Defender,
  especially when a new build produces a new file hash with no reputation. The build workflow runs
  a Defender scan on `Setup.exe` (and an extracted copy with Zone.Identifier) and reports the result.
  If Defender quarantines `Setup.exe` on another machine, restore it from Windows Security →
  Protection history (or add a temporary exclusion), verify its SHA-256, and submit the file to
  Microsoft's false-positive portal at https://www.microsoft.com/en-us/wdsi/filesubmission.
  Authenticode code signing of `Setup.exe` and `PiaConfig.exe` is the permanent way to avoid
  reputation and SmartScreen warnings; the installer uses native Task Scheduler COM, registry
  queries and `pnputil` instead of PowerShell commands.
- The SHA-256 of the built `Setup.exe` is published in the CI evidence report for the current
  version (`desktop/docs/FINAL-ROADMAP-REPORT.md` for 0.10.0) and printed in the workflow log.
  `desktop/setup/results/SETUP-REPORT.md` and `setup-results.json` are the preserved historical
  version 0.3.0 report and must not be used as evidence for later versions. Verify with:

  ```powershell
  Get-FileHash .\Setup.exe -Algorithm SHA256
  ```

## Build and tests

```powershell
# 1. binaries (tunnel.dll, wintun.dll, wireproxy-awg.exe) into a work dir
desktop/phase0/prepare_binaries.ps1 -WorkDir C:\work\setup
# 2. self-contained publish without debug symbols
dotnet publish desktop/src/PiaConfig/PiaConfig.csproj -c Release -r win-x64 --self-contained true -o C:\work\setup\publish -p:DebugType=None -p:DebugSymbols=false
Copy-Item C:\work\setup\bin\tunnel.dll, C:\work\setup\bin\wintun.dll, C:\work\setup\bin\wireproxy-awg.exe C:\work\setup\publish -Force
# 3. Setup.exe + setup-artifact.json (version, size, SHA-256 of Setup.exe and binaries)
desktop/setup/build-setup.ps1 -PublishDir C:\work\setup\publish -OutputDir C:\work\setup\out
```

- `.github/workflows/desktop-setup-build.yml` — on pushes touching the app/setup: builds
  `Setup.exe` and runs `desktop/setup/installer-test.ps1` on a fresh `windows-latest` runner
  (artifact only, no `setup-dotnet` step, restricted `PATH`, `DOTNET_ROOT` removed): silent
  install, required files and hashes, uninstall registry entry, shortcuts, version metadata, no
  builder/account strings, no secret files/PDBs, `diagnose`/`status`/tray startup, uninstall
  keeping data, reinstall preserving data, uninstall closing the running tray and deleting data.
- `.github/workflows/setup-integration.yml` — triggered by `desktop/setup/run-trigger.txt`; builds
  `Setup.exe`, runs the same clean-runner smoke test, then installs, logs in with the repository
  secrets `PIA_USER`/`PIA_PASS` (removed after the final verification at the user's request;
  re-add them before re-running this workflow), connects a real tunnel under a SYSTEM watchdog
  (self-tested first), uninstalls while connected with `/DELETEDATA=1`, and verifies the service,
  adapter, files, data, registry entry, shortcut and processes are gone and the internet/DNS/
  public IP are restored. Sanitized results are committed to `desktop/setup/results/`.
- The interactive uninstall data question is not clicked by the automated tests; the silent
  default (keep) and `/DELETEDATA=1` paths are what CI exercises.
