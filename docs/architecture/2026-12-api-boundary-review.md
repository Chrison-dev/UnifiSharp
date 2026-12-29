# API boundary review (December 2026)

Does the split of generated `.Api`, hand-written runtime and Legacy adapter still fit, now that
the official API documents writes for some of what Legacy covers?

## Outcome (updated 29 December)

Option A was adopted. PR #33 was closed, SSIDs are built on the official API (#47) and the pin
is on 11.0.97 (#44). The text below is the review as written on 23 December, before any
controller test. The tests (#39–#43, on Network 10.5.67) changed three things:

- **The ids do map.** Each `rest/networkconf` document has `external_id` equal to the official
  network `id`. The claim below that nothing maps them is wrong.
- **Network updates stay legacy:** an official VLAN-only update drops DHCP DNS.
- **A legacy `networkconf` PUT merges** omitted keys on a corporate network.

Static DNS can move (wildcards are accepted and both APIs share one store), but nothing needs it
to. An API key can be created on the test controller, so official writes can be tested there.

## Recommendation

- **Keep the three layers and the current packages.** Move the *boundary*, not the projects.
- **New writes go to the official API** where it documents them, starting with SSIDs.
- **Migrate an existing Legacy resource only after its official path is proven** on a controller.
- **Don't merge PR #33.** Rebuild SSID support on `wifi/broadcasts`.
- **Move the spec pin to 11.0.97** as its own PR. It is a small change, not a pure rename.

"Documented" means it is in the OpenAPI spec. Nothing below was run against a controller.

## What the evidence says

- 10.4.57 (committed) and 11.0.97 have the same 73 operations on 44 paths.
- ADR-0003 expected Legacy to cover firewall rules and port profiles. It covers neither:
  firewall policies went to the official API (`UnifiFirewallClient`), and there are no port
  profiles. What Legacy really holds is mostly what the official API has no operation for.
- `main` has two resources that overlap the official API (networks, static DNS). SSIDs are a
  third, but only on the PR #33 branch.
- The two APIs use different ids (hex `_id` against UUID), and the spec has no field that maps one
  to the other. NAT rules (`in_interface`) and reservations (`network_id`) need the hex id, so
  **Legacy network reads stay whatever happens to network writes**.
- The Homelab consumer (`Chrison.UnifiSharp` 0.4.0-preview.16) calls Legacy for port forwards,
  NAT, reservations, static DNS and DHCP DNS. It has no non-test caller of
  `CreateNetworkAsync`, `DeleteNetworkAsync` or the firewall-group methods.
- The test container cannot mint API keys (README, "Legacy adapter auth"; Homelab
  `.containers/unifi/README.md`). The official API authenticates with `X-API-KEY`, so **moving a
  write to it can lose container test coverage**. See M1.

## Resource by resource

| Resource | Legacy ops | Official ops | Recommendation | Breaks public API? |
|---|---|---|---|---|
| Port forwards | list, create, update, delete | none | Keep legacy | No |
| Custom NAT rules | list, create, update, delete, names | none | Keep legacy | No |
| Firewall groups | list, create, delete | none (`traffic-matching-lists` is a different object) | Keep legacy, add nothing | No |
| Known clients / reservations | list, create, update | connected clients: get and actions only | Keep legacy | No |
| Networks: create, delete | create, delete | create, update, delete, references | Migrate after M3 | Yes, when the legacy methods are removed |
| Networks: reads, DHCP DNS | list, list raw, get raw, replace raw | list, get, update (`dnsServerIpAddressesOverride`, max 4) | Keep legacy (ids; raw write keeps unmodelled fields) | No |
| Static DNS | list, create, update, delete | `dns/policies` full CRUD | Migrate after M4 | Yes, when removed |
| SSIDs | none on `main`; PR #33 adds four | `wifi/broadcasts` full CRUD | Build on official | No (unreleased) |
| Firewall policies | none | full CRUD plus ordering | Already official | No |

Nothing is recommended for dropping now.

"Migrate" means: add the official client next to the legacy methods, mark those methods
`[Obsolete]` with the replacement named, and remove them a minor version later (the library is
pre-1.0).

Notes on the two migrations:

- **Static DNS.** Homelab depends on wildcard records (`*.lab.chrison.dev`). The `domain` field
  has no documented pattern, so wildcard support is unknown. `ttlSeconds` is required officially
  and optional in Homelab's declarations, so the new client needs a default.
- **Networks.** The official update is a PUT of the typed object. Whether it keeps fields the
  schema does not model is unknown, so DHCP DNS stays on the raw legacy write. A VLAN-only
  network (#35) looks like `management: UNMANAGED` with `name`, `enabled` and `vlanId`.

## Layering options

Costs are rough sizes of code and tests, not measured.

### A. Keep the layout, add official clients beside `UnifiFirewallClient` (recommended)

- SSIDs, then static DNS and network create/delete, each as a small hand-written client in
  `UnifiSharp`.
- Legacy stays a namespace inside `Chrison.UnifiSharp`.
- Replace the class-level `[Obsolete]` on `UnifiLegacyClient` with per-method attributes where a
  proven replacement exists. Today it warns on NAT and port forwards, which have none.
- Cost: about 500–650 lines for SSIDs, 300–450 for static DNS, 200–300 for networks.
- Breakage: none until legacy methods are removed.

### B. Split Legacy into `Chrison.UnifiSharp.Legacy`

- Cost: a new project and package, publishing setup, versioning, and moving tests. Consumers add
  a package reference, unless `UnifiSharp` depends on it and forwards the types, which keeps the
  dependency the split was meant to remove.
- Buys: an official-only install. No consumer has asked for one, and Homelab needs both.
- Breakage: yes.

### C. Move networks, SSIDs and static DNS to official now and delete the legacy methods

- Cost: all of A at once, plus a Homelab change for ids and static DNS.
- Breakage: yes, on write paths that have never been run.

**Why A.** Legacy is not shrinking to nothing: port forwards, NAT, reservations and firewall
groups have no official operation and the spec shows none arriving. It is a permanent second
adapter, so a package boundary buys little and "delete the namespace" (its current doc comment)
will not happen. A spends effort only where a capability is added or a replacement is proven.

**The three projects.** `.Api` still earns its place: `UnifiDiscovery` and PowerOrchestrator use
it, and it is cheap because it is generated. The write clients need not go through it
(`UnifiFirewallClient` already does not).

## PR #33

**Verdict: don't merge. Close it as superseded and rebuild on `wifi/broadcasts`.** Its field
names, required ids and update behaviour are all inferred (its own description says so). The
official path is just as untested, but its shape is published by Ubiquiti.

### The two models

| Concern | `UnifiWlan` (PR #33, `rest/wlanconf`) | Official "Wifi broadcast create or update" |
|---|---|---|
| Shape | flat, snake_case, all nullable | structured, discriminated by `type` (`STANDARD`, `IOT_OPTIMIZED`) |
| Security | `security` + `wpa_mode` + `wpa3_support` + `wpa3_transition` + `pmf_mode` | `securityConfiguration.type`: `OPEN`, `WPA2_PERSONAL`, `WPA3_PERSONAL`, `WPA2_WPA3_PERSONAL` and three enterprise variants |
| Passphrase | `x_passphrase` | `securityConfiguration.passphrase`, 8–63 characters |
| Network | `networkconf_id` (hex) | `network`: `NATIVE`, or `SPECIFIC` + `networkId` (UUID) |
| Which APs | `ap_group_ids`, `ap_group_mode` | `broadcastingDeviceFilter` (devices or device tags), optional |
| Rate-limit group | `usergroup_id` | no equivalent |
| Bands | `wlan_bands` | `broadcastingFrequenciesGHz` (2.4, 5, 6) |
| Other | `hide_ssid`, `l2_isolation`, `is_guest` | `hideName`, `clientIsolationEnabled`, `hotspotConfiguration` |
| Create | send what you set | many required booleans, including `arpProxyEnabled`, `bssTransitionEnabled` |
| Update | partial PUT, merge behaviour unknown | documented as a full update |

Effect on open issues, if the official path holds up:

- #34 (user and AP group lists) is not needed.
- #35 (VLAN-only network) becomes an `UNMANAGED` network on the official API.
- #36 (merge or replace) is replaced by read-modify-write on a PUT.

### Shape of the rework

A `UnifiSharp.Wifi` client in the style of `UnifiFirewallClient`: a typed spec for the supported
subset, JSON mapping, and updates that read the current object and change only managed keys.

Do not simply expose the generated models. In a scratch check they serialized and parsed the
polymorphic body correctly, but:

- the builders have no error mappings, so the controller's error message is lost;
- `radiusConfiguration` is generated as `UntypedNode`;
- discriminator strings must be set by hand.

Keep from PR #33: passphrase masking, redaction of error bodies, `--passphrase-env`, and the test
structure. The GET details schema also returns the passphrase, so masking still matters.

**Cost:** about 500–650 lines with tests and CLI, against 321 added in PR #33. About one worktree
agent session (estimate: 30–60 minutes), not counting live verification. Read the result as
untested against a controller until M1 and M2 are done.

## Spec pin: 10.4.57 → 11.0.97

Operations are identical. The rest is not:

- 16 schemas changed, 2 added, 1 removed.
- Switch stacks: `members` became `units`, and `IntegrationSwitchStackMemberDto` is gone. **That
  breaks `Chrison.UnifiSharp.Api` consumers who use it**, and the version number (which tracks
  UniFi) does not signal it.
- Firewall policies gain `reportFlowEnabled`: optional on write (defaults to true), required in
  responses.
- Wireless radios gain `txPowerMode` (required), 0.9 GHz and `802.11ah`; LAG members moved between
  schemas; more mDNS service names.
- `servers` changed, so the generated default base URL is now the `api.ui.com` cloud connector.
  `UnifiApi.Create` sets `BaseUrl` itself, so it is unaffected; code that builds
  `UnifiApiClient` directly and leaves `BaseUrl` empty would now point at the cloud.

Checked in a scratch copy: it builds with 0 errors and the tests give 146 passed, 13 skipped
(container tests), 0 failed. The work is the schema file, `OpenApiFile`, `VersionPrefix`, README.

The controller this was last checked against runs Network 10.6.106, between the two specs, so
some 11.0.97 fields may be absent there.

**Found on the way:** `UnifiFirewallClient.UpdateAsync` is a full PUT and does not send
`reportFlowEnabled`. On a controller that supports the field, updating a policy would turn
reporting back on for someone who had switched it off. Inferred from the spec; worth its own issue.

## What would change these answers

| # | Measurement | Settles |
|---|---|---|
| M1 | On CT 3009: can an API key be created, or does `/integration` accept the session cookie? | Whether official writes can be tested in a container. If neither, they can only be checked on the live gateway, which ADR-0003 rules out without your say-so. |
| M2 | SSID create, get, update, delete on 10.6.x; compare `rest/wlanconf` before and after an update. | Whether the PR #33 rework is sound, and whether unmodelled fields survive. Needs to be checked whether a controller with no AP accepts SSIDs. |
| M3 | Official network create and delete, and an update, diffing `rest/networkconf`. | Network migration, and whether DHCP DNS could move too. A container has no gateway, so gateway-managed networks may not be testable there. |
| M4 | Create `*.x` through `dns/policies`; check that records made through `static-dns` are listed, and the reverse. | Static DNS migration. If wildcards are refused, it stays legacy. |

If M2 fails (the official SSID write does not work on 10.6.x), PR #33 becomes the fallback.

## Assumed, not verified

- That any official write operation works, on any controller.
- That `dns/policies` and `static-dns` are the same records, and that wildcards are accepted.
- That `wifi/broadcasts` needs no user or AP group (only that the schema has no required one).
- That no hidden mapping exists between `_id` and UUID; the spec declares none.
- That Ubiquiti has no plans for port-forward or NAT operations (only that 11.0.97 has none).
- That `UNMANAGED` is the official form of a VLAN-only network.
- The `reportFlowEnabled` reset described above.
- That the consumers found (Homelab, PowerOrchestrator, this CLI) are the only ones; the package
  is public on NuGet.
- That the 11.0.97 file in the evidence folder matches what Ubiquiti publishes (provided, not
  re-fetched).
- Line counts and time estimates.

## Stale text to fix separately

- README "Write coverage caveat" ("starts read-only").
- README projects table: library version `0.1.0` (the csproj says `0.4.0`).
- `UnifiLegacyClient` summary and `[Obsolete]` message ("rolling out through 2026").
- The diagram labels `UnifiSharp.Legacy` as if it were a separate package.
- ADR-0003 (Homelab repo): the adapter is a lasting part of the design, not a stopgap.
- `UnifiLegacyClient` says a `networkconf` PUT is a full replacement; Homelab's
  `UnifiNetworkDns.cs` says the controller merges omitted keys. One of them is wrong.
