# M3: official network writes on the test controller (issue #42)

## Network 10.6.109

Observed 2026-12-29 (NZ) against CT 3009 rebuilt fresh on UniFi OS Server 6.0.24 (image digest
`sha256:c6a8a23d…`), no gateway or other device. Version read from
`/integration/v1/info`. The gateway runs 10.6.106, not 10.6.109. The rest of this file is the
10.5.67 run as recorded.

**Same verdict.** Official updates of `UNMANAGED` networks still remove the legacy-only keys:

- A no-op official PUT removed `dhcpd_dns_*`, `dhcpd_boot_*`, `domain_name` and `igmp_snooping`,
  and kept `dhcpguard_enabled` and `dhcpd_ip_1`. The control network kept all of them through a
  legacy PUT, then lost the same ones to the official PUT.
- Official `GATEWAY` create and update: 400, no gateway on the site. `SWITCH` create: 400,
  `deviceId must not be null`. Still undecided for gateway-managed networks.
- A legacy `{_id,name}` PUT on a corporate network changed only the name (it merges). Partial
  bodies on a VLAN-only network were not retried.
- `external_id` equalled the official `id` for every network compared (3).
- A legacy `vlan-only` create read back as `UNMANAGED`.

Not retried: the SSID reference checks. All `m3-*` networks were deleted.

## Network 10.5.67

Observed 2026-12-23 (NZ) against CT 3009 `unifi-test`: **Network 10.5.67**, UniFi OS Server
5.1.42, **no gateway or other device**. Reached and authenticated as in M1 (SSH tunnel,
`X-API-KEY`). The issue assumes 10.6.x, so this controller is older.

## Verdict: undecided for gateway-managed networks; keep updates on the legacy adapter

The question that gates migration (does DHCP DNS survive an official update of a
gateway-managed network?) **cannot be tested here**: the controller refuses the update
without a gateway.

| Operation | `UNMANAGED` (VLAN-only) | `GATEWAY` (corporate) | `SWITCH` |
|---|---|---|---|
| Official create | 201 | 400 `gateway-not-found-on-site` | 400 `deviceId must not be null` |
| Official update | 200, **drops legacy-only keys** | 400 `gateway-not-found-on-site` | not testable |
| Official delete | 200 | 200 | not testable |

The two refusals are **environment limits** (no gateway, no switch), not a version gap or a
verdict on the API.

*Inferred:* VLAN-only create and delete could migrate on their own. An official update of a
VLAN-only network should not replace the raw legacy write.

## Unmodelled fields across an official update

VLAN-only network, keys set by legacy `PUT rest/networkconf/{id}`, then the official GET
body (without `id`, `metadata`, `default`) sent straight back:

| Legacy key | After official PUT |
|---|---|
| `dhcpd_dns_enabled`, `dhcpd_dns_1`, `dhcpd_dns_2` | **removed** |
| `domain_name`, `igmp_snooping` | **removed** |
| `dhcpd_boot_enabled`, `dhcpd_boot_server`, `dhcpd_boot_filename` | **removed** |
| `dhcpguard_enabled` + `dhcpd_ip_1` (official `dhcpGuarding`) | kept |

Control, on a second network with the same kinds of key: a full legacy PUT, unchanged and
then renamed, kept all of them. The official no-op PUT then removed them. So the removal comes
from the official update, not from the controller tidying the document on any write.

Limits of this result:

- These keys may do nothing on a VLAN-only network. It shows the official PUT rebuilds the
  document rather than merging; it does **not** show what happens to a corporate network.
- *Inferred:* a gateway-managed update keeps DHCP DNS, because the official GET of a corporate
  network returns it as `ipv4Configuration.dhcpConfiguration.dnsServerIpAddressesOverride`
  (observed). Whether keys the schema does not model survive there is unknown.

**What would settle it:** on a 10.6.x controller with a gateway, a scratch corporate network with
DHCP DNS and several legacy-only keys, an official no-op PUT, and a `rest/networkconf` diff. A
10.6.x gateway container is expected soon; run it there. **No test against the live gateway**
(decided 2026-12-23). Network updates stay on the legacy adapter until then.

## `management: UNMANAGED` and #35

All observed:

- Official create of `{management:"UNMANAGED", name, enabled, vlanId}` gives a legacy document
  with `purpose: "vlan-only"`, `vlan`, `vlan_enabled: true` and no subnet or DHCP keys.
- Legacy create of `{name, purpose:"vlan-only", vlan:"38", vlan_enabled:true}` (the client's
  field shape) is 200 and reads officially as `UNMANAGED`. The C# client itself was not run.
- An official SSID bound to the officially created network (`SPECIFIC`) has `networkconf_id`
  equal to that network's legacy `_id`.
- Official delete while the SSID referenced it: 400, asking for `cascade=true`; the network
  stayed. `/references` listed the SSID. Cascade was not tried.

## Ids: legacy documents carry the official UUID

Every `rest/networkconf` document seen had `external_id` equal to the official network `id`,
including `Default`. #42 says the spec declares no mapping between the hex `_id` and the UUID;
the legacy read provides one. *Inferred:* 10.6.x does the same.

## For #39 (legacy `PUT rest/networkconf/{id}`)

On a **corporate** network the legacy PUT **merged**: `{_id,name}` changed only the name, and
single-purpose bodies changed only `dhcpd_leasetime`, `domain_name` or `dhcpd_dns_2`. Omitted
keys were all kept. A body with only `mdns_enabled: false` was 200 and changed nothing.

On a **VLAN-only** network every partial body tried was 400 `api.err.MissingIPAddress`, even
with `purpose: "vlan-only"`. Full bodies were accepted.

This contradicts the "full replacement" comment in `UnifiLegacyClient`, for corporate networks
on 10.5.67 only. #39 is not closed by this.

## Requests

Official create bodies:

```json
{"management":"UNMANAGED","name":"m3-unmanaged","enabled":true,"vlanId":31}

{"management":"GATEWAY","name":"m3-gw","enabled":true,"vlanId":33,"internetAccessEnabled":true,
 "isolationEnabled":false,"mdnsForwardingEnabled":false,"cellularBackupEnabled":false,
 "ipv4Configuration":{"autoScaleEnabled":false,"hostIpAddress":"10.231.33.1","prefixLength":24,
  "dhcpConfiguration":{"mode":"SERVER","ipAddressRange":{"start":"10.231.33.6","stop":"10.231.33.200"},
   "leaseTimeSeconds":7200,"dnsServerIpAddressesOverride":["10.231.33.53","10.231.33.54"],
   "domainName":"m3.invalid","pingConflictDetectionEnabled":true}}}
```

The corporate network used for read, update and delete was created through the legacy API
(`purpose: corporate`, its own subnet, DHCP server and two DHCP DNS servers).

A legacy PUT carrying `network_isolation_enabled: true` on a VLAN-only network is 400
`api.err.NetworkIsolationAppliedOnNonCorporateNetwork`.

## State left behind

All `m3-*` networks and the `m3-ssid` broadcast were deleted. Final read: only `Default`, 0
SSIDs, 0 static DNS records, 0 devices, 0 API keys.

## Write log

Every `POST`, `PUT` and `DELETE` for this item, in order, including cleanup. `I` = `/proxy/network/integration/v1`, `L` = `/proxy/network/api/s/default`, `V` = `/proxy/network/v2/api/site/default`. Ids are elided and long messages cut.

```
POST   /proxy/users/api/v2/user/self/keys 200
POST   I/sites/{id}/networks 201
PUT    I/sites/{id}/networks/{id} 200
POST   I/sites/{id}/networks 400  No gateway found on the site for gateway-managed network
POST   L/rest/networkconf 200
PUT    I/sites/{id}/networks/{id} 400  No gateway found on the site for gateway-managed network
PUT    L/rest/networkconf/{id} 400  api.err.NetworkIsolationAppliedOnNonCorporateNetwork
PUT    I/sites/{id}/networks/{id} 200
PUT    I/sites/{id}/networks/{id} 200
PUT    L/rest/networkconf/{id} 200
PUT    I/sites/{id}/networks/{id} 200
PUT    I/sites/{id}/networks/{id} 200
POST   I/sites/{id}/networks 400  deviceId must not be null
PUT    L/rest/networkconf/{id} 400  api.err.MissingIPAddress
PUT    L/rest/networkconf/{id} 400  api.err.MissingIPAddress
PUT    L/rest/networkconf/{id} 400  api.err.MissingIPAddress
PUT    L/rest/networkconf/{id} 200
PUT    L/rest/networkconf/{id} 200
PUT    L/rest/networkconf/{id} 200
PUT    L/rest/networkconf/{id} 200
PUT    L/rest/networkconf/{id} 200
PUT    L/rest/networkconf/{id} 400  api.err.MissingIPAddress
POST   L/rest/networkconf 200
POST   I/sites/{id}/wifi/broadcasts 201
DELETE I/sites/{id}/networks/{id} 400  Selected network is referenced by other resources. Deleting it will remove those resources or reassign them to a default network. S
DELETE I/sites/{id}/wifi/broadcasts/{id} 200
DELETE I/sites/{id}/networks/{id} 200
DELETE I/sites/{id}/networks/{id} 200
DELETE I/sites/{id}/networks/{id} 200
POST   L/rest/networkconf 200
PUT    L/rest/networkconf/{id} 200
PUT    L/rest/networkconf/{id} 200
PUT    L/rest/networkconf/{id} 200
PUT    I/sites/{id}/networks/{id} 200
DELETE I/sites/{id}/networks/{id} 200
DELETE /proxy/users/api/v2/keys/{id} 200
POST   /proxy/users/api/v2/user/self/keys 200
DELETE /proxy/users/api/v2/keys/{id} 200
```
