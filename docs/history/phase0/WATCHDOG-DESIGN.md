# Proposed independent watchdog architecture (Phase 0 design, NOT implemented)

Status: proposal for review. No watchdog code or scheduled-task installation was added in
Phase 0. This document answers the design questions requested before implementation.

> Superseded in detail by `desktop/phase0/PHASE0.1-DESIGN-FA.md` (Phase 0.1 design review):
> ownership/heartbeat model, cleanup-only recovery conditions, Scheduled Task security model,
> corrupted-state startup correction and test matrix are refined there. This file is kept as
> the initial Phase 0 proposal.

## 1. Recommended architecture

- No new Windows service and no second background executable.
- Use **one Windows Scheduled Task per machine** named `PIAConfigTunnelWatchdog`, running as
  `SYSTEM` with highest privileges, hidden, with no stored password.
- The task action is the installed `PiaConfig.exe` itself with a small internal CLI verb
  (proposed: `PiaConfig.exe watchdog`). That process is short-lived (seconds), reuses the
  existing tested cleanup code in `ConnectionManager`/`NetworkOps`, and exits.
- The task repeats while a tunnel is active (first proposal: every 60 seconds), using the
  Task Scheduler XML/API rather than an installed PowerShell script under Program Files.
- The existing in-process tray monitor stays as the fast recovery path; the scheduled task
  only exists to cover crash/exit of the UI owner and to verify that the recovery path is
  independent of the UI process.
- Alternative considered: a persistent Windows service. Rejected for now because it adds a
  second long-running process, SCM install/update/uninstall lifecycle and more failure modes
  without improving recovery guarantees over a SYSTEM scheduled task.

## 2. How it starts when the tunnel becomes active

- In the connect path (`ConnectionManager.ConnectCoreAsync`), after clearing previous
  leftovers and before creating/starting the `PIAConfigTunnel` service, the app registers or
  verifies the single scheduled task and writes a fresh owner-heartbeat file
  (`%ProgramData%\PiaConfig\watchdog.heartbeat`).
- The task is enabled/started before the tunnel exists, matching the current test rule that
  a watchdog must be active before a tunnel is installed.
- If the task cannot be registered, the recommended behavior is to abort the connect before
  installing any tunnel (fail safe, no unprotected tunnel). This is an approval decision.
- A successful clean disconnect removes the task after cleanup is verified complete.

## 3. How it stays independent of the UI process

- Task Scheduler launches the watchdog action directly as `SYSTEM`; it does not depend on
  the tray app, its message loop, timers or user session.
- The task is periodic; each run is a separate short-lived process that inspects durable
  state (state.json, service, adapter, routes/DNS, heartbeat) and exits.
- If the tray app exits without disconnecting, the scheduled task remains installed and
  keeps checking the tunnel.

## 4. How it detects an abandoned or unhealthy tunnel

- The active owner (tray monitor or a connect CLI process) refreshes the heartbeat file at a
  small interval (proposed: every 10 seconds).
- On each tick, the watchdog reads state.json, the `PIAConfigTunnel` service state, the
  `PIAConfigTunnel` adapter state, and the heartbeat age.
- Cases:
  - No state and no `PIAConfigTunnel` service/adapter: nothing to do; unregister the task
    and exit.
  - Heartbeat fresh (owner process alive): the owner's in-process monitor owns reconnect
    decisions; the watchdog does not race it. It only records a log line if resources look
    inconsistent.
  - Heartbeat stale (proposed: older than 90 seconds, i.e. three missed intervals) while
    state says connected: the owner process is presumed gone (crash, kill, UI closed without
    disconnect). The watchdog checks the tunnel: service running, adapter up, tunnel routes
    and DNS present, and (optional, proposed) a public-IP probe through the tunnel that
    matches the recorded exit IP / differs from the pre-connect baseline. If unhealthy, it
    runs safe recovery. If healthy, it keeps monitoring on later ticks rather than tearing
    down a working tunnel that was intentionally left connected.
  - Service stopped/missing or tunnel adapter missing while state says connected: unhealthy;
    recovery runs after a short grace (proposed: two consecutive ticks) to avoid racing a
    connect/disconnect operation.
- Exact intervals and whether the watchdog should attempt auto-reconnect for an orphaned
  tunnel or only restore the network are open approval points. The low-complexity proposal
  for v1 is cleanup-only recovery (restore normal internet, never unattended reconnect loops
  with possibly expired credentials); auto-reconnect stays the owner/tray feature.

## 5. How it performs safe recovery

- Recovery calls the same tested disconnect/cleanup path (`DisconnectCoreAsync`) inside
  `PiaConfig.exe watchdog`: stop/delete only `PIAConfigTunnel`, remove only routes/DNS owned
  by the current `PIAConfigTunnel` adapter (no stale ifIndex on another adapter), remove the
  endpoint `/32` owned by PIAConfig, delete `session.conf`, verify network capture before and
  after, and delete `state.json` only when cleanup is fully verified.
- A single-instance named mutex (`Global\PiaConfigTunnelWatchdogMutex`) prevents a watchdog
  run from overlapping an owner connect/disconnect operation; if the mutex is busy the tick
  exits and retries on the next interval.
- If cleanup is incomplete, the task stays installed, state.json is kept (it may still be
  needed), and the next tick retries with the same bounded 60-second cadence. No tight loop.
- All results are logged with existing sanitized `PC-*` log lines; no secrets are logged.
- Follow-up required in Phase 2 (found in Phase 0 verification): tray startup recovery
  currently detects leftovers from parsed state (`StateExists` is false for a corrupted
  state.json), so a corrupted state file can remain; the watchdog cleanup must check file
  existence and/or clean corrupted state explicitly.

## 6. How it stops after a clean disconnect

- The disconnect path removes the scheduled task only after `DisconnectCoreAsync` reports
  full success and the state file is removed.
- If the app crashes after cleanup but before removing the task, the next watchdog tick sees
  no state and no `PIAConfigTunnel` resources and unregisters the task itself.
- Uninstall removes the scheduled task before deleting the installed files.

## 7. How duplicate scheduled tasks or watchdog processes are prevented

- Fixed task name `PIAConfigTunnelWatchdog`; creation uses create-or-update semantics, never
  separate per-user tasks.
- Task settings: `MultipleInstances = IgnoreNew` (or equivalent Task Scheduler XML) so a
  long-running tick cannot start a second one.
- The exe takes a global named mutex at startup of the `watchdog` verb; if another run holds
  it, the new run exits immediately.
- Startup/upgrade verifies the existing task action points to the current exe path and
  updates it if the installed path/version changed; no duplicate names are created.

## 8. How it handles missing, corrupted or incomplete state.json

- Never trust a parsed state alone for existence checks: if the `PIAConfigTunnel` service or
  adapter exists while state.json is missing or invalid, run the safe fallback cleanup that
  removes only PIAConfig-owned resources (service, adapter named `PIAConfigTunnel`, routes
  and DNS on that adapter's current ifIndex, endpoint `/32` if recorded).
- Do not use a stale `TunnelIfIndex`/`EndpointIfIndex` to remove routes from another adapter;
  resolve the current `PIAConfigTunnel` adapter ifIndex before cleanup (implemented and
  unit/CI verified in commit `706e87a` and Phase 0 verification).
- Corrupted state.json is deleted only when cleanup is verified fully clean; otherwise it is
  kept and recovery retries on the next tick.

## 9. How it avoids modifying unrelated services, routes, DNS and adapters

- Only names starting with `PIAConfig` are touched; the cleanup script removes only routes
  and DNS of the current `PIAConfigTunnel` adapter and the endpoint `/32` owned by PIAConfig.
- No global IPv6 disable, no changes to other adapters, DNS servers, firewall rules or
  services. Future IPv6 firewall rules (Phase 1) will use a `PIAConfig`-prefixed ownership
  marker and the same cleanup/verification lifecycle.
- Before/after network snapshots are captured in the cleanup path and residual checks are
  reported; the watchdog only calls that path.

## 10. Installation, permissions, updates and removal security

- Task is created/updated/removed only by the elevated app (it already requires
  Administrator); it runs as `SYSTEM`, highest privileges, hidden, no stored credentials.
- Action path is the installed `%ProgramFiles%\PiaConfig\PiaConfig.exe` (admin-only
  directory), argument fixed to `watchdog`; task XML contains no secrets.
- Task ExecutionTimeLimit should be short (for example 2 minutes) so a hung watchdog cannot
  run forever; multiple-instance policy `IgnoreNew`; task works without a user logged in.
- On update, the app rewrites the task action if the exe path changed; uninstall and clean
  disconnect remove the task, and a stale task with no tunnel self-removes on its next run.
- The exe is currently not code-signed (same SmartScreen note as the installer); the
  watchdog runs the same installed binary that the user already trusts, and file ACLs in
  Program Files restrict replacement to Administrators.

## Open approval points

1. Cleanup-only recovery vs cleanup plus auto-reconnect for an orphaned tunnel.
2. Tick interval (60 s proposed), stale-heartbeat threshold (90 s proposed) and unhealthy
   grace (two ticks proposed).
3. Abort connect if the scheduled task cannot be created (proposed) vs warn and continue.
4. Whether exit-without-disconnect should leave the tunnel monitored by the watchdog (the
   proposed design does).
