using System.Text.Json;
using System.Text.Json.Nodes;

namespace UnifiSharp.Wifi;

/// <summary>
/// Maps <see cref="WifiBroadcastSpec"/> onto the integration API's JSON
/// (<c>/v1/sites/{site}/wifi/broadcasts</c>). Built from the published 11.0.97 schema and
/// checked against Network 10.5.67 and 10.6.109 with no AP.
/// </summary>
public static class WifiBroadcastJson
{
    // The keys each security type declares, used to carry settings across a change of type.
    private static readonly Dictionary<WifiSecurity, string[]> SecurityKeys = new()
    {
        [WifiSecurity.Open] = ["encryption", "radiusConfiguration"],
        [WifiSecurity.Wpa2Personal] = ["fastRoamingEnabled", "groupRekeyIntervalSeconds", "passphrase", "pmfMode", "presharedKeys", "radiusConfiguration"],
        [WifiSecurity.Wpa3Personal] = ["fastRoamingEnabled", "groupRekeyIntervalSeconds", "passphrase", "radiusConfiguration", "saeConfiguration"],
        [WifiSecurity.Wpa2Wpa3Personal] = ["fastRoamingEnabled", "groupRekeyIntervalSeconds", "passphrase", "pmfMode", "radiusConfiguration", "saeConfiguration", "wpa3FastRoamingEnabled"],
    };

    /// <summary>A create body for a STANDARD broadcast, with every field the schema requires.</summary>
    public static JsonObject ToCreateJson(WifiBroadcastSpec s)
    {
        if (string.IsNullOrWhiteSpace(s.Name)) throw new ArgumentException("a new WiFi broadcast needs a name");
        if (s.Security is null) throw new ArgumentException("a new WiFi broadcast needs a security type");
        if (s.FrequenciesGHz is null) throw new ArgumentException("a new WiFi broadcast needs frequenciesGHz");

        // Assumption: the schema requires these booleans and states a default only for the two
        // 2.4 GHz locks. The rest start as false (feature off) and cannot be set from the spec.
        var body = new JsonObject
        {
            ["type"] = "STANDARD",
            ["enabled"] = true,
            ["hideName"] = false,
            ["clientIsolationEnabled"] = false,
            ["network"] = new JsonObject { ["type"] = "NATIVE" },
            ["multicastToUnicastConversionEnabled"] = false,
            ["uapsdEnabled"] = false,
            ["channel2gLockedTo6"] = false,
            ["dtimPeriod2gLockedTo3"] = false,
            ["advertiseDeviceName"] = false,
            ["arpProxyEnabled"] = false,
            ["bssTransitionEnabled"] = false,
        };
        Apply(body, s);
        return body;
    }

    /// <summary>
    /// Read-modify-write: a copy of <paramref name="current"/> with only the keys the spec sets
    /// changed, ready for the full-replacement PUT.
    /// </summary>
    public static JsonObject ToUpdateJson(JsonObject current, WifiBroadcastSpec s)
    {
        var body = current.DeepClone().AsObject();
        body.Remove("id");        // read-only: in the details schema, not in the update schema
        body.Remove("metadata");
        Apply(body, s);

        // The PUT replaces everything, so a key the read did not return would be lost.
        var security = body["securityConfiguration"];
        if (security?["type"]?.GetValue<string>() is "WPA2_PERSONAL" or "WPA3_PERSONAL" or "WPA2_WPA3_PERSONAL"
            && security["passphrase"] is null && security["presharedKeys"] is null)
            throw new ArgumentException("the controller returned no passphrase; set one to update this broadcast");
        return body;
    }

    private static void Apply(JsonObject body, WifiBroadcastSpec s)
    {
        if (s.Name is not null)
            body["name"] = string.IsNullOrWhiteSpace(s.Name) ? throw new ArgumentException("name must not be blank") : s.Name;
        if (s.Enabled is { } enabled) body["enabled"] = enabled;
        if (s.HideName is { } hide) body["hideName"] = hide;
        if (s.ClientIsolation is { } isolate) body["clientIsolationEnabled"] = isolate;

        if (s.NetworkId is not null && s.NativeNetwork is not null)
            throw new ArgumentException("set networkId or nativeNetwork, not both");
        if (s.NativeNetwork == false)
            throw new ArgumentException("nativeNetwork can only be true; set networkId to use another network");
        if (s.NativeNetwork == true) body["network"] = new JsonObject { ["type"] = "NATIVE" };
        if (s.NetworkId is { } net) body["network"] = new JsonObject { ["type"] = "SPECIFIC", ["networkId"] = net.ToString() };

        if (s.FrequenciesGHz is { } bands)
        {
            if (body["type"]?.GetValue<string>() != "STANDARD")
                throw new ArgumentException($"frequenciesGHz cannot be set on a {body["type"]} broadcast");
            if (bands.Count == 0 || bands.Distinct().Count() != bands.Count || bands.Any(b => b is not (2.4 or 5 or 6)))
                throw new ArgumentException("frequenciesGHz takes one or more of 2.4, 5 and 6, each once");
            body["broadcastingFrequenciesGHz"] = new JsonArray(bands.Select(b => (JsonNode?)JsonValue.Create(b)).ToArray());
            // The controller refuses band steering, even set to false, on a single band.
            if (bands.Count == 1) body.Remove("bandSteeringEnabled");
        }

        ApplyDeviceFilter(body, s);
        ApplySecurity(body, s);
    }

    /// <summary>
    /// <c>broadcastingDeviceFilter</c>: a union on <c>type</c>, or JSON null for "every AP".
    /// Null on the spec leaves whatever is there, which on an update is the current scope and on
    /// a create is the API's own default of every AP-capable device.
    /// </summary>
    private static void ApplyDeviceFilter(JsonObject body, WifiBroadcastSpec s)
    {
        if (s.BroadcastingDeviceFilter is not { } filter) return;

        if (body["type"]?.GetValue<string>() == "IOT_OPTIMIZED")
            throw new ArgumentException("broadcastingDeviceFilter is not available for IOT_OPTIMIZED broadcasts");

        if (filter.IsAllAccessPoints)
        {
            // Explicit null, not a removed key: the PUT is a full replacement, so dropping the
            // key would leave the controller's current scope in place -- the opposite of asking
            // for every AP.
            body["broadcastingDeviceFilter"] = null;
            return;
        }

        body["broadcastingDeviceFilter"] = new JsonObject
        {
            ["type"] = filter.WireType,
            [filter.IdsProperty] = new JsonArray(filter.Ids.Select(i => (JsonNode?)i.ToString()).ToArray()),
        };
    }

    private static void ApplySecurity(JsonObject body, WifiBroadcastSpec s)
    {
        if (s.Security is { } wanted && !Enum.IsDefined(wanted)) throw new ArgumentException("unknown security type");
        if (s.PmfMode is { } mode && !Enum.IsDefined(mode)) throw new ArgumentException("unknown pmfMode");
        if (s.PmfMode is not null && body["type"]?.GetValue<string>() == "IOT_OPTIMIZED")
            throw new ArgumentException("pmfMode is not available for IOT_OPTIMIZED broadcasts");
        if (s is { Security: null, Passphrase: null, Sae: null, PmfMode: null }) return;

        var current = body["securityConfiguration"] as JsonObject;
        var currentName = current?["type"]?.GetValue<string>();
        WifiSecurity? currentType = SecurityKeys.Keys.Where(k => WireName(k) == currentName).Select(k => (WifiSecurity?)k).FirstOrDefault();
        if (current is not null && currentType is null)
            throw new ArgumentException($"security type {currentName} is not supported; its security settings cannot be changed");

        var type = s.Security ?? currentType ?? throw new ArgumentException("the broadcast has no security type");
        var config = current;
        if (config is null || type != currentType)
        {
            if (config?["presharedKeys"] is not null)
                throw new ArgumentException("the broadcast has preshared keys, which a change of security type would drop");
            config = new JsonObject { ["type"] = WireName(type) };
            foreach (var key in SecurityKeys[type])
                if (current?[key] is { } value) config[key] = value.DeepClone();
            body["securityConfiguration"] = config;
        }

        var keys = SecurityKeys[type];
        if (s.Passphrase is { } psk)
        {
            if (!keys.Contains("passphrase")) throw new ArgumentException($"{WireName(type)} takes no passphrase");
            if (psk.Length is < 8 or > 63) throw new ArgumentException("passphrase must be 8 to 63 characters");
            config["passphrase"] = psk;
        }
        if (s.Sae is { } sae)
        {
            if (!keys.Contains("saeConfiguration")) throw new ArgumentException($"{WireName(type)} takes no SAE settings");
            if (sae.AnticloggingThresholdSeconds is < 1 or > 60 || sae.SyncTimeSeconds is < 1 or > 60)
                throw new ArgumentException("both SAE settings must be 1 to 60 seconds");
            config["saeConfiguration"] = JsonSerializer.SerializeToNode(sae);
        }
        if (s.PmfMode is { } pmf)
        {
            if (!keys.Contains("pmfMode")) throw new ArgumentException($"{WireName(type)} takes no pmfMode");
            config["pmfMode"] = JsonSerializer.SerializeToNode(pmf);
        }
        // Optional in the schema, but the controller refuses a standard WPA broadcast without it.
        if (type != WifiSecurity.Open && config["fastRoamingEnabled"] is null && body["type"]?.GetValue<string>() == "STANDARD")
            config["fastRoamingEnabled"] = false;
        if (type == WifiSecurity.Wpa2Wpa3Personal && config["wpa3FastRoamingEnabled"] is null)
            config["wpa3FastRoamingEnabled"] = false;

        // What the chosen type cannot do without. WPA2 also allows preshared keys instead of a passphrase.
        if (type != WifiSecurity.Open && config["passphrase"] is null && config["presharedKeys"] is null)
            throw new ArgumentException($"{WireName(type)} needs a passphrase");
        if (keys.Contains("saeConfiguration") && config["saeConfiguration"] is null)
            throw new ArgumentException($"{WireName(type)} needs SAE settings (sae)");
        if (type == WifiSecurity.Wpa2Wpa3Personal && config["pmfMode"] is null)
            throw new ArgumentException($"{WireName(type)} needs pmfMode");
    }

    internal static string WireName(WifiSecurity s) => JsonSerializer.SerializeToNode(s)!.GetValue<string>();
}
