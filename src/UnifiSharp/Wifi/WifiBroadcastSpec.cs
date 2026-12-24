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

/// <summary>Which kind of thing a <see cref="WifiBroadcastDeviceFilter"/> names.</summary>
public enum WifiDeviceFilterKind
{
    /// <summary>Access-point device ids, as the integration API's DEVICES filter.</summary>
    Devices,

    /// <summary>Device-tag ids, as the integration API's DEVICE_TAGS filter.</summary>
    DeviceTags,
}

/// <summary>
/// The custom scope of access points that broadcast an SSID — the API's
/// <c>broadcastingDeviceFilter</c>, a discriminated union on <c>type</c> whose two arms each
/// carry one non-empty list of uuids.
/// <para>
/// ⚠ A broadcast with NO filter is sent by <b>every AP-capable device</b>, which is what the
/// API means by "if null". That is a cap, not just a preference: an AP has a limited number of
/// broadcast slots, so one unscoped SSID consumes a slot on every AP in the site and the
/// weakest AP decides how many SSIDs the whole site can have.
/// </para>
/// <para>
/// On update, null means "leave the current scope alone", like every other property here. To
/// REMOVE a scope and go back to every AP, pass <see cref="AllAccessPoints"/> — a null here and
/// a cleared filter are different intentions and the type says so rather than leaving it to a
/// comment.
/// </para>
/// </summary>
public sealed record WifiBroadcastDeviceFilter
{
    private WifiBroadcastDeviceFilter(WifiDeviceFilterKind kind, IReadOnlyList<Guid> ids)
    {
        Kind = kind;
        Ids = ids;
    }

    /// <summary>Which arm of the union this is. Meaningless when <see cref="IsAllAccessPoints"/>.</summary>
    public WifiDeviceFilterKind Kind { get; }

    /// <summary>The ids the chosen arm names. Empty only for <see cref="AllAccessPoints"/>.</summary>
    public IReadOnlyList<Guid> Ids { get; }

    /// <summary>True for the sentinel that CLEARS a scope rather than setting one.</summary>
    public bool IsAllAccessPoints => Ids.Count == 0;

    /// <summary>
    /// Clear the scope: every AP-capable device broadcasts this SSID. Serializes to JSON null,
    /// which is how the API spells "no filter". Distinct from leaving the property null, which
    /// changes nothing.
    /// </summary>
    public static WifiBroadcastDeviceFilter AllAccessPoints { get; } =
        new(WifiDeviceFilterKind.Devices, []);

    /// <summary>Broadcast from these access points only. At least one id.</summary>
    public static WifiBroadcastDeviceFilter Devices(params Guid[] deviceIds) =>
        Build(WifiDeviceFilterKind.Devices, deviceIds);

    /// <summary>Broadcast from the access points carrying these device tags. At least one id.</summary>
    public static WifiBroadcastDeviceFilter DeviceTags(params Guid[] deviceTagIds) =>
        Build(WifiDeviceFilterKind.DeviceTags, deviceTagIds);

    private static WifiBroadcastDeviceFilter Build(WifiDeviceFilterKind kind, Guid[] ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        // The schema says minItems 1 and uniqueItems. An empty list is the sentinel, so letting
        // one through here would silently CLEAR a scope when the caller meant to set one.
        if (ids.Length == 0)
            throw new ArgumentException($"{kind} needs at least one id; use AllAccessPoints to clear the scope", nameof(ids));
        if (ids.Any(i => i == Guid.Empty))
            throw new ArgumentException("an id must not be empty", nameof(ids));
        if (ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("the ids must be unique", nameof(ids));
        return new WifiBroadcastDeviceFilter(kind, ids);
    }

    /// <summary>The API's discriminator value for <see cref="Kind"/>.</summary>
    internal string WireType => Kind == WifiDeviceFilterKind.Devices ? "DEVICES" : "DEVICE_TAGS";

    /// <summary>The API's property name for <see cref="Ids"/> under this arm.</summary>
    internal string IdsProperty => Kind == WifiDeviceFilterKind.Devices ? "deviceIds" : "deviceTagIds";

    public override string ToString() =>
        IsAllAccessPoints ? "all access points" : $"{WireType} [{string.Join(", ", Ids)}]";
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

    /// <summary>
    /// Which access points broadcast this SSID. Null leaves it as it is (and on create means
    /// EVERY AP-capable device, which is the API's own default and consumes a broadcast slot on
    /// all of them). <see cref="WifiBroadcastDeviceFilter.AllAccessPoints"/> clears an existing
    /// scope.
    /// </summary>
    [JsonIgnore] public WifiBroadcastDeviceFilter? BroadcastingDeviceFilter { get; init; }

    private bool PrintMembers(StringBuilder sb)
    {
        sb.Append($"Name = {Name}, Enabled = {Enabled}, Security = {Security}, ")
          .Append($"Passphrase = {(Passphrase is null ? "(unset)" : "***")}, Sae = {Sae}, PmfMode = {PmfMode}, ")
          .Append($"NetworkId = {NetworkId}, NativeNetwork = {NativeNetwork}, ")
          .Append($"FrequenciesGHz = [{string.Join(", ", FrequenciesGHz ?? [])}], HideName = {HideName}, ")
          .Append($"ClientIsolation = {ClientIsolation}, BroadcastingDeviceFilter = {BroadcastingDeviceFilter}");
        return true;
    }
}
