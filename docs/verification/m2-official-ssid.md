# M2: official `wifi/broadcasts` on the test controller (issue #41)

Observed 2026-12-23 (NZ) against CT 3009 `unifi-test`: **Network 10.5.67**, UniFi OS Server
5.1.42, no adopted device. Reached and authenticated as in M1 (SSH tunnel, `X-API-KEY`).
The issue is scoped to 10.6.x and the repo pins spec 11.0.97, so this controller is older.

## Verdict

**Yes, the official SSID path works on this controller. The client as committed in `b882328`
did not.** It could not create or switch to any WPA network. That was a real defect in the
client, fixed on this branch; two fixes, both re-run against the controller.

| # | Failure in `b882328` | Version gap or defect |
|---|---|---|
| 1 | Create of WPA2/WPA3 broadcast: 400 `WPA security combined with standard WiFi requires fast roaming setting`. The client left `fastRoamingEnabled` out | **Defect.** Neither 10.4.57 nor 11.0.97 marks the field required, so the specs do not predict it. *Inferred:* 10.6.x behaves the same |
| 2 | Narrowing two bands to one: 400 `band steering setting requires broadcasting on multiple bands`. Read-modify-write sent `bandSteeringEnabled` back; `false` is refused too | **Defect** in the read-modify-write. *Inferred:* not version-specific |

After the fixes, through `UnifiWifiClient`: list, create, get, update, delete, a 404 after
delete; creation of WPA2, WPA3, WPA2/WPA3 and open; changes WPA2 → WPA2/WPA3 → WPA3 → open →
WPA2; a `SPECIFIC` network and back to `NATIVE`. The CLI did create (with `--passphrase-env`),
update, list and delete, and its create output did not contain the passphrase.

**A controller with no AP accepts SSIDs**, so this can be tested in a container.

## Assumptions

| Assumption | Verdict | Observed |
|---|---|---|
| `arpProxyEnabled`, `bssTransitionEnabled`, `uapsdEnabled`, `multicastToUnicastConversionEnabled`, `advertiseDeviceName` created as `false` | **Holds** | Omitting any one is 400 `must not be null`; `false` and `true` are both accepted and read back. Whether `false` is what the UniFi UI would choose was **not** observed |
| Omitted network means `NATIVE` | **False** | Omitting `network` is 400 for open, WPA2 and WPA3. The client always sends it, so no change was needed |
| WPA2 personal requires a passphrase | **Holds** | 400 `requires exactly one of [preshared keys setting, all of [network setting, passphrase setting]]`. Under 8 characters is also 400 |
| A masked passphrase from GET might be written back | **Not triggered here** | GET, create and update return the passphrase in clear (admin key), and it was unchanged after official updates. The list omits it |

The mask risk itself is real: a PUT with `********` or bullets is **200 and stored literally**
as the new passphrase. The client refuses an update when GET returns no passphrase, but would
pass a mask through. A PUT without the passphrase is 400 and keeps the stored one. A key with
fewer rights was not tried.

## Legacy fields across an official update (`rest/wlanconf`)

One field per fresh SSID: set it by legacy PUT, then send the official GET body straight back.

| Field | Set to | After official PUT |
|---|---|---|
| `radius_das_enabled` | `true` | **reset to `false`** |
| `minrate_ng_advertising_rates` | `true` | **reset to `false`** |
| `is_guest`, `enhanced_iot` | `true` | kept |
| `dtim_mode`, `group_rekey` | `custom`, `1234` | kept |

So the official update **does not preserve everything** the legacy API can set. *Inferred:*
the reset fields belong to official settings the body leaves out (RADIUS, basic data rates).

Also seen, less controlled:

- With several fields set at once, `is_guest: true` was reset to `false`. It survived alone;
  the difference is unexplained.
- `p2p`, `b_supported` and `wpa_enc`, which new documents lack but legacy PUT accepts, were
  dropped.
- `short_id` and `x_iapp_key` change on every official PUT, including a no-op one.
- *Inferred:* `no2ghz_oui` is the legacy form of `bandSteeringEnabled`; the official view read
  `true` after a legacy write that set it.

For #36: single-field **legacy** PUTs changed only the field sent (merge), except that setting
`enhanced_iot` also changed `wlan_band`/`wlan_bands`. The official PUT is a full replacement.

## Against the design

- Read-modify-write is sound for the fields the official schema models. It can still fail where
  one setting depends on another (band steering); only that pair is handled.
- The published schema understates what the controller requires.
- The controller's error messages reach the caller through `UnifiWifiException`.
- The default network cannot be named as `SPECIFIC`
  (`referencing-default-network-not-allowed`); use `NATIVE`.
- A legacy `vlan-only` network appears officially as `UNMANAGED` with the same `vlanId`,
  and an SSID binds to it (relevant to #35).

## Not tested

Network 10.6.x; anything needing an AP (whether clients can join); IoT-optimised, enterprise,
hotspot and preshared-key broadcasts; 6 GHz; a non-default site.

## State left behind

Created and then deleted: every SSID (all `m2-*`), one `vlan-only` network `m2-vlan`
(VLAN 30, legacy API), and one API key `m2-verification`. Final read: 0 SSIDs, only the
`Default` network, 0 devices, 0 API keys. CT 3009 and the container were not stopped or
restarted. No device was adopted.

## Requests

`POST /api/auth/login` and the key routes are UniFi OS; `I` is
`/proxy/network/integration/v1`, `L` is `/proxy/network/api/s/default`, `{site}` and `{id}`
are elided. Passphrases and keys are not recorded. Not captured: the CLI runs, and the first
client run on unmodified `b882328` (its failing create is repeated as the last raw probe). The one
401 is the cleanup script sending a session cookie along with the key (*inferred*).

### Raw probes, key lifecycle and legacy reads/writes

```
POST   /api/auth/login 200
GET    /proxy/users/api/v2/user/self/keys 200
POST   /proxy/users/api/v2/user/self/keys 200
GET    I/info 200
GET    I/sites 200
GET    I/sites/{site}/wifi/broadcasts 200
GET    I/sites/{site}/networks 200
GET    I/sites/{site}/devices 200
GET    L/rest/wlanconf 200
GET    L/stat/device-basic 200
GET    L/rest/wlangroup 200
GET    L/rest/usergroup 200
GET    /proxy/network/v2/api/site/default/apgroups 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 400  arpProxyEnabled must not be null
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 400  bssTransitionEnabled must not be null
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 400  uapsdEnabled must not be null
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 400  multicastToUnicastConversionEnabled must not be null
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 400  advertiseDeviceName must not be null
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 400  WPA2 personal security requires exactly one of [preshared keys setting, all of [network setting, passphrase setting]]
POST   I/sites/{site}/wifi/broadcasts 400  WPA2 personal security requires exactly one of [preshared keys setting, all of [network setting, passphrase setting]]
POST   I/sites/{site}/wifi/broadcasts 400  securityConfiguration.passphrase size must be between 8 and 63
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 400  WPA security combined with standard WiFi requires fast roaming setting
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts 200
POST   I/sites/{site}/wifi/broadcasts 400  open security requires network setting
POST   I/sites/{site}/wifi/broadcasts 400  WPA3 personal security requires network setting
GET    I/sites/{site}/wifi/broadcasts 200
GET    I/sites/{site}/wifi/broadcasts 200
GET    L/rest/wlanconf 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    L/rest/wlanconf/{id} 400  api.err.HandoffSuggestionsIncompatibleWithIot
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 400  band steering setting requires broadcasting on multiple bands
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 400  band steering setting requires broadcasting on multiple bands
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 400  band steering setting requires broadcasting on multiple bands
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts 200
GET    L/rest/wlanconf 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 400  api.err.HandoffSuggestionsIncompatibleWithIot
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts 200
GET    L/rest/wlanconf 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    L/rest/wlanconf 200
PUT    L/rest/wlanconf/{id} 200
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    L/rest/wlanconf 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 400  WPA2 personal security requires exactly one of [preshared keys setting, all of [network setting, passphrase setting]]
GET    L/rest/wlanconf 200
GET    I/sites/{site}/wifi/broadcasts 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts 200
GET    L/rest/wlanconf 200
POST   L/rest/networkconf 200
GET    I/sites/{site}/networks 200
DELETE L/rest/networkconf/{id} 200
GET    I/sites/{site}/networks 200
GET    I/sites/{site}/wifi/broadcasts 200
GET    L/rest/wlanconf 200
POST   I/sites/{site}/wifi/broadcasts 400  WPA security combined with standard WiFi requires fast roaming setting
POST   /api/auth/login 200
GET    I/sites/{site}/wifi/broadcasts 401  Missing Credentials
POST   /api/auth/login 200
GET    /proxy/users/api/v2/user/self/keys 200
GET    L/rest/wlanconf 200
GET    L/rest/networkconf 200
GET    L/stat/device-basic 200
DELETE /proxy/users/api/v2/keys/{id} 200
GET    /proxy/users/api/v2/user/self/keys 200
```

### Client run 1, after fix 1 (stopped at the band-steering failure)

```
GET    I/sites?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 400  band steering setting requires broadcasting on multiple bands
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts/{id} 404  Requested resource does not exist
```

### Client run 2, after fix 2, then run 3 (stopped at the default network, then complete)

```
GET    I/sites?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 400  referencing default network is not allowed
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts/{id} 404  Requested resource does not exist
GET    I/sites?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
POST   I/sites/{site}/wifi/broadcasts 201
GET    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts/{id} 200
PUT    I/sites/{site}/wifi/broadcasts/{id} 200
POST   I/sites/{site}/wifi/broadcasts 201
POST   I/sites/{site}/wifi/broadcasts 201
POST   I/sites/{site}/wifi/broadcasts 201
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
DELETE I/sites/{site}/wifi/broadcasts/{id} 200
GET    I/sites/{site}/wifi/broadcasts?offset=0&limit=200 200
GET    I/sites/{site}/wifi/broadcasts/{id} 404  Requested resource does not exist
```

