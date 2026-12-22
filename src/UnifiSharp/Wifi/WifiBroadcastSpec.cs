using System.Text;
using System.Text.Json.Serialization;

namespace UnifiSharp.Wifi;

/// <summary>The security types this library writes. The enterprise types are not supported.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WifiSecurity>))]
public enum WifiSecurity
{
    [JsonStringEnumMemberName("OPEN")] Open,
    [JsonStringEnumMemberName("WPA2_PERSONAL")] Wpa2Personal,
    [JsonStringEnumMemberName("WPA3_PERSONAL")] Wpa3Personal,
    [JsonStringEnumMemberName("WPA2_WPA3_PERSONAL")] Wpa2Wpa3Personal,
}

/// <summary>Protected Management Frames mode.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WifiPmfMode>))]
public enum WifiPmfMode
{
    [JsonStringEnumMemberName("REQUIRED")] Required,
    [JsonStringEnumMemberName("OPTIONAL")] Optional,
}

/// <summary>SAE settings, required by the WPA3 types. Both are 1–60 seconds; the spec states no default.</summary>
public sealed record WifiSae(
    [property: JsonPropertyName("anticloggingThresholdSeconds")] int AnticloggingThresholdSeconds,
    [property: JsonPropertyName("syncTimeSeconds")] int SyncTimeSeconds);

/// <summary>
/// The managed subset of a WiFi broadcast (SSID). On update, a null property is left as the
/// controller holds it. On create, <see cref="Name"/>, <see cref="Security"/> and
/// <see cref="FrequenciesGHz"/> are required; see each property for what null means.
/// <para><see cref="Passphrase"/> is a secret: it is left out of <see cref="ToString"/> and record
/// printing, and is never serialized.</para>
/// </summary>
public sealed record WifiBroadcastSpec
{
    [JsonPropertyName("name")] public string? Name { get; init; }

    /// <summary>Create default: true.</summary>
    [JsonPropertyName("enabled")] public bool? Enabled { get; init; }

    [JsonPropertyName("security")] public WifiSecurity? Security { get; init; }

    /// <summary>8–63 characters. Required to create a personal (WPA) network.</summary>
    [JsonIgnore] public string? Passphrase { get; init; }

    /// <summary>Required to create a WPA3 or WPA2/WPA3 network.</summary>
    [JsonPropertyName("sae")] public WifiSae? Sae { get; init; }

    /// <summary>WPA2 and WPA2/WPA3 only; required to create the latter.</summary>
    [JsonPropertyName("pmfMode")] public WifiPmfMode? PmfMode { get; init; }

    /// <summary>Integration-API network id to put clients on. Excludes <see cref="NativeNetwork"/>.</summary>
    [JsonPropertyName("networkId")] public Guid? NetworkId { get; init; }

    /// <summary>True puts clients on the native network, which is also the create default.</summary>
    [JsonPropertyName("nativeNetwork")] public bool? NativeNetwork { get; init; }

    /// <summary>Any of 2.4, 5 and 6. Standard broadcasts only.</summary>
    [JsonPropertyName("frequenciesGHz")] public IReadOnlyList<double>? FrequenciesGHz { get; init; }

    /// <summary>Create default: false.</summary>
    [JsonPropertyName("hideName")] public bool? HideName { get; init; }

    /// <summary>Stop clients talking to each other. Create default: false.</summary>
    [JsonPropertyName("clientIsolation")] public bool? ClientIsolation { get; init; }

    private bool PrintMembers(StringBuilder sb)
    {
        sb.Append($"Name = {Name}, Enabled = {Enabled}, Security = {Security}, ")
          .Append($"Passphrase = {(Passphrase is null ? "(unset)" : "***")}, Sae = {Sae}, PmfMode = {PmfMode}, ")
          .Append($"NetworkId = {NetworkId}, NativeNetwork = {NativeNetwork}, ")
          .Append($"FrequenciesGHz = [{string.Join(", ", FrequenciesGHz ?? [])}], HideName = {HideName}, ClientIsolation = {ClientIsolation}");
        return true;
    }
}
