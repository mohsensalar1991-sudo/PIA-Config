# Phase 4 real-tunnel test scripts

These scripts are ready to run on a Windows test machine with PiaConfig 0.8.2 installed
(Desktop setup build run #47, Setup.exe SHA-256
`03fbc5712c544b61c6e1d5a9dbffe6809a4160159c1baaabcd3311dc94fce96f`). They do not modify the app,
installer or version. ASCII only.

## Prerequisites

- Run from an elevated Windows PowerShell window as the logged-in Windows user (Highest /
  Administrator), **not** as SYSTEM. The PIA login/password is stored encrypted with DPAPI in the
  current-user scope. Log in once as this elevated user before testing:
  `"C:\Program Files\PiaConfig\PiaConfig.exe" login` (or use the main window login).
- Run as a user where `C:\Program Files\PiaConfig\PiaConfig.exe` exists and the Windows Firewall
  cmdlets (`New-NetFirewallRule`, `Remove-NetFirewallRule`) and Task Scheduler (`schtasks.exe`) work.
- Test 4 needs a region with at least 2 AWG servers so the reconnect picks another server while
  the old endpoint UDP is blocked. The default is `us_california`; override with `-Region <id>`
  (list regions with `PiaConfig.exe servers`). The script verifies the count before starting.
- The scripts touch only PIAConfig resources: `PIAConfigTunnel` service/adapter, installed
  `PiaConfig.exe` processes started by the script, `PiaTest*` firewall rules, the
  `PiaTest-SafetySentinel` scheduled task, the `PIAConfigTunnelWatchdog` task installed by the
  app, and the safety process identified by its unique run id. Hiddify and other VPNs/services are
  not modified. Before starting, a test stops an already running PiaConfig tray app (only
  no-argument `PiaConfig.exe` processes) and cleans up pre-existing PIAConfig tunnel leftovers and
  `PiaTest*` rules, so the test machine should be reserved for testing.

## Safety task and cleanup

Before any tunnel is started, each test registers a separate scheduled task
`PiaTest-SafetySentinel` running as SYSTEM. It sleeps for `-SafetyTimeoutSec` (test 5 is capped at
360 seconds; test 2/3 use 780 seconds to cover the 600-second idle window) and then, if the test
did not finish, runs:

1. `PiaConfig.exe disconnect`,
2. removal of firewall rules whose Name or DisplayName starts with `PiaTest`,
3. `desktop/testing/tunnel-safety-watchdog.ps1` as a fallback that removes only the exact
   `PIAConfigTunnel` service and adapter,
4. deletion of its own task.

The task XML sets `<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>` and
`<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>` so the sentinel starts on battery and is
not stopped by switching to battery power. `Start-Phase4SafetyTask` registers the task, starts it
with `schtasks /run`, and waits up to 30 seconds for the `armed run=<RunId>` line in
`phase4-safety.log` before a tunnel connect is allowed to continue; a failed create, failed run or
missing armed line aborts the test.

All external program calls in `desktop/testing` (`schtasks.exe`, `curl.exe`, `sc.exe`,
`powershell.exe`, `PiaConfig.exe`) go through the shared `desktop/testing/safe-process.ps1`
wrapper (`Invoke-TestingProcess`). It captures stdout/stderr with `ProcessStartInfo` and decides
success from the exit code, so Windows PowerShell 5.1 with `$ErrorActionPreference = 'Stop'` does
not turn a native stderr line (for example `schtasks /delete` on a missing task) into a
terminating error. Create/run failures of the safety task still throw and stop the test.

Every test's `finally` block restores the environment: stops the tray app it started, removes
`PiaTest*` rules, runs `disconnect` (and `tunnel-safety-watchdog.ps1` if needed), verifies no
`PIAConfigTunnel` service/adapter/state/lease remains, stops the sleeping safety process and
deletes the safety task. The safety sleep process is identified by its unique `-RunId`; no other
PowerShell processes are stopped.

## Results

All result files go to `C:\PiaTest\results` by default (`-ResultsDir` override exists for DryRun):

- `phase4-test1.json` ... `phase4-test5.json` — sanitized JSON results.
- `phase4-safety.log` and `phase4-tunnel-safety-watchdog.log` — safety cleanup logs.

Result JSON and logs are masked: IPv4/IPv6 values are replaced with stable tokens and usernames
and profile paths are replaced; results contain no user IP address and no username. Raw app logs
remain in `C:\ProgramData\PiaConfig\logs\pia-config.log`.

## How to run

Open an elevated PowerShell as the logged-in user and run from the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\testing\phase4\test1.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\testing\phase4\test2.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\testing\phase4\test3.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\testing\phase4\test4.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\desktop\testing\phase4\test5.ps1
```

Optional parameters (defaults in parentheses):

- All tests: `-DryRun`, `-ResultsDir` (`C:\PiaTest\results`), `-ExePath`
  (`C:\Program Files\PiaConfig\PiaConfig.exe`), `-Region` (`us_california`),
  `-SafetyTimeoutSec` (test-specific).
- test2/test3: `-IdleSec` (`600`).
- test4: `-MaxWaitSec` (`180`), `-SafetyTimeoutSec` (`300`).
- test5: `-MaxWaitSec` (`300`), `-SafetyTimeoutSec` (`360`, must be 60..360).

What each test runs:

1. **test1** — registers the SYSTEM safety task, then performs 3 connect/disconnect cycles with
   `PiaConfig.exe connect <region>` / `status` / `disconnect` / `status`. For every cycle it
   extracts the `Checks:` line and counts/sanitized messages for `PC-3105`, `PC-3107`, `PC-3108`
   and `PC-3109`, and verifies the tunnel is gone after each disconnect.
2. **test2** — connects via CLI, opens the tray app as the same user (waits for `PC-8110` and an
   `OwnedActive` lease), adds `PiaTest-Block-PublicIpProbe` (outbound block TCP 80/443 for
   `PiaConfig.exe` only; DNS/UDP stays open), stays idle for 600 seconds, and verifies no
   `PC-8120`, the tunnel is still connected, and probe failures were logged.
3. **test3** — connects via CLI in detached mode (`DetachedIntentional` lease, no tray app),
   verifies `PIAConfigTunnelWatchdog`, stays idle for 600 seconds, verifies no
   `PC-8241`/`PC-8214`/`PC-8215` cleanup and the tunnel is still up, and writes a `PC-8240`
   liveness summary (verdict/action counts, max dead checks, stats/physical/sleep flags).
4. **test4** — connects via CLI, opens the tray app as the same user (waits for `PC-8110` and
   `OwnedActive`), adds `PiaTest-Block-Udp-Endpoint` (outbound block UDP to the endpoint IPv4 for
   `PiaConfig.exe` only), and records the time from rule creation to `PC-8112 verdict=DeadServer`,
   `PC-8120`, and `PC-8122 reconnect succeeded`, verifying the app stayed open and reconnected.
5. **test5** — connects via CLI in detached mode (no tray app), adds the same
   `PiaTest-Block-Udp-Endpoint` rule, waits for `PC-8241` and watchdog cleanup (`PC-8214`), then
   verifies no tunnel/state/lease remains, a physical default route exists, and direct HTTP works
   (`internet_restored`). Safety timeout is capped at 360 seconds.

## DryRun and CI

`-DryRun` performs no tunnel connection, process start, firewall change or scheduled task
creation and writes only a dry-run JSON plan to the results directory. It reports environment
facts (is_system/is_admin/exe_present/credentials_present/log_present/watchdog_task_present) and
lists planned steps.

In CI (`.github/workflows/ci.yml`), every `.ps1` file is syntax-checked by the existing
PowerShell parser step, and the five test scripts plus `safety-restore.ps1` are executed with
`powershell.exe -File ... -DryRun` on the Windows runner (no tunnel).

A second CI step runs `desktop/testing/phase4/ci-safety-smoke.ps1` with Windows PowerShell 5.1
(`shell: powershell` and child `powershell.exe`) and `$ErrorActionPreference = 'Stop'`:

- it checks safe external calls (`Get-Phase4EnvironmentInfo`, `Initialize-Phase4Environment`,
  `Test-Phase4DirectHttp`, `Test-Phase4ScheduledTaskExists`);
- it exercises the sentinel task lifecycle while the task does not exist: register, run as
  SYSTEM (verified in the task XML and process owner), observe the `armed run=<RunId>` line,
  stop/delete, verify no task or process remains, and register/run/stop it a second time;
- it verifies the exported task XML has `DisallowStartIfOnBatteries=false`,
  `StopIfGoingOnBatteries=false`, `RunLevel=HighestAvailable` and a SYSTEM principal;
- it runs the real `test1.ps1` .. `test5.ps1` with a stub `PiaConfig.exe` and
  `PHASE4_CI_FAKE_TUNNEL=1` (no PIA account, no tunnel). The stub simulates connected
  state/lease/log and fake service/adapter markers via `Test-Phase4*` helpers, the tray app,
  the detached watchdog ticker/cleanup and the `PIAConfigTunnelWatchdog` task. The tests still
  perform real `New-NetFirewallRule` / `Remove-NetFirewallRule` calls, write their JSON results,
  run the SYSTEM safety task and `finally` cleanup; `IdleSec=5` and `MaxWaitSec=30` are used only
  for CI speed. The step asserts each test's status/fields, no leftover task, process, firewall
  rule or temporary file and removes all temporary destinations afterwards.
- The fake-tunnel mode only replaces the service/adapter existence helpers when
  `PHASE4_CI_FAKE_TUNNEL=1`; real runs do not set it and still query Windows directly.

Still not executed in CI (need a real Windows machine with PIA account and installed app): real
PIA login/connect/disconnect, real tunnel and tray app, the 10-minute idle windows, real
firewall blocking, real DeadServer/reconnect timing, real watchdog ticks and internet
restoration.
