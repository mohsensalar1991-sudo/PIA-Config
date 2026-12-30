# Phase 0.2C — Design & Test Plan (DESIGN ONLY, NOT EXECUTED)

- Repository: `mohsensalar1991-sudo/PIA-Config`
- Branch verified: `dev/desktop-app`
- HEAD verified (at design start): `742a645` (bot results commit; underlying source/test commit `b1db893`, trigger `99258a5`)
- Version verified: `0.7.0` (`desktop/src/PiaConfig/PiaConfig.csproj`, `app.manifest`, `PiaConfig.iss`, `VERSION` untouched)
- `main` verified: `4c85f66`; no branch, tag, release or merge changes are part of this task
- Status: **Design and test planning only. No production code, test code, installer, Scheduled Task configuration, version or network was changed. No Phase 0.2C test was executed for this document. Do not mark any item in this plan PASS until executed with evidence.**

## 1. Scope and Objectives

Phase 0.2C is the broader failure, integration, security and test-matrix phase following the approved
Phase 0.2B implementation. This document defines what must be tested, how, with which privileges,
what evidence is required, and the safety gates that prevent the tests themselves from violating the
project's invariants.

Objectives:

1. Verify the Phase 0.2B lease/watchdog/recovery architecture across process, health, failure,
   concurrency, permission and cleanup scenarios, separating unit, Windows dummy/controlled
   integration, and real PIA tunnel tests.
2. Verify all 13 safety invariants in Section 10 for every applicable scenario.
3. Define objective pass/fail criteria and evidence collection before any execution.
4. Keep real PIA tunnel tests blocked until the owner explicitly authorizes an approved test
   environment; never add, request, commit or print PIA credentials or GitHub secrets.
5. Divide execution into independently reviewable stages with an approval gate after each stage.
6. This document itself is an uncommitted draft; it implements nothing.

Out of scope for this document: implementing Phase 0.2C, modifying production code/tests/installer,
executing tests, real VPN/network tests, adding credentials/secrets, changing version, merging,
tagging or releasing.

## 2. Current Architecture Summary (verified from current source, not from old reports)

### 2.1 Process model and paths

- Single EXE `PiaConfig.exe` (WPF/.NET 10, manifest `requireAdministrator`). No arguments starts the
  tray app; `/service <conf> <name>` is the tunnel service stub; CLI verbs are `login`, `servers`,
  `connect <region>`, `disconnect`, `watchdog`, `status`, `diagnose`. `watchdog` accepts no
  additional arguments (`Cli.cs`, `Program.cs`).
- Tray single-instance mutex: `Local\PiaConfigTrayInstance`; a second launch signals
  `Local\PiaConfigShowWindow` to show the existing main window.
- `main` window close does not exit the application (`ShutdownMode = OnExplicitShutdown`); the tray
  `TrayController` timer and heartbeat keep running. Exit is explicit through tray Exit.
- Data directory: `%ProgramData%\PiaConfig` (CommonApplicationData). Files:
  `state.json`, `tunnel-lease.json`, `watchdog-state.json`, `session.conf`, `serverlist-v7.json`,
  `credentials.dat`, `logs\pia-config.log`.
- ACL hardening: `AppPaths.EnsureDataDir()` runs `icacls <path> /inheritance:r /grant:r
  *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F` for DataDir and LogDir; `RestrictAcl(file)` grants
  only `*S-1-5-18:F` and `*S-1-5-32-544:F`. Quarantine files, `session.conf`, lease/state files
  inherit or are explicitly restricted to SYSTEM and Administrators.
- `AppPaths.ExePath` is `Environment.ProcessPath`; the watchdog task accepts only the canonical
  `%ProgramFiles%\PiaConfig\PiaConfig.exe` path (case-insensitive full path, existing, no reparse
  point on file, directory, or Program Files).

### 2.2 Ownership lease model (`TunnelLease.cs`)

- **Invariant-13 approved target for lease/ownership semantics:** when required structural tunnel
  setup succeeds, a public-IP probe failure alone must not delete or invalidate the active lease,
  release tunnel ownership, or stop/invalidate heartbeat; lease/connectionId/ownership remain
  valid and "Connected — IP Unverified" is the intended active state. Current source: lease stays
  `Connecting` during public-IP polling and `ConnectCoreAsync` cleanup deletes state/lease/task on
  probe timeout (violation recorded as defect; Section 2.9; no source fix authorized here).
- Modes (`LeaseModes`): `Connecting`, `OwnedActive`, `DetachedIntentional`, `DetachedObserved`
  (case-insensitive normalized on load).
- `TunnelLease` fields: `connectionId`, `mode`, `reason`, `ownerPid`, `ownerProcessStartUtc`,
  `ownerSessionId`, `processHeartbeatUtc`, `monitorHeartbeatUtc`, `updatedAtUtc`,
  `tunnelServiceName`, `adapterName`, `endpointIp`, `endpointIfIndex`, `endpointNextHop`, `exePath`.
- Lease validation (`LeaseValidation.Validate`) requires: GUID `connectionId`; known `mode`;
  `ownerPid >= 0`; `ownerSessionId >= 0`; valid non-empty `processHeartbeatUtc` and `updatedAtUtc`
  (round-trip timestamp); fixed service/adapter names `PIAConfigTunnel`; non-empty `exePath`;
  endpoint metadata either completely empty (`endpointIp=""`, `endpointIfIndex=0`,
  `endpointNextHop=""`) or valid IPv4 `endpointIp` + `endpointIfIndex > 0` + valid IPv4
  `endpointNextHop`. `OwnedActive` and `Connecting` additionally require `ownerPid > 0` and non-empty
  `ownerProcessStartUtc`. `reason` and `monitorHeartbeatUtc` may be empty; unknown fields ignored;
  property names case-insensitive.
- File classification: `Missing`, `Valid`, `CorruptJson`, `InvalidLease`.
- `LeaseStore` read uses `FileShare.ReadWrite | FileShare.Delete`; atomic writes use
  `file + ".tmp"` then `File.Move(tmp, file, true)`.
- Fail-closed mutation semantics (verified in current source): `Save`, `Update`, `Delete`,
  `TryQuarantineCorrupt`, `QuarantineIfInvalid`, `AdoptForCurrentProcess`,
  `MarkDetachedIntentional` all acquire `Global\PiaConfigLeaseMutex` and fail without touching the
  lease file when the mutex is unavailable/timed out. Default timeouts: Save/Delete/Quarantine/
  Adopt/MarkDetached = 3000 ms; Update default = 1500 ms; heartbeat process update = 1500 ms;
  heartbeat monitor update = 500 ms. Explicit `out string? error` overloads report
  `"lease mutex timeout after N ms"` or `"lease mutex error: ..."`.
- Quarantine naming: `tunnel-lease.corrupt-<UTC yyyyMMddTHHmmssfffZ>.json` (suffix `-N` on collision);
  newest 5 retained (`MaxQuarantineFiles = 5`); log code `PC-8202`; atomic rename preserves bytes.
  State quarantine is analogous with prefix `state.corrupt-`, max 5, log `PC-8144`.
- `LeaseReadResult`/`StateReadResult` distinguish missing/corrupt/invalid; reads are unlocked
  (atomic file replacement plus shared-delete read sharing), all mutations use the lease mutex.
- `WatchdogStateStore` stores `{connectionId, unhealthyChecks, updatedAtUtc}` in
  `watchdog-state.json` (best-effort load/save/delete; no lease mutex).
- Process identity (`ProcessIdentity`):
  - `CurrentStartUtcIso()` from current process start time; `CurrentSessionId()` from process
    session (returns 0 on query failure).
  - `IsOwnerAlive(TunnelLease lease, out string detail)` fails if `ownerPid <= 0`
    (`no-owner-pid`), process missing (`pid-not-found`), session id differs
    (`session-mismatch`; **session is compared even when it is 0**), process start time missing/
    invalid or differs by more than 2.0 seconds (`invalid-owner-start`,
    `process-start-mismatch`), or start-time query fails (`process-start-query-failed`). Only when
    all present checks pass does it return true.

### 2.3 Heartbeat (`LeaseHeartbeat.cs`)

- **Invariant-13 approved target for heartbeat/ownership semantics:** under the approved target,
  a public-IP probe failure must not stop or invalidate the watchdog heartbeat or release tunnel
  ownership; the watchdog continues normal ownership and heartbeat responsibilities. Current
  source: tray monitor probe failures trigger `TriggerAutoReconnectAsync`, which calls
  `StopLeaseHeartbeat()` and may eventually replace/cleanup the lease (violation recorded as
  defect; Section 2.9; no source fix authorized here).
- Process heartbeat timer: default period `PeriodMs = 10000` ms, first tick immediate on `Start()`.
  Uses `LeaseStore.Update` with 1500 ms timeout, updating only `processHeartbeatUtc` and
  `updatedAtUtc` when `connectionId` matches. Skipped tick if an in-flight update exists
  (`_inFlight`).
- Monitor heartbeat: `TouchMonitor()` is throttled to at most once per 5000 ms, runs async on the
  thread pool, uses `LeaseStore.Update` with 500 ms timeout, and updates only `monitorHeartbeatUtc`
  and `updatedAtUtc` for matching `connectionId`.
- Mutex/update failure logging: throttled to once per 60 s, log code `PC-8206`.
- `Dispose()` stops the timer and waits up to 2000 ms for an in-flight process tick; constructor
  overload `(connectionId, leasePath, periodMs)` added for deterministic tests, default behavior
  unchanged.
- Owner/process rules (`WatchdogLogic.EvaluateOwner`): `ProcessExists` false or
  `ProcessStartMatches` false => `Lost`; `now - processHeartbeatUtc > 45 s` => `Lost`;
  `now - monitorHeartbeatUtc > 120 s` => `Unresponsive`; otherwise `Alive`. Process stale takes
  precedence over monitor stale.

### 2.4 Watchdog execution and scheduling (`WatchdogRunner.cs`, `WatchdogTaskManager.cs`)

- CLI `PiaConfig.exe watchdog` runs exactly one tick and exits. It does not initialize WPF, tray,
  normal startup recovery or connect flow. A test hook `PIACONFIG_TEST_TASK_ENSURE=1` only calls
  `WatchdogTaskManager.EnsureInstalled` and exits.
- Tick sequence (source verified):
  1. Acquire `Global\PiaConfigTunnelWatchdogMutex` with timeout 0 ms. If busy: log `PC-8200`, exit 0.
     If mutex error: log `PC-8234`, exit 1.
  2. Log `PC-8229` tick start.
  3. Acquire `Global\PiaConfigTunnelOperationMutex` with timeout 2000 ms. If busy: log `PC-8201`,
     exit 0. If mutex error: log `PC-8234`, exit 1.
  4. `AppPaths.EnsureDataDir()`, inspect `state.json` and `tunnel-lease.json`. If valid lease
     `exePath` differs from current process path: log `PC-8233` (does not abort tick).
  5. Native service query `ServiceManager.NativeQuery("PIAConfigTunnel")`; `NetworkOps.CaptureState()`
     (PowerShell, 30 s timeout). If capture fails: `captureOk=false`, log `PC-8231`; destructive
     decisions are skipped this tick.
  6. Build exact health facts: service exists/running; adapter named exactly `PIAConfigTunnel`
     exists/up/ifIndex; captured routes/DNS; `session.conf` existence.
  7. For valid lease modes `OwnedActive`/`Connecting`, run `ProcessIdentity.IsOwnerAlive` then
     `WatchdogLogic.EvaluateOwner`. Other modes have no live owner (`Lost`).
  8. Load `watchdog-state.json`; call `WatchdogLogic.Decide`.
  9. Execute decision: quarantine invalid lease (`PC-8202`, sets `leaseUnresolved` on failure);
     quarantine invalid state when `!RunCleanup` (`PC-8144`); reset/increment unhealthy counter
     (log `PC-8213`); write adopted `DetachedObserved` lease (`PC-8210` owner-lost, `PC-8211`
     owner-unresponsive, `PC-8212` startup-adopt/other; write failure warns and preserves tunnel);
     on `RunCleanup` call `ConnectionManager.DisconnectCoreAsync` under the already-held operation
     mutex (log `PC-8214` full, `PC-8215` incomplete with pending counter `>=2` and retry next tick,
     `PC-8216` exception); on idle `RemoveTask` call `WatchdogTaskManager.TryRemove` (log `PC-8217`
     or `PC-8203` on removal failure).
  10. Log `PC-8230` tick summary (`mode`, `owner(detail)`, `healthy`, `action`, `reason`,
      `quarantineLease`); return 0. Unhandled exception logs `PC-8299`, returns 1.
- Watchdog task (`WatchdogTaskManager`): fixed name `PIAConfigTunnelWatchdog`; Task Scheduler COM
  `Schedule.Service`, `RegisterTask` access flag 6 (create/update), user `SYSTEM`, logon type 5
  (service account), SDDL `D:(A;;GA;;;SY)(A;;GA;;;BA)`; XML has no secret/password:
  - Principal: `UserId` `S-1-5-18`, `RunLevel` `HighestAvailable` (no LogonType XML element).
  - Trigger: one `TimeTrigger`, repetition `Interval=PT1M`, `StartBoundary=2020-01-01T00:00:00Z`,
    enabled.
  - Settings: `MultipleInstancesPolicy=IgnoreNew`, execution limit `PT2M`, hidden, enabled,
    `StartWhenAvailable=true`, `DisallowStartIfOnBatteries=false`,
    `StopIfGoingOnBatteries=false`, `RunOnlyIfNetworkAvailable=false`, `RunOnlyIfIdle=false`,
    `WakeToRun=false`, `Priority=7`, `AllowStartOnDemand=true`, `AllowHardTerminate=true`.
  - Action: exactly one `Exec`: `Command` = installed exe path, `Arguments=watchdog`,
    `WorkingDirectory` = exe directory.
- Task verification checks principal SYSTEM, run level HighestAvailable, exactly one Exec with
  fixed path/`watchdog`, one TimeTrigger PT1M, IgnoreNew, PT2M, hidden; requires installed path
  validation (no reparse points). `TryRemove` retries `DeleteTask` twice (250 ms sleep) and confirms
  task absence; missing task is treated as absent (including `FileNotFoundException`/HRESULT
  0x80070002/0x80070490).

### 2.5 Watchdog decision logic (`WatchdogLogic.cs`)

- Thresholds: `ProcessHeartbeatStale = 45 s`, `MonitorHeartbeatStale = 120 s`,
  `CleanupFailureThreshold = 2`, `OrphanCounterKey = "orphan"`.
- Structural health (`EvaluateHealth`): capture must be OK; service must be running; adapter named
  exactly `PIAConfigTunnel` must exist and be Up; `AdapterIfIndex > 0`; route
  `0.0.0.0/1` and route `128.0.0.0/1` must exist on that exact ifIndex; DNS entry for that exact
  ifIndex must have non-empty server list. Reason strings: `capture-failed`, `service-missing`,
  `service-not-running`, `adapter-missing`, `adapter-down`, `route-0.0.0.0/1-missing`,
  `route-128.0.0.0/1-missing`, `dns-missing`. **No public-IP probe is used for watchdog
  structural health or watchdog cleanup decisions. Under the approved invariant-13 design target
  the watchdog continues normal ownership and heartbeat responsibilities during public-IP probe
  failure; current source's tray reconnect path can stop lease heartbeats via
  `StopLeaseHeartbeat()` (Section 2.9); watchdog-only evidence does not establish app-level
  compliance (see Sections 2.6/2.9).**
- Decision table (source verified):
  - Capture failed: `SkipDestructive=true`, action `passive-capture-failed`; no cleanup, counters
    or task removal; invalid lease/state quarantine flags can still be set (file-only actions).
  - Valid lease, mode `OwnedActive`/`Connecting`:
    - Owner `Alive`: passive (`ResetUnhealthy` if prior count exists/stale connection id).
    - Owner `Lost`/`Unresponsive` and health healthy: adopt `DetachedObserved` with reason
      `owner-lost`/`owner-unresponsive`, reset counter.
    - Owner `Lost`/`Unresponsive` and health unhealthy: count unhealthy keyed by `connectionId`;
      first check increments to 1, second consecutive check (or persisted `>=2` from incomplete
      cleanup) runs cleanup.
  - Valid lease, mode `DetachedIntentional`/`DetachedObserved`:
    - Healthy: passive/reset counter; never torn down for stale/stopped heartbeat.
    - Unhealthy: same two-check cleanup keyed by `connectionId`.
  - Missing/invalid lease with actual resources (`ServiceExists || AdapterExists`):
    - Healthy: adopt `DetachedObserved` reason `startup-adopt` (new GUID if no valid lease;
      endpoint metadata copied from valid state when available).
    - Unhealthy: count unhealthy under key `orphan`; cleanup on second check.
  - Missing/invalid lease and no resources: if `state.json` exists, `session.conf` exists, or lease
    status was invalid/non-missing => `RunCleanup` action `cleanup-stale-files` (quarantine/file
    cleanup only); otherwise `RemoveTask` action `idle-remove-task`.
  - Invalid lease always sets `QuarantineLease=true`.

### 2.6 Connection, disconnect, intentional detach (`ConnectionManager.cs`, `TrayController.cs`)

- **Approved invariant-13 connect-lifecycle target:** connection establishment is considered
  successful when the required structural tunnel setup succeeds; public-IP verification is a
  separate diagnostic result; a failed probe must not turn a structurally successful connection
  into destructive failure or cleanup, and intended UI state is "Connected — IP Unverified." The
  current source behavior below implements a different/contradicting lifecycle (recorded defect;
  see Section 2.9).
- Connect (`ConnectAsync`): in-process `OperationGate` semaphore; cross-process
  `Global\PiaConfigTunnelOperationMutex` timeout 30000 ms (errors `PC-4060` mutex error,
  `PC-4061` busy). Requires Administrator (`PC-1005`). Pre-cleans previous state/lease/service/
  session leftovers via `DisconnectCoreAsync`. Requires stored credentials (`PC-1001`), server list
  and region AWG servers; captures baseline (`NetworkOps.CaptureState`, `baselineIp` optional 5000
  ms warning `PC-3006`), requires IPv4 default route (`PC-3004`), token, PIA CA, X25519 key pair;
  tries up to 3 candidates (preferred/excluded rules).
- For each candidate: obtains AWG key; writes `session.conf` with restricted ACL; saves
  `state.json` status `connecting`; creates lease `Connecting` (reason `connecting`) via
  `LeaseStore.Save(..., 3000, out error)`; **if lease save fails, logs `PC-8206` and aborts before
  watchdog task/service/route**, cleaning pre-tunnel files. Then `WatchdogTaskManager.EnsureInstalled`
  must succeed (`PC-8204` otherwise abort before endpoint route/service). Adds endpoint `/32` route
  via physical ifIndex/next hop, installs/starts `PIAConfigTunnel` service, waits up to 20 s for
  adapter Up with IPv4, saves `tunnelIfIndex`, applies routes `0.0.0.0/1`/`128.0.0.0/1` metric 0 and
  DNS on tunnel adapter plus interface metric 1, flushes DNS, polls public IP up to 25 s (3500 ms
  probe, 800 ms delay, HTTP/DNS diagnostics 2500 ms). **Public-IP probe failure path (source
  finding; current implementation violates the approved invariant-13 design target — recorded
  defect): state remains `connecting` and lease remains `Connecting` during polling; if no
  acceptable public IP is obtained before the 25 s deadline (`exitIp` remains null), logs
  `PC-3006` and calls `CleanupAndOutcomeAsync(state)` -> `CleanupAttemptAsync(state)`, which
  removes tunnel service/adapter/routes/DNS/state/lease/task even when the underlying
  tunnel/network may otherwise be healthy. A public-IP endpoint failure alone can therefore cause
  destructive connection failure and cleanup instead of remaining connected with IP unverified.**
  On success saves state `connected`, sets lease
  mode `DetachedIntentional` reason `cli-connect` (CLI) or `OwnedActive` reason `connected` (tray),
  updates owner PID/start/session/heartbeats/exePath, saves lease (failure warning `PC-8206`);
  saves `LastRegion`; prints diagnostics incl. IPv6 default route warning `PC-3101` and DNS leak
  warning `PC-3102`. Failed attempt cleanup (`CleanupAttemptAsync`): stop/wait 8 s/delete/wait 12 s,
  capture, remove endpoint + current tunnel routes, delete `session.conf`, capture and verify
  service/adapter gone and no route/DNS residue; if restored, lease delete is fail-closed (if
  delete fails logs `PC-4012` and returns false, keeping state/lease/task); otherwise deletes
  state/watchdog-state and removes task (warn `PC-8203` if removal fails).
- Disconnect (`DisconnectAsync`): operation mutex 30000 ms; requires Administrator (`PC-1005`);
  `DisconnectCoreAsync`:
  - Inspects state and lease; quarantines invalid state (`PC-8144`) and invalid lease (`PC-8202`)
    when possible; notes failures; `leaseUnresolved` when invalid lease could not be quarantined.
  - `hadAnything` includes state, lease, session.conf, service, adapter, or initial capture failure.
  - Stops/deletes `PIAConfigTunnel` (wait stopped 8 s, wait gone 15 s).
  - Valid state: captures current tunnel ifIndex and removes endpoint `/32` + tunnel `/1` routes on
    current `PIAConfigTunnel` ifIndex (no stale ifIndex from state used for other adapters); DNS is
    not explicitly rewritten on disconnect (removing tunnel adapter/service removes its DNS);
    unrelated DNS/routes are untouched.
  - Missing/invalid state: conservative branch only when PIA evidence or lease exists. Endpoint
    `/32` is removed only when valid lease endpoint metadata matches an **exact route tuple**
    `endpointIp/32 | endpointNextHop | endpointIfIndex` in the pre-cleanup snapshot; tunnel routes
    only on current exact `PIAConfigTunnel` adapter ifIndex; notes report whether endpoint
    ownership was verified/unavailable/invalid/no metadata and whether state baseline was
    unavailable; never guesses DNS/DHCP defaults or deletes unknown routes.
  - Deletes `session.conf`; captures final network state; `serviceGone`, `adapterGone`, `routesOk`,
    `dnsOk` require successful final capture; `Fully = captureOk && serviceGone && adapterGone &&
    routesOk && dnsOk` (route/DNS equality with baseline OR no residue on current tunnel adapter /
    verified endpoint tuple). Public IP difference is diagnostic only (`IpOk`) and never makes
    cleanup incomplete (disconnect-result classification only; connect-verification and tray
    monitor probe-to-cleanup paths are NOT compliant — see Section 2.9 and invariant 13).
  - If `Fully`: deletes state if valid-state path (`ShouldDeleteState`), then handles lease:
    `leaseUnresolved` keeps lease/task; otherwise `LeaseStore.Delete(..., 3000, out error)`
    fail-closed; if delete fails, keeps lease/task and warns `PC-8202`; if deleted, deletes
    `watchdog-state.json` and removes watchdog task (`PC-8203` warning on failure; note added).
  - CLI exit 0 with `Disconnected.` if `Fully`; `Already disconnected.` if nothing had anything and
    capture succeeded; exit 1 with `PC-4020` remnants details otherwise.
- Status/diagnose: `status` exits 0 if service Running + adapter Up (and state/lease check in quick
  status); 2 otherwise. `diagnose` prints JSON (version, exe, binaries hashes, service, adapter,
  state, routes, DNS, IP interfaces, IPv6 defaults, other VPN adapters, public IP, recent errors);
  no credentials/tokens.
- Tray monitor/auto-reconnect (`TrayController`, `TrayLogic`, `TunnelLogic`): timer 4000 ms;
  `RefreshStatus` uses `ConnectionManager.GetQuickStatus` which treats state `connected` OR
  state missing + valid lease detached/OwnedActive + service running as connected; `StateExists`
  also true for valid lease; `LeaseExists` true when lease file exists; starts monitor and
  `EnsureLeaseHeartbeat("startup-adopt")` on startup/connect/CLI connection. Healthy probe interval
  12 s; failed probe retry 3 s; probe timeout 4000 ms; `IsTunnelHealthy` requires non-empty IP,
  IP != baseline if baseline known, and IP == exit IP if exit IP known; two consecutive probe
  failures trigger owner auto-reconnect (existing tray behavior; **watchdog itself never
  reconnects**). **Public-IP probe failure path (source finding; current implementation violates
  the approved invariant-13 design target — recorded defect): `OnMonitorTickAsync` increments
  `_consecutiveProbeFailures` on each failed/leaky public-IP probe and at 2 calls
  `TriggerAutoReconnectAsync`, which calls `StopLeaseHeartbeat()` and attempts reconnect even
  though structural tunnel health may be unaffected; if reconnect fails (or region is empty),
  `RestoreInternetAfterFailedReconnectAsync` calls `DisconnectAsync` cleanup and stops the
  monitor. A probe failure alone can therefore stop the application lease heartbeat, trigger
  auto-reconnect, and cause auto-disconnect/cleanup instead of the target "Connected — IP
  Unverified" diagnostic state.** Auto-reconnect selects previous region or `LastRegion`,
  excludes previous server IP up to 3 candidates, falls back to same server; on success starts
  heartbeat with reason `connected`; on failure runs `DisconnectAsync` cleanup and stops monitor. NetworkChange and
  PowerMode resume schedule a monitor check within 2 s. Periodic task verification every 60 s
  (background, operation mutex 3000 ms, `VerifyInstalled` then `EnsureInstalled`, warn `PC-8204`).
  Heartbeat ownership reclaim on each monitor tick: if lease invalid/missing/not OwnedActive/
  connection mismatch/owner PID mismatch, calls `EnsureLeaseHeartbeat("startup-adopt")`.
- Tray connect/disconnect: disable busy state; connect stops heartbeat, runs `ConnectAsync` on
  background task, on success starts monitor + heartbeat (`connected`); disconnect stops heartbeat,
  runs `DisconnectAsync`; if still connected on failure restarts monitor + heartbeat.
- Intentional exit: `TrayController.ExitAsync` waits for busy completion, stops timer, prompts
  three-way if `NeedsDisconnectPrompt` (Connected/service exists/running/state exists/lease exists).
  Cancel restores; yes stops heartbeat, runs `DisconnectAsync`, stays open on failure, otherwise
  shuts down; no stops heartbeat, then background task acquires operation mutex with 10000 ms
  timeout (if busy it still calls `MarkDetachedIntentional`) and calls
  `LeaseStore.MarkDetachedIntentional("user-exit", StateStore.Load())`, logs `PC-8236` on success
  or `PC-8235` on failure, then `ShutdownCore` exits without disconnecting tunnel. `MarkDetachedIntentional`
  keeps existing connectionId/endpoint metadata if valid lease exists, or creates a new
  `DetachedIntentional` lease from valid state metadata if missing.

### 2.7 State validation, startup recovery, cleanup/route/DNS details

- `state.json` validation (current source = `STATE-SCHEMA.md`): root JSON object; status
  `connecting` or `connected` (case-insensitive); connected requires `tunnelIfIndex > 0`;
  required region, serverIp IPv4, serverCn non-empty, serverPort 1..65535, peerIp IPv4, dnsServers
  non-empty IPv4 array, tunnelIfIndex >= 0, endpointIp IPv4, endpointIfIndex > 0, endpointNextHop
  IPv4, non-empty baselineRoutes (CIDR IPv4 /0..32 | nextHop IPv4 | ifIndex > 0 | metric >= 0),
  non-empty baselineDns (`ifIndex>0|comma IPv4 list or empty`); optional baselinePublicIp/
  exitPublicIp (empty or IPv4), startedAtUtc/updatedAtUtc (valid timestamp if present); unknown
  fields ignored; property names case-insensitive; no schema version/migration.
- `NetworkOps.CaptureState()` (PowerShell) captures IPv4 routes excluding 224.*/255.* as
  `prefix|nextHop|ifIndex|metric`, IPv4 DNS `ifIndex|servers`, all adapters including hidden
  (`name/description/status/ifIndex`), IPv6 default routes `::/0|ifIndex|alias`, IPv4 IP interface
  metrics, and first default route (`ifIndex/nextHop/alias`), with 30 s timeout; failure throws
  `PC-7001` and is treated as capture failure by callers.
- Route cleanup script removes endpoint tuple only when `endpointIp` non-empty, `endpointIfIndex>0`
  and endpointIp parses as IP; removes `0.0.0.0/1` and `128.0.0.0/1` only when `tunnelIfIndex>0`.
  Residue detection checks current `PIAConfigTunnel` adapter ifIndex (never old state ifIndex) and
  endpoint tuple; DNS residue checks current `PIAConfigTunnel` adapter DNS.
- Startup tray recovery (`TrayApp.RunStartupRecoveryAsync`, `RecoveryLogic`):
  - `RecoveryInspector` captures state health, lease health, native service exists/running, network
    capture adapter exact `PIAConfigTunnel` status/ifIndex, `session.conf` exists.
  - `ActiveTunnelEvidence = ServiceRunning && (!CaptureOk || (CaptureOk && ServiceRunning && adapterExists && adapterUp))`.
  - Invalid/missing state: if `ActiveTunnelEvidence` => preserve tunnel, quarantine invalid state
    and invalid lease (unless cleanup runs), report unresolved; else leftovers if any PIA
    resource/service/adapter/session.conf/lease => run cleanup via `DisconnectAsync`; otherwise
    quarantine-only.
  - Valid state: `validConnected` = valid + status connected + service running => preserve tunnel
    (quarantine invalid lease separately); else any leftover = valid state OR resources OR
    session.conf OR lease => cleanup; otherwise nothing.
  - Logs `PC-8145` preserve, `PC-8140` cleanup start, `PC-8141` success, `PC-8142` incomplete,
    `PC-8143` exception.
- Installer/uninstaller (`PiaConfig.iss`): on install upgrade (`PrepareToInstall`) and uninstall
  (`CurUninstallStepChanged usUninstall`) runs `StopTunnelAndApp`:
  1. `taskkill /IM PiaConfig.exe /F /T`, sleep 800 ms.
  2. If exe exists and state/lease/session.conf/service registry exists: run hidden
     `PiaConfig.exe disconnect` and capture exit code.
  3. Delete `session.conf`; delete `%ProgramData%\PiaConfig\health` temp dir.
  4. Fallback up to two attempts: `sc stop PIAConfigTunnel`, `sc delete PIAConfigTunnel`, sleep
     1 s; PowerShell removes only adapter named `PIAConfigTunnel` (Disable then Remove).
  5. `TunnelIncomplete = DisconnectCode != 0 || service registry exists || adapter exists`; logs
     and shows non-silent error MsgBox if incomplete.
  6. `RemoveWatchdogTask`: up to two attempts `schtasks /delete /tn PIAConfigTunnelWatchdog /f`,
     verify `schtasks /query /tn PIAConfigTunnelWatchdog` returns nonzero; log and warn if fails.
     **This runs unconditionally after `StopTunnelAndApp`, even when `TunnelIncomplete` is true.**
  7. Uninstaller then deletes `%ProgramData%\PiaConfig` if `DeleteUserData` (interactive yes or
     `/DELETEDATA=1`); silent default keeps data. Installer files removed by Inno after this step.
  8. **Post-install launch (`[Run]`): `Filename: "{app}\PiaConfig.exe"; Flags: nowait postinstall
     skipifsilent shellexec`.** Silent installs skip the post-install app launch; non-silent
     installs launch the app after install. **The installer does not explicitly re-register the
     watchdog task after installation** (the app may ensure it on connect/tray startup, but that
     is application behavior, not installer restoration).
  Note: `TunnelIncomplete` does not inspect residual routes/DNS directly; `RemoveWatchdogTask` runs
  regardless of `TunnelIncomplete`, and data deletion can still proceed after warning. This is an
  invariant-10 safety concern/test target (D12, D13, F13-B); no waiver is allowed.

### 2.8 Existing workflow configuration (verified)

- `.github/workflows/desktop-build.yml`: Windows `windows-latest`; build
  `PiaConfig.csproj -c Release`; run `dotnet run --project desktop/tests/PiaConfig.Tests` (offline
  unit tests); tray startup smoke 5 s (process must stay alive).
- `.github/workflows/desktop-setup-build.yml`: build job prepares pinned third-party binaries,
  publishes self-contained win-x64, builds `Setup.exe`; smoke job downloads artifact and runs
  `desktop/setup/installer-test.ps1` on fresh `windows-latest` (install, hashes, registry,
  shortcuts, no secrets/PDB, diagnose, status, tray startup, silent uninstall keep-data, reinstall,
  silent uninstall delete-data, final clean).
- `.github/workflows/phase0-verify.yml`: Windows `windows-latest`; build app; run
  `desktop/phase0/verify-phase0.ps1`; compose report and **commit/push results files on
  `dev/desktop-app`** with `permissions: contents: write` (path-triggered or `workflow_dispatch`).
  Requires Admin and clean runner; uses no PIA credentials. **Stage 1A must not dispatch this
  workflow under the no-Git-write authorization; see Stage 1.**
- `.github/workflows/phase1.yml`, `setup-integration.yml`, `phase0.yml`: use `secrets.PIA_USER` and
  `secrets.PIA_PASS`; currently these secrets are absent and real-tunnel tests are blocked.
- `.github/workflows/ci.yml`: Python syntax/unit tests, PowerShell parse check, required files,
  secret/generated-file check on `windows-latest`.

### 2.9 Public-IP probe design target and current source findings (Invariant 13; current implementation NOT compliant with approved target)

**Approved design target (owner decision; this is the intended behavior and acceptance target, NOT
a claim about current source behavior):**

> A failed Public-IP Probe is diagnostic information, not proof of tunnel failure.
> When tunnel establishment and the independently verifiable structural setup have succeeded, a
> Public-IP Probe failure alone must NOT:
> - fail the connection destructively;
> - trigger tunnel cleanup;
> - delete or invalidate the active lease;
> - release tunnel ownership;
> - stop or invalidate the watchdog heartbeat;
> - trigger automatic disconnect;
> - trigger automatic reconnect.

Intended user-visible state: **Connected — IP Unverified** — the tunnel remains active while
public IP verification is unavailable. Use existing UI terminology and architecture where
appropriate, preserving this meaning. Current UI inspection: `TrayLogic.StatusText` already returns
`متصل — <region>` when `ExitIp` is empty, `MainWindow` shows `متصل` and displays `—` for an empty
exit IP, and `StateValidation` permits optional/empty `exitPublicIp` with `status: connected` and
`tunnelIfIndex > 0`; current connect code never saves that state on probe failure, and the UI does
not explicitly state IP is unverified. Exact final Persian wording/control is part of a later
UI/implementation review (existing UI rules apply; no source change in this task).

Intended state/lifecycle semantics (approved target):
1. Connection establishment is considered successful when the required structural tunnel setup
   succeeds.
2. Public-IP verification is a separate diagnostic result.
3. A failed probe must not turn an otherwise structurally successful connection into a destructive
   connection failure.
4. The active lease and tunnel ownership remain valid.
5. The watchdog continues its normal ownership and heartbeat responsibilities.
6. Tray Monitor records probe failure as diagnostic information only.
7. Probe retries may use bounded retry intervals with increasing delays.
8. Only an independently established structural tunnel failure may qualify for recovery or
   cleanup.

**Current source findings (from inspection; current implementation contradicts the target and must
not be described as compliant; discrepancy recorded as a defect requiring a later, separately
authorized implementation phase):**

- `ConnectionManager.ConnectCoreAsync` (source around lines 522–551): state is saved `connecting`
  and lease remains `Connecting` during verification; after applying tunnel routes/DNS it polls
  `GetPublicIpAsync` (3500 ms probes, 800 ms delay, up to 25 s) until it gets a public IP different
  from baseline. If `exitIp` remains null, it logs `PC-3006` and calls
  `CleanupAndOutcomeAsync(state)` -> `CleanupAttemptAsync(state)`, stopping/deleting the tunnel
  service, removing adapter/routes/DNS, and deleting state/lease/task per cleanup outcome even when
  the tunnel/network may otherwise be healthy. This violates target semantics 1–4/8 and produces
  destructive connection failure/an auto-cleanup from a probe-only failure; no "Connected — IP
  Unverified" state is saved.
- `TrayController.OnMonitorTickAsync` (source around lines 544–570): on each probe interval
  (`QueryPublicIpAsync(4000)`; healthy 12 s, retry 3 s), `TunnelLogic.IsTunnelHealthy` failure
  increments `_consecutiveProbeFailures`; at 2 failures it calls `TriggerAutoReconnectAsync`.
  `TriggerAutoReconnectAsync` calls `StopLeaseHeartbeat()` (line ~582) and begins reconnect even
  though structural health may be unaffected; if reconnect fails or no region is known,
  `RestoreInternetAfterFailedReconnectAsync` (around lines 640–653) calls `DisconnectAsync()`
  cleanup and stops the monitor. This violates semantics 4–8: a probe failure alone stops the
  application lease heartbeat, triggers automatic reconnect, and can trigger auto-disconnect/
  cleanup. `IsTunnelHealthy` currently treats null IP/probe failure and baseline/exit-IP mismatch
  alike as failure; probe failure is not tracked as diagnostic-only.
- Watchdog subset: `WatchdogLogic`/`WatchdogRunner` performs structural health only and no
  public-IP probe, which is compatible with the target, but probe failure can indirectly stop the
  application lease heartbeat through the tray reconnect path above; the target requires the
  watchdog to continue normal ownership and heartbeat responsibilities. B09 validates only the
  watchdog subset; watchdog-only evidence is not sufficient for invariant 13.
- UI/state observation (for target implementation, not a claim of implementation): `GetQuickStatus`
  marks connected from running service + state `connected`; `TrayLogic.StatusText` shows `متصل —
  <region>` when `ExitIp` is empty; `MainWindow` shows `—` for empty exit IP; state schema accepts
  empty `exitPublicIp`. The explicit **Connected — IP Unverified** state and diagnostic-only probe
  lifecycle are not implemented.
- **B13 must not be treated as one universally executable test; it is split into B13-A
  (Connect Verification — BLOCKED, dedicated Connect Verification Harness Required), B13-B (Tray
  Monitor — BLOCKED, Controlled Tray Monitor Fixture Required), and B13-C (Failed Auto-Reconnect
  — BLOCKED, Independent Failure Injection and Observation Required). See Section 4.** All
  real-tunnel F scenarios remain BLOCKED unless separately and explicitly authorized by the owner.
  Current implementation must not be described as compliant with invariant 13.
- Related installer source finding (invariant 10): `PrepareToInstall` calls `StopTunnelAndApp`;
  `StopTunnelAndApp` calls `RemoveWatchdogTask` unconditionally after warning on
  `TunnelIncomplete`; the installer has no explicit watchdog task re-registration, and its
  post-install `[Run]` app launch uses `skipifsilent`. See Section 2.7 and D13.

## 3. Existing Test Coverage (distinguishable from planned Phase 0.2C tests)

### 3.1 Existing automated tests and latest evidence

All of the following were already run before this design; **none are Phase 0.2C tests** and no new
test was executed for this document.

- Offline unit suite (`desktop/tests/PiaConfig.Tests/Program.cs`, 27 test methods called by `Main`):
  - Cryptography/config: X25519, ConfigBuilder, server list parsing, login endpoint logic, UI logic,
    DPAPI, PowerShell quoting, certificate host match, native service query, settings, tray logic,
    tunnel monitor logic/health/reconnect candidate logic, audit hardening, state recovery,
    main logic/window construction, health/speed/server-list-cache logic.
  - State tests (`TestCorruptedStateRecovery`): state schema validation (missing/invalid JSON/
    semantically invalid combinations), quarantine content/cap 5/lock failure/retry, recovery
    decisions for missing/corrupt/invalid/valid state and active/capture-failed tunnel.
  - Lease tests (`TestLeaseValidationAndQuarantine`, `TestProcessIdentityAndLeaseUpdate`,
    `TestLeaseMutexContentionAndTimeout`, `TestHeartbeatConcurrency`): lease validation rules,
    quarantine content/cap/lock/retry, process identity PID/start-time/session including
    session 0, Update round-trip/no-op/missing/invalid, fail-closed timeout for Save/Delete/Update/
    both quarantine methods/Adopt/MarkDetached with unchanged file, success after contention
    clears, real `LeaseHeartbeat` concurrency with Save/Delete/Quarantine and no temp/resurrection.
  - Watchdog tests (`TestWatchdogLogic`, `TestWatchdogTaskXml`): owner Alive/Lost/Unresponsive
    thresholds and precedence; structural health all conditions and reasons; exact endpoint route
    tuple; full decision matrix (owned/detached/missing/invalid lease, healthy/unhealthy, two-check
    cleanup, reset counters, capture-failed skip, idle self-remove); task path validation,
    XML principal/action/trigger/settings validation, rejects wrong args/path/runlevel/principal/
    interval/instances/time limit, no password.
  - `TestNamedMutexGuard`: acquire/timeout/reacquire on unique global mutex.
  - Optional env-gated integration branches exist in the same test executable:
    `PIACONFIG_RUN_HEALTH_INTEGRATION=1` (needs `PIACONFIG_TEST_WIREPROXY`) and
    `PIACONFIG_RUN_SPEED_INTEGRATION=1` (needs connected tunnel); not run by default CI.
- `desktop-build` workflow: unit suite + 5 s tray startup smoke; latest run on `b1db893` passed
  (commit and run are historical evidence; not Phase 0.2C).
- `desktop-setup-build` workflow: Setup build + installer smoke passed on `b1db893`; historical
  0.7.0 setup evidence is in `desktop/setup/results/SETUP-REPORT-0.7.0.md` (from older commit
  `1a8995a`; real-tunnel install/uninstall and interactive wizard NOT TESTED). Setup smoke uses
  silent install/uninstall, no tunnel and no credentials.
- `phase0-verify` workflow: latest report status `passed` for commit `99258a5` (results commit
  `742a645`) with 22 test groups in `desktop/phase0/results/phase0-recovery.json`:
  1. watchdog legacy SYSTEM PowerShell self-test on dummy service;
  2. missing state + disconnect;
  3. corrupt state + disconnect quarantine/no network touch;
  4. corrupt state + dummy `PIAConfigTunnel` service conservative cleanup;
  5. stale state + stale ifIndex on physical adapter + disconnect;
  6. tray startup stale state cleanup;
  7. tray startup corrupt state quarantine;
  8. invalid state + disconnect quarantine with reason;
  9. invalid state + dummy service + stale ifIndex conservative cleanup;
  10. tray startup invalid state quarantine with reason;
  11. quarantine failure under Windows file-sharing lock + retry;
  12. `watchdog extra` rejects free args;
  13. in-app `watchdog` via SYSTEM scheduled task clean idle (tick/summary/no tray startup/no
      state/lease/last result 0);
  14. corrupt lease quarantine + ACL restricted;
  15. corrupt state quarantine by watchdog;
  16. endpoint `/32` route cleanup using validated lease exact tuple vs unknown route kept;
  17. dummy unhealthy orphan requires 2 consecutive watchdog ticks and cleans;
  18. watchdog skips when another process holds operation mutex;
  19. duplicate watchdog tick skips when watchdog mutex held;
  20. watchdog proceeds after owner killed while holding operation mutex (abandoned mutex);
  21. disconnect waits for operation mutex owner;
  22. installed-path task lifecycle: installed copy ensure exit 0, XML SYSTEM/Highest/action/
      schedule, task DACL restricted (ODDL detail `D:(A;;FA;;;SY)(A;;FA;;;BA)...` with only SY/BA
      principals), SYSTEM task execution, self-removal, reinstall, clean disconnect removes task;
      snapshots global IPv4+IPv6 routes/DNS/key services unchanged and no test leftovers.
  All checks are PASS in that report; findings/errors none.

### 3.2 Coverage gaps (why Phase 0.2C exists)

- No real PIA tunnel tests currently run: no real `PIAConfigTunnel` Wintun adapter, no real service
  handshake, no real connect/disconnect, no intentional tray exit preserving real tunnel, no real
  crash/hang adoption, no real unhealthy-tunnel cleanup, no real network outage/public-IP probe
  behavior, no real reboot/restart while tunnel active, no real uninstall while connected.
- No standard-user tests have been executed: current CI runs as Administrator; ACL/DACL are
  inspected only for DataDir/quarantine/watchdog-state and task; no non-admin launch, file access,
  mutex access, UAC/elevation, task modification denial, or permission-failure runtime test.
- No black-box UI interaction tests for Exit dialog (yes/no/cancel), window-close behavior, hung
  monitor process, or interactive uninstall data prompt; those require desktop automation/manual.
- No multi-process integration for concurrent heartbeat + Save/Delete/Quarantine with the real tray
  process and multiple concurrent app/CLI/watchdog processes; current concurrency tests are
  in-process unit tests plus mutex skip/abandon integration.
- No real capture-failure scenario on Windows network state (only decision logic/unit and dummy
  failure paths).
- No test of cleanup partial failure/retry (e.g., route/service deletion failure), uninstaller
  cleanup-failure behavior, preservation of recovery mechanisms after failed cleanup, or real
  incomplete-task install/remove race outside current task lifecycle test.
- No Windows 10/11 client test environment; CI uses Windows Server 2025 Datacenter image; target is
  Windows 10/11 x64 (compatibility not verified).
- No fault-injection hooks exist for controlled system-state failure (unless Phase 0.2C adds
  approved test-only hooks/scripts); design proposes fixtures/fault injection below.
- No test currently isolates public-IP probe failure from tunnel failure: existing unit tests
  decide monitor health/reconnect and disconnect `IpOk` semantics, but no test proves a failed
  public-IP probe cannot trigger cleanup directly (connect verification) or through a
  reconnect-failure chain (tray monitor). Current source couples both paths (see Section 2.9 and
  invariant 13); B13 is split into BLOCKED B13-A/B13-B/B13-C requiring dedicated harness/fixture
  evidence; current source fix is not authorized; all F real-tunnel tests remain BLOCKED unless
  separately and explicitly authorized by the owner.

### 3.3 Current source files inspected for this design

`desktop/src/PiaConfig/`: `TunnelLease.cs`, `LeaseHeartbeat.cs`, `NamedMutexGuard.cs`,
`WatchdogLogic.cs`, `WatchdogRunner.cs`, `WatchdogTaskManager.cs`, `RecoveryLogic.cs`,
`ConnectionManager.cs`, `NetworkOps.cs`, `ServiceManager.cs`, `StateStore.cs`, `StateValidation.cs`,
`TrayApp.cs`, `TrayController.cs`, `TrayLogic.cs`, `TunnelLogic.cs`, `Program.cs`, `Cli.cs`,
`AppPaths.cs`, `PiaConfig.csproj`, `app.manifest`; `desktop/setup/PiaConfig.iss`;
`desktop/tests/PiaConfig.Tests/Program.cs`; `desktop/phase0/verify-phase0.ps1`,
`desktop/phase0/compose_recovery_report.py`, `desktop/phase0/results/PHASE0-RECOVERY-REPORT.md`,
`desktop/phase0/results/phase0-recovery.json`, `desktop/phase0/PHASE0.1-DESIGN-FA.md`,
`desktop/phase0/WATCHDOG-DESIGN.md`, `desktop/phase0/STATE-SCHEMA.md`, `desktop/phase0/README.md`;
`desktop/GUIDE.md`, `desktop/README.md`; `.github/workflows/{desktop-build,desktop-setup-build,phase0-verify,ci,phase1,setup-integration}.yml`;
`desktop/setup/results/SETUP-REPORT-0.7.0.md`.


## 4. Complete Test Matrix

Legend used in every row below (all rows identify every required field):
- **Ctx:** `CTX-ADMIN` = elevated Administrator CLI/process on isolated Windows test VM or
  disposable Windows runner; `CTX-SYSTEM` = non-interactive SYSTEM context (Scheduled Task or
  SYSTEM-run helper); `CTX-USER` = non-admin standard user CLI/desktop session on isolated VM;
  `CTX-INTERACTIVE` = interactive desktop session with UI/UAC/dialog; `CTX-PIA` = owner-approved
  real PIA tunnel VM/environment (Windows 10/11 x64 recommended, snapshot before tests).
- **Ev:** evidence aliases defined in Section 8 (`EV-LOG`, `EV-FILES`, `EV-NET`, `EV-PROC`,
  `EV-OUT`, `EV-TASK`, `EV-ACL`, `EV-SNAP`, `EV-TIME`). Additional evidence is named inline.
- **Risk:** `Low` = read-only/unit/isolated fixture; `Med` = controlled Windows integration with
  snapshot and cleanup; `High` = real tunnel, real network change, reboot, uninstall, or
  destructive/dirty-state test; high-risk tests require isolated VM snapshot.
- **Auth:** `No` = may run in disposable isolated VM/CI once Phase 0.2C execution is approved;
  `Yes-PIA` = explicit owner authorization and approved PIA test environment required, no secrets
  in repo/CI; `Yes-VM` = requires owner-provisioned Windows 10/11 VM/interactive/rebootable
  environment rather than current Server 2025 CI.
- **Inv:** invariant numbers from Section 10 verified by the test.
- All tests below are **PLANNED / NOT RUN** until executed in Phase 0.2C; expected behavior is
  derived from current source. None of these are marked PASS in this document.

### A. Process and Lease Lifecycle

- **A01 — Normal application startup with no tunnel or files.** Init: clean `%ProgramData%\PiaConfig`
  (no state/lease/session.conf), no `PIAConfigTunnel` service/adapter/task. Action: start tray
  process with no args; inspect status/startup behavior after 5–10 s; exit normally. Expected:
  process stays alive, single-instance mutex acquired, startup recovery finds nothing and leaves
  no state/lease/`session.conf`, no network changes, no public-IP side effects beyond existing
  startup server-list refresh. Ctx: `CTX-ADMIN`/interactive. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`,
  `EV-PROC`, `EV-OUT`. Pass: exit/startup succeeds; no files created except logs/settings/cache
  if refresh runs; no routes/DNS/services changed. Risk: Low. Auth: No. Inv: 9, 12.
- **A02 — Lease creation/mode transition in connect flow.** Init: isolated VM with credentials
  fixture and test candidate server (or controlled connect harness; no real PIA unless F01).
  Action: observe `ConnectAsync` from before candidate through success. Expected: state
  `connecting` saved then lease mode `Connecting` reason `connecting` written; on success state
  `connected` and lease becomes `OwnedActive`/`connected` (tray) or `DetachedIntentional`/
  `cli-connect` (CLI), with matching connectionId/owner PID/start/session/endpoint metadata;
  lease save failure aborts before watchdog task/endpoint route/service (`PC-8206`). Ctx:
  `CTX-ADMIN` or `CTX-PIA` for real connect. Ev: `EV-LOG`, `EV-FILES`, `EV-OUT`. Pass: mode/reason
  and ordering match source; no service/route exists on lease-save-failure abort. Risk: High if
  real tunnel; Med with controlled harness. Auth: Yes-PIA if real network. Inv: 9, 10, 11, 12.
- **A03 — Normal heartbeat updates (process 10 s, monitor throttle 5 s).** Init: isolated VM with
  a running dummy `PIAConfigTunnel` service and valid connected fixture state/lease (baseline/exit
  public IP empty so monitor probe does not classify internet as leak); no real tunnel required.
  Action: start tray; wait ≥12 s; inspect lease. Expected: tray adopts lease `OwnedActive` with
  current PID/start/session, starts heartbeat; `processHeartbeatUtc` advances about every 10 s
  (first tick immediate), `monitorHeartbeatUtc` updates at most once per 5 s from monitor tick;
  no `PC-8206` mutex errors under normal operation; lease remains valid. Ctx: `CTX-ADMIN`.
  Ev: `EV-FILES`, `EV-LOG`, `EV-TIME`, `EV-PROC`. Pass: timestamps advance within tolerance
  (~10 s process period), connectionId unchanged, file valid. Risk: Med. Auth: No. Inv: 11, 12.
- **A04 — Graceful application exit while disconnected.** Init: clean or connected=tray with no
  tunnel files; no state/lease/service. Action: invoke tray Exit (dialog/action, or normal window
  close plus explicit Exit). Expected: exit without disconnect; no new lease/state/service; tray
  process exits cleanly; heartbeat timer stopped/disposed; `watchdog-state`/task absent or cleaned
  if idle. Note: main-window close alone must NOT exit (verify process/alive and timer). Ctx:
  `CTX-ADMIN` + `CTX-INTERACTIVE`. Ev: `EV-LOG`, `EV-FILES`, `EV-PROC`, `EV-OUT`. Pass: process
  exits only on explicit Exit; no tunnel files/services; no stray processes. Risk: Low.
  Auth: No. Inv: 9, 12.
- **A05 — Intentional detach persistence without tunnel.** Init: valid lease fixture for current
  live process (OwnedActive) in isolated DataDir; valid state fixture; no live tunnel required.
  Action: call `LeaseStore.MarkDetachedIntentional("user-exit", state)` in-process/CLI test
  harness (or simulate tray exit-no-disconnect flow). Expected: lease mode `DetachedIntentional`,
  reason `user-exit`, same connectionId and endpoint metadata preserved, updatedAt refreshed;
  heartbeat stopped by caller; returns true; if mutex contention or invalid lease quarantine
  failure returns false with error and tunnel/files remain intact. Ctx: `CTX-ADMIN`. Ev:
  `EV-FILES`, `EV-LOG`, `EV-OUT`. Pass: exact mode/reason/connectionId; no service/network changes.
  Risk: Low. Auth: No. Inv: 2, 10, 11.
- **A06 — Unexpected process termination while tunnel is healthy.** Init: unit/decision harness
  with valid lease `OwnedActive` owner missing/stale and `TunnelHealthFacts` healthy (service
  running, exact adapter Up with ifIndex, both `/1` routes, tunnel DNS); plus real tunnel variant
  in F02. Action: evaluate `WatchdogLogic.EvaluateOwner`/`Decide` then execute watchdog tick on
  fixture where feasible. Expected: owner `Lost`/`Unresponsive`; healthy structural health =>
  adopt `DetachedObserved` (`owner-lost`/`owner-unresponsive`), reset unhealthy counter, preserve
  tunnel, no cleanup/remove task; no public-IP decision. Ctx: `CTX-ADMIN` (decision/fixture);
  real black-box under `CTX-PIA` (F02). Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-OUT`. Pass:
  decision adopt only; tunnel/service/adapter/routes/DNS untouched; lease mode/reason/owner fields
  updated as `DetachedObserved` (owner PID 0, new timestamps). Risk: Med (fixture) / High (real).
  Auth: No (fixture) / Yes-PIA (real). Inv: 1, 3, 4, 9, 12.
- **A07 — Unexpected process termination while tunnel is unhealthy.** Init: isolated VM with dummy
  `PIAConfigTunnel` service (stopped/not running) and a `Connecting`/`OwnedActive` lease whose
  owner PID is dead/stale; no real adapter/routes. Action: run watchdog ticks (direct CLI or
  SYSTEM task) twice with interval; inspect counter/logs/service/lease. Expected: first tick
  increments `watchdog-state` count to 1, preserves service/lease; second consecutive tick runs
  cleanup (service stop/delete, conservative cleanup, state/lease handling), logs `PC-8213` then
  `PC-8214`; `watchdog-state` cleared on full cleanup; task kept on incomplete cleanup. Ctx:
  `CTX-ADMIN` + `CTX-SYSTEM`. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-PROC`, `EV-SNAP`. Pass:
  exactly two consecutive checks required; cleanup only `PIAConfig` resources; no routes/DNS of
  unrelated interfaces changed. Risk: Med. Auth: No. Inv: 3, 4, 5, 9, 10, 11, 12.
- **A08 — Hung or unresponsive application process.** Init: lease `OwnedActive` with live owner
  PID/start/session, fresh `processHeartbeatUtc` (age <45 s), stale `monitorHeartbeatUtc`
  (age >120 s); health facts healthy and unhealthy variants. Action: evaluate/watchdog tick.
  Expected: `EvaluateOwner` returns `Unresponsive`; healthy => adopt `DetachedObserved` reason
  `owner-unresponsive`; unhealthy => count/cleanup after two checks; no cleanup merely because
  monitor heartbeat is old when tunnel healthy; real variant freeze monitor process >120 s under
  F05. Ctx: `CTX-ADMIN` (fixture/unit); `CTX-PIA` real. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`,
  `EV-TIME`, `EV-OUT`. Pass: exact Unresponsive threshold (>120 s; 120 s not stale), correct
  adopt/cleanup; no mistaken owner-lost disconnect. Risk: Med/High real. Auth: No/Yes-PIA.
  Inv: 1, 4, 9, 12.
- **A09 — Stale heartbeat and expired lease.** Init: valid lease with live PID but
  `processHeartbeatUtc` ages 44/45/46 s and `monitorHeartbeatUtc` ages 119/120/121 s (boundaries);
  healthy/unhealthy fixtures. Action: unit/decision evaluation and watchdog fixture tick.
  Expected: 44 s with fresh monitor = Alive; >45 s process stale = Lost even if monitor fresh;
  119 s monitor = Alive; >120 s monitor = Unresponsive; stale process takes precedence over
  monitor. Expired/stale lease alone never causes healthy tunnel cleanup; detached modes ignore
  heartbeat staleness for preservation. Ctx: `CTX-ADMIN`. Ev: `EV-LOG`, `EV-FILES`, `EV-TIME`,
  `EV-OUT`. Pass: exact boundary behavior (strict `>` comparison); healthy tunnel preserved;
  unhealthy cleanup only after two checks. Risk: Low/Med. Auth: No. Inv: 1, 4, 9, 11, 12.
- **A10 — PID reuse / process start-time mismatch.** Init: lease owner PID = live test process
  PID, session matching, `ownerProcessStartUtc` intentionally wrong by >2 s (and boundary +2 s
  vs +3 s). Action: call `ProcessIdentity.IsOwnerAlive` / watchdog decision. Expected: returns
  false with `process-start-mismatch`; watchdog treats owner as `Lost`; healthy tunnel adopt,
  unhealthy tunnel two-check cleanup; never authorizes owner-alive passive path. Ctx:
  `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`. Pass: PID reuse rejection both unit and fixture tick;
  exact 2 s tolerance verified. Risk: Low. Auth: No. Inv: 1, 4, 11.
- **A11 — Session ID mismatch, including Session 0.** Init: lease owner PID/live start matching
  current test process, `ownerSessionId` set to a different session (explicitly test 0 when the
  live process session is non-zero, and non-zero when live session is 0; also simulate session
  query failure if injectable). Action: `ProcessIdentity.IsOwnerAlive` and watchdog decision.
  Expected: session is always compared even when lease value is 0; mismatch returns
  `session-mismatch` and owner `Lost`; matching session (including 0 for SYSTEM/session-0 process)
  returns Alive subject to heartbeat/start checks. Note: existing unit already covers session 0;
  this plan adds cross-process/SYSTEM-context check. Ctx: `CTX-ADMIN` + `CTX-SYSTEM`. Ev:
  `EV-OUT`, `EV-PROC`, `EV-LOG`. Pass: explicit session-0 mismatch correctly rejected; matching
  session accepted; no fail-open when 0. Risk: Low. Auth: No. Inv: 1, 4, 11.
- **A12 — Missing, corrupt, and semantically invalid lease state.** Init: isolated DataDir with:
  missing lease; corrupt JSON; valid JSON wrong root; missing/invalid GUID/mode/exePath/timestamps/
  ownerPid/ownerSessionId; invalid endpoint metadata combinations; valid lease variants; older
  unknown fields/PascalCase. Action: `LeaseStore.Inspect`/validation, quarantine tests (atomic
  rename, content bytes preserved, max 5, unique collision suffix, ACL restricted, file-sharing
  lock failure then retry), and watchdog/startup decisions. Expected: classifications
  Missing/Valid/CorruptJson/InvalidLease with explicit reason; quarantine atomic and capped at 5;
  invalid lease never alone destroys a healthy tunnel; invalid lease with resources healthy
  adopts `DetachedObserved` (new GUID) while quarantining; unhealthy orphan requires two checks;
  corrupt lease quarantine failure sets unresolved and preserves task/lease for retry; no network
  changes solely for JSON invalid. Ctx: `CTX-ADMIN`. Ev: `EV-LOG`, `EV-FILES`, `EV-ACL`,
  `EV-NET`, `EV-OUT`. Pass: all validation/quarantine/decision criteria; original bytes preserved;
  no unrelated route/DNS changes. Risk: Low/Med. Auth: No. Inv: 1, 5, 7, 9, 10, 11.
- **A13 — Mutex contention and timeout for lease operations (cross-process).** Init: isolated VM;
  helper process holds `Global\PiaConfigLeaseMutex`; fixture valid lease/state present; app/CLI
  operations ready. Action: while helper holds mutex (beyond operation timeout), run targeted
  scenarios for Save, Update (heartbeat), Delete, TryQuarantineCorrupt, QuarantineIfInvalid,
  AdoptForCurrentProcess, MarkDetachedIntentional; then release and retry. Expected: each fails
  closed (returns false/`null` + timeout error; no file write/delete/rename), app paths log
  `PC-8206`/`PC-8202`/`PC-8235` as applicable; state/lease unchanged; after release operations
  succeed; no partial `.tmp` files; mutex error (not timeout) path also returns explicit error.
  Ctx: `CTX-ADMIN`. Ev: `EV-FILES`, `EV-LOG`, `EV-OUT`, `EV-TIME`. Pass: all operations fail
  closed and leave byte-identical file; timeout/error text recorded; retry succeeds. Risk: Med.
  Auth: No. Inv: 10, 11, 12.
- **A14 — Concurrent heartbeat with Save, Delete, Quarantine.** Init: isolated VM with a real
  running tray/harness heartbeat writing a lease at normal period (or accelerated test helper
  using actual `LeaseHeartbeat`), plus concurrent CLI/helper operations. Action: interleave
  repeated Save, Delete, TryQuarantineCorrupt/QuarantineIfInvalid (including corrupt fixture) and
  monitor heartbeat updates; inspect files, logs, temp files, JSON validity; use cross-process
  and multi-thread variants. Expected: every operation serialized by lease mutex; no corrupt/
  partial JSON read; no resurrection after Delete (heartbeat must not recreate deleted lease);
  quarantine moves file atomically and preserves bytes; heartbeat resumes after re-save; no
  `.tmp` leftover; failures are fail-closed timeout errors only under deliberate lock hold.
  Ctx: `CTX-ADMIN` + `CTX-SYSTEM` (heartbeat process/SYSTEM task). Ev: `EV-FILES`, `EV-LOG`,
  `EV-OUT`, `EV-PROC`, `EV-TIME`. Pass: all invariants of concurrency test hold across repeated
  iterations; no data loss; clean final file state. Risk: Med/High. Auth: No. Inv: 9, 10, 11, 12.
- **A15 — Lease/state combinations at startup and recovery.** Init: matrix of missing/valid/
  corrupt/invalid state x missing/valid/corrupt/invalid lease x actual service/adapter presence
  and session.conf. Action: `RecoveryLogic.DecideStartupRecovery` and real tray startup on
  fixtures/dummy service; watchdog decision for same combinations. Expected: invalid/missing
  state with healthy active tunnel preserves tunnel and quarantines invalid files; valid
  connected+running preserves; no active tunnel with leftovers cleans up; no leftovers does
  nothing/quarantine-only; invalid lease quarantined when no cleanup; missing lease with healthy
  resources adopts `DetachedObserved`; no network mutation solely from invalid JSON. Ctx:
  `CTX-ADMIN` + `CTX-SYSTEM`. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-OUT`. Pass: every
  combination matches source decision table; unrelated network unchanged; quarantine files
  preserved/capped. Risk: Med. Auth: No. Inv: 1, 5, 7, 8, 9, 10, 12.
- **A16 — New application instance adopts/reclaims detached tunnel with original connectionId.**
  Init: isolated VM with connected fixture (dummy service running + valid state/lease detached)
  or real tunnel in F03; existing valid lease connectionId recorded. Action: start tray (or call
  `AdoptForCurrentProcess` through monitor flow); inspect lease; simulate new process PID/start;
  run monitor tick. Expected: new app adopts ownership (`OwnedActive`, current PID/start/session,
  fresh heartbeats, same connectionId and endpoint metadata when available); heartbeat starts;
  watchdog stays passive; existing task unchanged/verified; invalid lease quarantined then fresh
  lease created; no cleanup of healthy tunnel. Ctx: `CTX-ADMIN` / `CTX-PIA` real. Ev:
  `EV-FILES`, `EV-LOG`, `EV-PROC`, `EV-NET`. Pass: connectionId preserved on valid detached
  lease; new owner fields correct; no tunnel disruption. Risk: Med/High. Auth: No/Yes-PIA.
  Inv: 1, 2, 4, 9, 12.
- **A17 — Public CLI operation mutex timeout and watchdog busy skip.** Init: helper holds
  `Global\PiaConfigTunnelOperationMutex` >30 s; no tunnel resources or controlled fixture.
  Action: run `PiaConfig.exe disconnect` (expect wait then `PC-4061` at ~30 s) and
  `PiaConfig.exe watchdog` (expect skip `PC-8201` at ~2 s, exit 0); repeat with error-creation
  condition if available. Expected: disconnect waits then reports busy error, no state/lease/
  task/network mutation; watchdog exits without changes and logs skip; no deadlock/long UI
  thread block beyond documented timeout. Ctx: `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`,
  `EV-TIME`, `EV-NET`. Pass: timing within tolerance, exact codes/exit statuses, files/network
  unchanged. Risk: Low/Med. Auth: No. Inv: 3, 9, 10, 11, 12.
- **A18 — Tray Exit under Operation Mutex Contention.** Init: owner-provided interactive Windows
  client VM running the actual tray application (no arguments, elevated manifest) with an active
  connected fixture/dummy tunnel (or owner-authorized real tunnel only if separately authorized),
  valid `state.json`, and an `OwnedActive` lease carrying current owner PID/start/session/
  connectionId/endpoint metadata; tray status prompts disconnect on exit; a separate helper process
  can hold `Global\PiaConfigTunnelOperationMutex` for >15 s. Action: start the helper holding
  `Global\PiaConfigTunnelOperationMutex`; trigger the actual tray Exit flow, choose the
  detach/no-disconnect option (`No`), and let the `TrayController.ExitAsync` 10-second mutex
  acquisition timeout elapse; inspect lease/state/logs/process/network; repeat with the mutex free
  as a control. Expected (required behavior under review): the actual `TrayController.ExitAsync`
  path must not call `LeaseStore.MarkDetachedIntentional` unless it successfully acquired
  `Global\PiaConfigTunnelOperationMutex`; when the 10-second acquisition times out, the lease must
  remain semantically unchanged (`OwnedActive` with same connectionId, endpoint metadata, and owner
  identity, or untouched), and tunnel service/adapter/routes/DNS must remain uncorrupted and
  unexpectedly unchanged; process exit result, timing, and log/available evidence must be recorded.
  **Known current-source finding: `TrayController.ExitAsync` does not check whether the operation
  mutex acquisition returned null and still calls `MarkDetachedIntentional`; this test is expected
  to expose that behavior and must not be claimed PASS against the current implementation.**
  Control with mutex free: detach succeeds (`DetachedIntentional`, reason `user-exit`,
  connectionId/endpoint preserved) and healthy tunnel is preserved. Ctx: `CTX-ADMIN` +
  `CTX-INTERACTIVE`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-PROC`, `EV-TIME`,
  `EV-SNAP`. Pass: exact observed sequence recorded; under the required contract, no
  `MarkDetachedIntentional` occurs without successful mutex acquisition and lease/connection
  identity/tunnel resources remain intact on timeout; against current source, record FAIL/known
  defect if the unchecked path marks the lease (do not claim PASS); control path preserves tunnel
  and detaches correctly; no tunnel teardown/reconnect, no unrelated network change. Risk:
  Med/High. Auth: Yes-VM. Inv: 2, 3, 9, 10, 11, 12.
- **A19 — Tray UI Responsiveness during Lease Heartbeat Contention.** Init: owner-provided
  interactive Windows client VM running the actual tray application with a connected dummy fixture
  and valid state/lease; helper processes able to hold `Global\PiaConfigTunnelOperationMutex` and
  `Global\PiaConfigLeaseMutex` for controlled periods. Test cases are distinct: (1)
  **operation-mutex contention** (hold operation mutex > 1500 ms); (2) **lease-mutex contention**
  (hold lease mutex > 3000 ms while operation mutex is free); and (3) **controlled sequential
  contention** (arrange operation mutex available so `EnsureLeaseHeartbeat` acquires it, then
  hold lease mutex past the 3000 ms `AdoptForCurrentProcess` timeout; separately hold operation
  mutex > 1500 ms so acquisition fails before any lease-mutex attempt). Approved UI
  responsiveness measurement tool/script (dispatcher/window message latency probe and
  input-to-response timing); no-deadlock baseline. Action: run the three contention cases
  separately while exercising the real tray UI and heartbeat/lease path (`EnsureLeaseHeartbeat`,
  monitor ticks, tray menu and main-window interactions, controls/Cancel); measure UI dispatcher
  responsiveness and input-to-response latency, observe windows for "Not Responding" or
  message-pump stalls, inspect logs for `PC-8147` (operation mutex error/timeout path) or
  `PC-8212` (lease/heartbeat failure) and recovery behavior, release mutexes, measure recovery,
  and verify lease/network integrity. **Sequencing fact from source:** `EnsureLeaseHeartbeat`
  first calls `NamedMutexGuard.TryAcquire(OperationMutexName, 1500, ...)`; if acquisition fails
  (timeout/error) it logs `PC-8147` on error and returns before attempting lease-mutex acquisition
  or `AdoptForCurrentProcess`. Only after operation-mutex acquisition does
  `LeaseStore.AdoptForCurrentProcess` wait on the lease mutex (3000 ms timeout); on failure it
  logs `PC-8212` and returns. **Do not assume holding both mutexes simultaneously produces an
  additive 4.5-second wait; measure each case and the controlled sequential case separately.**
  Expected: UI remains usable with no deadlock or crash during deliberate contention; measured
  dispatcher/input latency and window responsiveness meet the owner-approved threshold below;
  heartbeat lease operations fail closed and log the applicable timeout/error while mutexes are
  held, then recover and advance after release; operation-mutex timeout path returns before
  lease-mutex acquisition as source specifies; lease remains valid with unchanged connectionId;
  tunnel/network resources are not unexpectedly altered. **PROPOSED UI responsiveness acceptance
  threshold (must be approved by the owner before A19 execution; this is not an existing source
  requirement and the owner may set different numeric limits):** dispatcher round-trip/
  input-to-response latency p95 ≤ 250 ms and worst-case ≤ 1000 ms; no window enters "Not
  Responding" or has a message-pump stall > 2000 ms; tray menu/window open/close and Cancel
  interactions respond within 1000 ms; heartbeat resumes advancing within 10 s after mutex
  release. Record the approved threshold in the test manifest before execution. **Current-source
  note (not a pass claim): `EnsureLeaseHeartbeat` runs on the UI thread; its wait can be up to
  1500 ms on the operation mutex, or (if operation acquisition succeeds) up to 3000 ms in
  `AdoptForCurrentProcess` on the lease mutex, depending on which mutex is contended; do not
  claim an additive 4.5 s wait without measurement. This test measures actual behavior.** Ctx:
  `CTX-ADMIN` + `CTX-INTERACTIVE`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-PROC`,
  `EV-TIME`, `EV-SNAP`. Pass: no deadlock/crash/unresponsive window beyond the approved threshold;
  measured UI latency meets the owner-approved threshold (if threshold or measurement method is
  not approved/available, mark BLOCKED or INCONCLUSIVE, not PASS); each contention case matches
  source sequencing; heartbeat fails closed and recovers; lease/connectionId/network integrity
  confirmed; zero unrelated network change. Risk: Med/High. Auth: Yes-VM. Inv: 1, 3, 9, 10, 11,
  12.

### B. Tunnel Health Detection

- **B01 — Healthy structural matrix.** Init: unit facts: captureOk=true, service exists/running,
  exact adapter exists/up/ifIndex=12, routes `0.0.0.0/1|...|12|` and `128.0.0.0/1|...|12|`,
  DNS `12|<servers>`. Action: `WatchdogLogic.EvaluateHealth` and `Decide` in each lease mode.
  Expected: `Healthy=true`, no reasons; detached modes passive; owned+alive passive; owned+lost
  adopt; missing lease+resources adopt `startup-adopt`; no cleanup/counter. Ctx: `CTX-ADMIN`.
  Ev: `EV-OUT`, `EV-LOG`. Pass: exact healthy result and decisions; no cleanup. Risk: Low.
  Auth: No. Inv: 1, 3, 4, 9, 12.
- **B02 — Only the service stops / service missing.** Init: healthy facts except
  `ServiceRunning=false` (exists true) and separately `ServiceExists=false`. Action: health
  evaluation + detached/owned-unhealthy decisions. Expected: unhealthy with reasons
  `service-not-running` / `service-missing`; detached loses health, first check increments and
  second cleans; owned-with-live-owner remains passive; no route/DNS guessing. Ctx:
  `CTX-ADMIN`; fixture integration with dummy stopped service. Ev: `EV-OUT`, `EV-NET`,
  `EV-LOG`. Pass: exact reason; two-check policy; no unrelated cleanup. Risk: Low/Med. Auth: No.
  Inv: 1, 4, 9, 12.
- **B03 — Only the adapter disappears / is down.** Init: healthy facts except
  `AdapterExists=false`; separately exists with `AdapterUp=false`. Action: EvaluateHealth +
  decisions. Expected: `adapter-missing` / `adapter-down`; health false; no route/DNS checks
  beyond missing adapter; two-check cleanup for detached/unhealthy; owner alive passive; no
  stale ifIndex route deletion on physical adapter. Ctx: `CTX-ADMIN`; fixture/dummy where
  possible. Ev: `EV-OUT`, `EV-NET`, `EV-LOG`. Pass: reasons and decisions correct; unrelated
  adapter routes intact. Risk: Med. Auth: No. Inv: 1, 4, 9, 12.
- **B04 — Required routes disappear / on wrong interface.** Init: healthy facts with individually
  missing `0.0.0.0/1`, missing `128.0.0.0/1`, both routes present on interface 5 while adapter is
  12, routes on adapter but ifIndex 0. Action: EvaluateHealth/Decide. Expected: respectively
  `route-0.0.0.0/1-missing`, `route-128.0.0.0/1-missing`, missing reasons despite other-interface
  routes, adapter-ifIndex-zero unhealthy; no cleanup on a single failed check (two checks);
  unrelated routes untouched. Ctx: `CTX-ADMIN`. Ev: `EV-OUT`, `EV-NET`, `EV-LOG`. Pass: exact
  interface-scoped reason/result; no physical-interface route removed. Risk: Low/Med. Auth: No.
  Inv: 1, 5, 9, 12.
- **B05 — DNS becomes inconsistent/missing.** Init: healthy facts with DNS missing for adapter
  ifIndex, DNS entry `12|` empty, DNS only on another ifIndex. Action: EvaluateHealth/Decide.
  Expected: `dns-missing`; unhealthy; two-check cleanup; no DNS values are guessed or rewritten
  by watchdog/DisconnectCore; unrelated interface DNS preserved. Ctx: `CTX-ADMIN`. Ev: `EV-OUT`,
  `EV-NET`, `EV-LOG`. Pass: exact dns-missing detection; no DNS guessing; unrelated DNS
  unchanged. Risk: Low/Med. Auth: No. Inv: 1, 6, 9, 12.
- **B06 — Network state cannot be captured reliably.** Init: `CaptureOk=false`, any other fact
  combinations (healthy-looking service/adapter vs missing); valid lease modes and invalid lease
  flags separately. Action: EvaluateHealth/Decide then watchdog fixture with capture failure
  (e.g., controlled test hook or PowerShell capture fault injection if approved). Expected:
  `Determinate=false`, `Healthy=false`, reason `capture-failed`; `SkipDestructive=true`; no
  cleanup/counter changes/task removal; invalid lease/state quarantine file operations may occur
  but no network mutation; repeated failed captures keep tunnel untouched. Ctx: `CTX-ADMIN`.
  Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`. Pass: no destructive action while capture fails;
  recovery/file safety confirmed. Risk: Med. Auth: No. Inv: 1, 5, 8, 9, 10, 12.
- **B07 — Isolated single-signal change and inconsistent results.** Init: healthy fixture; apply
  one unhealthy signal for one tick then restore before second; also two consecutive identical
  unhealthy signals; also change connectionId between checks. Action: drain watchdog ticks and
  inspect counter/logs. Expected: one unhealthy tick increments to 1 but no cleanup; next healthy
  tick resets/removes counter; two consecutive unhealthy ticks same counter key trigger cleanup;
  connectionId change resets prior counter to 0; no destructive cleanup on isolated signal.
  Ctx: `CTX-ADMIN`/`CTX-SYSTEM`. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-TIME`. Pass: counter
  and cleanup transitions exact; single transient failure never deletes tunnel. Risk: Med.
  Auth: No. Inv: 1, 4, 5, 8, 9, 10, 12.
- **B08 — Lease ownership combined with health signals.** Init: full cross-product of lease modes
  (`Connecting`, `OwnedActive`, `DetachedIntentional`, `DetachedObserved`, missing, invalid) x
  owner states (`Alive`, `Lost`, `Unresponsive`) x health (`healthy`, `unhealthy`, capture
  failed). Action: `WatchdogLogic.Decide` matrix + representative fixture ticks. Expected:
  owned+Alive always passive even if unhealthy; owned+Lost/Unresponsive healthy adopts
  `DetachedObserved`; owned+Lost/Unresponsive unhealthy two-check cleanup; detached healthy
  passive regardless heartbeat; missing lease resources healthy adopts `startup-adopt`; missing
  lease unhealthy two-check orphan cleanup; invalid lease quarantines; capture failed passthrough.
  Ctx: `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`. Pass: exact decision for every cell;
  no destructive decision outside unhealthy two-check path. Risk: Low/Med. Auth: No.
  Inv: 1, 3, 4, 5, 8, 9, 10, 11, 12.
- **B09 — Watchdog has no public-IP dependency (watchdog-only check; not global invariant 13
  proof).** Init: healthy structural fixture with internet/probe unavailable or public-IP
  endpoints blocked/temporarily unreachable; detached lease. Action: run watchdog ticks while
  public IP cannot be fetched; compare with healthy control; inspect watchdog process/network
  behavior. Expected: watchdog health uses only service/adapter/routes/DNS/ownership; no HTTP/IP
  probe from watchdog; healthy tunnel stays untouched, no cleanup. **This test validates only the
  watchdog subset. It does not prove the owner rule that public-IP probing is diagnostic-only:
  current application connect-verification and tray monitor paths still couple probe failure to
  cleanup (Section 2.9, approved invariant-13 design target); B13-A/B13-B/B13-C (all BLOCKED
  pending dedicated harness/fixture — see Section 4) cover those paths. Do not describe current
  implementation as globally compliant based on B09.** Ctx: `CTX-ADMIN` (network isolation) /
  `CTX-PIA` for real outage risk. Ev: `EV-LOG`, `EV-NET`, `EV-TIME`, `EV-FILES`. Pass: no
  watchdog cleanup during probe outage; no outbound IP probe attributable to watchdog (code/
  network evidence); claim is limited to watchdog behavior. Risk: High if network blocked; use
  isolated VM/firewall. Auth: Yes-PIA for real-tunnel variant (BLOCKED unless separately and
  explicitly authorized by owner; current source contradicts approved invariant-13 target);
  isolated network fault otherwise. Inv: 1, 4, 8, 9, 12.
- **B10 — Exact adapter identity and current ifIndex; unrelated adapters/DNS/routes.** Init:
  state fixture with stale old tunnel ifIndex matching a physical adapter, plus another VPN/TUN
  adapter and extra route/DNS on physical adapter; current `PIAConfigTunnel` adapter absent or
  new ifIndex. Action: EvaluateHealth, `CurrentTunnelIfIndex`, residue checks and cleanup with
  dummy/service fixtures; full route/DNS snapshot compare. Expected: exact name equality
  case-insensitive; hidden adapters considered via capture; health uses current adapter ifIndex
  only; no stale state ifIndex cleanup on another adapter; unrelated routes/DNS/VPN service/
  adapter unchanged after cleanup/health tests. Ctx: `CTX-ADMIN`. Ev: `EV-NET`, `EV-OUT`,
  `EV-LOG`, `EV-SNAP`. Pass: exact identity and ifIndex behavior; snapshot unchanged for
  unrelated resources. Risk: Med. Auth: No. Inv: 5, 6, 7, 9, 12.
- **B11 — Health across consecutive watchdog ticks and restored/cleaned state.** Init: fixture
  with unhealthy state on tick 1, then externally repair service/adapter/routes/DNS before tick
  2; separately remain unhealthy through tick 2; separately capture fails on tick 2. Action:
  run ticks. Expected: repair before second tick resets counter and preserves tunnel; persistent
  unhealthy triggers cleanup on second tick; capture failure on second tick skips destructive
  action and preserves counter/state per decision (capture failure `SkipDestructive` returns no
  reset/increment in Decide); no rapid retry loop inside a tick. Ctx: `CTX-ADMIN`/`CTX-SYSTEM`.
  Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-TIME`. Pass: exact tick outcomes; no cleanup on
  isolated/capture-failed check; cleanup only on two determinate unhealthy checks. Risk: Med.
  Auth: No. Inv: 1, 4, 5, 8, 9, 10, 12.
- **B12 — Lease-only/state-only health decisions and counter keying.** Init: valid state with no
  lease, valid lease with no state, both valid, both missing; owner counter keys `orphan` vs
  connectionId A/B; prior counts 0/1/2. Action: Decision matrix and fixture tick. Expected:
  missing lease with resources uses `orphan` counter; valid lease uses connectionId; changing
  connectionId/owner stale resets counter; invalid state alone with no resources/file evidence
  enters cleanup-stale-files or quarantine, not network cleanup; task removal only idle with no
  lease/state/resources/session.conf. Ctx: `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`.
  Pass: exact counter keys/decisions; no unrelated network change. Risk: Low. Auth: No.
  Inv: 4, 5, 8, 9, 10, 11, 12.
- **B13-A — Connect Verification (public-IP probe failure after structural tunnel setup).**
  **Status: BLOCKED — Dedicated Connect Verification Harness Required.** Init/prerequisites:
  approved disposable isolated Windows VM and an existing, reliable dedicated Connect
  Verification Harness capable of exercising the actual Connect path end-to-end, including PIA
  API key acquisition, session config creation, service installation/startup, adapter
  availability, route/DNS configuration, and public-IP verification. A simple dummy service or
  dummy adapter is not sufficient evidence that the real Connect path was tested. Minimum harness
  capabilities: reproduce/observe all those dependencies without modifying production source or
  using real PIA credentials/VPN operations in this restricted phase; execute actual
  `ConnectionManager.ConnectCoreAsync` through service install/start, adapter Up/ifIndex, routes
  `0.0.0.0/1` and `128.0.0.0/1`/DNS application; independently verify structural setup; then make
  all public-IP probe endpoints fail deterministically while leaving tunnel service/adapter/
  routes/DNS intact; observe `state.json`, `tunnel-lease.json`, watchdog state/task, logs, exit
  output, cleanup invocation, and network snapshots; distinguish diagnostic probe failure from
  structural failure. No such approved harness is documented in the repository or approved
  environment; a simplified mock is not sufficient; no harness/test hook is added in this phase.
  Action (once harness exists): run actual Connect flow with probe-only failure after structural
  setup and inspect state/lease/task/network/logs/harness trace. Expected (approved invariant-13
  design target): connect succeeds when required structural setup succeeds; public-IP
  verification is a separate diagnostic; probe failure alone causes no destructive connection
  failure, cleanup, disconnect, reconnect, lease deletion/invalidation, ownership release, or
  heartbeat stop/invalidation; tunnel remains active; user-visible state is "Connected — IP
  Unverified"; watchdog continues normal ownership/heartbeat responsibilities. Current source
  discrepancy: `ConnectCoreAsync` keeps state/lease connecting and calls `CleanupAndOutcomeAsync`
  when `exitIp` is null after 25 s (Section 2.9), a recorded defect; do not claim current
  implementation compliant or PASS. Ctx: `CTX-ADMIN` + `CTX-INTERACTIVE` (dedicated harness on
  approved isolated Windows VM). Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`, `EV-OUT`,
  `EV-PROC`, `EV-TIME`, plus harness manifest/trace. Pass: harness evidence demonstrates all
  required dependencies and probe-only failure contract; against current source record
  FAIL/known defect; if harness is unavailable, status is BLOCKED, not PASS or NOT RUN. Risk:
  High. Auth: Yes-VM (approved disposable Windows VM and dedicated Connect Verification Harness).
  Inv: 1, 3, 4, 9, 12, 13.
- **B13-B — Tray Monitor (public-IP probe failures are diagnostic only).**
  **Status: BLOCKED — Controlled Tray Monitor Fixture Required.** Init/prerequisites: approved
  isolated Windows VM with interactive tray and an existing isolated fixture that can
  deterministically inject public-IP probe failures, observe Tray Monitor decisions, distinguish
  diagnostic probe failures from independent structural tunnel failures, and verify probe failure
  alone does not trigger reconnect or cleanup. Fixture must observe the relevant decision path
  (`OnMonitorTickAsync`, `_consecutiveProbeFailures`, `TriggerAutoReconnectAsync`,
  `RestoreInternetAfterFailedReconnectAsync`, `DisconnectAsync`, lease/heartbeat/watchdog
  behavior, UI state, logs) while structural tunnel resources remain intact. No such controlled
  Tray Monitor fixture exists in the repository/approved environment; no fixture/test hook is
  added in this phase; a simplified mock that does not exercise the relevant decision path is
  insufficient. Action (once fixture exists): with structurally healthy tunnel (service running,
  exact adapter Up/ifIndex, tunnel routes/DNS present, valid state/lease, owner alive, monitor
  active), inject probe failures only at bounded intervals; observe monitor decisions; release
  fixture; verify lease/ownership/heartbeat/tunnel/network and UI. Expected (approved target):
  probe failure recorded as diagnostic information only; no automatic reconnect, disconnect,
  cleanup, lease deletion/invalidation, ownership release, or heartbeat stop/invalidation;
  watchdog continues normal ownership/heartbeat; bounded retry intervals with increasing delays
  permitted; tunnel remains active; UI communicates "Connected — IP Unverified"; only
  independently established structural failure may qualify for recovery/cleanup. Current source
  discrepancy: two probe failures trigger `TriggerAutoReconnectAsync` ->
  `StopLeaseHeartbeat()` and reconnect; failed reconnect calls `DisconnectAsync` cleanup (Section
  2.9), a recorded defect; do not claim current implementation compliant or PASS. Ctx:
  `CTX-ADMIN` + `CTX-INTERACTIVE` (controlled fixture on approved isolated Windows VM). Ev:
  `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`, `EV-OUT`, `EV-PROC`, `EV-TIME`, plus fixture
  trace/manifest. Pass: fixture demonstrates deterministic probe-only failure and independent
  observation of relevant decision path plus target contract; against current source record
  FAIL/known defect; if fixture is unavailable, status is BLOCKED, not PASS or NOT RUN. Risk:
  High. Auth: Yes-VM (approved disposable Windows VM and Controlled Tray Monitor Fixture).
  Inv: 1, 3, 4, 9, 12, 13.
- **B13-C — Failed Auto-Reconnect (probe failure alone must not initiate reconnect/cleanup chain).**
  **Status: BLOCKED — Independent Failure Injection and Observation Required.** Init/prerequisites:
  approved isolated Windows VM fixture able to independently inject and observe (a) public-IP
  probe failure only, (b) independently detected structural tunnel failure, and (c) actual
  reconnect failure; fixture must make each condition independently observable/controllable and
  trace the causal trigger for `TriggerAutoReconnectAsync`,
  `RestoreInternetAfterFailedReconnectAsync`, `DisconnectAsync`, lease/ownership/heartbeat
  changes, logs, and network. No existing harness/fixture documented provides independent control
  and observation of all three conditions; no harness/test hook is added in this phase; a
  simplified mock that cannot independently separate probe failure, structural failure, and
  actual reconnect failure is insufficient. Action (once available): run the three independent
  conditions and observe causal chain; record which condition triggers reconnect/cleanup and
  verify the probe-only case triggers neither. Expected (approved target): a public-IP probe
  failure alone cannot initiate a reconnect or cleanup chain; reconnect/cleanup is permitted only
  when an independently established structural tunnel failure occurs (and actual reconnect
  failure is handled according to structural-recovery behavior and attributed to that structural
  failure, not to probe failure); probe-only failure preserves tunnel/lease/ownership/heartbeat
  and shows "Connected — IP Unverified." Current source discrepancy: probe-only failures trigger
  auto-reconnect and failed-reconnect cleanup (Section 2.9), a recorded defect; do not claim
  current implementation compliant or PASS. Ctx: `CTX-ADMIN` + `CTX-INTERACTIVE` (independent
  failure-injection fixture on approved isolated Windows VM). Ev: `EV-LOG`, `EV-FILES`, `EV-NET`,
  `EV-SNAP`, `EV-OUT`, `EV-PROC`, `EV-TIME`, plus fixture trace/manifest. Pass: evidence
  demonstrates independent control/observation and causal distinction of the three conditions;
  probe-only shows zero reconnect/cleanup; against current source record FAIL/known defect; if
  fixture/harness is unavailable, status is BLOCKED, not PASS or NOT RUN. Risk: High. Auth:
  Yes-VM (approved disposable Windows VM and independent failure-injection/observation fixture).
  Inv: 1, 3, 4, 9, 12, 13.


### C. Watchdog Behavior

- **C01 — Normal periodic watchdog tick on a healthy owned tunnel.** Init: isolated fixture with
  valid `OwnedActive` lease (owner process alive, fresh heartbeats), healthy dummy `PIAConfigTunnel`
  service/adapter/routes/DNS, valid `state.json`, no `watchdog-state.json`, watchdog and operation
  mutexes free, scheduled task registered. Action: run `PiaConfig.exe watchdog` once and observe a
  scheduled task tick. Expected: acquires watchdog mutex (0 ms) and operation mutex (≤2000 ms), logs
  `PC-8229`, evaluates structural health healthy, decision passive, logs `PC-8230` with
  mode/owner/healthy/action/reason, exits 0 after exactly one tick; no counter, lease, state,
  route, DNS, service, adapter or task mutation; no reconnect attempt, no public-IP probe; child
  processes exit cleanly. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-LOG`, `EV-OUT`, `EV-FILES`,
  `EV-NET`, `EV-PROC`, `EV-TIME`. Pass: exit 0; exact log evidence; before/after files and network
  snapshots identical; total tick duration within capture budget; no lingering process. Risk: Low.
  Auth: No. Inv: 1, 3, 4, 9, 12.
- **C02 — Application crash leaves a healthy tunnel (watchdog adoption, no teardown).** Init:
  healthy fixture; valid `OwnedActive` lease whose owner PID is a live/fabricated process then
  terminated (simulating crash after connect), owner heartbeat stale, healthy service/adapter/
  routes/DNS, valid state. Action: stop owner process without intentional detach; run watchdog ticks
  1–3 at intervals. Expected: tick 1 Owner=`Lost`, healthy health, adopts `DetachedObserved` reason
  `owner-lost` (`PC-8210`), writes valid detached lease preserving existing `connectionId` and
  endpoint metadata, resets unhealthy counter; ticks 2–3 passive healthy detached; no service stop,
  route/DNS change, reconnect, or task removal; lease heartbeat staleness alone never triggers
  cleanup. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-OUT`,
  `EV-TIME`. Pass: adoption appears exactly once with correct mode/reason and preserved
  connectionId; network snapshot unchanged across all ticks; no reconnect evidence. Risk: Med.
  Auth: No. Inv: 1, 2, 3, 4, 9, 12.
- **C03 — Application crash with an unhealthy tunnel (two-check cleanup, no reconnect).** Init:
  valid `OwnedActive` lease, owner process dead, unhealthy fixture (individually: service stopped;
  adapter down; missing tunnel route; missing DNS), valid state, no prior counter. Action: run
  watchdog tick 1, inspect; restore nothing; run tick 2; optionally run tick 3 after cleanup.
  Expected: tick 1 Owner=`Lost`, unhealthy, increments counter to 1 under `connectionId`
  (`PC-8213`; `PC-8202` only if invalid), no cleanup; tick 2 count reaches 2 and executes
  `DisconnectCoreAsync` under the held operation mutex (`PC-8214` full, or `PC-8215` incomplete with
  pending counter persisted for retry, or `PC-8216` on exception); cleanup removes only proven PIA
  resources; tick 3 sees idle/no resources/lease and follows idle removal rules; watchdog never
  reconnects, restarts service, or creates routes. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`.
  Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-OUT`, `EV-TIME`. Pass: no destructive action on tick 1;
  cleanup only on tick 2; exact counter/log sequence; no reconnection artifacts; unrelated network
  unchanged. Risk: Med/High. Auth: No. Inv: 1, 3, 4, 5, 8, 9, 10, 12.
- **C04 — Intentional detach preserves a healthy tunnel.** Init: fixture with valid
  `DetachedIntentional` lease (reason `user-exit` or `cli-connect`), healthy service/adapter/routes/
  DNS, valid state, no owner process. Action: run watchdog ticks over several minutes including
  stale heartbeat timestamps; repeat after `DetachedObserved` adoption. Expected: passive healthy
  decisions every tick; no cleanup even with stale/absent heartbeat; lease not rewritten or
  overwritten, connectionId preserved; no task removal while lease/resources/state exist; no
  reconnect and no service restart. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-LOG`, `EV-FILES`,
  `EV-NET`, `EV-TIME`. Pass: tunnel snapshot unchanged; lease semantics unchanged; no
  cleanup/reconnect codes. Risk: Med. Auth: No. Inv: 1, 2, 3, 4, 9, 12.
- **C05 — Invalid lease file with a healthy tunnel (quarantine, adoption, cap, failure).** Init:
  variants: invalid JSON; schema-invalid lease; invalid lease with valid state; quarantine already
  at 5 files; lease mutex held so quarantine fails. Healthy resources in all variants. Action: run
  watchdog tick; inspect files and logs; repeat for failure variant. Expected: decision sets
  `QuarantineLease`; healthy tunnel is not torn down; valid quarantine renames to
  `tunnel-lease.corrupt-*` with restricted ACL and logs `PC-8202`, then healthy resources adopt
  `DetachedObserved` (`PC-8212` startup-adopt) with new GUID and endpoint metadata copied from valid
  state; quarantine count capped at 5; if quarantine fails, logs `PC-8202`, leaves original lease
  intact, sets `leaseUnresolved`, skips adoption/`RemoveTask` (`PC-8210` waits) and performs no
  destructive network action for healthy tunnel. Ctx: `CTX-ADMIN`. Ev: `EV-LOG`, `EV-FILES`,
  `EV-NET`, `EV-ACL`, `EV-OUT`. Pass: original corrupt bytes preserved in quarantine; exact
  adoption/blocking behavior; network unchanged; quarantine ACL restricted; no data loss. Risk:
  Med. Auth: No. Inv: 1, 4, 5, 9, 10, 11, 12.
- **C06 — Missing or stale lease with active resources (orphan adoption and cleanup).** Init:
  variants: lease file absent with active healthy resources; lease absent with unhealthy resources;
  valid stale detached lease from a previous connection with a different connectionId and active
  healthy resources; lease absent with no resources. Action: run watchdog ticks 1–2 per variant.
  Expected: healthy resources without valid lease adopt `DetachedObserved` reason `startup-adopt`
  (new GUID, endpoint metadata from valid state when available); unhealthy resources without lease
  count under `orphan` and clean on second tick; stale valid lease with healthy resources is
  passive/consistent; no resources/no state/no session/no lease triggers idle `RemoveTask`
  (`PC-8217` or `PC-8203` warning); never terminates healthy tunnel solely for missing/stale
  ownership file. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-OUT`.
  Pass: exact decisions and counter keys; no unrelated network change; idle removal only when all
  resources/state/lease/session are absent. Risk: Med. Auth: No. Inv: 1, 3, 4, 5, 8, 9, 10, 12.
- **C07 — Watchdog behavior during Connect.** Init: dummy fixture where `ConnectAsync` is exercised
  with an already-owned or newly-created lease and the operation mutex held; separate variant where
  lease creation (`LeaseStore.Save`) is made to fail before task/service/route creation. Action:
  run scheduled/manual watchdog while connect is in progress (before and after lease save, before
  service creation, before route creation); inspect resulting lease/state/logs/network. Expected:
  while connect holds operation mutex, watchdog waits ≤2000 ms then logs `PC-8201` and exits 0 with
  no file/network mutation; if connect fails at lease save, logs `PC-8206`, aborts before watchdog
  task/service/route, cleans pre-tunnel files; watchdog never cleans or quarantines a
  `Connecting` lease owned by an alive process; final post-connect lease mode matches entry point
  (CLI `DetachedIntentional`, tray `OwnedActive`). Ctx: `CTX-ADMIN` / `CTX-SYSTEM`.
  Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-OUT`, `EV-TIME`, `EV-TASK`. Pass: serialization and
  exact skip codes; no duplicate/wasted resources; connect result and ownership fields correct.
  Risk: Med. Auth: No. Inv: 1, 3, 4, 5, 9, 10, 11, 12.
- **C08 — Watchdog behavior during Disconnect.** Init: active dummy tunnel with valid state/lease,
  capability to run `PiaConfig.exe disconnect` and watchdog concurrently. Action: start disconnect
  (pause/hold operation mutex through cleanup), trigger watchdog during each phase (before service
  stop, during stop wait, after lease delete, after task removal); also run watchdog after a fully
  completed disconnect. Expected: watchdog skips with `PC-8201` exit 0 while disconnect holds
  operation mutex; no concurrent cleanup, no double delete, no quarantine of files being removed; if
  disconnect fails partway, retained state/lease/task/watchdog-state allow next watchdog tick or
  retry disconnect to complete; after fully clean disconnect and no resources, watchdog performs
  idle task removal if task still present (`PC-8217` or `PC-8203` warning) without network actions.
  Ctx: `CTX-ADMIN`. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-OUT`, `EV-TIME`, `EV-TASK`. Pass: no
  overlapping cleanup, no lost recovery metadata, exact exit codes, unrelated network unchanged.
  Risk: Med/High. Auth: No. Inv: 1, 4, 5, 8, 9, 10, 11, 12.
- **C09 — Concurrent watchdog ticks and duplicate scheduling.** Init: fixture; task registered with
  `IgnoreNew`; mutexes free; first watchdog process paused or long-running in capture/cleanup.
  Action: start second `PiaConfig.exe watchdog` (manual and scheduled) while first holds
  `Global\PiaConfigTunnelWatchdogMutex`; also let Task Scheduler attempt overlap at a trigger
  boundary; repeat multiple iterations. Expected: second instance locks watchdog mutex with 0 ms
  timeout, logs `PC-8200` and exits 0 without reading/mutating state/network; scheduled task
  `IgnoreNew` also prevents overlap; after first exits, next tick runs normally; concurrent
  invocations produce at most one active tick at a time with no corrupted JSON or duplicate
  cleanup. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-LOG`, `EV-OUT`, `EV-FILES`, `EV-TIME`,
  `EV-TASK`. Pass: exactly one tick mutates state per concurrency window; no deadlock; all
  non-owner instances exit 0 with `PC-8200`. Risk: Med. Auth: No. Inv: 3, 4, 10, 11, 12.
- **C10 — Operation mutex contention, timeout, and early release.** Init: fixture; helper holds
  `Global\PiaConfigTunnelOperationMutex` for controlled durations (500 ms, 1500 ms, 2100 ms,
  >30 s); separate variant where mutex is released at 1000 ms. Action: run watchdog; run CLI
  `disconnect` with >30 s hold; measure timings; inspect snapshot and logs. Expected: watchdog with
  500/1500 ms hold waits then proceeds normally; with hold >2000 ms logs `PC-8201` after ~2 s and
  exits 0 with no mutation; CLI waits up to 30 s then `PC-4061` exit 1, or proceeds if lock
  releases before timeout; no deadlock; no partial cleanup or lost state. Ctx: `CTX-ADMIN`.
  Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-TIME`. Pass: timings within tolerance;
  exact busy/timeout codes; files/network unchanged during skips. Risk: Med. Auth: No.
  Inv: 1, 3, 10, 11, 12.
- **C11 — Abandoned, malformed, and inaccessible named mutexes.** Init: fixtures simulate: previous
  process terminates while holding watchdog/operation/lease mutex (abandoned); mutex inaccessible
  or creation error (e.g., DACL/privilege fault via controlled environment); lease mutex held
  during watchdog lease operations; named mutex pre-existing with wrong security. Action: run
  watchdog/lease operations; measure; inspect logs. Expected: `NamedMutexGuard` treats
  `WAIT_ABANDONED` as acquired and completes tick; mutex creation/wait errors log `PC-8234` and
  exit 1 (watchdog) or `PC-8202`/`PC-8206`/`PC-4012` and fail-closed lease operation respectively;
  inaccessible mutex never treated as success; lease file remains unchanged/uncorrupted; no
  destructive action when lease result uncertain. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-OUT`,
  `EV-LOG`, `EV-FILES`, `EV-TIME`, `EV-PROC`. Pass: exact error codes/exits; abandoned lock
  recovers cleanly; all failures fail closed with files preserved. Risk: Med. Auth: No.
  Inv: 1, 10, 11, 12.
- **C12 — Watchdog faults, capture failure, interruption, and task removal failure.** Init:
  disposable fixture with approved fault-injection mechanisms only (no unapproved production code
  changes): capture failure (e.g., controlled PowerShell failure shim on isolated VM or approved
  test hook), forced unhandled exception (if reachable via controlled filesystem permissions),
  killing watchdog mid-tick after mutex acquisition, making Task Scheduler removal fail. Action:
  run each fault scenario; inspect files, logs, network, mutex state, retry tick. Expected: capture
  failure logs `PC-8231`, sets `SkipDestructive`, no cleanup/counters/task removal, exit 0,
  file-only quarantine may occur; unhandled exception logs `PC-8299`, exit 1, no partial network
  mutation; killed process releases locks (abandoned) and next tick recovers from retained files;
  task removal failure logs `PC-8203` warning and keeps retrying on later idle ticks without
  breaking cleanup of network resources. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-LOG`, `EV-OUT`,
  `EV-FILES`, `EV-NET`, `EV-PROC`, `EV-TIME`, `EV-TASK`. Pass: every failure is contained, logged,
  and leaves recoverable files/network; no destructive decision under capture failure. Risk:
  Med/High. Auth: No. Inv: 1, 4, 5, 8, 9, 10, 11, 12.
- **C13 — Repeated scheduled execution, task configuration, and single-tick contract.**
  Init: installed candidate build on isolated VM with watchdog task registered by the app; dummy
  stable fixture. Action: export task XML, query security/SDDL, observe at least 5 consecutive
  scheduled triggers plus manual `watchdog` invocations; inspect processes and logs. Expected: task
  name `PIAConfigTunnelWatchdog`, principal SYSTEM (`S-1-5-18`) and `HighestAvailable`, trigger
  `PT1M`, `IgnoreNew`, execution limit `PT2M`, hidden, one `Exec` with installed exe and argument
  `watchdog`, working dir exe dir, no secrets in XML, SDDL `D:(A;;GA;;;SY)(A;;GA;;;BA)`; each tick
  logs one start/summary pair and exits; no accumulation of processes/files/counters; repeated
  healthy ticks are idempotent and never reconnect; manual invocation separate from scheduled tick
  respects mutex. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-TASK`, `EV-ACL`, `EV-LOG`, `EV-PROC`,
  `EV-FILES`, `EV-TIME`. Pass: XML/DACL/timing exact; repeated ticks produce no mutations on
  healthy fixture. Risk: Med. Auth: Yes-VM. Inv: 1, 3, 4, 9, 10, 11, 12.
- **C14 — Windows restart, logon startup recovery, and missed-tick catch-up.** Init: owner-provided
  rebootable isolated VM with dummy fixture; variants: (a) active healthy fixture + valid
  `connected` state + service running + valid lease; (b) leftovers without active tunnel; (c) valid
  state but service stopped; (d) invalid state + active tunnel evidence; (e) no files/resources.
  Action: reboot the VM (and separately log off/log in); inspect logs/state/network before any
  connect; allow scheduled task `StartWhenAvailable` tick and tray startup recovery (if logged in).
  Expected: startup recovery preserves active tunnel evidence (`PC-8145`), quarantines invalid
  state/lease without teardown, cleans leftovers only through conservative `DisconnectAsync`
  (`PC-8140`/`PC-8141`/`PC-8142`/`PC-8143`), does nothing when nothing exists; watchdog starts on
  schedule/after missed start, does not reconnect, obeys two-check policy; no unrelated network
  changed by boot/logon itself. Ctx: `CTX-ADMIN` + `CTX-SYSTEM` + `CTX-INTERACTIVE`.
  Ev: `EV-SNAP`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-PROC`, `EV-TASK`, `EV-TIME`. Pass: each
  variant follows exact recovery branch; tunnel never destroyed merely by restart/logon; no
  reconnection. Risk: High (reboot). Auth: Yes-VM. Inv: 1, 2, 3, 4, 5, 8, 9, 10, 12.

### D. Cleanup and Recovery

- **D01 — Complete cleanup of proven PIA resources.** Init: isolated VM with dummy
  `PIAConfigTunnel` service running, exact dummy adapter Up, tunnel routes `0.0.0.0/1` and
  `128.0.0.0/1` on its ifIndex, DNS entry on its ifIndex, endpoint `/32` route with valid verified
  tuple, valid `state.json`, valid lease/endpoint metadata, `session.conf`,
  `watchdog-state.json`, registered watchdog task; pre-snapshot of all unrelated adapters/routes/
  DNS/services. Action: `PiaConfig.exe disconnect`. Expected: stops/deletes service, waits bounded
  per source, removes endpoint/tunnel routes only on current exact adapter, removes DNS with
  adapter/service (no guessed DNS rewrite), deletes `session.conf`, final capture verifies
  `serviceGone && adapterGone && routesOk && dnsOk`, `Fully=true`, deletes state, deletes lease
  fail-closed, deletes `watchdog-state.json`, removes task, logs `PC-4000`, prints `Disconnected.`,
  exits 0; unrelated resources unchanged. Ctx: `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`,
  `EV-NET`, `EV-SNAP`, `EV-TASK`, `EV-TIME`. Pass: exact clean end state; exit 0; zero diff in
  unrelated snapshot; no orphan routes/DNS/service/adapter/task/state/lease/session. Risk: Med.
  Auth: No. Inv: 1, 5, 6, 7, 9, 10, 12.
- **D02 — Partial cleanup failure: service stop/delete or adapter removal fails.** Init: fixture
  with dummy service configured to resist stop/delete (e.g., hung service or handle holding it) or
  adapter that fails removal; valid state/lease; pre-snapshot. Action: run `disconnect`; inspect
  timings/logs/remnants; release fault; retry `disconnect`. Expected: stop wait ~8 s and gone wait
  ~15 s (per source) observed; `Fully=false`; prints `WARNING PC-4020` remnants and exits 1;
  state/lease/watchdog-state/task retained because `Fully=false`; only proven PIA resources
  removed; unrelated routes/DNS unchanged; retry after fault clears completes full cleanup and
  deletes retained files; no premature state/lease/task deletion. Ctx: `CTX-ADMIN`.
  Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`, `EV-TIME`, `EV-TASK`. Pass: bounded
  waits, exact exit/logs, recovery files retained until fully clean, retry succeeds, unrelated
  snapshot unchanged. Risk: Med/High. Auth: No. Inv: 1, 5, 8, 9, 10, 12.
- **D03 — Route or DNS restoration cannot be verified or residue remains.** Init: variants: final
  capture succeeds with tunnel route residue on current adapter; DNS residue present; routes/DNS
  differ from baseline but no current-adapter residue; final capture fails; unrelated interface
  has its own routes/DNS. Action: `disconnect`; compare snapshots. Expected: `routesOk`/`dnsOk`
  require successful final capture and exact baseline equality or no residue on current tunnel
  adapter/verified endpoint tuple; snapshot differences on unrelated interfaces alone do not
  fail cleanup; DNS is never rewritten or guessed by disconnect; when residue exists or capture
  fails `Fully=false`, `PC-4020`, exit 1, recovery files retained; uninvolved interface DNS/routes
  unchanged. Ctx: `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`, `EV-NET`, `EV-SNAP`, `EV-FILES`.
  Pass: exact `routesOk`/`dnsOk` semantics; no DNS guessing; no unrelated interface changes; safe
  retention on failure. Risk: Med. Auth: No. Inv: 5, 6, 7, 8, 9, 10, 12.
- **D04 — Capture failure prevents destructive cleanup decisions.** Init: fixture with active
  tunnel/leftovers; force `NetworkOps.CaptureState` failure (approved test-only fault mechanism,
  e.g., controlled PowerShell failure shim on isolated VM) for initial capture, mid-cleanup, and
  final capture in separate runs; explicitly verify watchdog path logs `PC-8231`. Action: run
  `watchdog` tick and `disconnect`; restore capture; retry. Expected: watchdog capture failure:
  `Determinate=false`, `Healthy=false`, reason `capture-failed`, `SkipDestructive=true`, no
  cleanup/counter/task changes, file-only quarantine allowed, exit 0; disconnect initial-capture
  failure: conservative/no network deletions based on unknown state, `hadAnything` true, reports
  state capture failed, `Fully=false`, `PC-4020`, exit 1, state/lease/task retained; mid/final
  capture failure never claims cleanup success; retry after capture restored completes; no
  guessed DNS/default routes; unrelated snapshot unchanged. Ctx: `CTX-ADMIN`. Ev: `EV-LOG`,
  `EV-OUT`, `EV-FILES`, `EV-NET`, `EV-SNAP`. Pass: zero destructive decision while capture
  uncertain; exact flags/codes; recovery succeeds. Risk: Med/High. Auth: No.
  Inv: 1, 5, 6, 7, 8, 9, 10, 12.
- **D05 — Endpoint route ownership uncertain (missing state, invalid/mismatch metadata).** Init:
  variants: `state.json` absent with valid lease whose endpoint metadata is empty/zero/non-IP;
  endpoint metadata valid but route tuple `endpointIp/32 | nextHop | ifIndex` missing in snapshot;
  tuple present with different next hop; tuple present with different ifIndex; only an unrelated
  `/32` route exists; valid state present. Action: `disconnect`; inspect notes/logs/snapshot.
  Expected: endpoint `/32` removed only when valid lease metadata exists and exact route tuple
  matches the pre-cleanup snapshot; otherwise preserved and notes report
  verified/unavailable/invalid/no-metadata; tunnel routes removed only on current exact
  `PIAConfigTunnel` adapter ifIndex; never guesses endpoint route ownership or deletes unrelated
  `/32`; unrelated routes unchanged; `Fully` reflects actual verification. Ctx: `CTX-ADMIN`.
  Ev: `EV-OUT`, `EV-LOG`, `EV-NET`, `EV-SNAP`, `EV-FILES`. Pass: every variant preserves routes
  without proven ownership; exact tuple matching; no unrelated route deleted. Risk: Med.
  Auth: No. Inv: 5, 6, 7, 9, 10, 12.
- **D06 — Missing or incomplete snapshots/state, conservative cleanup paths.** Init: variants:
  state-only; lease-only (valid/invalid); `session.conf` only; service only; adapter only;
  invalid state + valid lease; missing state with valid lease and active tunnel. Action:
  `disconnect` and tray startup recovery; inspect. Expected: valid-state path used only for valid
  state; otherwise conservative branch only when PIA evidence or lease exists; no baseline DNS
  rewrite or DHCP default guessing; no deletion of routes without current-adapter identity or
  verified endpoint tuple; final capture required for `Fully`; missing state and no evidence gives
  `Already disconnected.` exit 0 when capture succeeds; retained recovery files when incomplete.
  Ctx: `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`. Pass: exact
  conservative behavior; zero guessing; unrelated resources preserved. Risk: Med. Auth: No.
  Inv: 5, 6, 7, 8, 9, 10, 12.
- **D07 — No endpoint route removed without valid ownership metadata.** Init: fixture with
  endpoint `/32` route present and unrelated static `/32` routes; lease state variants: no lease;
  lease endpoint fields partially empty (`endpointIp=""`, `endpointIfIndex=0`,
  `endpointNextHop="0.0.0.0"`, malformed IP/tuple); lease valid; lease invalid but quarantine
  succeeds; lease invalid and quarantine fails. Action: `disconnect`; compare route table and
  logs. Expected: route removed only with all endpoint fields valid and exact tuple matching; if
  lease invalid/unquarantinable (`leaseUnresolved`), no endpoint route deleted and lease/task
  retained; unrelated `/32` routes identical; notes accurately state reason; no route added or
  modified. Ctx: `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`, `EV-NET`, `EV-SNAP`, `EV-FILES`. Pass:
  route deletion exactly matches proven ownership; all other routes byte-identical; invariant 7
  shown explicitly. Risk: Med. Auth: No. Inv: 5, 7, 9, 10, 11, 12.
- **D08 — Lease deletion failure after verified network cleanup (state deletion order).** Init:
  fixture where network cleanup completes (`Fully=true`) but `LeaseStore.Delete` fails (lease
  mutex held past 3000 ms or approved failure injection); valid state/lease/watchdog-state/task
  present. Action: `disconnect`; inspect files immediately and after retry; also compare against
  source line ordering observed in design (state deletion occurs at `ShouldDeleteState(result)`
  before lease delete result is known). Expected: network resources cleaned, `PC-8202` warning
  logged, lease/watchdog-state/task retained so next tick can retry; per safety invariant 10
  (hard constraint, not waivable), required recovery metadata must not be removed prematurely —
  specifically `state.json` (baseline routes/DNS and session metadata) must remain until lease
  deletion succeeds. Pass: record exact file state; state remains while lease/task remain;
  invariant-10 violation (state gone while lease/task remain) is recorded FAIL/STOP, not waived or
  reclassified as an acceptable deviation; no unrelated network changes; retry succeeds and
  removes retained lease/task. Ctx: `CTX-ADMIN` + `CTX-SYSTEM`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`,
  `EV-NET`, `EV-SNAP`, `EV-TIME`, `EV-TASK`. Risk: High (safety invariant 10 exposure). Auth: No.
  Inv: 1, 5, 8, 9, 10, 11, 12.
- **D09 — Invalid lease cannot be quarantined (`leaseUnresolved`) during cleanup.** Init: fixture
  with invalid `tunnel-lease.json`, lease mutex unavailable/failure preventing quarantine, active
  or leftover resources, valid state, watchdog task registered. Action: `disconnect`; inspect
  files/logs/network; release lease mutex; retry. Expected: invalid lease left in place, notes
  explain, `leaseUnresolved=true`; cleanup may remove proven network resources if capture valid,
  but lease/task retained; per invariant 10 (hard constraint, not waivable) state/baseline must
  remain until lease issue resolves; source currently deletes state before lease handling when
  `Fully=true` despite unresolved lease — if state is gone while unresolved lease/task remain,
  record invariant-10 violation FAIL/STOP, not an owner-approved reduction; no destructive
  guessing; retry successfully quarantines invalid lease and completes file/task removal;
  original corrupt bytes never lost unless valid quarantine succeeded. Pass: exact retention/
  behavior documented; state remains while unresolved lease/task remain; fail/STOP if recovery
  metadata is prematurely lost; no unrelated network change. Ctx: `CTX-ADMIN` + `CTX-SYSTEM`.
  Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-ACL`, `EV-NET`, `EV-SNAP`, `EV-TIME`, `EV-TASK`.
  Risk: High. Auth: No. Inv: 1, 5, 8, 9, 10, 11, 12.
- **D10 — Watchdog task removal failure after verified cleanup.** Init: fixture where `TryRemove`
  fails (Task Scheduler COM/access fault, both delete retries exhausted, task remains); network
  already fully clean or cleanup succeeds in same run. Action: `disconnect` and watchdog idle
  tick; restore Task Scheduler; retry. Expected: cleanup reports success/Fully true with note and
  `PC-8203` warning; task remains pointing at installed exe; next watchdog tick when idle retries
  removal (`PC-8217` or `PC-8203`); no network changes from this failure; task removed when
  possible; no recurring destructive cleanup after removal. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`.
  Ev: `EV-LOG`, `EV-OUT`, `EV-TASK`, `EV-FILES`, `EV-NET`. Pass: cleanup not blocked/rolled back
  by task removal failure; retry works; no unrelated network impact; task XML unchanged until
  removed. Risk: Med. Auth: No. Inv: 3, 4, 10, 12.
- **D11 — Uninstaller with active dummy tunnel, fully cleanable.** Init: owner-provided Windows
  client VM with candidate build installed (including watchdog task, Program Files files, data
  dir); dummy active tunnel fixture; pre-snapshot of unrelated network; variants silent
  keep-data, silent `/DELETEDATA=1`, and interactive. Action: run uninstaller; observe
  `StopTunnelAndApp` sequence, service/adapter removal, logs, exit, data dir. Expected:
  installer requires elevation; runs `taskkill /IM PiaConfig.exe /F /T`, calls
  `PiaConfig.exe disconnect` when evidence exists, removes `session.conf` and temp health dir,
  applies fallback `sc stop`/`sc delete` and adapter removal up to two attempts, evaluates
  `TunnelIncomplete` false when disconnect code 0 and service/adapter gone, removes watchdog
  task (up to two attempts, verified absent), deletes `%ProgramData%\PiaConfig` only when
  DeleteUserData selected; unrelated routes/DNS/adapters/services unchanged. Ctx:
  `CTX-ADMIN` + `CTX-INTERACTIVE`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`,
  `EV-TASK`, `EV-PROC`, `EV-TIME`. Pass: exact sequence/removal; no residual PIA resources; data
  policy exact; unrelated snapshot identical. Risk: High. Auth: Yes-VM. Inv: 1, 5, 9, 10, 12.
- **D12 — Uninstaller when cleanup fails: recovery mechanisms must not be removed
  prematurely.** Init: owner-provided VM with installed candidate and dummy active tunnel arranged
  so `disconnect` returns nonzero or service/adapter remains after fallback (e.g., service locked
  or adapter held), or cleanup is incomplete. Action: run interactive and silent uninstallers with
  keep-data and `/DELETEDATA=1`; inspect warning UI/log, task, data dir, residual resources.
  Expected per current source: `TunnelIncomplete=true`, warning MsgBox in non-silent mode, yet
  `RemoveWatchdogTask` and `DeleteUserData` still run. Under invariant 10 (hard constraint, not
  waivable), when cleanup is incomplete the watchdog task (and state/lease under
  `%ProgramData%\PiaConfig`, especially with DeleteUserData) must be retained as required recovery
  mechanisms. Pass: record exact behavior; any removal of recovery task/state while PIA
  service/adapter/routes/DNS remain is an invariant-10 violation recorded FAIL/STOP (not waived or
  reclassified as acceptable orphaning); no unrelated network changes. This is the controlled
  dummy-VM test documenting current incomplete-cleanup behavior while F13-B remains blocked (see
  F13-B). Ctx: `CTX-ADMIN` + `CTX-INTERACTIVE`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`,
  `EV-SNAP`, `EV-TASK`, `EV-PROC`, `EV-TIME`. Risk: High (known safety concern). Auth: Yes-VM.
  Inv: 1, 5, 9, 10, 12.
- **D13 — Upgrade install over an existing active tunnel.** Init: owner-provided VM with older
  installed candidate and active dummy tunnel fixture + state/lease/watchdog task; installer
  upgrade invoked; pre-snapshot of unrelated network. Action: run upgrade install; observe
  `PrepareToInstall` -> `StopTunnelAndApp`, cleanup logs, watchdog task presence/removal, file
  replacement, data preservation, and post-install `[Run]` app launch behavior (`nowait
  postinstall skipifsilent shellexec`); inspect whether the installer explicitly re-registers the
  watchdog task and whether incomplete cleanup leaves recovery mechanisms. Expected (actual
  current-source lifecycle): `PrepareToInstall` calls `StopTunnelAndApp`; `StopTunnelAndApp`
  removes the watchdog task (`RemoveWatchdogTask`) regardless of `TunnelIncomplete`; the installer
  does not explicitly re-register the watchdog task after installation; silent install skips the
  post-install app launch (`skipifsilent`), while non-silent install launches the app after
  install (application behavior, not installer restoration); cleanup runs before replacing files;
  app data is preserved. Under invariant 10 (hard constraint, not waivable), incomplete upgrade
  cleanup must not remove recovery mechanisms while PIA resources remain: verify this; if cleanup
  is incomplete and watchdog task/state is removed while service/adapter/routes/DNS remain, record
  FAIL/STOP. Do not claim the installer automatically updates or restores the watchdog task.
  Pass: actual lifecycle observed and documented (including no installer task re-registration and
  `skipifsilent` launch behavior); if cleanup complete, no orphan PIA resources and unrelated
  network snapshot identical; if cleanup incomplete, recovery mechanisms retained or else
  invariant-10 FAIL/STOP; no claim of installer task restoration; no secrets. Ctx: `CTX-ADMIN` +
  `CTX-INTERACTIVE`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`, `EV-TASK`,
  `EV-PROC`, `EV-TIME`. Risk: High. Auth: Yes-VM. Inv: 1, 5, 9, 10, 12.
- **D14 — Corrupted state/lease combinations across cleanup and startup recovery.** Init:
  variants: invalid state only; invalid lease only; both invalid; both truncated; quarantine
  count at cap 5; invalid state + active tunnel evidence; invalid state + no evidence; invalid
  state + valid lease. Action: run `disconnect`, watchdog tick, and tray startup recovery per
  variant. Expected: invalid files quarantined with exact bytes, restricted ACL, capped files
  (`state.corrupt-*` / `tunnel-lease.corrupt-*`, max 5), logs `PC-8144`/`PC-8202`; active tunnel
  evidence leads to preserve + quarantine (`PC-8145`), not teardown; leftovers lead to
  conservative cleanup (`PC-8140`..`PC-8143`); invalid lease unresolved blocks adoption/task
  removal; no network cleanup when evidence absent; no crash/data loss. Ctx: `CTX-ADMIN`.
  Ev: `EV-LOG`, `EV-FILES`, `EV-ACL`, `EV-NET`, `EV-SNAP`, `EV-OUT`. Pass: every branch exact;
  corrupt bytes/ACL preserved; no healthy tunnel destroyed; no unrelated network change. Risk:
  Med. Auth: No. Inv: 1, 4, 5, 7, 8, 9, 10, 11, 12.
- **D15 — Fail-closed lease operations under mutex contention during cleanup/recovery.** Init:
  fixture + helper holds `Global\PiaConfigLeaseMutex` across timeouts (Save 3000 ms, Delete
  3000 ms, Quarantine 3000 ms, Adopt/MarkDetached 3000 ms, Update 1500 ms, heartbeat 1500/500 ms);
  includes abandoned-holder case. Action: exercise disconnect, watchdog adoption/cleanup, tray
  detach, heartbeat across contention; measure. Expected: every lease operation returns failure
  on timeout/error, never partially writes/corrupts/truncates file; `Save` failure logs `PC-8206`
  and aborts connect before network; `Delete` failure retained state/lease/task with `PC-4012`/
  `PC-8202` fail-closed; `TryQuarantine` failure leaves file intact and sets `leaseUnresolved`;
  adoption failure logs warning and preserves healthy tunnel; no operation proceeds as if lease
  update succeeded; after contention clears retry works; abandoned mutex acquired cleanly. Ctx:
  `CTX-ADMIN` + `CTX-SYSTEM`. Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-TIME`, `EV-NET`. Pass:
  all timeouts/failures exact and fail-closed; files always valid JSON or untouched; no premature
  recovery-file removal; unrelated network unchanged. Risk: High. Auth: No. Inv: 1, 8, 9, 10,
  11, 12.
- **D16 — Idempotent repeated cleanup and kill-mid-cleanup retry.** Init: dummy fixture; scripted
  approved fault sequence kills `PiaConfig.exe`/watchdog at points: after service stop before
  adapter delete, after adapter delete before route cleanup, after route cleanup before lease
  delete, and after lease delete before task removal; also run repeated harmless
  `disconnect`/watchdog ticks. Action: observe state then rerun cleanup/watchdog; inspect
  snapshots. Expected: retained state/lease/watchdog-state/task allow next run to resume safely;
  no error crash on second run; resources already gone are skipped without failing; no routes/DNS
  guessed or re-added; final state fully clean and idempotent; `Already disconnected.` exit 0
  when nothing remains; unrelated resources unchanged after each iteration. Ctx: `CTX-ADMIN`.
  Ev: `EV-LOG`, `EV-OUT`, `EV-FILES`, `EV-NET`, `EV-SNAP`, `EV-PROC`, `EV-TIME`. Pass: every kill
  point recovers to full clean state; no duplicate destructive action; no unrelated change;
  recovery files intact until clean. Risk: High. Auth: No. Inv: 1, 5, 8, 9, 10, 11, 12.
- **D17 — Unrelated network resources remain unchanged (invariant 12 full snapshot).** Init:
  isolated VM with additional unrelated configuration: a second VPN/TUN adapter (e.g., test dummy
  or existing non-PIA adapter), its service/routes/DNS, static `/32` and default routes on
  physical adapter, extra DNS servers on another interface, IPv6 default routes, custom interface
  metrics; PIA dummy fixture active or leftovers. Action: run complete matrix of cleanup/
  recovery/watchdog paths (D01–D16 representative subset); compare full before/after snapshots.
  Expected: only entries belonging to PIA-owned resources (exact service `PIAConfigTunnel`,
  exact adapter name, exact tunnel routes on current PIAConfigTunnel ifIndex, verified endpoint
  tuple, PIAConfigTunnel DNS entry) may change; all unrelated adapters, routes, DNS, IPv6
  defaults, metrics, other VPN services byte-identical; no DHCP/DNS/default route guessed or
  reset; IPv6 default routes untouched (only warning `PC-3101`). Ctx: `CTX-ADMIN` /
  `CTX-SYSTEM`. Ev: `EV-SNAP`, `EV-NET`, `EV-LOG`, `EV-OUT`. Pass: exact diff contains only
  expected PIA entries in every run; unrelated records zero diff. Risk: High. Auth: No.
  Inv: 5, 6, 7, 9, 10, 12.


### E. Standard User and SYSTEM Permissions

- **E01 — Standard-user launch and UAC elevation contract (tray and CLI exe).** Init:
  owner-provided Windows 10/11 client VM; local standard user account (not in Administrators) and
  a separate administrator account; default UAC; candidate build installed; no tunnel active.
  Action: launch `PiaConfig.exe` from Explorer/Start menu as standard user; enter admin credentials
  at the UAC prompt; cancel UAC on a second attempt; launch CLI command from a non-elevated
  standard-user cmd; inspect process token/integrity, window/tray, logs. Expected: manifest
  `requireAdministrator` triggers UAC for tray and CLI exe; on accept the process runs elevated
  with Administrators role and normal UI/tray; on cancel no process, no files/task/network changes;
  the app knows it is elevated (`diagnose` `isAdmin:true`); no silent write to user profile for
  machine state; no unexpected browser/dialog. Ctx: `CTX-USER` + `CTX-INTERACTIVE`.
  Ev: `EV-PROC`, `EV-OUT`, `EV-LOG`, `EV-ACL`, `EV-FILES`, `EV-TASK`. Pass: exact elevation
  behavior; cancellation is side-effect-free; process identity recorded; no surprising state
  changes. Risk: Low/Med. Auth: Yes-VM. Inv: 9, 12.
- **E02 — Standard user without elevation: CLI admin gates, read-only commands, mutex access.**
  Init: owner-provided VM; standard user; candidate build; the primary approved non-elevated
  invocation is `dotnet PiaConfig.dll` with the installed .NET runtime (so the exe's
  `requireAdministrator` manifest is not applied) while UAC remains enabled on the primary client
  VM; test both an existing admin/SYSTEM-created operation mutex and no mutex pre-existing. If a
  supported non-elevated invocation cannot be established (runtime/entrypoint unavailable or
  elevation still applies), record the limitation and mark E02 BLOCKED; do not disable UAC on the
  primary client VM. Action: run `status`, `diagnose`, `watchdog`, `connect <region>`,
  `disconnect` as non-elevated standard user in each mutex state; inspect exit codes, stderr,
  logs, files, network before/after. Expected: `connect`/`disconnect` fail without network/file
  mutation and report the source gate (`PC-1005` when elevation check reached; if the named mutex
  DACL denies access first, `PC-4060` fail-closed, no mutation); read-only commands do not crash,
  do not alter routes/DNS/service/task, and may report degraded state because ProgramData ACL
  denies state/lease/log reads; `diagnose` reports `isAdmin:false`; `watchdog` fails or skips
  safely without network mutation when run unelevated (record exact behavior); stderr contains no
  secrets; exit codes match source (`1` error, `0/2` status). Ctx: `CTX-USER`.
  Ev: `EV-OUT`, `EV-PROC`, `EV-LOG`, `EV-FILES`, `EV-NET`. Pass: no mutation from non-elevated
  commands; fail-closed clear errors; exact observed behavior documented (including whether
  `PC-1005` or `PC-4060` is first); no hidden side effects; if the approved non-elevated
  invocation could not be established, result is BLOCKED with documented limitation, not PASS.
  Risk: Med. Auth: Yes-VM.
  Inv: 9, 10, 11, 12.
- **E03 — Data directory, log, state, lease, session, credential, and quarantine ACLs.** Init:
  owner-provided VM; installed candidate; ProgramData data after at least one run/tick; inspect
  ACLs with `icacls` and file hashes/sizes without printing credential contents. Action: command
  `icacls` on `%ProgramData%\PiaConfig`, `%ProgramData%\PiaConfig\logs`, `credentials.dat`,
  `session.conf`, `state.json`, `tunnel-lease.json`, `watchdog-state.json`, any quarantine files;
  attempt read/write/delete as standard user and as elevated admin/SYSTEM. Expected: DataDir and
  LogDir have inheritance removed and exactly SYSTEM + Administrators full control
  (`/inheritance:r`, `*S-1-5-18:F`, `*S-1-5-32-544:F`, with `(OI)(CI)` on directories);
  restricted files have explicit SYSTEM/Administrators full control; no Users/Everyone/Authenticated
  Users ACEs; standard user read/write/delete denied; SYSTEM and elevated admin succeed; quarantine
  files restricted after rename; no credential content exposed in evidence. Ctx: `CTX-USER` +
  `CTX-ADMIN`. Ev: `EV-ACL`, `EV-FILES`, `EV-OUT`, `EV-PROC`. Pass: exact ACE sets; all denied
  operations fail without corrupting files; hashes only for sensitive files; no unexpected
  principals or inheritance. Risk: Med. Auth: Yes-VM. Inv: 9, 10, 12.
- **E04 — SYSTEM watchdog execution identity and task security.** Init: owner-provided VM;
  candidate build with watchdog task registered; approved SYSTEM helper/process monitor (test-only
  script) able to capture process token/session for the task; no logged-in user variant possible
  later in E10. Action: trigger scheduled task and manual `watchdog`; capture task XML, task SDDL,
  process user/session/elevation, working directory, command line; inspect logs and data ACL
  writes. Expected: task runs as `SYSTEM` (`S-1-5-18`), service logon type, session 0,
  `HighestAvailable`, arguments `watchdog`, fixed exe path, hidden, repetition `PT1M`, execution
  limit `PT2M`, `IgnoreNew`; task SDDL `D:(A;;GA;;;SY)(A;;GA;;;BA)`; no password/secret in XML;
  process can read/write DataDir, logs, state, lease, mutexes; no WPF/UI thread; exits per tick;
  logs show correct tick/health behavior. Ctx: `CTX-SYSTEM`. Ev: `EV-TASK`, `EV-PROC`, `EV-ACL`,
  `EV-LOG`, `EV-FILES`, `EV-OUT`. Pass: identity/context/XML/SDDL exact; tick succeeds with no UI
  dependency; no secret in task definition. Risk: Med. Auth: Yes-VM. Inv: 3, 4, 9, 10, 12.
- **E05 — Standard user cannot modify task, binaries, or data files.** Init: owner-provided VM;
  installed candidate; standard user; standard `Program Files` install. Action: attempt from
  standard-user session: `schtasks /change`, `schtasks /delete`, `/run` on task; Task Scheduler COM
  registration access; replace/rename/delete exe/dlls in install dir; modify/create/delete files
  in `%ProgramData%\PiaConfig`; modify ACLs; inspect results as admin. Expected: all modification
  attempts are denied (access denied) by NTFS/task DACL; readable install binaries remain intact;
  task XML/state unchanged; then elevated admin repeats and succeeds; verify no privilege boundary
  bypass through standard-user-writable files; app remains functional. Ctx: `CTX-USER` +
  `CTX-ADMIN`. Ev: `EV-OUT`, `EV-ACL`, `EV-TASK`, `EV-FILES`, `EV-LOG`. Pass: every denial
  recorded without unintended modification; privileged operations succeed only elevated; no
  corruption; task remains valid. Risk: Med. Auth: Yes-VM. Inv: 9, 10, 12.
- **E06 — Execution-context behavior matrix (admin vs standard-user elevated vs non-elevated vs
  SYSTEM).** Init: owner-provided VM with standard user, admin user, SYSTEM task; candidate build;
  dummy fixture. Action: run representative connect-path validation, disconnect, status,
  diagnose, watchdog tick, startup recovery, task install/verify under each context; record which
  commands succeed, exact error codes, files/network created. Expected: behavior matches documented
  gates; admin-only tests do NOT prove standard-user behavior; elevated standard user has same
  privileges as admin for commands/files/task; non-elevated standard user fails closed with no
  mutation; SYSTEM watchdog operates independently of logged-in user; no operation assumes the
  interactive user's profile/temp path or credentials; differences explicitly catalogued. The
  non-elevated cell uses the approved `dotnet PiaConfig.dll` invocation with UAC left enabled on
  the primary client VM; if that invocation cannot be established, mark that cell BLOCKED and
  document the limitation. Ctx:
  `CTX-USER` + `CTX-ADMIN` + `CTX-SYSTEM` + `CTX-INTERACTIVE`. Ev: `EV-OUT`, `EV-LOG`, `EV-PROC`,
  `EV-FILES`, `EV-TASK`, `EV-NET`. Pass: complete matrix with exact outcomes; every elevation/
  context decision documented; no privilege-dependent data corruption; no missing gate.
  Risk: Med/High. Auth: Yes-VM. Inv: 1, 9, 10, 12.
- **E07 — Permission and filesystem failure paths (fail closed, no orphan network state).**
  Init: owner-provided VM/dummy fixture; simulate permission failures on isolated snapshot:
  DataDir/file ACL deny write for app's elevated context, log directory unwritable, lease file
  read-only/locked, lease mutex unavailable, credentials unreadable. Action: run `connect`,
  `disconnect`, `watchdog`, tray startup recovery; inspect network/files/exit codes; restore
  permissions. Expected: lease `Save` failure logs `PC-8206` and aborts connect before watchdog
  task/service/route creation with pre-tunnel files cleaned as source allows; `Save` failure at
  final connect only warns and preserves tunnel per source; lease `Delete` failure fail-closed
  keeps recovery files and reports incomplete; quarantine failure keeps corrupt file and blocks
  adoption/task removal; task install failure aborts before endpoint route/service; logging failure
  does not crash or mutate network; disconnect incomplete retains state/lease/task; retry after
  permissions restored completes; no secrets in errors. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`.
  Ev: `EV-OUT`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`, `EV-ACL`. Pass: every permission fault
  handled fail-closed; zero orphan PIA network resources; exact codes; unrelated network
  unchanged; recovery succeeds. Risk: Med/High. Auth: Yes-VM. Inv: 1, 8, 9, 10, 11, 12.
- **E08 — Task Scheduler unavailable or COM access denied.** Init: owner-provided VM; approved
  snapshot where Task Scheduler service is stopped (or COM access denied for test context);
  dummy fixture and active-tunnel variant. Action: attempt connect (task `EnsureInstalled`);
  trigger watchdog/`TryRemove`; inspect state/lease/session/service/route/network; restart Task
  Scheduler; retry. Expected: connect fails task ensure with `PC-8204` and aborts before endpoint
  route/service creation, cleaning pre-tunnel files as source specifies; no partial tunnel;
  existing healthy tunnel preserved by watchdog when task query/removal unavailable; task removal
  failure logs `PC-8203` warning and retries later; disconnect network cleanup still proceeds when
  Task Scheduler remove fails, with note; restore and retry completes; no secret/credential
  dependency. Ctx: `CTX-ADMIN` / `CTX-SYSTEM`. Ev: `EV-OUT`, `EV-LOG`, `EV-TASK`, `EV-FILES`,
  `EV-NET`, `EV-SNAP`. Pass: exact abort/warning codes; no orphan routes/service; healthy tunnel
  preserved; recovery after service restored; unrelated network unchanged. Risk: Med. Auth:
  Yes-VM. Inv: 1, 3, 4, 5, 9, 10, 12.
- **E09 — Multi-user sessions, logoff, and owner-session identity checks.** Init: owner-provided
  VM; standard user A with elevated tray connected dummy tunnel + heartbeat/lease; standard user B
  logged in via RDP or fast user switching; SYSTEM watchdog task; dummy fixture supporting logoff.
  Action: verify B cannot read/modify ProgramData state/task/files; log off A (process terminates);
  run watchdog ticks; inspect owner/session identity decisions and lease adoption; log back in;
  repeat with a fabricated lease claiming a different session ID/PID start time. Expected: A's
  logoff removes owner process; watchdog treats owner Lost and adopts healthy `DetachedObserved`
  or cleans unhealthy after two checks; owner identity includes PID+start+session per source and
  rejects mismatched session; B cannot interfere; no tunnel teardown solely from logoff when
  healthy; no cross-session file access; logs/state ACL preserved. Ctx: `CTX-USER` +
  `CTX-SYSTEM` + `CTX-INTERACTIVE`. Ev: `EV-PROC`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-OUT`,
  `EV-FILES`, `EV-ACL`. Pass: exact session/identity behavior; no unauthorized access; healthy
  tunnel preserved across logoff; no reconnect; unrelated network unchanged. Risk: Med/High.
  Auth: Yes-VM. Inv: 1, 2, 3, 9, 12.
- **E10 — SYSTEM watchdog with no interactive user or desktop.** Init: owner-provided VM at logon
  screen (no user logged in) or with desktop locked/disconnected; candidate scheduled task
  registered; dummy fixture active/healthy and separately unhealthy; no tray process. Action:
  allow at least 3 scheduled ticks (or run scheduled task manually); capture logs, process
  evidence, timing; also simulate capture slowness/hang and ensure timeouts. Expected: task runs
  without interactive session; watchdog performs structural health checks and adopts/cleans per
  policy; no UI prompt, no hang on desktop/WPF, no dependency on user profile or mapped drives;
  capture timeout 30 s respected; exits cleanly; no reconnection; logs correct; task hidden.
  Ctx: `CTX-SYSTEM`. Ev: `EV-TASK`, `EV-PROC`, `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-TIME`.
  Pass: ticks complete without interactive user; exact decisions; no UI/dependency hang; clean
  exits. Risk: Med. Auth: Yes-VM. Inv: 1, 3, 4, 9, 12.
- **E11 — Credential/session file ACL and non-exposure of secrets.** Init: owner-provided VM;
  installed candidate; existing `credentials.dat` if present (do not create/change/print
  credentials); session.conf from dummy fixture or active connect if owner approves; logs and
  diagnose outputs. Action: inspect only ACLs, file sizes, hashes; search captured logs, `diagnose`
  output, status output, task XML, event logs for password/token/private-key/credential patterns
  and any known account identifiers the owner flags; ensure evidence redacts account names/IPs as
  needed. Expected: credentials.dat and session.conf ACL restricted to SYSTEM/Administrators; no
  password, auth token, private key, or full session.conf content appears in stdout/stderr/logs/
  diagnose/task XML; `diagnose` output contains no secrets per source; standard user cannot read
  files; no credential file is created/modified/logged out by test actions unless owner approved
  (login/logout is out of scope for E11). Ctx: `CTX-USER` + `CTX-ADMIN`. Ev: `EV-ACL`, `EV-FILES`,
  `EV-LOG`, `EV-OUT`, `EV-TASK`. Pass: ACL exact; zero secret patterns/values in evidence; no
  credential file mutation (hash unchanged if untouched); no credential exposure. Risk: Med.
  Auth: Yes-VM. Inv: 9, 12.
- **E12 — Installer/uninstaller elevation and machine-wide behavior.** Init: owner-provided VM;
  standard user; downloaded candidate `Setup.exe`; no prior install or upgrade variant. Action:
  launch installer as standard user; cancel UAC; then accept UAC and install; inspect install
  location, shortcuts, task registration, ProgramData; launch app as a different standard user;
  run uninstaller as standard user (UAC accept/cancel). Expected: installer/uninstaller require
  elevation; UAC cancel leaves nothing installed/changed; accepted install places binaries in
  Program Files and shared data in ProgramData with machine-wide task; shortcuts/launch work for
  standard users via UAC elevation; no per-user secret/state required for operation; uninstaller
  requires elevation and cancellation changes nothing; uninstall cleanup follows D11/D12; no
  partial installation on cancel. Ctx: `CTX-USER` + `CTX-INTERACTIVE`. Ev: `EV-PROC`, `EV-OUT`,
  `EV-FILES`, `EV-TASK`, `EV-ACL`, `EV-LOG`. Pass: exact elevation and machine-wide behavior;
  cancel side-effect-free; install usable by standard user; no per-user dependency; no
  unintended files/ACL. Risk: Med/High. Auth: Yes-VM. Inv: 9, 10, 12.
- **E13 — Watchdog task tampering, missing-task recomposition, and DACL enforcement.** Init:
  owner-provided VM; installed candidate; dummy fixture with valid tunnel/lease; task present.
  Action: standard user attempts modify/delete task (denied); elevated admin deletes task while
  tray app running and while no tray app; wait ≥60 s periodic verification or run connect/tray
  path; inspect recreation; replace task XML with malformed/wrong-path/duplicate action variant
  and observe VerifyInstalled/EnsureInstalled behavior; inspect task SDDL. Expected: standard user
  cannot alter/delete task; admin can; tray periodic verification (every 60 s, operation mutex
  3000 ms) verifies and re-registers task when missing/invalid (`PC-8204` warning on failure);
  connect ensures task before network; task DACL remains `D:(A;;GA;;;SY)(A;;GA;;;BA)` after
  re-registration; no duplicate tasks; wrong exe path triggers validation/rebuild from installed
  path; existing healthy tunnel preserved if re-registration fails. Ctx: `CTX-ADMIN` +
  `CTX-SYSTEM` + `CTX-INTERACTIVE`. Ev: `EV-TASK`, `EV-ACL`, `EV-LOG`, `EV-OUT`, `EV-FILES`,
  `EV-NET`. Pass: tampering denied for standard user; repair/recreation exact and secure; no
  duplicate task; no tunnel teardown from task re-registration; no unrelated network change.
  Risk: Med. Auth: Yes-VM. Inv: 1, 3, 4, 9, 10, 12.

### F. Real PIA Tunnel Testing (all require explicit owner authorization)

> All F tests use an owner-authorized real PIA environment (real account session, real PIA
> servers, real Windows client VM) with the owner present to log in if needed. **No credentials,
> passwords, tokens, or PIA session cookies may be created, modified, printed, stored as evidence,
> or added as GitHub secrets by these tests.** Tests must not alter account settings or perform
> destructive account operations. Each F test requires explicit owner authorization before
> running; none has been executed yet.
>
> **BLOCKING STATUS — ALL real-tunnel scenarios F01–F12, F13-A, F13-B, F14, and F15 remain
> BLOCKED unless separately and explicitly authorized by the owner.** Current implementation
> contradicts the approved invariant-13 design target (Section 2.9) — a source defect requiring a
> later, separately authorized implementation phase. Every F scenario is affected because its
> setup/steps exercise one or both unsafe paths: real connect verification
> (`ConnectionManager.ConnectCoreAsync` public-IP polling -> `CleanupAndOutcomeAsync` cleanup on
> probe timeout) and/or tray monitor probe failure (`TrayController.OnMonitorTickAsync` ->
> `TriggerAutoReconnectAsync` -> `RestoreInternetAfterFailedReconnectAsync` -> `DisconnectAsync`
> cleanup); F07, F08, and F15 directly exercise probe/reconnect/diagnostic behavior, and
> F01–F06, F09–F12, F13-A/F13-B, F14 include real connect or tray-monitor setup paths.
> Owner authorization must be explicit and specific to each test/batch; do not describe the
> current implementation as compliant with invariant 13. **F13-B has four mandatory gates**:
> (1) invariant-10 uninstaller defect fixed in a separately authorized implementation phase,
> (2) that fix independently verified, (3) invariant 13 design target independently verified,
> (4) owner gives explicit, specific authorization for F13-B itself (see F13-B). D12 remains the
> controlled dummy-VM test for current incomplete-cleanup behavior.

- **F01 — Real connect and disconnect baseline (CLI and tray), ownership and task.** Init:
  owner-authorized VM; candidate build installed; stored login present or owner logs in
  interactively; no active tunnel; baseline network/public-IP snapshot; owner approval recorded.
  Action: connect via tray and via CLI `connect` on separate runs; inspect state/lease/task/
  network/public IP; disconnect; repeat. Expected: tunnel service/adapter/routes/DNS/state saved;
  lease mode `OwnedActive` (tray) / `DetachedIntentional` `cli-connect` (CLI); watchdog task
  installed as SYSTEM; public IP changes to PIA exit while connected; disconnect restores
  baseline network and reports Fully, exit 0; no secrets in output/logs; unrelated adapters/
  routes/DNS unchanged except PIA-owned tunnel entries. Ctx: `CTX-PIA` + `CTX-INTERACTIVE` /
  `CTX-ADMIN`. Ev: `EV-SNAP`, `EV-NET`, `EV-LOG`, `EV-FILES`, `EV-OUT`, `EV-TASK`, `EV-PROC`.
  Pass: both paths cleanly connect/disconnect; exact ownership/task/network behavior; baseline
  restored; zero secrets; unrelated snapshot unchanged. Risk: High. Auth: Yes-PIA.
  Inv: 1, 5, 6, 7, 9, 12.
- **F02 — Intentional exit/detach preserves a healthy real tunnel.** Init: owner-authorized VM;
  real tunnel connected via tray; valid `OwnedActive` lease and state; watchdog task registered.
  Action: exit tray app, choose the detach option (`No` to disconnect prompt); verify tray process
  gone, tunnel remains up, public IP still PIA; wait through at least 3 scheduled watchdog ticks;
  inspect lease; then connect again via tray/CLI and disconnect normally. Expected:
  `MarkDetachedIntentional("user-exit", state)` succeeds (`PC-8236`) producing
  `DetachedIntentional` lease preserving existing connectionId/endpoint metadata; tunnel stays
  up; watchdog stays passive; no reconnect; no service/route/DNS change; when later user
  explicitly connects/disconnects behavior is normal; if operation mutex is held at exit the
  known race is exercised separately in F09/F10 (record observed outcome). Ctx: `CTX-PIA` +
  `CTX-INTERACTIVE`. Ev: `EV-SNAP`, `EV-NET`, `EV-FILES`, `EV-LOG`, `EV-PROC`, `EV-TIME`.
  Pass: healthy real tunnel preserved after intentional exit; lease detached intentional;
  watchdog makes no destructive changes; no reconnect; public IP path unchanged. Risk: High.
  Auth: Yes-PIA. Inv: 1, 2, 3, 4, 9, 12.
- **F03 — Application crash leaves a healthy real tunnel (watchdog adoption).** Init:
  owner-authorized VM; real tunnel connected (tray `OwnedActive`), healthy; owner approval for
  forced process kill. Action: force-kill `PiaConfig.exe` (`taskkill /IM PiaConfig.exe /F` or
  approved crash method); verify process gone and tunnel still up; allow ≥3 watchdog ticks
  (scheduled or manual); inspect lease/logs/network/public IP; then reconnect or disconnect
  normally at end. Expected: watchdog tick 1 adopts `DetachedObserved` reason `owner-lost`
  (`PC-8210`) preserving connectionId/endpoint; real tunnel remains up with same public IP and
  network snapshot across all ticks; no reconnect, no service restart, no route/DNS modification;
  task remains; later explicit disconnect cleans fully. Ctx: `CTX-PIA`. Ev: `EV-SNAP`, `EV-NET`,
  `EV-FILES`, `EV-LOG`, `EV-OUT`, `EV-PROC`, `EV-TIME`. Pass: tunnel not destroyed merely by
  crash; exact adoption; no reconnect; unaffected public IP/network; cleanup later works.
  Risk: High. Auth: Yes-PIA. Inv: 1, 2, 3, 4, 9, 12.
- **F04 — Window close versus Exit prompt (Yes/Cancel/No).** Init: owner-authorized VM; real
  tunnel connected via tray; app window open/tray active. Action: close main window (X) and verify
  tray/minimize behavior; trigger Exit; test Cancel (stays open/connected), Yes (disconnect and
  exit clean), separately No (detach and exit preserves tunnel). Expected: X does not silently
  tear down or exit unexpectedly (per source behavior recorded); Exit prompt appears only when
  `NeedsDisconnectPrompt` true; Cancel makes no changes; Yes stops heartbeat, runs disconnect,
  stays open on failure, shuts down only on success with network restored; No runs detach path
  with healthy tunnel preserved and lease detached; no secret in UI/evidence. Ctx: `CTX-PIA` +
  `CTX-INTERACTIVE`. Ev: `EV-SNAP`, `EV-NET`, `EV-FILES`, `EV-LOG`, `EV-PROC`, `EV-OUT`.
  Pass: each response matches exact source semantics; no unintended tunnel loss; Cancel
  side-effect-free; cleanup/recovery files consistent. Risk: High. Auth: Yes-PIA.
  Inv: 1, 2, 3, 9, 10, 12.
- **F05 — Hung or unresponsive application owner with a real tunnel.** Init: owner-authorized VM;
  real tunnel connected via tray with heartbeat; valid `OwnedActive` lease; ability to suspend the
  owner process (approved test procedure, e.g., Sysinternals/approved script or UI hang) without
  killing it; healthy tunnel baseline. Action: suspend/hang owner process; advance past heartbeat
  thresholds (process heartbeat stale >45 s, monitor stale >120 s) using controlled timestamps or
  real wait (budgeted); run watchdog ticks; observe owner state, lease, tunnel; separately create
  unhealthy variant while owner suspended; resume process; observe reclamation. Expected:
  owner process alive but heartbeats stale is classified `Unresponsive` after >120 s (not stale
  at exactly 120 s); healthy tunnel adopts `DetachedObserved` reason `owner-unresponsive`
  (`PC-8211`), preserves tunnel; unhealthy suspended owner triggers two-check cleanup;
  after resume, monitor heartbeat/is-owner-alive behavior reclaims ownership via
  `EnsureLeaseHeartbeat` without tunnel teardown or duplicate connection; no reconnect by
  watchdog. Ctx: `CTX-PIA` + `CTX-SYSTEM` + `CTX-INTERACTIVE`. Ev: `EV-FILES`, `EV-LOG`,
  `EV-NET`, `EV-SNAP`, `EV-PROC`, `EV-TIME`. Pass: exact health/owner thresholds; healthy real
  tunnel preserved during hang; no watchdog reconnect; recovery after resume clean. Risk: High.
  Auth: Yes-PIA. Inv: 1, 2, 3, 4, 9, 12.
- **F06 — Crashed app with an unhealthy real tunnel cleans after two checks.** Init:
  owner-authorized VM; real tunnel connected; crash/kill app leaving no live owner; then induce
  real unhealthy condition (owner-approved: stop `PIAConfigTunnel` service or disable tunnel
  adapter) without manual disconnect; capture pre-snapshot. Action: run watchdog tick 1 (verify
  no teardown), tick 2 (verify cleanup), tick 3; inspect network, logs, files, unrelated
  routes/DNS; reconnect via app to confirm PIA works after. Expected: tick 1 increments counter
  only; tick 2 performs cleanup (`PC-8214` full or `PC-8215` retryable incomplete), removes only
  proven PIA service/adapter/tunnel routes/DNS/session/state/lease/task; unrelated physical
  network/default route/other adapters unchanged; no reconnect by watchdog; connectivity restored
  to normal internet; subsequent real connect succeeds. Ctx: `CTX-PIA`. Ev: `EV-SNAP`, `EV-NET`,
  `EV-FILES`, `EV-LOG`, `EV-OUT`, `EV-TIME`. Pass: two-check cleanup exact; no unrelated network
  damage; internet reachable; reconnect works; recovery files retained only if incomplete.
  Risk: High. Auth: Yes-PIA. Inv: 1, 3, 4, 5, 6, 7, 8, 9, 10, 12.
- **F07 — Temporary internet outage or public-IP probe failure with detached healthy real
  tunnel.** Init: owner-authorized VM; real tunnel connected then intentionally detached healthy
  (CLI `cli-connect` lease or tray detach); owner-approved network interruption/probe failure
  while structural tunnel health remains healthy; owner approval. Action (only if separately and
  explicitly authorized by owner; current source contradicts approved target): induce public-IP
  probe failure/outage and observe watchdog (structural only) and tray monitor (if active)
  separately; inspect cleanup logs/state/lease/network. Expected: watchdog health is structural
  only and never uses public IP; detached healthy tunnel remains untouched with no watchdog
  cleanup/reconnect. **Do not conflate watchdog with tray monitoring: current tray monitor can
  treat two public-IP probe failures as unhealthy and trigger auto-reconnect; if reconnect fails,
  `RestoreInternetAfterFailedReconnectAsync` calls `DisconnectAsync` cleanup (Section 2.9,
  invariant 13). Current implementation is not compliant (recorded defect); this scenario
  remains BLOCKED unless separately and explicitly authorized by owner.** Under the approved
  target, public-IP probe failure must not trigger cleanup directly or via reconnect-failure
  chain; tunnel remains healthy, no route/DNS loss/service restart from probe failure; no
  secrets captured. Ctx: `CTX-PIA` + `CTX-SYSTEM` + `CTX-INTERACTIVE` (tray variant). Ev:
  `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`, `EV-TIME`. Pass (evaluated against approved
  invariant-13 target; record defect if current source violates): watchdog structural behavior
  exact; probe/internet outage causes zero cleanup via connect/monitor/reconnect-failure paths;
  detached tunnel preserved; no watchdog reconnect; unrelated network unchanged. Risk: High.
  Auth: Yes-PIA; Status: BLOCKED unless separately and explicitly authorized by owner. Inv: 1, 3,
  4, 8, 9, 12, 13.
- **F08 — Sudden PIA service/adapter stop while the owner process is alive.** Init:
  owner-authorized VM; real tunnel connected via tray with live owner heartbeat/monitor; owner
  approves stopping `PIAConfigTunnel` service or adapter; pre-snapshot. Action (only if separately
  and explicitly authorized by owner; current source contradicts approved target): stop service or
  disable adapter while tray app remains running (owner alive); observe watchdog ticks and tray
  monitor behavior separately; inspect which component reconnects/cleans up. Expected: watchdog
  sees owner `Alive` and stays passive regardless of unhealthy health (no cleanup from watchdog);
  **tray monitor probe failures can trigger owner auto-reconnect; current source, if auto-reconnect
  fails, runs `DisconnectAsync` cleanup and stops monitor via
  `RestoreInternetAfterFailedReconnectAsync`. Do not conflate that owner/tray public-IP path with
  watchdog behavior, and do not describe it as compliant with invariant 13: a public-IP probe
  failure must not trigger cleanup directly or through a reconnect-failure chain. Current
  implementation is not compliant (recorded defect); this scenario remains BLOCKED unless
  separately and explicitly authorized by owner.** Record owner auto-reconnect behavior (up to 3
  candidates, excluding previous server IP then same server fallback) as owner behavior only;
  under the approved target probe-only failure must not cause cleanup; watchdog never reconnects;
  no duplicate cleanup/routes; unrelated snapshot unchanged. Ctx: `CTX-PIA` + `CTX-INTERACTIVE`.
  Ev: `EV-LOG`, `EV-NET`, `EV-SNAP`, `EV-FILES`, `EV-OUT`, `EV-TIME`, `EV-TASK`. Pass (evaluated
  against approved invariant-13 target; record defect if current source violates): watchdog
  passive while owner alive; owner reconnect/cleanup semantics exact; probe-failure-only cleanup
  absent; no watchdog reconnect; final network clean/connected or as expected; unrelated
  unchanged. Risk: High. Auth: Yes-PIA; Status: BLOCKED unless separately and explicitly
  authorized by owner. Inv: 1, 3, 4, 5, 8, 9, 10, 12, 13.
- **F09 — Real connect concurrent with a scheduled/manual watchdog tick.** Init:
  owner-authorized VM; candidate installed; watchdog task scheduled every minute; no active
  tunnel; owner approval; optional controlled timing to trigger watchdog near connect start.
  Action: start real connect (tray/CLI) and trigger watchdog concurrently at multiple points:
  before lease save, after lease save before task ensure, after route apply, during public-IP
  polling; also attempt simultaneous connects. Expected: operation mutex serializes; watchdog
  skips (`PC-8201`, exit 0) or waits ≤2000 ms; connect holds mutex up to 30 s; second connect
  receives `PC-4061`/in-process gate; no duplicate routes/service/lease; no watchdog cleanup of
  a `Connecting` lease owned by alive process; if task ensure fails connect aborts before
  endpoint route/service; final state/lease/task consistent; connect succeeds or fails cleanly
  with no residue. Ctx: `CTX-PIA` + `CTX-ADMIN`. Ev: `EV-LOG`, `EV-FILES`, `EV-NET`, `EV-SNAP`,
  `EV-OUT`, `EV-TASK`, `EV-TIME`. Pass: no conflicting operations or duplicate resources;
  exact skip/busy codes; successful connect with correct ownership; unrelated network unchanged.
  Risk: High. Auth: Yes-PIA. Inv: 1, 3, 4, 5, 9, 10, 11, 12.
- **F10 — Real disconnect concurrent with watchdog ticks.** Init: owner-authorized VM; real
  tunnel active with valid state/lease/task; owner approval. Action: start real `disconnect` and
  trigger watchdog concurrently (manual and scheduled) during phases; also run disconnect while
  watchdog owns operation mutex (injected slow cleanup tick if controllable); inspect outcomes.
  Expected: serialized; no double cleanup or double delete; disconnect returns 0/Fully true or
  retains recovery files with `PC-4020` exit 1; watchdog skipped with `PC-8201` or runs before/
  after coherently; after complete cleanup task removed/idle behavior consistent; no orphan
  state/lease/session/routes/DNS/service; unrelated network unchanged. Ctx: `CTX-PIA` +
  `CTX-ADMIN`. Ev: `EV-LOG`, `EV-OUT`, `EV-FILES`, `EV-NET`, `EV-SNAP`, `EV-TASK`, `EV-TIME`.
  Pass: exact serialization; no corruption/duplicate destructive action; clean end state;
  unrelated network unchanged. Risk: High. Auth: Yes-PIA. Inv: 1, 4, 5, 8, 9, 10, 11, 12.
- **F11 — Stale, invalid, or corrupted lease/state with an active real tunnel.** Init:
  owner-authorized VM; real tunnel connected and healthy; variants (each on clean snapshot):
  overwrite/delete `tunnel-lease.json` with invalid JSON; delete lease; corrupt `state.json`
  while tunnel active; both invalid. Action: run watchdog tick and tray startup recovery;
  inspect quarantine files, new lease, network, public IP; then explicit disconnect. Expected:
  invalid lease quarantined with exact bytes/`PC-8202`; healthy tunnel preserved and adopted
  (`DetachedObserved` `startup-adopt` new GUID, endpoint metadata from valid state when
  available); missing lease adopts without teardown; invalid state preserved/quarantined when
  active tunnel evidence and watchdog does not clean network without valid decision; invalid
  state + invalid lease quarantine preserve active tunnel; no route/DNS/service change; no
  reconnect; later disconnect uses conservative verified rules and restores network; original
  corrupt bytes preserved; unrelated network untouched. Ctx: `CTX-PIA`. Ev: `EV-FILES`,
  `EV-ACL`, `EV-LOG`, `EV-NET`, `EV-SNAP`, `EV-OUT`. Pass: healthy real tunnel never destroyed
  by corrupted/missing metadata; quarantine exact; safe conservative cleanup later; zero
  unrelated changes. Risk: High. Auth: Yes-PIA. Inv: 1, 4, 5, 6, 7, 8, 9, 10, 12.
- **F12 — Kill during cleanup or reconnect retry (crash recovery on real tunnel).** Init:
  owner-authorized VM; real tunnel connected or leftover from a faulted run; owner approval for
  killing processes mid-operation; scripted fault points. Action: force-kill app/watchdog during
  disconnect cleanup after service stop, after adapter delete, before/after lease delete, and
  during auto-reconnect attempt; restart app/watchdog; observe recovery/retry; inspect network
  and unrelated snapshot. Expected: retained state/lease/watchdog-state/task drive safe retry;
  no route/DNS guessing; cleanup either completes on next tick/startup or preserves tunnel as
  healthy according to state; no orphan adapter/service; no unrelated network change; final
  internet/tunnel state correct; reconnect after recovery works. Ctx: `CTX-PIA` +
  `CTX-INTERACTIVE`. Ev: `EV-SNAP`, `EV-NET`, `EV-FILES`, `EV-LOG`, `EV-PROC`, `EV-OUT`,
  `EV-TIME`. Pass: every interruption recovers to clean consistent state or preserved healthy
  tunnel; no unsafe cleanup/guessing; no unrelated changes; recovery path idempotent. Risk:
  High. Auth: Yes-PIA. Inv: 1, 5, 6, 7, 8, 9, 10, 11, 12.
- **F13-A — Real-tunnel uninstall with successful cleanup.** Init: owner-authorized VM;
  candidate build installed; real tunnel active and healthy; cleanup path expected to complete
  successfully (no induced cleanup failure); pre-snapshot of unrelated network; owner approval.
  Action: run uninstaller in interactive, silent keep-data, and silent delete-data modes while
  the real tunnel is active; inspect `StopTunnelAndApp`, disconnect exit code, fallback
  service/adapter removal, `TunnelIncomplete`, watchdog task removal, and data retention; verify
  network restored and internet reachable. Expected: uninstaller kills app, calls `disconnect`
  with successful exit/fully clean result, removes session/temp files and fallback service/adapter
  if needed, `TunnelIncomplete` false, watchdog task removal verified, data dir removed only when
  DeleteUserData selected; real tunnel service/adapter/routes/DNS gone; unrelated network
  byte-identical; internet/public IP restored; no secrets in logs/evidence; no orphan resources.
  Ctx: `CTX-PIA` + `CTX-ADMIN` + `CTX-INTERACTIVE`. Ev: `EV-SNAP`, `EV-NET`, `EV-LOG`,
  `EV-FILES`, `EV-OUT`, `EV-TASK`, `EV-PROC`, `EV-TIME`. Pass: successful-cleanup uninstall leaves
  no PIA resources, restores network, honors data policy, removes watchdog task, and preserves
  unrelated network; no secrets; all modes pass. Risk: High. Auth: Yes-PIA. Inv: 1, 5, 6, 7, 9,
  10, 12.
- **F13-B — Real-tunnel uninstall with incomplete cleanup.** **Status: BLOCKED — NOT AUTHORIZED
  FOR EXECUTION until all four mandatory gates are satisfied: (1) the invariant-10 uninstaller
  defect is fixed in a separately authorized implementation phase, (2) that fix is independently
  verified, (3) the approved invariant-13 design target implementation is independently verified,
  and (4) the owner gives explicit, specific authorization for F13-B itself. Do not authorize or
  recommend testing the known incomplete-cleanup path against a real PIA tunnel while the current
  uninstaller behavior remains unresolved. No owner waiver, undocumented exception, or assumption
  may bypass these gates.** Init (for when unblocked):
  owner-authorized VM; candidate build after the approved fix and independent verification; real
  tunnel active; an owner-approved way to make cleanup incomplete (e.g., disconnect returns
  nonzero or service/adapter remains after fallback); pre-snapshot of unrelated network; explicit
  owner authorization for this specific scenario. Action (planned after unblock): arrange
  incomplete cleanup, run interactive, silent keep-data, and silent delete-data uninstallers,
  and inspect warning UI/log, watchdog task presence, data dir/state/lease retention, residual
  resources, and recovery capability. Expected (only after the fix is implemented and
  independently verified): under invariant 10 (hard constraint, not waivable), on incomplete
  cleanup the uninstaller must not remove the watchdog task or required state/lease recovery
  metadata while PIA service/adapter/routes/DNS remain; warning is surfaced and residual
  resources are reported/recoverable; unrelated network remains unchanged; no secrets exposed.
  Current-source known behavior (why this test is blocked): the uninstaller sets
  `TunnelIncomplete`, warns, and still runs `RemoveWatchdogTask` and `DeleteUserData`, risking
  removal of required recovery mechanisms (invariant 10). Ctx: `CTX-PIA` + `CTX-ADMIN` +
  `CTX-INTERACTIVE`. Ev: `EV-SNAP`, `EV-NET`, `EV-LOG`, `EV-FILES`, `EV-OUT`, `EV-TASK`,
  `EV-PROC`, `EV-TIME`. Pass: evidence after fix+independent verification demonstrates recovery
  mechanisms are retained; removal while resources remain is an invariant-10 FAIL/STOP, not
  waived or reclassified as acceptable; residual resources are recoverable; unrelated network is
  unchanged; any attempt before the fix/verification/owner authorization is treated as not
  authorized/invalid. Risk: High. Auth: Yes-PIA; Status: BLOCKED until all four gates
  (invariant-10 fix in separately authorized phase, fix independently verified, invariant-13
  approval-target implementation independently verified, explicit specific owner authorization
  for F13-B) are satisfied. Inv: 1, 5, 9, 10, 12, 13.
- **F14 — Reboot, logoff, and leftover recovery with a real tunnel.** Init: owner-authorized
  VM; real tunnel connected (or intentionally left as leftovers via controlled fault); owner
  approval; pre-snapshot; PIA service/tunnel status recorded. Action: reboot the VM while tunnel
  active; at boot/login inspect network, files, logs, task, tray startup recovery; also test
  logoff/logon and a leftover run with state/lease but no active tunnel; then explicit
  connect/disconnect. Expected: startup recovery preserves active tunnel evidence if present
  (`PC-8145`) and quarantines only invalid metadata; if leftovers, conservative cleanup removes
  only proven PIA resources (`PC-8140`..`PC-8143`); watchdog task runs after reboot
  (`StartWhenAvailable`), no reconnect, two-check policy; unrelated network after boot
  unchanged from valid configuration snapshot; no orphan routes/DNS that break internet; if
  Windows/PIA brings tunnel up, records show actual state and recovery does not destroy it;
  reconnect/disconnect works afterwards; no secrets in logs/evidence. Ctx: `CTX-PIA` +
  `CTX-ADMIN` + `CTX-SYSTEM` + `CTX-INTERACTIVE`. Ev: `EV-SNAP`, `EV-NET`, `EV-LOG`,
  `EV-FILES`, `EV-OUT`, `EV-TASK`, `EV-PROC`, `EV-TIME`. Pass: safe, exact recovery across
  reboot/logoff; no unrelated route/DNS damage; no watchdog reconnect; internet functional;
  post-recovery connect/disconnect succeeds. Risk: High. Auth: Yes-PIA. Inv: 1, 2, 3, 4, 5, 8,
  9, 10, 12.
- **F15 — Real tunnel diagnostics, public-IP probe behavior, IPv6/DNS warnings, and
  non-destructive reporting.** Init: owner-authorized VM; real tunnel active/healthy; IPv6
  default route present variant and absent variant; DNS configuration recorded; owner approval.
  Action (only if separately and explicitly authorized by owner; current source contradicts
  approved target): run `status`, `diagnose`, disconnect; review logs/diagnostics for IPv6
  warning `PC-3101`, DNS leak warning `PC-3102`, public IP matching baseline diagnostic, IPv6
  default routes snapshot; verify no configuration mutation from read-only commands; compare
  against B13-A/B13-B/B13-C and approved invariant-13 target.
  Expected: `diagnose` reports version/exe/hashes/service/adapter/state/routes/DNS/IP
  interfaces/IPv6 defaults/other VPN adapters/public IP/recent errors without secrets; `status`
  returns 0 healthy connected, 2 otherwise; IPv6 default route triggers warning only (no
  leak-protection feature exists); DNS warning appears when applicable; read-only `status`/
  `diagnose` public-IP probes are diagnostic-only and do not themselves trigger cleanup; public-IP
  change is diagnostic only and never makes disconnect incomplete; disconnect restores baseline
  and reports diagnostic public-IP mismatch without failing `Fully`; read-only commands make no
  persistent changes. **Do not conflate these read-only diagnostic probes with the unsafe
  connect-verification and tray monitor/reconnect-failure cleanup paths in `ConnectionManager`
  and `TrayController` (Section 2.9); current implementation as a whole is not compliant with
  invariant 13 (recorded defect), and this real-tunnel scenario remains BLOCKED unless separately
  and explicitly authorized by owner. Under the approved target, no public-IP probe failure
  anywhere may trigger cleanup.** Ctx: `CTX-PIA` + `CTX-ADMIN`. Ev: `EV-OUT`, `EV-LOG`, `EV-NET`,
  `EV-SNAP`, `EV-FILES`. Pass (evaluated against approved invariant-13 target; record defect if
  current source violates): diagnostics accurate, complete, secret-free; warnings exact; zero
  mutation from read-only commands; disconnect success classification correct; no
  public-IP-probe-triggered cleanup; unrelated network unchanged. Risk: Med/High. Auth:
  Yes-PIA; Status: BLOCKED unless separately and explicitly authorized by owner. Inv: 1, 5, 6, 7,
  9, 12, 13.


## 5. Expected result for every test scenario

The **Expected** and **Pass** fields on each row in Section 4 are the binding expected result and
pass/fail criteria for that scenario. There are 94 scenario rows — the previous 92-row count is
corrected to 94 because B13 was split into three independently evaluated subtests (B13-A, B13-B,
B13-C), adding two unique scenario IDs. Composition: original 88 + A18/A19 + B13-A/B13-B/B13-C
(replacing single B13; net +2) + F13 split into F13-A/F13-B (net +1) = 94. All 94 are
**PLANNED / NOT RUN**; none is marked PASS. This section repeats the primary expected outcome per
test ID as a quick reference and to make omissions detectable; it does not override Section 4.
**All F01–F15 real-tunnel scenarios remain BLOCKED unless separately and explicitly authorized
by the owner; F13-B is BLOCKED until all four mandatory gates are satisfied.**

| Test | Primary expected result | Test | Primary expected result |
|---|---|---|---|
| A01 | Clean startup stays alive, no files/network changes | A02 | State/lease mode transitions exact; lease-save failure aborts before task/service/route |
| A03 | Heartbeats advance at 10 s/5 s cadence; lease valid | A04 | Window close hides; only explicit Exit exits; no stray files |
| A05 | `MarkDetachedIntentional` preserves connectionId/endpoint; contention fails closed | A06 | Crash + healthy tunnel adopts `DetachedObserved`, no teardown |
| A07 | Crash + unhealthy tunnel cleans only on second tick | A08 | Unresponsive owner classified >120 s; adopt/cleanup per health |
| A09 | Exact 45 s/120 s strict boundaries; healthy tunnel preserved | A10 | PID reuse rejected by >2 s start-time mismatch |
| A11 | Session mismatch (including Session 0) rejected; matching accepted | A12 | Lease validation exact; quarantine atomic, capped, bytes preserved |
| A13 | All lease ops fail closed under mutex contention with no file change | A14 | Concurrent heartbeat/lease ops never corrupt/resurrect files |
| A15 | Startup recovery decision matrix exact; no tunnel loss on invalid JSON | A16 | New instance reclaims ownership preserving connectionId |
| A17 | CLI busy `PC-4061` ~30 s; watchdog skip `PC-8201` ~2 s exit 0 | B01 | Healthy structural matrix exact; detached/owned decisions correct |
| A18 | Tray Exit under op-mutex timeout: no detach mark without lock (current source unchecked; not claimed PASS) | A19 | Tray UI responsiveness meets owner-approved threshold; operation-only (1500 ms), lease-only (3000 ms), and controlled sequential contention distinct; no deadlock/network change |
| B02 | Service missing/stopped reasons exact; two-check policy | B03 | Adapter missing/down reasons exact; no stale-ifIndex deletion |
| B04 | Route missing/wrong-interface reasons exact; unrelated routes intact | B05 | `dns-missing` detected; no DNS guessing/rewriting |
| B06 | Capture failure => `SkipDestructive`, no network mutation | B07 | Single transient unhealthy tick never cleans; second consecutive does |
| B08 | Full lease x owner x health decision matrix exact | B09 | Watchdog-only no public-IP dependency; explicitly not global invariant 13 proof |
| B10 | Exact adapter identity/current ifIndex; unrelated adapters/DNS/routes intact | B11 | Repair resets counter; persistent unhealthy cleans; capture failure skips destructive |
| B12 | Counter keys orphan vs connectionId exact; idle removal only when empty | C01 | Healthy tick passive, exit 0, no mutation, no reconnect |
| B13-A | BLOCKED — Dedicated Connect Verification Harness Required; target: probe-only failure after real Connect structural setup causes no cleanup/destructive failure, lease/ownership/heartbeat preserved, Connected — IP Unverified | | |
| B13-B | BLOCKED — Controlled Tray Monitor Fixture Required; target: probe-only failure diagnostic, no auto-reconnect/cleanup/heartbeat loss | | |
| B13-C | BLOCKED — Independent Failure Injection and Observation Required; target: probe failure alone cannot initiate reconnect/cleanup chain | | |
| C02 | Crash healthy real/fixture tunnel adopted once; tunnel untouched | C03 | Crash unhealthy cleanup on tick 2; no reconnect |
| C04 | Intentional detach preserved regardless of stale heartbeat | C05 | Invalid lease quarantined/adopted; quarantine failure blocks safely |
| C06 | Missing/stale lease: orphan adoption/cleanup exact | C07 | Watchdog skips during connect; no interference/duplicate resources |
| C08 | Watchdog skips during disconnect; no double cleanup/lost metadata | C09 | Concurrent ticks at most one active; losers `PC-8200` exit 0 |
| C10 | Operation mutex timeout/early release exact; no mutation on skip | C11 | Abandoned mutex acquired; errors fail closed with exact codes |
| C12 | Capture failure skips destructive; faults contained; retry recovers | C13 | Task XML/SDDL/timing exact; repeated ticks idempotent, no reconnect |
| C14 | Restart/logon recovery variants exact; healthy tunnel preserved | D01 | Complete proven cleanup, exit 0, unrelated snapshot zero diff |
| D02 | Partial cleanup bounded waits, exit 1, files retained, retry succeeds | D03 | Route/DNS verification semantics exact; no guessing; unrelated DNS intact |
| D04 | Capture failure prevents destructive cleanup; retry succeeds | D05 | Endpoint route removed only via exact verified tuple |
| D06 | Conservative cleanup for missing/incomplete state; no guessing | D07 | No endpoint route deleted without valid ownership metadata |
| D08 | Lease-delete failure retains recovery metadata; state gone while lease/task remain = invariant-10 FAIL/STOP, no waiver | D09 | `leaseUnresolved` retains lease/task/state; premature loss = FAIL/STOP, no waiver |
| D10 | Task removal failure warns and retries; network cleanup unaffected | D11 | Uninstaller active tunnel clean, data policy exact, unrelated unchanged |
| D12 | Dummy-VM uninstaller incomplete cleanup documents current behavior; removal while resources remain = FAIL/STOP, F13-B blocked | D13 | Actual installer lifecycle (no task re-registration; task removed regardless of incomplete; post-install skipifsilent); invariant-10 failure = FAIL/STOP |
| D14 | Corrupted state/lease branches exact; bytes/ACL preserved; no tunnel loss | D15 | Lease mutex contention fail-closed across all ops; retry works |
| D16 | Kill-mid-cleanup at every point recovers idempotently | D17 | Full unrelated network snapshot zero diff across cleanup paths |
| E01 | Standard user launch triggers UAC; cancel side-effect-free | E02 | Non-elevated CLI fails closed (`PC-1005` or `PC-4060`), no mutation; read-only safe |
| E03 | Data/log/credential/session/quarantine ACLs exact; standard user denied | E04 | SYSTEM watchdog identity/session/XML/SDDL exact; no secrets |
| E05 | Standard user cannot modify task/exe/data; admin can | E06 | Complete admin/standard elevated/non-elevated/SYSTEM behavior matrix |
| E07 | Permission faults fail closed with no orphan network state; retry works | E08 | Task Scheduler unavailable: `PC-8204` abort before network; warnings exact |
| E09 | Multi-user sessions isolated; logoff owner-loss correct; tunnel preserved | E10 | SYSTEM watchdog ticks with no interactive user; no UI hang |
| E11 | Credential/session ACL exact; zero secret exposure in logs/evidence | E12 | Installer/uninstaller elevation exact; machine-wide; cancel side-effect-free |
| E13 | Task tampering denied to standard user; missing/invalid task repaired securely | F01 | Real connect/disconnect clean both paths; baseline restored; no secrets |
| F02 | Real intentional exit/detach preserves tunnel; watchdog passive | F03 | Real app crash with healthy tunnel adopted; tunnel/public IP preserved |
| F04 | Close vs Exit Yes/Cancel/No semantics exact; no unintended tunnel loss | F05 | Real unresponsive owner (process/monitor thresholds) adopts/cleans safely |
| F06 | Real crash + unhealthy tunnel cleans on tick 2; internet/reconnect works | F07 | BLOCKED; watchdog structural-only vs tray probe/reconnect cleanup chain kept distinct |
| F08 | BLOCKED; owner alive watchdog passive vs tray probe-failure/reconnect cleanup chain must not conflate | F09 | BLOCKED; real connect serializes with watchdog; connect probe-timeout cleanup path must not violate invariant 13 |
| F10 | BLOCKED; real disconnect serializes with watchdog; no double cleanup | F11 | BLOCKED; stale/invalid lease/state preserved without public-IP cleanup coupling |
| F12 | BLOCKED unless separately and explicitly authorized; real kill mid-cleanup/reconnect recovery, no public-IP probe cleanup | F13-A | BLOCKED unless separately and explicitly authorized; real uninstaller successful cleanup |
| F13-B | BLOCKED until all four gates satisfied (inv-10 fix in separately authorized phase, fix independently verified, inv-13 approval-target implementation independently verified, explicit specific owner authorization) | F14 | BLOCKED unless separately and explicitly authorized; reboot/logoff recovery, internet functional |
| F15 | BLOCKED unless separately and explicitly authorized; read-only diagnostics vs unsafe connect/tray probe paths not conflated | | |

**All F01–F15 real-tunnel scenarios remain BLOCKED unless separately and explicitly authorized
by the owner; F13-B is BLOCKED until all four mandatory gates are satisfied.**

## 6. Required privileges and execution context

- `CTX-ADMIN`: elevated administrator token on an isolated Windows test VM or disposable runner;
  required for `connect`, `disconnect`, service/adapter/route/DNS/ACL changes, task
  install/remove, and most fixture operations. `diagnose` reports `isAdmin: true`.
- `CTX-SYSTEM`: non-interactive LocalSystem (`S-1-5-18`) context, session 0, as used by the
  `PIAConfigTunnelWatchdog` scheduled task. Required to validate task identity, no-UI execution,
  SYSTEM file access, and real scheduled-tick behavior. Tests must capture the actual token/session.
- `CTX-USER`: local non-admin standard user session. Required for UAC prompts, non-elevated CLI
  gates (`PC-1005`/mutex DACL behavior), ACL denial checks, and multi-user isolation. An
  administrator account running non-elevated is not equivalent and must not be labelled `CTX-USER`.
- `CTX-INTERACTIVE`: interactive desktop session with visible UI, UAC dialog, tray, and prompt
  dialogs; required wherever a user must click Yes/Cancel/No, approve UAC, or observe tray/window
  behavior.
- `CTX-PIA`: owner-authorized real PIA environment (real Windows client VM, real account session,
  real PIA servers/network) with the owner present/available for authorized login. No credentials
  may be requested, created, modified, printed, or added to secrets by the test process.
- The executable manifest is `requireAdministrator`. Therefore launching `PiaConfig.exe` directly,
  including CLI commands, triggers UAC (or requires an elevated parent). The unelevated
  `IsAdministrator() == false` path (E02) must be reached deliberately through the primary
  approved non-elevated invocation, `dotnet PiaConfig.dll` with the installed runtime; do not
  disable UAC on the primary client VM. The exact launch method must be recorded as part of
  evidence. If a supported non-elevated invocation cannot be established, mark E02 and the
  non-elevated cells of E06/E07 BLOCKED and document the limitation rather than assuming PC-1005
  was exercised.
- The model/decision tests (A06, A08–A12, A15 portions, B01–B12 decision portions; B13-A,
  B13-B, B13-C require dedicated harness/fixture and are BLOCKED pending those capabilities)
  require no privileged network mutation and may run in `CTX-ADMIN` in a disposable process;
  fixture integration portions require the contexts stated per row.
- Admin/CI success must not be treated as evidence of standard-user or SYSTEM behavior; E06 exists
  specifically to compare execution contexts.

## 7. Test prerequisites and environmental dependencies

- **Approved source and build:** execution must use a recorded commit (currently branch
  `dev/desktop-app`, HEAD `742a645`, version `0.7.0`) and a recorded artifact hash of the built
  candidate (including `tunnel.dll`, `wintun.dll`, `ca.rsa.4096.crt` and installer `Setup.exe`
  where relevant). No production changes are part of Phase 0.2C design; any later test-only
  implementation, fixture, or hook needs separate approval.
- **Operating systems:** Windows 10 or Windows 11 x64 **client** VM(s) with snapshots for
  UAC/standard-user/standard-tray/SYSTEM Task Scheduler/reboot tests. GitHub `windows-latest`
  (Windows Server 2025 Datacenter 10.0.26100) is acceptable only for offline/unit and limited
  non-interactive checks; it cannot substitute for client UAC/desktop/standard-user evidence.
- **Accounts and security settings:** at least one administrator account, one local standard
  user not in Administrators, default UAC enabled, Task Scheduler service available, PowerShell
  5.1, `sc.exe`, `schtasks.exe`, `route.exe`, `netsh.exe`, `icacls.exe`; ability to log off/reboot
  and restore snapshots; ability to create/delete a disposable test user if approved. The
  primary non-elevated standard-user invocation is the approved `dotnet PiaConfig.dll` method
  with an installed .NET runtime; keep UAC enabled on the primary client VM and do not disable UAC
  as a workaround. If that supported invocation cannot be established, mark E02 and dependent
  non-elevated cells (E06/E07) BLOCKED and document the limitation.
- **UI responsiveness measurement (A19):** an approved tool/script to measure dispatcher and
  input-to-response latency and window responsiveness, plus an owner-approved numeric acceptance
  threshold recorded before A19 execution (the numbers in A19 are proposed, not an existing
  source requirement). If threshold or measurement method is not approved, A19 is BLOCKED/
  INCONCLUSIVE.
- **Real PIA uninstaller blocking (F13-B):** F13-B is BLOCKED until all four gates are satisfied:
  (1) invariant-10 uninstaller defect fixed in a separately authorized implementation phase,
  (2) that fix independently verified, (3) approved invariant-13 design target implementation
  independently verified, (4) owner explicit specific authorization for F13-B. All F real-tunnel
  tests remain BLOCKED unless separately and explicitly authorized; D12 remains the controlled
  dummy-VM test documenting current incomplete-cleanup behavior.
- **B13 dedicated harness/fixture prerequisite:** B13-A requires a Dedicated Connect Verification
  Harness, B13-B requires a Controlled Tray Monitor Fixture, and B13-C requires Independent
  Failure Injection and Observation; none is currently documented as existing in the repository/
  approved environment, so all three subtests are BLOCKED. No harness or test hook is implemented
  in this phase.
- **Dummy fixture (no PIA credentials):** for A–E, a deterministic isolated fixture is needed:
  a dummy `PIAConfigTunnel` service (startable/stoppable/removable, including a hung variant), a
  network adapter named exactly `PIAConfigTunnel` (hidden-capable, Up/Down/removable), controlled
  routes `0.0.0.0/1` and `128.0.0.0/1` plus endpoint `/32` tuple, controlled DNS entry for its
  ifIndex, `state.json`/`tunnel-lease.json`/`watchdog-state.json`/`session.conf` fixtures
  conforming to current schema, and a pre-snapshot of unrelated network state. A real
  wintun/adapter or service fixture requires approved test-only tooling/scripts and admin/device
  access; if not approved, affected tests are limited to decision/unit level and must say so.
- **Fault injection:** only two test hooks exist in source (`PIACONFIG_TEST_TASK_ENSURE=1` and
  `PIACONFIG_TEST_ENDPOINT_OVERRIDE`). Deterministic capture failure, public-IP probe failure/
  endpoint blackhole for B13-A/B13-B/B13-C, lease delete/quarantine failure, task removal failure, service/adapter
  stop timeout, UI hang, and kill-at-phase tests require approved external test-only mechanisms on
  the VM (controlled PowerShell/command shim, named-mutex helper, ACL/permission faults, service
  configuration, public-IP endpoint/DNS blocking, process suspend/kill, firewall isolation) or
  approved test-only hooks added in a later implementation phase. Design does not assume hooks
  that do not yet exist, and no production hook may be added without approval.
- **Real PIA environment:** owner-authorized Windows client VM with internet access, PIA account
  session already signed in or owner logging in interactively, PIA servers reachable through the
  normal network, owner aware of forced-kill/reboot/network-disruption risks, and explicit
  authorization recorded per test batch. No `PIA_USER`/`PIA_PASS` workflow secrets exist and none
  may be added; real tests must not read, print, store, or modify credentials.
- **Isolation and safety:** fresh VM snapshot per stage and before each high-risk test; no
  production network; stable physical/VM network restored after each fault; time synchronized;
  evidence directory outside the repository; all baseline snapshots (adapters, routes, DNS, IPv6
  defaults, metrics, services, files, tasks, ACLs) captured before mutation; approved rollback
  path verified.
- **Tooling limits on this device:** this chat has no Windows shell. This task produced only the
  design document; execution requires the approved environment above in a later, separately
  authorized phase.

## 8. Evidence to collect

Every test must collect evidence sufficient for an independent reviewer to reproduce the result.
Evidence must contain **no credentials, passwords, tokens, private keys, PIA session cookies, or
unredacted secrets** (hash or redact sensitive files; never print `credentials.dat` or
`session.conf` contents).

- `EV-LOG`: relevant `%ProgramData%\PiaConfig\logs\pia-config.log` excerpts with timestamps, full
  `PC-*` code lines and surrounding tick context; identify log file hash/size and OS clock source.
- `EV-FILES`: directory listings and SHA-256 hashes of `state.json`, `tunnel-lease.json`,
  `watchdog-state.json`, `session.conf` (metadata/hash only), quarantine files
  `state.corrupt-*`/`tunnel-lease.corrupt-*`, temp files, and test fixture files; note timestamps,
  sizes, ACLs, and original fixture bytes preserved in test archive.
- `EV-NET`: before/after snapshots of IPv4/IPv6 routes (`Get-NetRoute`/`route print`), DNS
  (`Get-DnsClientServerAddress`), adapters including hidden (`Get-NetAdapter -IncludeHidden`),
  interface metrics, services (`sc query`/`Get-Service`), and public IP only when authorized;
  explicit diff showing PIA-owned changes and zero unrelated diff.
- `EV-PROC`: process inventory with PID/start time/user/session/command line/integrity level
  (`Get-CimInstance Win32_Process`), exit codes, stdout/stderr capture, child process tree, and
  process lifetime/termination evidence.
- `EV-OUT`: exact command lines (no secret arguments), exit codes, stdout/stderr, UI dialog
  transcripts/screenshots (redacted), installer/uninstaller logs and exit codes.
- `EV-TASK`: exported watchdog task XML, `schtasks /query /v /fo LIST` or `Get-ScheduledTask`
  definition, LastTaskResult/NextRunTime, task SDDL/security descriptor, Task Scheduler event
  excerpts for trigger/execution/failure.
- `EV-ACL`: `icacls` output for data/log/files/quarantine and installed directories; mutex DACL
  check via approved helper; task security descriptor; evidence of denied standard-user
  operations.
- `EV-SNAP`: full signed/hashed baseline snapshots before and after each test (network, files,
  tasks, services, ACLs) plus VM snapshot name/ID used for rollback; diff report.
- `EV-TIME`: UTC timestamps from logs/files plus measured durations for all timing assertions
  (e.g., 0 ms/500 ms/1500 ms/2000 ms/30 s/8 s/15 s/45 s/120 s, ~10 s heartbeat cadence, 5 s
  throttle, 1-minute trigger), using a synchronized clock; report tolerance and environment
  load.

Evidence naming: store under an external or approved path as
`PHASE0.2C/<TestID>/<UTC-timestamp>/` with `manifest.md` stating build hash, VM snapshot,
context (Ctx), operator, authorization record, outcome, and invariant check. Quarantine/dummy
bytes copied into evidence must not contain real credentials. A test is PASS only when the
collected evidence demonstrates every **Pass** criterion in its row; otherwise it is FAIL, BLOCKED,
or INCONCLUSIVE with rationale.

## 9. Cleanup and rollback procedure

- **Before every test:** verify VM snapshot exists and note its identifier; capture baseline
  `EV-SNAP`; confirm no active PIA tunnel unless the test requires one; confirm no orphan
  `PIAConfigTunnel` service/adapter/task/state/lease/session; record candidate build hashes;
  confirm no test credentials were created/modified.
- **After every test (automated or scripted cleanup, verified by evidence):**
  1. Stop test-owned helper processes and mutex holders; verify named mutexes released (process
     termination releases abandoned handles).
  2. Run application cleanup where appropriate (`disconnect` if tunnel exists) and capture result;
     never invent cleanup for resources not created by the fixture.
  3. Remove only test-created dummy service (`sc stop` then `sc delete PIAConfigTunnel`),
     test-created adapter (`Disable`/`Remove` for exact name only via approved fixture script),
     test-created routes/DNS tuples, test firewall rules, test environment shims, and test files
     under `%ProgramData%\PiaConfig`/install directories. Do not delete real PIA/user files unless
     test-owned.
  4. Remove test-created watchdog task if present and verify absence; remove test user account
     if created; close test applications/tray processes.
  5. Restore network configuration and verify normal internet/DNS; wait for stable state.
  6. Copy all evidence out; redact/verify no secrets; compute hashes; record
     before/after unrelated snapshot diff (must be zero).
  7. Verify no residual PIA service/adapter/routes/DNS/state/lease/session/watchdog task; verify
     unrelated adapters/routes/DNS/services/IPv6 defaults unchanged.
- **Rollback:** if any cleanup step fails, if a test is high-risk/reboot/fault-injected, or if the
  unrelated snapshot diff is nonzero, revert the VM to its pre-test snapshot after preserving
  evidence, then verify the baseline snapshot again before continuing. If snapshot reversion is
  impossible, stop the stage, record exact residual state, and obtain owner direction; do not
  proceed to destructive tests.
- **Real PIA stage:** use an explicit normal disconnect (or authorized recovery procedure) before
  snapshot rollback; do not delete or modify PIA credentials/account settings or logout unless the
  owner approves; restore the VM snapshot after collecting evidence; verify internet reachability
  and public IP return to baseline; never leave a real tunnel active between tests unless the next
  authorized test explicitly requires it.
- **Repository cleanup:** the only current Phase 0.2C file is the uncommitted design document.
  Future test scripts/results must be stored outside the repo or committed only after owner
  approval; no temporary files, logs, credentials, or fixtures may be committed inadvertently.

## 10. Safety gates and explicit stop conditions

### Pre-execution gates (must be confirmed for every stage/test batch)

1. Owner has approved the design and the specific stage/test batch and environment.
2. Approved build commit and artifact hashes recorded; source tree unchanged except approved test
   artifacts; no production code modifications during execution without approval.
3. VM snapshot and rollback procedure exist and were tested; pre-test baseline snapshot is clean
   and recorded; no active real PIA tunnel unless authorized for that test.
4. `PIAConfigTunnelWatchdog` task is verified present/valid (or explicitly absent for the test's
   initial state), and the candidate's task behavior is understood before any tunnel state exists.
5. Evidence capture is ready and verified secret-free; no credentials will be printed or stored.
6. Fault-injection method is approved for the test and cannot affect anything outside the isolated
   VM; unrelated network fixture is recorded and protected.
7. Real PIA tests have explicit, specific owner authorization, owner availability for login if
   needed, and an agreed stop/disconnect procedure. **All F01–F15 real-tunnel tests remain
   BLOCKED unless separately and explicitly authorized by the owner**; owner authorization does
   not imply invariant-13 compliance because current source contradicts the approved design
   target (documented defect requiring later separately authorized implementation phase).
8. A19 has an owner-approved UI responsiveness threshold and approved measurement tool recorded
   before execution; the numbers in A19 are proposals until approved.
9. F13-B remains blocked until all four mandatory gates are satisfied: (1) invariant-10
   uninstaller defect fixed in a separately authorized implementation phase, (2) fix independently
   verified, (3) approved invariant-13 design target independently verified, (4) owner explicit
   specific authorization for F13-B. D12 remains the controlled dummy-VM test documenting current
   incomplete-cleanup behavior.
10. A18 is understood to exercise the known current-source unchecked operation-mutex acquisition
    result; its result must not be reported as PASS against current code unless observed behavior
    satisfies the required contract (see A18).
11. Invariant 13 gate: approved target (Section 2.9) is NOT the current source behavior; the
    discrepancy is recorded as a defect requiring a later separately authorized implementation
    phase. B13-A/B13-B/B13-C are BLOCKED pending dedicated Connect Verification Harness,
    Controlled Tray Monitor Fixture, and Independent Failure Injection and Observation
    respectively; do not claim app-level compliance without evidence; do not mark any B13 subtest
    PASS from code inspection or mock coverage.
12. Stage 1A Git-write gate: `.github/workflows/phase0-verify.yml` (contents: write; commits and
    pushes results to `dev/desktop-app`) must not be dispatched under the current no-Git-write
    authorization. Direct execution of `verify-phase0.ps1` on an approved disposable Windows VM
    is permitted with required parameters `-AppDir` and `-ResultsPath`, results stored outside the
    repository until owner review; verify clean prerequisites before execution; do not modify the
    workflow or script.

### Explicit stop conditions (pause immediately; do not continue destructive work until reviewed)

- Any unexpected change to unrelated adapters, routes, DNS, IPv6 defaults, metrics, services, or
  firewall/network configuration (invariant 12).
- A healthy tunnel is lost without an intentional, expected action (invariants 1, 2); or the
  watchdog reconnects any tunnel (invariant 3).
- Any route or DNS value is modified/deleted under uncertain ownership, or any DNS value is
  guessed/rewritten (invariants 5, 6); or an endpoint `/32` route is removed without valid
  ownership metadata/exact tuple (invariant 7).
- A capture failure is followed by any destructive cleanup/counter/task action (invariant 8); or
  cleanup touches a resource not proven to belong to PiaConfig (invariant 9).
- A cleanup failure or incomplete cleanup removes state, lease, watchdog-state, or watchdog task
  needed for recovery (invariant 10). Safety invariants are hard constraints and cannot be
  waived: record **FAIL/STOP**, not an accepted deviation or owner-approved waiver.
- Any public-IP probe failure alone causes destructive connection failure, cleanup, lease
  deletion/invalidation, ownership release, heartbeat stop/invalidation, automatic disconnect, or
  automatic reconnect when required structural tunnel setup succeeded (approved invariant-13
  design target, Section 2.9); record **FAIL/STOP**; do not reclassify as acceptable.
- Any F real-tunnel test is executed without separate explicit owner authorization; or F13-B is
  executed before all four gates are satisfied; or any test claims current implementation is
  compliant with invariant 13 without independent verification; or B13-A/B13-B/B13-C is marked
  PASS without its required dedicated harness/fixture exercising the relevant decision path.
- Any attempt to waive an invariant-10 or invariant-13 violation through an owner approval
  checkbox/acceptable-deviation reclassification instead of recording **FAIL/STOP**.
- The known incomplete-cleanup uninstaller path is run against a real PIA tunnel while the
  invariant-10 recovery-mechanism removal risk is unresolved or F13-B has not been unblocked by
  owner approval after a fix and independent verification (do not authorize/recommend it).
- A19 is executed without an owner-approved responsiveness threshold and measurement method, or
  A19 observes a deadlock/unresponsive UI beyond the approved threshold; A18 observes unexpected
  tunnel teardown/lease corruption or the known unchecked mutex acquisition marks the lease
  without successful acquisition (record known defect; stop if tunnel/lease corruption occurs).
- Any lease operation reports success after a mutex timeout/error, or leaves a partial/corrupt
  file (invariant 11).
- Any secret, password, token, private key, or credential content appears in output/logs/evidence,
  or a test would need to create/modify/request credentials without owner approval.
- Cleanup cannot restore the baseline snapshot; VM becomes unstable; unexpected reboot/hang beyond
  test bounds; Task Scheduler/OS repeatedly returns errors; test exceeds its timing/time budget.
- An unexpected `PC-9999`/`PC-8299`/unhandled failure occurs, or observed behavior contradicts the
  source-derived decision table and cannot be explained without code changes.
- Any high-risk scenario is about to run without a current VM snapshot, approved fault method, or
  explicit owner authorization.
- Owner requests stop for any reason; stage evidence is incomplete or contains secrets.

### Mandatory safety invariants (must hold for every test and be verified in evidence)

1. A healthy tunnel is not destroyed merely by app crash or exit.
2. Intentional detach preserves a healthy tunnel.
3. The watchdog must not reconnect.
4. The watchdog is cleanup-only.
5. No route or DNS with uncertain ownership is modified or deleted.
6. No DNS value is guessed.
7. No endpoint route is removed without valid ownership metadata.
8. Capture failure prevents destructive recovery decisions.
9. Cleanup touches only resources proven to belong to PIA-Config.
10. Cleanup failure must not cause premature removal of required recovery mechanisms.
11. Lease operations are fail-closed under mutex contention.
12. Unrelated network resources remain unchanged.
13. Public-IP probing is diagnostic-only: once required structural tunnel setup succeeds, a
    Public-IP Probe failure alone must not fail the connection destructively, trigger cleanup,
    delete/invalidate the active lease, release ownership, stop/invalidate the watchdog
    heartbeat, trigger automatic disconnect, or trigger automatic reconnect; user-visible state
    is "Connected — IP Unverified"; only independently established structural tunnel failure may
    qualify for recovery or cleanup.

**Safety invariants are hard constraints, not waivable preferences: an invariant violation is
recorded FAIL/STOP and cannot be reclassified as an acceptable deviation by owner approval.**

### Invariant-to-test mapping (primary coverage)

| Invariant | Primary tests |
|---|---|
| 1 | A06–A19, B01–B12, B13-A, B13-B, B13-C, C01–C06, C09–C14, D01–D17, E06–E10, E13, F01–F12, F13-A, F13-B, F14, F15 |
| 2 | A05, A16, A18, C02, C04, F02, F04, F14 |
| 3 | B01, B07, B08, B13-B, B13-C, C01–C04, C06–C09, C13, C14, D10, E04, E10, F02, F03, F07, F08, F14, F15 |
| 4 | A06–A09, A15, B01–B12, C01–C06, C09–C13, D10, E04, E10, F02–F11, F14 |
| 5 | A07, A12, A15, B04–B12, B13-A, B13-B, B13-C, C03, C05, C06, C08, C12–C14, D01–D17, E07–E09, F01, F06, F08–F12, F13-A, F13-B, F14, F15 |
| 6 | B05, B10, D01–D07, D14, D17, F01, F06, F11, F12, F13-A, F13-B, F14, F15 |
| 7 | A12, A15, B10, D01, D03–D07, D14, F01, F06, F11, F12, F13-A, F13-B, F15 |
| 8 | A15, B06–B12, C03, C08, C12, C14, D03–D09, D14–D16, E07, F06, F07, F11, F12, F13-A, F13-B, F14 |
| 9 | A07, A12, A14, A15, A18, A19, B01–B12, B13-A, B13-B, B13-C, C01–C14, D01–D17, E01–E13, F01–F12, F13-A, F13-B, F14, F15 |
| 10 | A05, A07, A12, A13, A14, A17, A18, A19, B06–B12, C03, C05–C14, D01–D17, E01, E02, E04–E09, E11–E13, F01, F04–F12, F13-A, F13-B, F14 |
| 11 | A03, A05, A09–A19, C05, C08–C12, D07–D09, D14–D16, E02, E07, F09–F12 |
| 12 | A01, A04, A07, A12–A19, B01–B12, B13-A, B13-B, B13-C, C01–C14, D01–D17, E01–E13, F01–F12, F13-A, F13-B, F14, F15 |
| 13 | B13-A (BLOCKED — dedicated Connect Verification Harness Required), B13-B (BLOCKED — Controlled Tray Monitor Fixture Required), B13-C (BLOCKED — Independent Failure Injection and Observation Required); B09 (watchdog-only subset, not sufficient); F01–F12, F13-A, F13-B, F14, F15 (BLOCKED unless separately and explicitly authorized) |

### Safety concerns already discovered from source inspection (owner decisions/tests)

- **Uninstaller incomplete cleanup (`PiaConfig.iss`):** `PrepareToInstall` calls
  `StopTunnelAndApp`; `TunnelIncomplete` checks only disconnect code, service registry existence,
  and adapter existence — not residual routes/DNS — and the uninstaller still runs
  `RemoveWatchdogTask` and `DeleteUserData` after warning. This can remove the watchdog
  task/state/lease recovery mechanisms while PIA resources remain, exposing invariant 10 (tests
  D11–D13, F13-A, F13-B). The installer does not explicitly re-register the watchdog task after
  installation or upgrade, and its post-install `[Run]` app launch uses `skipifsilent` (D13).
  F13-B is explicitly BLOCKED until the invariant-10 defect is fixed and independently verified
  and the owner authorizes that specific test; D12 is the controlled dummy-VM test documenting
  current behavior. Invariant-10 violation is FAIL/STOP, never waivable.
- **Public-IP probe coupling (`ConnectionManager.cs`, `TrayController.cs` — invariant 13
  approved design target NOT compliant in current source):** target is that a probe failure alone
  (after successful structural setup) is diagnostic information, must not fail connection
  destructively, trigger cleanup/disconnect/reconnect, delete/invalidate lease, release ownership,
  or stop/invalidate watchdog heartbeat, and user-visible state is "Connected — IP Unverified".
  Current source: `ConnectCoreAsync` polls public IP up to 25 s and calls
  `CleanupAndOutcomeAsync` -> `CleanupAttemptAsync` when `exitIp` remains null (`PC-3006`),
  destroying tunnel service/adapter/routes/DNS/state/lease/task even if structurally healthy;
  tray monitor `OnMonitorTickAsync` increments `_consecutiveProbeFailures` on probe failures and
  at 2 calls `TriggerAutoReconnectAsync`, which stops lease heartbeat and reconnects; on failed
  reconnect/empty region `RestoreInternetAfterFailedReconnectAsync` calls `DisconnectAsync`
  cleanup. **B13-A/B13-B/B13-C** are the dedicated independently evaluated tests (all BLOCKED —
  see Section 4): B13-A requires dedicated Connect Verification Harness, B13-B requires
  Controlled Tray Monitor Fixture, B13-C requires Independent Failure Injection and Observation.
  All F01–F15 real-tunnel scenarios remain BLOCKED unless separately and explicitly authorized.
  B09 only proves watchdog itself uses no public IP; do not describe current implementation as
  compliant.
- **State deletion before lease deletion result (`ConnectionManager.cs` around line 937):**
  `StateStore.Delete()` runs when `ShouldDeleteState(result)` (`Fully`) is true, before
  `LeaseStore.Delete` is attempted/knows failure, and also when `leaseUnresolved` prevents lease
  deletion. A failed/unresolved lease deletion can leave lease/task without state baseline
  (invariant 10; tests D08, D09, F12).
- **Intentional exit race (`TrayController.ExitAsync`):** the detach path acquires
  `OperationMutexName` with 10000 ms timeout but does not check whether acquisition returned null
  before calling `MarkDetachedIntentional`; concurrent disconnect/cleanup could race
  (invariants 2/10/11; tests A05, A18, C07, C08, F09, F10). A18 exercises the actual
  `TrayController.ExitAsync` path and must not be claimed PASS against current code unless the
  required no-mark-without-lock contract is observed.
- **UI-thread blocking in `EnsureLeaseHeartbeat`:** runs on the UI thread; `TryAcquire` on the
  operation mutex has a 1500 ms timeout and if it fails `EnsureLeaseHeartbeat` returns before
  attempting lease-mutex acquisition; if operation mutex is acquired, `AdoptForCurrentProcess`
  can wait up to 3000 ms on the lease mutex. Do not assume holding both simultaneously produces
  an additive 4.5 s wait; A19 measures operation-only, lease-only, and controlled sequential
  cases separately against the owner-approved threshold (invariants 11/12; tests A13, A14, A19,
  C10, E06, F09).
- **Standard-user boundaries:** manifest `requireAdministrator` means direct CLI launch also
  elevates; if elevation is bypassed, ProgramData ACLs grant only SYSTEM/Administrators and named
  mutex DACL likewise restricts standard users, so exact failure mode (`PC-1005` vs mutex
  `PC-4060`) and read-only command behavior must be measured, not assumed (tests E01–E13).
- **Watchdog health is structural only, but that does not satisfy invariant 13 globally:** target
  requires watchdog continues normal ownership and heartbeat responsibilities during a public-IP
  probe failure; current tray reconnect path can call `StopLeaseHeartbeat()` on probe failure
  (Section 2.9). Tests must not conflate tray auto-reconnect with watchdog behavior; B09 is
  watchdog-only, B13-A/B13-B/B13-C cover probe-failure lifecycle isolation (all BLOCKED pending
  required harness/fixture), and all F scenarios remain BLOCKED unless separately and explicitly
  authorized (invariant 3; tests B09, B13-A, B13-B, B13-C, F07, F08, F15).
- **Capture failure paths:** disconnect with capture failure still stops/deletes service for
  explicit disconnect and reports `Fully=false`, retaining recovery files; watchdog skips all
  destructive/counter actions (`SkipDestructive=true`) while file quarantine may still occur.
  Verify this exact asymmetry (invariant 8; B06, D04, C12).
- **No kill-switch/IPv6 leak-protection feature is implemented in this phase:** tests can only
  verify preservation of IPv6 configuration and warning `PC-3101`, not leak protection.

## 11. Known limitations and tests that cannot currently be performed

- **All Phase 0.2C tests are currently NOT RUN.** No test in Section 4 has been executed for this
  design; Section 3's pre-existing unit/smoke/phase0 verification evidence is prior work only and
  does not count as Phase 0.2C execution evidence. No PASS is claimed.
- **Real PIA tests F01–F15 remain BLOCKED unless separately and explicitly authorized by the
  owner** of an isolated real environment with interactive login availability. Current source
  contradicts the approved invariant-13 design target (Section 2.9); the discrepancy is recorded
  as a defect requiring a later, separately authorized implementation phase. Current workflows
  that reference PIA secrets cannot run because `secrets.PIA_USER`/`secrets.PIA_PASS` are absent,
  and design explicitly forbids creating/requesting credentials or adding GitHub secrets.
  **F13-B is BLOCKED until all four mandatory gates are satisfied: (1) invariant-10 uninstaller
  defect fixed in a separately authorized implementation phase, (2) that fix independently
  verified, (3) approved invariant-13 design target implementation independently verified,
  (4) owner gives explicit, specific authorization for F13-B itself.** The known
  incomplete-cleanup path must not be authorized or recommended against a real PIA tunnel while
  unresolved; D12 remains the controlled dummy-VM test documenting current behavior.
- **Public-IP probe coupling known defect (invariant 13):** current source is NOT compliant with
  the approved target that a Public-IP Probe failure is diagnostic information, not proof of
  tunnel failure. `ConnectionManager.ConnectCoreAsync` can call destructive cleanup when
  public-IP polling yields no result in 25 s, and `TrayController` monitor probe failures can
  stop lease heartbeat, auto-reconnect, and through failed reconnect call `DisconnectAsync`
  cleanup; user-visible "Connected — IP Unverified" state is not implemented. B13-A/B13-B/B13-C
  are BLOCKED: B13-A requires a Dedicated Connect Verification Harness; B13-B requires a
  Controlled Tray Monitor Fixture; B13-C requires Independent Failure Injection and Observation.
  No harness/fixture/test hook is implemented in this phase; no source fix is authorized here;
  do not describe current implementation as compliant; B09 only covers the watchdog subset.
- **No Windows 10/11 client VM is available in this chat/repository CI:** existing CI uses
  `windows-latest` (Windows Server 2025), which cannot exercise UAC, interactive tray dialogs,
  standard-user desktop, real Task Scheduler SYSTEM session behavior, or reboot safely. Tests
  requiring `CTX-USER`, `CTX-INTERACTIVE`, `CTX-SYSTEM` client behavior, or reboots are BLOCKED
  until an owner-provided VM exists (all E tests, A18, A19, B13-A/B13-B/B13-C, C13/C14,
  D11–D13, F tests).
- **No approved disposable Windows execution environment is attached to the current design
  session:** Stage 1A direct execution requires an approved disposable Windows VM with actual VM
  paths recorded before execution; no actual VM paths were available/verified here, so placeholders
  in Stage 1A are not verified paths and no execution may be improvised.
- **A18 exercises a known unchecked mutex-acquisition result:** the current `TrayController.ExitAsync`
  detach path ignores whether the 10-second operation-mutex acquisition returned null and still
  calls `MarkDetachedIntentional`. A18 is expected to expose this; it must not be claimed PASS
  against the current implementation unless evidence demonstrates the required no-mark-without-
  successful-acquisition contract. Any observed violation is a known defect for owner decision,
  not proof that the required contract holds.
- **A19 requires a pre-approved UI threshold:** the numeric responsiveness limits in A19 are
  proposed tests criteria, not an existing source requirement. Unless the owner approves the
  threshold (or supplies different values) and an approved measurement method before execution,
  A19 must be marked BLOCKED or INCONCLUSIVE, not PASS.
- **Standard-user non-elevated invocation:** E02 and the non-elevated cells of E06/E07 rely on the
  approved `dotnet PiaConfig.dll` invocation with the installed runtime to bypass the
  `requireAdministrator` manifest. UAC must remain enabled on the primary client VM. If that
  supported non-elevated invocation cannot be established, the relevant test(s) are BLOCKED and
  the limitation must be documented.
- **No deterministic dummy fixture is currently part of the repository:** dummy service/adapter/
  route/DNS fixture scripts/binaries and an approved way to create the exact `PIAConfigTunnel`
  adapter are prerequisites to be approved/implementation later. Until then, only unit/decision
  tests using the existing test project or manual fixture setup are possible; assertions requiring
  real dummy adapter/service/route/DNS mutation are BLOCKED.
- **Limited fault-injection hooks:** only `PIACONFIG_TEST_TASK_ENSURE` and
  `PIACONFIG_TEST_ENDPOINT_OVERRIDE` exist in source. Deterministic capture failure, public-IP
  probe failure/endpoint blackhole for B13-A/B13-B/B13-C, lease delete/quarantine failure, task
  removal failure, service stop/delete timeouts, hung UI, and kill-at-phase tests need approved
  external harness mechanics or approved later test-only hooks. Without them, those paths can
  only be tested at unit/decision level or partially; full end-to-end failure-path evidence is
  BLOCKED.
- **Time/concurrency proof limits:** race tests are probabilistic and repeated iterations cannot
  prove absence of races; 45 s/120 s/unresponsive and scheduled-minute tests are slow and depend
  on clock stability; PID reuse is simulated via fabricated start-time mismatch rather than
  deterministic OS PID wraparound; service timeout assertions depend on VM load.
- **Watchdog is structural only; app-wide public-IP target is not satisfied:** no public-IP probe
  in watchdog, no reconnect logic, no kill-switch, no IPv6 leak-protection feature exists. B09
  verifies only that watchdog lacks public-IP dependency; F15 read-only diagnostics do not prove
  connect/tray behavior; F07/F08 must distinguish watchdog from tray probe/reconnect cleanup.
  Under the approved target the watchdog must continue normal ownership/heartbeat during probe
  failure; current tray reconnect can stop lease heartbeat (defect). Current source is not
  compliant with invariant 13 and all F scenarios remain BLOCKED unless separately and explicitly
  authorized; F15/B09 also cover warnings `PC-3101`/`PC-3102`.
- **Environment-specific results:** real PIA behavior depends on PIA servers, region, account,
  network conditions and time; results are snapshot-specific and cannot guarantee stability across
  future PIA changes or diverse hardware/VPN drivers.
- **UI coverage is functional only:** tray/window dialog tests cover decision semantics, not
  localization/DPI/multi-monitor polish; no UI automation framework currently exists.
- **No production fix authorized now:** the safety concerns in Section 10 (uninstaller removal on
  incomplete cleanup — F13-B blocked until all four gates; state-before-lease deletion; ExitAsync
  unchecked mutex race — A18; UI heartbeat blocking — A19 threshold pending; public-IP probe
  lifecycle — invariant 13 approved design target vs current defect, B13-A/B13-B/B13-C blocked
  pending harness/fixture) are source-inspection findings and test expectations, not fixes or
  confirmed runtime defects. Addressing them or adding tests is Phase 0.2C implementation / later
  work requiring separate approval. Safety invariants are not waivable; any violation must be
  recorded FAIL/STOP.

## 12. Proposed execution order in independently reviewable stages

No stage has been executed. Each stage requires completion of the previous stage's evidence review
and explicit owner approval before starting. Stages are ordered from lowest risk/offline to highest
risk/real network. Any stage may be stopped based on Section 10 gates; results from a later stage
are not accepted in place of an earlier blocked stage.

- **Stage 0 — Preconditions and baseline readiness (no tunnel mutation).** Confirm owner approval,
  environment availability, branch/commit/artifact hashes, VM snapshots, account setup (standard
  user/admin), fixture/fault-injection approval, evidence storage and redaction, and stop/rollback
  procedures. Also confirm the approved `dotnet PiaConfig.dll` non-elevated invocation, the
  owner-approved A19 UI responsiveness threshold and measurement tool, the F13-B four-gate status,
  the B13-A/B13-B/B13-C harness/fixture availability (or BLOCKED status), the actual approved
  disposable Windows VM paths for Stage 1A, and the approved invariant-13 design target vs current
  source defect status (discrepancy recorded for a later separately authorized implementation
  phase; all F tests remain BLOCKED unless separately and explicitly authorized). Record baseline
  source findings and open safety-concern decisions. Exit criterion: approved Stage 0 readiness
  record; no tests run yet.
- **Stage 1 — Existing tests and approved decision-level verification.** Stage 1A (executable
  without adding code): run the existing offline unit suite and, only on an approved disposable
  Windows VM/snapshot, direct execution of `verify-phase0.ps1`, installer smoke, and tray startup
  smoke strictly as pre-existing partial evidence. **Do NOT dispatch
  `.github/workflows/phase0-verify.yml` under the current no-Git-write authorization:** it has
  `permissions: contents: write` and commits/pushes results to `dev/desktop-app`. Permitted
  Stage 1A alternative is direct execution of `desktop/phase0/verify-phase0.ps1` on an approved
  disposable Windows VM using required parameters `-AppDir` and `-ResultsPath` (exact command and
  prerequisites in the Stage 1A mapping subsection below), with results stored outside the
  repository until owner review; no automatic Git write is permitted, the workflow must not be
  modified, and the script must not be modified to make tests pass. Stage 1B (new decision-level
  tests requiring implementation): add approved test-only decision/unit coverage only after
  separate owner approval; until implemented these tests cannot be executed. Integration tests
  requiring approved dummy/client/PIA fixtures are not Stage 1 (see Stage 1 mapping below). Do
  not imply that planned but unimplemented tests can already be executed; any new test
  implementation requires separate owner approval. Exit criterion: reviewed evidence for
  actually executed Stage 1A tests; explicit list of Stage 1B tests still unimplemented and
  integration tests still blocked; owner approval; confirmation no Git write occurred.
- **Stage 2 — Isolated Windows VM dummy lifecycle, health, watchdog, and cleanup basics
  (non-reboot, non-installer, non-UAC).** Execute A01–A17 (non-real portions), B01–B05/B07–B12
  (those runnable with dummy fixture), C01–C05, C06, C09–C12 (dummy), D01–D07, D10, D14, D15,
  D16, D17 with isolated dummy fixtures, only where required fixtures/fault mechanisms are
  approved. Use VM snapshot; approve dummy service/adapter fixture; verify baseline snapshots
  after each test. A18/A19 require the real interactive tray UI and belong to Stage 3. Exit
  criterion: reviewed evidence; all applicable invariant checks pass; any invariant violation is
  recorded FAIL/STOP (not waived as an acceptable deviation); unrelated snapshot zero diff;
  owner approval.
- **Stage 3 — Permissions, SYSTEM task, interactive tray UI, installer/uninstaller, restart
  behaviors.** Execute E01–E13, A18, A19, C13, C14, D11–D13 on an owner-provided Windows 10/11
  interactive/rebootable client VM with a real standard user account, UAC enabled (default),
  Task Scheduler SYSTEM task, and approved installer artifact. Use the approved non-elevated
  `dotnet PiaConfig.dll` invocation for E02/E06 non-elevated cells and mark BLOCKED if it cannot be
  established; do not disable UAC on the primary client VM. Include UAC cancel, ACL checks, task
  tampering/recomposition, uninstaller keep/delete-data modes, A18 actual `ExitAsync` contention
  (expected to expose the known unchecked acquisition; not claimed PASS against current code),
  A19 UI responsiveness against the owner-approved threshold, and reboot/logon recovery. D12
  remains the controlled dummy-VM test documenting current incomplete-cleanup behavior. Exit
  criterion: reviewed evidence including system-wide ACL/task XML, UI measurements/threshold
  record, and A18/A19 outcomes; no unrelated network or user-profile side effects; owner approval.
- **Stage 4 — Fault injection, crash/hang/mutex/recovery stress.** Execute remaining deterministic
  fault tests: B06, C05 (quarantine-failure variant), C07, C08, C10–C12 variants, D02, D04, D08,
  D09, D14–D16 strict variants, E07, E08, and any tests requiring capture/cleanup/task/public-IP-
  probe failure injection. **B13-A/B13-B/B13-C are each BLOCKED pending their dedicated harness/
  fixture (see Section 4) and must not be executed by substituting a simplified mock; do not mark
  them PASS from code inspection.** Requires approved test-only fault mechanics; highest risk
  before real PIA. Exit criterion: every failure path contained/logged/fail-closed; any invariant
  violation recorded FAIL/STOP, not waived or treated as an owner-approved deviation; B13-A/B13-B/
  B13-C documented as BLOCKED unless their harness/fixture exists and executes the required
  decision path; recovery/cleanup complete; owner approval.
- **Stage 5 — Real PIA tunnel tests and real-environment uninstaller/reboot.** **ALL real-tunnel
  scenarios F01–F12, F13-A, F13-B, F14, F15 remain BLOCKED unless separately and explicitly
  authorized by the owner.** Current implementation contradicts the approved invariant-13 design
  target (Section 2.9), a recorded source defect requiring a later, separately authorized
  implementation phase; do not describe current implementation as compliant and do not claim
  invariant-13 compliance from any F result unless implementation was separately verified. Once
  explicit, specific per-test/per-batch owner authorization is recorded (owner available for
  login, no credential exposure, public-IP/internet verification, pre-approved disconnect/
  rollback), execute only the authorized F tests. **F13-B additionally remains BLOCKED until all
  four gates are satisfied: (1) invariant-10 uninstaller defect fixed in a separately authorized
  implementation phase, (2) that fix independently verified, (3) approved invariant-13 design
  target implementation independently verified, (4) owner explicit, specific authorization for
  F13-B itself.** Do not test the known incomplete-cleanup path against a real PIA tunnel while
  unresolved; D12 remains the controlled dummy-VM test documenting current behavior. Exit
  criterion: reviewed evidence; all applicable invariants pass or are recorded FAIL/STOP for
  defects; F13-B explicitly recorded as BLOCKED unless all four gates satisfied; no secrets;
  unrelated network restored; owner sign-off. (Stages 2–4 may also be re-run in this environment
  only if owner approves, but F results are not a substitute for E/VM results.)
- **Stage 6 — Consolidated review and acceptance.** Assemble evidence index mapped to test IDs and
  all 13 invariants, record pass/fail/blocked/inconclusive/STOP results (including B13-A/B13-B/
  B13-C BLOCKED status and rationale, F01–F15 BLOCKED unless separately and explicitly authorized,
  F13-B four-gate status, D13 lifecycle/invariant-10 outcome, A18 known unchecked-acquisition
  outcome, A19 threshold approval), defects and invariant FAIL/STOP records, and owner decisions;
  propose results artifacts for separate review/commit (no automatic commit/push). Exit criterion:
  owner accepts Phase 0.2C execution results and determines follow-up fixes as a separate approved
  task; no invariant violation reclassified as an acceptable deviation/waiver.

### Stage 1 existing-test mapping and executable scope

**Scope rule:** Only the Stage 1A tests listed below exist and can be run without adding code.
Stage 1B decision-level tests still require implementation and separate owner approval; they
cannot be executed yet. Integration tests need approved fixtures/environments (see the
integration table) and are not Stage 1. **No existing test satisfies every Pass criterion of any
Phase 0.2C scenario; every mapping below is partial coverage only.** Historical results remain
prior evidence and must not be relabeled as Phase 0.2C PASS without collecting the row's full
evidence. **Git-write prohibition for Stage 1A:** do not dispatch
`.github/workflows/phase0-verify.yml` (it has `permissions: contents: write` and commits/pushes
results to `dev/desktop-app`). Run `desktop/phase0/verify-phase0.ps1` directly on an approved
disposable Windows environment instead, storing results outside the repository until owner
review; no automatic Git write is permitted and the workflow must not be modified.

#### Stage 1A — Existing tests runnable without adding code

**Direct `verify-phase0.ps1` command (no workflow dispatch; no Git write):**
No approved disposable Windows VM or actual VM paths were available/verified in this design
session; the bracketed values are placeholders and must be replaced with actual verified VM paths
before execution (record them in evidence; do not present placeholders as verified). Run as
Administrator on the approved disposable Windows VM:

```powershell
$AppDir = '<actual VM path to the build output directory containing PiaConfig.exe>'
$ResultsDir = '<actual VM path outside the repository for results>'
$ResultsPath = Join-Path $ResultsDir 'phase0-recovery.json'
New-Item -ItemType Directory -Path $ResultsDir -Force | Out-Null
powershell.exe -NoProfile -ExecutionPolicy Bypass -File '<actual VM path>\desktop\phase0\verify-phase0.ps1' -AppDir $AppDir -ResultsPath $ResultsPath
```

Before execution verify documented prerequisites: Administrator elevation; approved VM snapshot;
clean environment with no conflicting previous `PIAConfigTunnel` service or adapter, and no
existing `%ProgramData%\PiaConfig\state.json`, `tunnel-lease.json`, `watchdog-state.json`,
`session.conf`, or `phase0-marker.txt` (as checked by script preconditions); `-AppDir` contains
`PiaConfig.exe` built from the approved candidate commit; results directory is outside the
repository; script and workflow are unmodified. Keep raw results/logs outside the repository and
preserve evidence. Do not modify `verify-phase0.ps1` or the workflow to make tests pass.

1. Offline unit suite: `desktop/tests/PiaConfig.Tests/Program.cs` (27 test methods invoked by
   `Main`, run via `dotnet run --project desktop/tests/PiaConfig.Tests`; CI in
   `.github/workflows/desktop-build.yml` on Windows Server 2025 as Administrator).

| Existing test method(s) | Phase 0.2C scenarios partially covered | What it actually checks / gaps |
|---|---|---|
| `TestWatchdogLogic` | B01–B12 (decision/unit subset); A06, A08, A09, A15 (decision/unit subset); C03/C06/B07/B11/B12 decision subset; D14 startup-decision subset | `EvaluateOwner` thresholds (44/46, 119/121; not exact 45/120 boundary), `EvaluateHealth` subset (not every missing reason/branch), `Decide` matrix subset, exact endpoint route tuple, capture-failed skip, recovery decisions subset. No `WatchdogRunner` execution, files/logs/network evidence, or CLI/service/network integration; no PID start 2 s boundary, no session query failure, no runtime quarantine. |
| `TestWatchdogTaskXml` | C13 (XML-validation subset); E13 partial | Task path/XML validation: SYSTEM, Highest, PT1M, IgnoreNew, PT2M, hidden, fixed action/args, rejects wrong values, no password. No actual Task Scheduler registration, DACL/SDDL check, SYSTEM execution, or repair/recomposition. |
| `TestLeaseValidationAndQuarantine`, `TestCorruptedStateRecovery` | A12, A15, B12, C05/C06 (partial); D06, D14 (partial) | Schema validation, quarantine bytes/cap 5/lock retry and recovery decision matrix subsets. No runtime network/CLI/watchdog path; unit suite does not assert ACLs (ACL is checked only in existing `verify-phase0` group 14). |
| `TestProcessIdentityAndLeaseUpdate` | A10, A11 (partial); A16 (partial Update/identity-preservation subset) | Live owner, year-2000 start mismatch (not +2/+3 s tolerance), session mismatch including 0, dead/zero PID, atomic Update preserving connectionId. No exact 2 s tolerance, no session-query failure, no cross-process SYSTEM/session-0 check. |
| `TestLeaseMutexContentionAndTimeout` | A13 (partial), D15 (partial) | All named lease operations return failure with custom 120 ms timeout and leave file unchanged; success after contention clears. Does not cover default 3000/1500 ms timeouts, app/CLI/watchdog log codes, CLI/UI paths, state/network, or success-value preservation (A05). |
| `TestHeartbeatConcurrency` | A14 (partial), A03 (partial cadence not covered) | Real `LeaseHeartbeat` at accelerated 20 ms period with Save/Delete/Quarantine, no resurrection/temp files. No real tray/UI, multi-process or SYSTEM context, and no 10 s/5 s production cadence. |
| `TestNamedMutexGuard` | C11 (partial), C09 (partial), A13 (partial) | Basic fresh acquire, timeout while held, reacquire on unique global mutex. No `WAIT_ABANDONED`, timeout/error/DACL variants, or watchdog/operation-mutex use. |
| `TestAuditHardening` | B04, B05, B10, D03, D06, D07, D17 (decision/logic subset) | `NetworkOps` residue logic/cleanup-script strings, disconnect result evaluation, config injection hardening. No actual adapters/routes/DNS snapshots or cleanup execution. |
| `TestTrayLogic` | A04, F04 (prompt/status decision subset) | `NeedsDisconnectPrompt`, status/visual text, error selection. No interactive Exit, window-close, or `ExitAsync` execution. |
| `TestTunnelMonitorLogic` | B09, F07, F08 (decision subset); partial B13-B/B13-C context only | Healthy probe/exit-IP and reconnect candidate selection; no watchdog/tray integration and **no verification that probe failure does not trigger cleanup or of invariant 13**. |
| `TestNativeServiceQuery` | B02 (service-query foundation subset) | Native query for EventLog and a missing service. Does not exercise `PIAConfigTunnel` fixture health. |
| `TestTrayIconFactory`, `TestMainWindowConstruction` | None directly for A18/A19 | Icon creation and basic RTL window construction only; no UI latency, heartbeat contention, or `ExitAsync`. |
| Other unit methods (`TestX25519`, `TestConfigBuilder`, `TestServerListParsing`, `TestLoginEndpointLogic`, `TestUiImprovements`, `TestDpapi`, `TestPsQuote`, `TestCertHostMatch`, `TestSettingsStore`, `TestMainLogic`, `TestHealthLogic`, `TestSpeedLogic`, `TestServerListRefreshLogic`) | None directly | Non-Phase-0.2C features; `TestDpapi` is adjacent to E11 credential storage but does not test ACL/exposure. |
| Optional env-gated branches `PIACONFIG_RUN_HEALTH_INTEGRATION=1` / `PIACONFIG_RUN_SPEED_INTEGRATION=1` | None directly | Need wireproxy/connected tunnel and result env vars; not run by default CI and not part of Phase 0.2C fixtures. |

2. Existing Windows/CI checks (already in repository, no new code; rerunnable only on approved
   Windows runner/VM with snapshots and recorded hashes; they are not full Phase 0.2C scenarios):

| Existing check | Phase 0.2C scenarios partially covered | Gaps / limits |
|---|---|---|
| `desktop/phase0/verify-phase0.ps1` (`.github/workflows/phase0-verify.yml`; Windows Server 2025, Administrator; historical report `passed` at `99258a5`/results `742a645`) groups 1 (`watchdog_self_test`) | Harness infrastructure self-test only | Validates dummy cleanup safety task, not app behavior; no Phase 0.2C scenario PASS. **Do not dispatch the workflow during Stage 1A** (contents:write; commits/pushes results); execute the script directly on an approved disposable Windows environment and store results outside the repository until owner review. |
| `verify-phase0` groups 2–11 (`missing_state_disconnect`, `corrupt_state_disconnect`, `corrupt_state_dummy_service`, `stale_state_no_tunnel_disconnect`, `tray_startup_stale_state`, `tray_startup_corrupt_state`, `invalid_state_disconnect`, `invalid_state_dummy_service`, `tray_startup_invalid_state`, `quarantine_failure_retry`) | A15, D01/D03/D06/D14/D17 partial | Windows Server admin, dummy/no-tunnel focus; not full cleanup/state-lease matrix, no client UAC/reboot/real tunnel. |
| `verify-phase0` groups 12–13 (`app_watchdog_fixed_args`, `app_watchdog_system_tick`) | C01, C13, C14, E04 partial | Fixed args and clean idle SYSTEM tick with test task; no installed-task lifecycle/reboot/real state matrix. |
| `verify-phase0` groups 14–16 (`app_watchdog_lease_quarantine`, `app_watchdog_state_quarantine`, `lease_endpoint_route_cleanup`) | A12, C05, D05, D07, D14 partial | Quarantine/ACL (lease group only) and exact-tuple endpoint cleanup subset; not all lease/state/ownership variants. |
| `verify-phase0` group 17 (`app_watchdog_unhealthy_two_ticks`) | A07, C03, C06, B11 partial | Dummy unhealthy two-tick path only; no real tunnel/adapter-route matrix. |
| `verify-phase0` groups 18–21 (`app_watchdog_operation_mutex_busy`, `app_watchdog_duplicate_tick`, `app_watchdog_abandoned_mutex`, `disconnect_waits_for_operation_mutex`) | A17, C09, C10, C11 partial | Basic skip/duplicate/abandoned/wait timing only; no A18/A19/A05 exhaustion/boundary details. |
| `verify-phase0` group 22 (`app_watchdog_task_lifecycle`) | C13, D10, E04, E13, D17 partial | Installed-copy task ensure/XML/DACL/SYSTEM self-remove/reinstall/disconnect task removal and global snapshots; no standard-user/UAC/reboot/real tunnel. |
| `desktop/setup/installer-test.ps1` (`.github/workflows/desktop-setup-build.yml` smoke) | E12, D11 (basic install/uninstall subset) | Silent install/uninstall keep & delete data, registry/shortcuts/hashes/no secrets/no PDB, installed diagnose/status/tray smoke; **no active tunnel**, no UAC cancel/standard-user check, no D12/D13/F13-A/F13-B. |
| `.github/workflows/desktop-build.yml` 5 s tray startup smoke | A01 (process-alive subset only) | No file/network assertions or startup recovery assertions. |
| PIA-secret workflows (`phase1.yml`, `setup-integration.yml`, `phase0.yml`) | None currently runnable | Require `secrets.PIA_USER`/`secrets.PIA_PASS`, currently absent; design forbids creating credentials/secrets. |

#### Stage 1B — New decision-level tests still requiring implementation

These are **not implemented and cannot be executed yet**; writing/adding any new test code requires
separate owner approval. Planned decision-level additions include:

| Planned decision/unit coverage | Scenario IDs that need it | Why existing tests are insufficient |
|---|---|---|
| `LeaseStore` success/validation extensions | A05, A12, A16 | Existing contention test covers timeout failure but not successful `MarkDetachedIntentional`/`AdoptForCurrentProcess` field preservation; full invalid-lease matrix is incomplete; no exhaustive state/lease combos. |
| `ProcessIdentity` boundary extensions | A10, A11 | Exact +2 s tolerance boundary, session-query failure path, cross-context cases not covered. |
| `WatchdogLogic` complete matrix extensions | B01–B12; A06, A08, A09, A15; B08, B12 | Existing test covers many decisions but not every reason/branch (e.g., adapter-missing, route-0.0.0.0/1-missing, exact 45/120 boundaries, full lease × owner × health cross-product, lease-only/state-only/counter-key variants). |
| `RecoveryLogic`/state/lease decision extensions | A15, B12, C06, D06, D14 | Full missing/valid/corrupt/invalid × resources/session.conf × lease combos and branch criteria not all asserted. |
| `NetworkOps`/`ConnectionManager` pure-logic extensions | B10, D03, D05, D06, D07, D17 | Exact adapter identity/ifIndex and endpoint metadata/tuple/route-DNS verification variants have gaps; no runtime snapshots. |
| Tray/decision refinements if review finds gaps | A04, F04 | Existing tests cover basic prompt/status logic only; no additional code exists for deeper Exit decisions. |

#### Integration tests requiring approved fixtures (not Stage 1)

| Fixture/environment | Phase 0.2C scenarios | Required prerequisite / status |
|---|---|---|
| Stage 2 isolated Windows VM with approved dummy `PIAConfigTunnel` service/adapter/routes/DNS fixture (non-interactive, non-reboot) | remaining A01–A17 runner-level cases; B fixture checks; C01–C12 dummy; D01–D07, D10, D14–D17 dummy | Approved fixture scripts/service/adapter and fault mechanisms; not implemented yet; no planned decision test is integration evidence. |
| Stage 3 owner-provided Windows 10/11 interactive/rebootable client VM with standard user, UAC enabled, SYSTEM Task Scheduler, installer | E01–E13, A18, A19, C13, C14, D11–D13 | Owner-provided VM; approved `dotnet PiaConfig.dll` invocation for E02; A19 threshold approved; A18 expected known defect; D13 lifecycle/invariant-10 verification; not implemented yet. |
| Stage 4 approved fault-injection harness | B06, B13-A, B13-B, B13-C (each BLOCKED pending dedicated harness/fixture), C05/C07–C12, D02, D04, D08, D09, D14–D16, E07, E08 and listed variants | Approved external fault mechanics and the specific B13-A Dedicated Connect Verification Harness / B13-B Controlled Tray Monitor Fixture / B13-C Independent Failure Injection and Observation; no harness or test hook implemented yet; no simplified mock sufficient. |
| Stage 5 owner-authorized real PIA environment | F01–F12, F13-A, F14–F15 (all BLOCKED unless separately and explicitly authorized by owner); F13-B has all four mandatory gates | Owner authorization and interactive login availability are necessary; current source contradicts invariant-13 design target (recorded defect requiring later separately authorized implementation phase); **F13-B remains BLOCKED** until (1) inv-10 fix in separately authorized phase, (2) fix independently verified, (3) inv-13 approval-target implementation independently verified, (4) explicit specific owner authorization for F13-B; not implemented yet. |

#### Uncovered scenarios (existing tests only)

- **No scenario is fully covered** by existing tests. **Zero existing scenario-level coverage**
  exists for A18, A19, B13-A, B13-B, B13-C, and every F scenario (F01–F12, F13-A, F13-B,
  F14–F15), all interactive standard-user/UAC/SYSTEM-client/reboot behavior,
  active-tunnel/real uninstaller behavior, and most end-to-end A/B/C/D/E failure and cleanup
  paths. Existing monitor logic tests do not verify invariant 13 (public-IP probe failure cannot
  trigger cleanup).
- Existing tests provide only the partial decision/unit and prior Windows-Server integration
  subsets mapped above; planned Stage 1B tests are not yet implemented and integration fixtures
  are not yet approved.

## 13. Objective acceptance criteria for Phase 0.2C

### Design deliverable acceptance (this phase: design and test planning only)

- `desktop/phase0/PHASE0.2C-DESIGN.md` exists as an uncommitted draft on branch
  `dev/desktop-app` at recorded HEAD `742a645`, version `0.7.0`, with no modifications to
  production source, tests, installer, workflows, versions, secrets, tags, releases, branches, or
  `main`/`stable`.
- The document contains all 13 required sections, covers areas A–F, and derives thresholds,
  transitions, timeouts, ACLs, workflow facts, and installer behavior from actual current source
  inspection rather than only prior reports.
- Every one of the 94 scenario rows (original 88 + A18 + A19 + B13-A/B13-B/B13-C + F13 split
  into F13-A/F13-B; documented count correction from 92 to 94 due required B13 split) identifies
  Test ID, Scenario, Initial state, Action, Expected behavior, Required execution context (`Ctx`),
  Evidence (`Ev`), Pass/fail criteria (`Pass`), Risk level, whether explicit owner authorization
  is required (`Auth`), and associated invariants (`Inv`). D08, D09, D12, and D13 include
  explicit `Ctx`/`Ev`; A18 and A19 include every mandatory field; B13-A/B13-B/B13-C include every
  mandatory field and explicit BLOCKED statuses; F13-B is explicitly marked BLOCKED until all
  four mandatory gates are satisfied.
- The Public-IP probe design target is documented in Section 2.9 (diagnostic-only; Connected —
  IP Unverified; no destructive failure/cleanup/lease deletion/ownership release/heartbeat
  stop/auto-disconnect/auto-reconnect from probe failure alone) and current source discrepancy is
  explicitly recorded as a defect requiring a later separately authorized implementation phase:
  `ConnectionManager.ConnectCoreAsync` (`CleanupAndOutcomeAsync`/`CleanupAttemptAsync` on
  public-IP verification timeout) and `TrayController` monitor/reconnect-failure
  `DisconnectAsync` chain are NOT compliant with invariant 13; B09/F07/F08/F15 distinguish
  watchdog/tray/read-only behavior; B13 is split into B13-A/B13-B/B13-C all BLOCKED pending
  dedicated harness/fixture; all real-tunnel F01–F15 remain BLOCKED unless separately and
  explicitly authorized by owner.
- Invariant-10/13 language contains no waiver/approved-deviation option: violations are recorded
  FAIL/STOP; D08/D09/D12/D13/F13-B reflect hard retention requirements.
- Stage 1 mapping distinguishes existing tests runnable without adding code from new
  decision-level tests still requiring implementation and integration tests requiring approved
  fixtures; it does not claim unimplemented tests are executable and states that new test
  implementation requires separate owner approval. Stage 1A explicitly prohibits dispatching
  `.github/workflows/phase0-verify.yml` (contents: write / commits and pushes); direct
  `verify-phase0.ps1` execution with `-AppDir` and `-ResultsPath` on an approved disposable
  Windows VM, results outside the repository, and prerequisite/actual-path recording are the
  permitted alternative.
- Standard-user test environment rule is explicit: approved non-elevated `dotnet PiaConfig.dll`
  invocation is primary, UAC remains enabled on the primary client VM, and unavailable
  invocation marks affected tests BLOCKED with documented limitation.
- All 13 mandatory safety invariants are stated and mapped to tests; discovered safety concerns
  and limitations are documented honestly; no unexecuted test is marked PASS; real PIA tests are
  explicitly BLOCKED unless separately and explicitly authorized by owner; no credentials/secrets
  are required or present.
- The execution stages are independently reviewable, gated by evidence and owner approval, and
  identify owner decisions required before execution.

### Future execution acceptance (not part of this design-only turn)

- Owner explicitly authorizes execution stages and environment; every executed test has complete,
  secret-free evidence and a reproducible build hash; tests executed under their required context
  (admin, standard user, SYSTEM, interactive, real PIA) without substituting one context for
  another; **all 13 invariants verified with no waiver.** Safety invariants are hard constraints:
  any invariant-10 or invariant-13 violation is recorded **FAIL/STOP** and may not be reclassified
  as an acceptable known deviation or waived via owner approval; other failures/blocked tests are
  recorded and resolved or scheduled by owner. A19 executed only with owner-approved threshold
  and measurement method; A18 not reported PASS against current code unless required
  no-mark-without-lock contract is evidenced; **all F01–F15 real-tunnel scenarios remain BLOCKED
  unless separately and explicitly authorized by the owner** (and must not claim invariant-13
  compliance while current source contradicts the approved target); **F13-B not executed until
  all four mandatory gates are satisfied** (invariant-10 fix in separately authorized
  implementation phase, fix independently verified, approved invariant-13 design target
  implementation independently verified, explicit specific owner authorization for F13-B);
  **B13-A/B13-B/B13-C not executed or marked PASS without their dedicated harness/fixture**
  exercising the relevant decision path; standard-user tests BLOCKED if approved non-elevated
  invocation cannot be established; cleanup/rollback verified after every test; results reviewed
  and signed off by owner before any commit/push or further phase work.

### Decisions requiring owner approval before any execution

1. Approve this design, the **94-row scenario scope** (documented count correction from 92 to 94
   because B13 was split into B13-A/B13-B/B13-C; includes A18, A19, B13-A/B13-B/B13-C, and the
   F13-A/F13-B split), the stage plan, and whether Phase 0.2C execution is authorized as a
   separate next step.
2. Approve the execution environment: owner-provided Windows 10/11 x64 client VM(s) with
   snapshots, standard user and administrator accounts, default UAC enabled, interactive desktop,
   and reboot permission; confirm CI Windows Server 2025 is limited to Stage 1A/offline or
   existing-check reruns only. **Stage 1A must not dispatch `phase0-verify.yml`** (contents:
   write; commits/pushes); direct execution of `verify-phase0.ps1` with both required parameters
   `-AppDir` and `-ResultsPath` on an approved disposable Windows VM, results stored outside the
   repository until owner review, and actual verified VM paths recorded before execution are
   required. Use approved non-elevated `dotnet PiaConfig.dll` invocation for
   `PC-1005`/unelevated tests; do not disable UAC on the primary client VM. If that invocation
   cannot be established, affected tests (E02 and non-elevated E06/E07 cells) are BLOCKED and
   documented, not silently skipped or replaced.
3. Approve test-only fixtures and fault-injection methods (dummy `PIAConfigTunnel` service/
   adapter/routes/DNS scripts, named-mutex helper, capture/cleanup/task failure simulation,
   dedicated B13-A Connect Verification Harness, B13-B Controlled Tray Monitor Fixture, B13-C
   Independent Failure Injection and Observation fixture, process suspend/kill helpers, UI
   latency measurement tool) and whether later Phase 0.2C implementation may add approved test
   files/hooks to the repository without changing production behavior. Any new decision-level
   test implementation (Stage 1B) requires separate owner approval.
4. **Safety invariants are hard constraints and not waivable.** Decide fix scheduling/how current
   behavior is recorded: (a) uninstaller removing watchdog task/data on incomplete cleanup
   (invariant 10; F13-B BLOCKED until all four gates: fix in separately authorized implementation
   phase, fix independently verified, invariant-13 approval-target implementation independently
   verified, explicit specific owner authorization for F13-B), (b) `state.json` deletion before
   lease delete succeeds in disconnect (invariant 10), (c) `ExitAsync` ignoring operation-mutex
   acquisition failure (A18 exercises actual path and must not be claimed PASS against current
   code), (d) UI-thread wait in `EnsureLeaseHeartbeat` (A19 measures operation-only, lease-only,
   and controlled sequential cases against owner-approved threshold; no additive-wait assumption),
   and (e) public-IP probe target violation in `ConnectionManager.ConnectCoreAsync` and
   `TrayController` monitor/reconnect-failure/heartbeat path (invariant 13 approved design
   target; current source defect requiring a later separately authorized implementation phase;
   B13-A/B13-B/B13-C BLOCKED pending dedicated harness/fixture; all F01–F15 BLOCKED unless
   separately and explicitly authorized by owner). An invariant violation must be recorded
   **FAIL/STOP**; it must not be reclassified as an acceptable known deviation merely through an
   approval checkbox.
5. Approve real PIA Stage 5: environment, owner availability for interactive login, credential
   handling (no secrets in evidence/GitHub), which F tests and fault operations (kill/stop service/
   network interruption/reboot) are authorized, and acceptable disruption window. **All F01–F15
   real-tunnel tests remain BLOCKED unless separately and explicitly authorized by the owner.**
   Current source contradicts the approved invariant-13 design target, so authorized F tests must
   not be reported as proving invariant-13 compliance; apart from any specifically authorized F
   test, they remain blocked. **F13-B additionally requires all four mandatory gates**:
   (1) invariant-10 fix in separately authorized implementation phase, (2) fix independently
   verified, (3) invariant-13 approval-target implementation independently verified, (4) explicit
   specific owner authorization for F13-B itself. Do not run the known incomplete-cleanup path on
   a real PIA tunnel while unresolved.
6. Approve evidence location/retention/redaction and whether future result documents may be
   committed under `desktop/phase0/results/` and by whom.
7. Decide whether any known blocked tests (e.g., if dummy adapter fixture is not approved, or if
   non-elevated `dotnet PiaConfig.dll` invocation is unavailable) remain blocking for Phase 0.2C
   completion; partial coverage must not waive any invariant.
8. Confirm no merge, release, tag, or `main`/`stable` changes are performed until execution
   evidence is reviewed and separately authorized.
9. Approve the A19 UI responsiveness acceptance threshold (the numbers in A19 are proposed, not an
   existing source requirement) and measurement method before A19 execution; record any owner
   changes in the test manifest.
10. Approve the F13-B unblock gate: no F13-B real-tunnel incomplete-cleanup testing until all
    four mandatory gates are satisfied — invariant-10 uninstaller defect fixed in a separately
    authorized implementation phase, that fix independently verified, approved invariant-13 design
    target implementation independently verified, and owner gives explicit, specific authorization
    for that F13-B run; no waiver, undocumented exception, or assumption bypasses these gates.
11. Approve sequencing of a later separately authorized implementation phase for the approved
    invariant-13 design target (fixing the current source defect) and independent verification;
    approve the B13-A Dedicated Connect Verification Harness, B13-B Controlled Tray Monitor
    Fixture, and B13-C Independent Failure Injection and Observation prerequisites; do not
    authorize F tests unless separately and explicitly authorized, and do not describe current
    implementation as compliant or accept a waiver of invariant 13.
