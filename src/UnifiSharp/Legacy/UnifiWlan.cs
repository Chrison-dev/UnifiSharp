using System.Text;
using System.Text.Json.Serialization;

namespace UnifiSharp.Legacy;

/// <summary>
/// A wireless network / SSID (<c>rest/wlanconf</c>). Only the commonly-managed fields are typed;
/// the server fills the rest with defaults on create. Null properties are omitted on serialize,
/// so an update built from a fresh instance is a partial one.
/// <para><b>The passphrase is a secret.</b> <see cref="Passphrase"/> is never written by
/// <see cref="ToString"/>, by record printing, or into an exception message from this library
/// (the client redacts <c>x_passphrase</c> from any response body it quotes). Take the value from
/// an environment variable or secret store at the call site; do not put it in a file or a log.
/// The controller echoes the passphrase back on read, so <see cref="Passphrase"/> is populated
/// on listed rows and a caller can compare it for drift without printing it.</para>
/// </summary>
public sealed record UnifiWlan
{
    [JsonPropertyName("_id")] public string? Id { get; init; }
    [JsonPropertyName("site_id")] public string? SiteId { get; init; }
    /// <summary>The SSID as clients see it.</summary>
    [JsonPropertyName("name")] public string? Name { get; init; }
    [JsonPropertyName("enabled")] public bool? Enabled { get; init; }
    /// <summary>Security mode: <c>open</c>, <c>wpapsk</c> (WPA personal), <c>wpaeap</c> (enterprise).</summary>
    [JsonPropertyName("security")] public string? Security { get; init; }
    /// <summary>WPA generation for <c>wpapsk</c>: <c>wpa2</c> (a WPA3 SSID is wpa2 plus <see cref="Wpa3Support"/>).</summary>
    [JsonPropertyName("wpa_mode")] public string? WpaMode { get; init; }
    /// <summary>Offer WPA3 (SAE) alongside WPA2.</summary>
    [JsonPropertyName("wpa3_support")] public bool? Wpa3Support { get; init; }
    /// <summary>Let WPA2-only clients join a WPA3 SSID. False means WPA3 only.</summary>
    [JsonPropertyName("wpa3_transition")] public bool? Wpa3Transition { get; init; }
    /// <summary>Protected management frames: <c>disabled</c>, <c>optional</c> or <c>required</c> (WPA3 needs <c>required</c> or <c>optional</c>).</summary>
    [JsonPropertyName("pmf_mode")] public string? PmfMode { get; init; }
    /// <summary>The pre-shared key. Write-only in spirit: never logged, never in <see cref="ToString"/>.</summary>
    [JsonPropertyName("x_passphrase")] public string? Passphrase { get; init; }
    /// <summary>_id of the <see cref="UnifiNetwork"/> this SSID's clients land on.</summary>
    [JsonPropertyName("networkconf_id")] public string? NetworkConfId { get; init; }
    /// <summary>Required by the controller on create: the client rate-limit group (the built-in "Default" group's _id).</summary>
    [JsonPropertyName("usergroup_id")] public string? UserGroupId { get; init; }
    /// <summary>Which AP groups broadcast the SSID (<c>ap_group_ids</c>); the controller requires one on current builds.</summary>
    [JsonPropertyName("ap_group_ids")] public IReadOnlyList<string>? ApGroupIds { get; init; }
    /// <summary><c>all</c> or <c>custom</c>.</summary>
    [JsonPropertyName("ap_group_mode")] public string? ApGroupMode { get; init; }
    /// <summary>Radio bands, e.g. <c>["2g","5g"]</c>.</summary>
    [JsonPropertyName("wlan_bands")] public IReadOnlyList<string>? WlanBands { get; init; }
    [JsonPropertyName("hide_ssid")] public bool? HideSsid { get; init; }
    /// <summary>Stop clients on this SSID talking to each other.</summary>
    [JsonPropertyName("l2_isolation")] public bool? L2Isolation { get; init; }
    [JsonPropertyName("is_guest")] public bool? IsGuest { get; init; }

    // Record printing is how a secret reaches a log by accident, so the member list is explicit.
    private bool PrintMembers(StringBuilder sb)
    {
        sb.Append($"Id = {Id}, Name = {Name}, Enabled = {Enabled}, Security = {Security}, WpaMode = {WpaMode}, ")
          .Append($"Wpa3Support = {Wpa3Support}, Wpa3Transition = {Wpa3Transition}, PmfMode = {PmfMode}, ")
          .Append($"Passphrase = {(Passphrase is null ? "(unset)" : "***")}, NetworkConfId = {NetworkConfId}, ")
          .Append($"UserGroupId = {UserGroupId}, ApGroupIds = [{string.Join(", ", ApGroupIds ?? [])}], ")
          .Append($"WlanBands = [{string.Join(", ", WlanBands ?? [])}], HideSsid = {HideSsid}");
        return true;
    }
}
