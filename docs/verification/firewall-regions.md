# Firewall policy REGION filter on the test controller

Observed 2026-12-25 (NZ) against CT 3009: UniFi Network 10.6.109, no adopted device.

The controller did not have Zone-Based Firewall, and the integration API answered
`api.firewall.zone-based-firewall-not-configured`. It was enabled with
`POST /proxy/network/v2/api/site/default/firewall/migrate` (204), after taking the Proxmox
snapshot `pre_zbf`.

Through `UnifiFirewallClient`, three BLOCK/ALLOW policies were accepted, read back equal to
their specs, updated to other regions, read back equal again, and deleted:

| Policy | REGION on | With ports |
|---|---|---|
| `rgn-src-block` | source | none |
| `rgn-dst-ports` | destination | port and range |
| `rgn-src-allow` | source (IPv4, TCP) | inverted source port |

The controller may return `regions` in a different order from the one sent; equality ignores order.

Not tested: whether a gateway enforces the rules; an empty list, unknown codes or duplicates.

State left behind: no `rgn-` policies, no API keys. Zone-Based Firewall stays enabled.
