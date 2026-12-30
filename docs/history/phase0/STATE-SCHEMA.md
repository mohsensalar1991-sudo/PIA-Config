# state.json schema validation

`state.json` is the connection snapshot used for cleanup and baseline restoration. A file that
is **syntactically valid JSON** is not necessarily a **semantically valid application state**:
`{}` or `{"status":"connected"}` parse as JSON and deserialize into defaults, but they do not
contain the fields required to authorize safe cleanup or DNS/route restoration. Such a file must
enter the same conservative recovery path as corrupt JSON.

## State file classification (`StateFileStatus`)

| Status | Meaning | Recovery behavior |
|---|---|---|
| `Missing` | `state.json` does not exist | Use actual PIAConfig resources and conservative recovery; no baseline restore |
| `Valid` | Valid JSON and passes every rule below | Normal validated state path (existing baseline/cleanup verification) |
| `CorruptJson` | File cannot be read or is not valid JSON syntax | Quarantine (atomic rename) and conservative recovery only |
| `InvalidState` | Valid JSON object, but fails semantic validation (with an explicit reason) | Quarantine (atomic rename, reason logged) and conservative recovery only |

Quarantined files are renamed in the same directory to `state.corrupt-<UTC>.json` (original bytes
preserved); only the newest 5 quarantine files are kept. Log event `PC-8144` records the new name
and validation reason. If quarantine fails (for example a Windows file-sharing lock), the original
file remains intact, an error is logged, cleanup stays conservative, and a later retry quarantines
it once the lock is released.

## Validation rules

Required fields (written on every connect, needed for identity, ownership or safe restoration):

- `status`: string, exactly `connecting` or `connected` (comparison is case-insensitive); no
  other status is persisted by the app. Allowed transition is `connecting` -> `connected`.
- `region`: non-empty string (connection metadata / reconnect identity).
- `serverIp`: valid IPv4 address.
- `serverCn`: non-empty string.
- `serverPort`: integer 1..65535.
- `peerIp`: valid IPv4 address (tunnel peer address).
- `dnsServers`: non-empty array of valid IPv4 addresses.
- `tunnelIfIndex`: integer >= 0; must be > 0 when `status` is `connected`.
- `endpointIp`: valid IPv4 address (endpoint `/32` route ownership).
- `endpointIfIndex`: integer > 0.
- `endpointNextHop`: valid IPv4 address.
- `baselineRoutes`: non-empty array of route snapshot entries
  `DestinationPrefix|NextHop|InterfaceIndex|RouteMetric` where DestinationPrefix is IPv4 CIDR
  (`a.b.c.d/0..32`), NextHop is IPv4, InterfaceIndex > 0 and RouteMetric >= 0.
- `baselineDns`: non-empty array of DNS snapshot entries `InterfaceIndex|ServerAddresses` where
  InterfaceIndex > 0 and ServerAddresses is either empty (`5|`, an interface captured with no
  servers) or a comma-separated list of valid IPv4 addresses.

Optional fields (documented reasons — not required for cleanup ownership):

- `baselinePublicIp`: may be empty (the pre-connect public-IP lookup can fail); if non-empty must
  be a valid IPv4 address.
- `exitPublicIp`: may be empty/absent (diagnostic only; not used to authorize cleanup); if
  non-empty must be a valid IPv4 address.
- `startedAtUtc` / `updatedAtUtc`: optional timestamps (diagnostic only); if present must be
  valid ISO/round-trip timestamps.

General rules:

- Root JSON value must be an object.
- Property names are matched case-insensitively (current files are camelCase); unknown extra
  properties are ignored for forward compatibility.
- Invalid interface indexes (`0`/negative), invalid IPv4 formats, malformed route/DNS snapshot
  entries and missing/empty baseline snapshots make the state `InvalidState` with a specific
  reason (for example `missing required field 'status'`, `field 'serverIp' is not a valid IPv4
  address`, `baselineRoutes entry 1 is malformed (invalid prefix length)`).
- No schema/version field exists today. `PiaState` and its serialized fields have not changed
  since the Phase 1 desktop core (`3ee1893`), so legitimate historical files pass validation; no
  silent migration or destructive conversion is performed. A future schema change should add a
  version and migration document first.

## Conservativeness on invalid state

Invalid/corrupt state never authorizes speculative cleanup:

- No use of default field values as ownership evidence.
- No baseline route or DNS restoration (`BaselineRoutes`/`BaselineDns` ignored).
- No stale `TunnelIfIndex`/`EndpointIfIndex` cleanup on unrelated adapters; only the current
  `PIAConfigTunnel` adapter ifIndex is used when it actually exists.
- No endpoint `/32` route deletion without valid ownership metadata.
- No DNS changes or DHCP-default guessing; unrelated routes, DNS and IPv6 routes are untouched.
- A healthy active tunnel is preserved when only the state file is invalid/missing.

`StateValidation.Validate` implements these rules; `StateStore.Inspect` classifies the file;
`RecoveryLogic.DecideStartupRecovery` and `ConnectionManager.DisconnectCoreAsync` apply the
same conservative path for `CorruptJson` and `InvalidState`.
