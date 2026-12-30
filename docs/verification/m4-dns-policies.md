# M4: official `dns/policies` on the test controller (issue #43)

## Network 10.6.109

Observed 2026-12-29 (NZ) against CT 3009 rebuilt fresh on UniFi OS Server 6.0.24 (image digest
`sha256:c6a8a23d…`), no gateway or other device. Version read from
`/integration/v1/info`. The gateway runs 10.6.106, not 10.6.109. The rest of this file is the
10.5.67 run as recorded.

**Same verdict.**

- Wildcards: accepted for A and AAAA, refused for CNAME and TXT, by both APIs.
- One store: each API listed the other's records; update and delete crossed. The UUID was
  unchanged by a legacy update.
- `ttlSeconds`: omitted or `null` 400; 0 and 86400 accepted; 86401 400. A legacy record without
  `ttl` read as 0.
- A legacy body with `ttl`, `port`, `priority` and `weight`, as `UnifiStaticDnsRecord` serialises:
  200 for A, AAAA and CNAME; **400 for MX and TXT**. So the legacy client defect below still
  applies (inferred: the C# client was not run).

Not retried: the SRV, MX and `FORWARD_DOMAIN` crossings and duplicate handling. All test records
were deleted.

## Network 10.5.67

Observed 2026-12-23 (NZ) against CT 3009 `unifi-test`: **Network 10.5.67**, UniFi OS Server
5.1.42, no gateway. The issue assumes 10.6.x, so this controller is older.

## Verdict: migration is viable; no blocker found

Nothing forces it: the legacy methods work for the A records used here. **DNS resolution was
not tested** (no gateway), only what the two APIs accept and store.

| Question | Answer (observed) |
|---|---|
| Wildcard domains | **Accepted** for A and AAAA, by both APIs |
| Same records as `static-dns` | **Yes**, one store: create, update and delete in either show in the other |
| `ttlSeconds` omitted | 400 `ttlSeconds must not be null` (A record; explicit `null` too) |

## Wildcards

| Type | `dns/policies` | `static-dns` |
|---|---|---|
| A, AAAA | 201 | 200 |
| CNAME | 400 `domain must be valid domain` | 400 `Invalid Hostname` |
| TXT | 400 `domain must be valid domain` | 400 `Invalid Hostname` |

The CNAME and TXT refusals are the same on both sides, so they do not count against migrating.
A wildcard created through `static-dns` can be read and updated through `dns/policies`.
MX, SRV and forward-domain wildcards were not tried.

## One store, two id schemes

A record has a hex `_id` in `static-dns` and a UUID in `dns/policies`; neither response carries
the other's. A migrating client would match on type, domain and value. The UUID was unchanged
after a legacy update.

| `static-dns` | `dns/policies` |
|---|---|
| `key` | `domain` (SRV: `_service._protocol.domain` vs three fields) |
| `value` | `ipv4Address`, `ipv6Address`, `targetDomain`, `text`, `mailServerDomain`, `serverDomain`, `ipAddress` |
| `record_type` A, AAAA, CNAME, MX, TXT, SRV | `A_RECORD` … `SRV_RECORD` |
| `record_type` NS | `FORWARD_DOMAIN` |

All seven types crossed in both directions.

## TTL

- `ttlSeconds` 0 and 86400 are accepted; 86401 is 400. Legacy also caps `ttl` at 86400.
- A legacy A record created without `ttl` reads as `ttlSeconds: 0`.
- *Inferred:* a migrated client should default to 300, matching `UnifiStaticDnsRecord.Ttl`,
  so Homelab's optional TTL keeps its current value.
- MX, TXT, SRV and forward-domain have no TTL in the official schema. *Inferred:* AAAA and
  CNAME require it, as A does.

## Duplicates

An identical second official create is 400 `DNS policy with the same type and properties
already exists`. The same domain with a different address is 201.

## Defect to check in the legacy client

`static-dns` rejects fields a type does not use, even when they are 0: MX is 400 for `port`,
`ttl`, `weight`; TXT for `port`, `ttl`, `weight`, `priority`. A body with the fields and
defaults `UnifiStaticDnsRecord` always serialises (`ttl:300`, `port:0`, `weight:0`) was 200
for A and 400 for MX and TXT.

*Inferred:* `CreateStaticDnsAsync` cannot create MX or TXT records on this version. The C#
client was not run, AAAA, CNAME and SRV were not tried with that body, and 10.6.x may differ.

## Requests

```json
{"type":"A_RECORD","enabled":true,"domain":"*.m4-test.invalid","ipv4Address":"10.231.40.1","ttlSeconds":300}
{"key":"*.m4-legacy.invalid","value":"10.231.40.2","record_type":"A","enabled":true}
```

The first went to `POST I/sites/{siteId}/dns/policies` (201), the second to
`POST V/static-dns` (200). Each list then showed both.

## State left behind

All `m4-*` records were deleted. Final read: 0 static DNS records, 0 DNS policies.

The API keys used for M3 and M4 were revoked; the list is empty. **A revoked key keeps working
for a few seconds**: measured on a second key, 200 immediately after the delete and 401 at
15 s.

## Write log

Every `POST`, `PUT` and `DELETE` for this item, in order, including cleanup. `I` = `/proxy/network/integration/v1`, `L` = `/proxy/network/api/s/default`, `V` = `/proxy/network/v2/api/site/default`. Ids are elided and long messages cut.

```
POST   /proxy/users/api/v2/user/self/keys 200
POST   I/sites/{id}/dns/policies 201
POST   V/static-dns 200
POST   I/sites/{id}/dns/policies 400  ttlSeconds must not be null
POST   I/sites/{id}/dns/policies 400  ttlSeconds must not be null
POST   I/sites/{id}/dns/policies 201
DELETE I/sites/{id}/dns/policies/{id} 200
POST   I/sites/{id}/dns/policies 201
DELETE I/sites/{id}/dns/policies/{id} 200
POST   I/sites/{id}/dns/policies 400  ttlSeconds must be less than or equal to 86400
POST   V/static-dns 400  Validation failed for argument [1] in public com.ubnt.g.c.ai.AQTJZom com.ubnt.net.k.al.oiFBAnX.bUGnmQhkcUmRE(com.ubnt.data.rTAIkncETeEdJEiJAZN,co
PUT    I/sites/{id}/dns/policies/{id} 200
PUT    V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE I/sites/{id}/dns/policies/{id} 200
POST   I/sites/{id}/dns/policies 201
POST   I/sites/{id}/dns/policies 201
POST   I/sites/{id}/dns/policies 201
POST   I/sites/{id}/dns/policies 201
POST   I/sites/{id}/dns/policies 201
POST   I/sites/{id}/dns/policies 201
POST   I/sites/{id}/dns/policies 400  domain must be valid domain
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
POST   V/static-dns 200
POST   V/static-dns 200
POST   V/static-dns 200
POST   V/static-dns 200
POST   V/static-dns 200
POST   V/static-dns 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
DELETE V/static-dns/{id} 200
POST   I/sites/{id}/dns/policies 201
DELETE I/sites/{id}/dns/policies/{id} 200
POST   V/static-dns 200
PUT    I/sites/{id}/dns/policies/{id} 200
DELETE V/static-dns/{id} 200
POST   I/sites/{id}/dns/policies 201
DELETE I/sites/{id}/dns/policies/{id} 200
POST   V/static-dns 200
PUT    I/sites/{id}/dns/policies/{id} 200
DELETE V/static-dns/{id} 200
POST   I/sites/{id}/dns/policies 400  domain must be valid domain
POST   V/static-dns 400  Invalid Hostname
POST   I/sites/{id}/dns/policies 400  domain must be valid domain
POST   V/static-dns 400  Invalid Hostname
POST   I/sites/{id}/dns/policies 201
POST   I/sites/{id}/dns/policies 400  DNS policy with the same type and properties already exists
POST   I/sites/{id}/dns/policies 201
DELETE I/sites/{id}/dns/policies/{id} 200
DELETE I/sites/{id}/dns/policies/{id} 200
POST   V/static-dns 400  A record may not have a value set on the following parameters - port, priority, weight
POST   V/static-dns 400  MX record may not have a value set on the following parameters - port, ttl, weight
POST   V/static-dns 400  TXT record may not have a value set on the following parameters - port, ttl, weight, priority
POST   V/static-dns 200
DELETE V/static-dns/{id} 200
POST   V/static-dns 400  MX record may not have a value set on the following parameters - port, ttl, weight
POST   V/static-dns 400  TXT record may not have a value set on the following parameters - port, ttl, weight, priority
DELETE /proxy/users/api/v2/keys/{id} 200
POST   /proxy/users/api/v2/user/self/keys 200
DELETE /proxy/users/api/v2/keys/{id} 200
```
