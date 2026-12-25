# PiaConfig desktop app - Setup.exe results for version 0.7.0

This report covers the **version 0.7.0** installer built from commit
`1a8995aac579a65ae2baf9e4a367953461b34732` on branch `dev/desktop-app`.
It is separate from the historical version 0.3.0 report in
`desktop/setup/results/SETUP-REPORT.md` / `setup-results.json`, which must not be used as
evidence for 0.7.0.

## Source of this report

- Workflow: `Desktop setup build` (`.github/workflows/desktop-setup-build.yml`)
- Workflow run: `51774879447`
  (https://github.com/mohsensalar1991-sudo/PIA-Config/actions/runs/51774879447)
- Build job: `160060618496` - passed (`2m 33s`)
- Smoke job: `160061673695` - passed (`1m 4s`)
- Runner: Windows Server 2025 Datacenter `10.0.26100`, GitHub runner image
  `windows-2025-vs2026` version `20261213.340.1`
- .NET setup on the build runner: SDK `10.0.405`, runtime `10.0.16`

Every value below is copied from the job logs of that run; nothing was invented or
reconstructed.

## Build job evidence

- Version built: `0.7.0` (from `desktop/src/PiaConfig/PiaConfig.csproj`)
- Third-party binaries prepared by `desktop/phase0/prepare_binaries.ps1` (log values):
  - `tunnel.dll sha256=e1ea685c311bb62f72b2a9a1974fd64925b92fd89f76b0f5759c688ff14cc552`
  - `wireproxy sha256=3e59b2c518cf2402f8d858caf977205dfa9277703eddb266a34395c93674bbec`
- `dotnet publish` completed successfully with no debug symbols
  (`-p:DebugType=None -p:DebugSymbols=false`)
- `build-setup.ps1` log output:
  - `Setup.exe sha256=c008936f7a676107a17bdf9a3c53bfe780592702220cb21f80dfcb48806be3db`
  - `Setup.exe size=55402697`
  - `Inno Setup version=unknown` (the compiler file version was reported as `unknown` on
    this runner)
- Uploaded artifact: `PiaConfig-Setup`, artifact ID `17844413267`, final archive size
  `54818839` bytes, uploaded artifact zip SHA-256
  `dad2c124e87f4a1d3e194f0d49a4e492c9063d87c0fa296c7193054e0e57ed08`
  (the artifact zip contains `Setup.exe` and `setup-artifact.json`; the `Setup.exe` SHA-256
  above is the file to compare before running it).

## Smoke job evidence

- The smoke job downloaded the `PiaConfig-Setup` artifact from the same run (artifact ID
  `17844413267`, expected digest `sha256:dad2c124e87f4a1d3e194f0d49a4e492c9063d87c0fa296c7193054e0e57ed08`)
- Log output:
  - `setup sha256=c008936f7a676107a17bdf9a3c53bfe780592702220cb21f80dfcb48806be3db`
  - `SMOKE TEST PASSED`
- The smoke job runs `desktop/setup/installer-test.ps1` on a fresh `windows-latest` runner.
  It asserts: clean environment, silent install exit code, required files installed, binary
  hashes match the build artifact, uninstall registry entry and version metadata, Start Menu
  shortcut and absent desktop shortcut, no builder/account strings, no secret files or PDBs,
  `diagnose`, runs without .NET installed, `status` disconnected exit code 2, tray startup,
  uninstall keeping data, marker kept, reinstall preserving data, uninstall closing the tray,
  uninstall deleting data, and final clean state.
  The workflow prints the summary line above and passes only when all assertions succeed;
  per-assertion JSON from this workflow is not uploaded as a separate artifact, so individual
  boolean values are not reproduced here.

## What was NOT tested for 0.7.0

- Real-tunnel install/uninstall integration (`.github/workflows/setup-integration.yml`) was
  **NOT TESTED** on 0.7.0: it needs repository secrets `PIA_USER` and `PIA_PASS`, which were
  removed after the final verification at the user's request.
- The interactive uninstall data question is not clicked by automated tests; the silent
  default (keep) and `/DELETEDATA=1` paths are what CI exercises.
- Interactive visual review of the installer wizard on a real desktop is **NOT TESTED** in CI.

## SmartScreen

`Setup.exe` is not code-signed, so Windows may show "Windows protected your PC". Verify the
SHA-256 printed above (`Get-FileHash .\Setup.exe -Algorithm SHA256`) before choosing
**More info > Run anyway**.
