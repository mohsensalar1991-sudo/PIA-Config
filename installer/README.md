# installer

`amneziawg-amd64-3.1.0.msi` is the official AmneziaWG for Windows client (x64):

- Source: https://github.com/amnezia-vpn/amneziawg-windows-client/releases/tag/3.1.0
- Size: 3,641,344 bytes
- SHA-256: `A1B48EA8699CD347832A3691D832004574EF8AD65BCF887611AC8ACB99B7DE8B` (see `SHA256SUMS.txt`)
- Authenticode signer: `CN=Privacy Technologies OU, O=Privacy Technologies OU, S=Harjumaa, C=EE` (valid)
- Installs to `C:\Program Files\AmneziaWG` (`amneziawg.exe`, `awg.exe`, `wintun.dll`) and service `AmneziaWGManager`.

The `.msi` is **not** committed to git (binary). Obtain it by:
- `Setup.cmd` → `scripts\Setup-AWG.ps1` (downloads it automatically if missing and verifies the SHA-256), or
- manual: `curl -L -o amneziawg-amd64-3.1.0.msi https://github.com/amnezia-vpn/amneziawg-windows-client/releases/download/3.1.0/amneziawg-amd64-3.1.0.msi`

Install: `msiexec /i amneziawg-amd64-3.1.0.msi /qn` (Administrator/UAC).
