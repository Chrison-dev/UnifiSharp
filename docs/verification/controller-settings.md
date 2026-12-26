# Controller settings and remote syslog (0.5.1)

Observed 2026-12-27 (NZ) against CT 3009 `unifi-test`: UniFi OS Server 6.0.24, **Network
10.6.109**, no adopted device. Legacy API under `/proxy/network/api/s/default`, session login.
Only the `rsyslogd` setting was written.

## The controller merges

`PUT rest/setting/rsyslogd/{_id}` **merges** into the stored row. It does not replace it.

| Body sent (on a configured row) | Result |
|---|---|
| `{"port":5515}` | 200. Only `port` changed; every other key kept |
| `{"contents":["vpn"]}` (was two entries) | 200. Array replaced whole |
| `{"contents":[]}` | 200. Stored empty |
| `{"ip":null}` | 400 `api.err.InvalidPayload` / `InvalidValue`; nothing changed |
| `{"host":"192.0.2.99"}` (not a field) | **200, silently dropped** |
| `{"port":70000}` | 400, validation error naming `port` |
| `{"contents":["bogus"]}` | 400, validation error naming `contents` |
| `{"port":"514"}` | 200, stored as a string (a number is stored as a number) |

So a key cannot be removed through this path, and a misspelt key reports success.

The URL's `_id` does not select the row: `{"port":5516}` to `rest/setting/rsyslogd` (no id) and
`{"port":5517}` to `rest/setting/rsyslogd/000000000000000000000000` both updated `rsyslogd`.
The `{key}` segment did. A body whose `key` differs from the URL was not tried;
`ReplaceSettingRawAsync` refuses it before sending.

`GET get/setting/{key}` and `GET rest/setting/{key}` returned the same single row. An unknown key
is 400 `api.err.Invalid` on both.

## Field names

From the controller's own field schema (`api/fields/Setting.json` inside `ace.jar`), matching
what its web UI submits:

| Key | Allowed |
|---|---|
| `enabled`, `debug`, `this_controller`, `this_controller_encrypted_only`, `log_all_contents`, `netconsole_enabled` | boolean |
| `ip`, `netconsole_host` | string. There is **no `host` key** |
| `port`, `netconsole_port` | 1 to 65535 |
| `contents` | list of `device`, `client`, `firewall_default_policy`, `triggers`, `updates`, `admin_activity`, `critical`, `security_detections`, `vpn`, `gateway`, `access_points`, `switches` |

Before any target is configured the row holds only `_id`, `key`, `site_id`, `enabled`,
`this_controller`, `this_controller_encrypted_only` and `log_all_contents`.

## What the web UI sends for a remote server

Read from the 10.6.109 UI bundle, not captured from a browser: `enabled: true`,
`this_controller: false`, `ip`, `port`, `contents`, `log_all_contents` (true when all twelve are
selected), `debug`, `netconsole_*`, and `this_controller_encrypted_only: false`.
`this_controller: true` is its "keep logs in the Network application" choice.

`RemoteSyslog.With` sets the first six and leaves the rest, `this_controller_encrypted_only`
included, as the controller sent them. The UI offers `firewall_default_policy` only together
with `gateway`; the helper does not enforce that, and whether the controller does was not tested.

## Library run

From the untouched row: `GetSettingRawAsync`, `RemoteSyslog.With(row, "syslog.example.invalid",
5514, ["device", "client", "critical"])`, `ReplaceSettingRawAsync`, then read again. The re-read
equalled the object sent, and `this_controller_encrypted_only` stayed `true`.

**Not tested:** whether any log is actually delivered (no device, no syslog server), other
setting keys, other Network versions, or settings writes with an API key (session login only).

## State left behind

`rsyslogd` is back to its original seven keys and values; 34 settings as before. Because a
merge cannot remove the added keys, this took a `replaceOne` of that one document in the
controller's MongoDB, followed by an API `PUT` of the same values: the per-key reads kept
serving the old cached row until a write. CT 3009 and its container were not restarted.
