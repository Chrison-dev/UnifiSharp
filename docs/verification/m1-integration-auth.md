# M1: authenticating to `/integration` on the test controller (issue #40)

## Network 10.6.109

Observed 2026-12-29 (NZ) against CT 3009 rebuilt fresh on UniFi OS Server 6.0.24 (image digest
`sha256:c6a8a23d…`), no gateway or other device. Version read from
`/integration/v1/info`. The gateway runs 10.6.106, not 10.6.109. The rest of this file is the
10.5.67 run as recorded.

**Same three answers.** A key was minted through `POST /proxy/users/api/v2/user/self/keys` and
revoked afterwards. Session cookie on `/integration`: 401, with and without the CSRF token.
`X-API-KEY`: 200 on `/integration` and on the legacy API; a bogus key: 401. The other key delete
routes were not retried.

## Network 10.5.67

Observed 2026-12-23 (NZ) against CT 3009 `unifi-test`, through an SSH tunnel to
`https://127.0.0.1:8443`. TLS validation was off (self-signed certificate).

| Question | Verdict |
|---|---|
| (a) API key mintable programmatically | **Yes** |
| (b) Session cookie accepted on `/integration` | **No** (401, with or without the CSRF token) |
| (c) `X-API-KEY` accepted on `/integration` | **Yes** |

So official-API calls can be authenticated against a throwaway controller without the UI.

## Versions

- UniFi OS Server: `5.1.42` (`GET /api/system`, `hardware.firmwareVersion`)
- Network Application: `10.5.67` (`stat/sysinfo` and `/integration/v1/info`)

#41-#43 are scoped to Network 10.6.x. This controller is older, so their endpoints and
payloads are **not** verified by this result.

## Requests

First-run setup and login, with the `UnifiContainerFixture` throwaway credentials:

| Request | Result |
|---|---|
| `GET /api/system` (before setup) | 200, `isSetup: false` |
| `POST /api/setup` `{name, username, password}` | 200 |
| `POST /api/auth/login` `{username, password}` | 200, `TOKEN` cookie and `x-csrf-token` |
| `GET /proxy/network/api/s/default/rest/portforward` (cookie) | 200 |

Integration API before any key existed:

| Request | Result |
|---|---|
| `GET /proxy/network/integration/v1/sites` and `/info`, no credentials | 401 `api.authentication.missing-credentials` |
| Same, cookie only | 401, same code |
| Same, cookie + `X-CSRF-Token` | 401, same code |

Key lifecycle (cookie + `X-CSRF-Token`):

| Request | Result |
|---|---|
| `GET /proxy/users/api/v2/user/self/keys` | 200, empty list |
| `POST /proxy/users/api/v2/user/self/keys` `{"name":"m1-verification"}` | 200, key in `data.full_api_key` (32 chars) |
| `DELETE /proxy/users/api/v2/keys/{id}` | 200; the list is empty afterwards |

`DELETE` under `user/self/keys/{id}`, `user/{userId}/keys/{id}` and `user/keys/{id}` returns 404.

With the new key, no cookie:

| Request | Result |
|---|---|
| `GET /proxy/network/integration/v1/info` | 200, `{"applicationVersion":"10.5.67"}` |
| `GET /proxy/network/integration/v1/sites` | 200, one site (`default`) |
| `GET /proxy/network/api/s/default/rest/portforward` (legacy) | 200 |
| `GET .../integration/v1/sites` with `X-API-KEY: bogus` | 401 |

## What this contradicts

`README.md` says the test container cannot mint API keys, so session mode is the only one
it supports. Both are wrong for 5.1.42: a key can be minted, and the legacy API accepts it.

## Inferred, not observed

- The fixture's own container should behave the same, since it pins the same 5.1.42 image.
  The fixture was not run.
- No integration **write** was attempted. The key was created with `network.management: admin`,
  so writes are expected to be authorised.
- The key route is part of UniFi OS's internal API, not the published integration spec, so
  another UniFi OS version may move it.

## State left behind

- The controller is now set up, with the fixture admin `labadmin`.
- The `m1-verification` key is deleted. No device was adopted.
- CT 3009 root has an `authorized_keys` entry for the operator workstation that opens the
  tunnel (added with approval). Remove it there when the verification work is finished.
