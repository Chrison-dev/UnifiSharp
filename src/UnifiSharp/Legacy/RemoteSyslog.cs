using System.Text.Json;
using System.Text.Json.Nodes;

namespace UnifiSharp.Legacy;

/// <summary>
/// The remote syslog target in the <c>rsyslogd</c> setting. Works on the raw row from
/// <see cref="UnifiLegacyClient.GetSettingRawAsync"/> so a change touches the target's keys
/// and nothing else. Key names are those of the field schema in Network 10.6.109.
/// </summary>
public static class RemoteSyslog
{
    public const string SettingKey = "rsyslogd";

    // The values the 10.6.109 schema allows in `contents`. Used only to derive log_all_contents;
    // the controller, not this list, decides what is valid.
    private static readonly string[] KnownContents =
    [
        "device", "client", "firewall_default_policy", "triggers", "updates", "admin_activity",
        "critical", "security_detections", "vpn", "gateway", "access_points", "switches",
    ];

    /// <summary>
    /// A deep clone of <paramref name="setting"/> that sends logs to a remote server:
    /// <c>enabled</c> true, <c>this_controller</c> false (true means "keep them in the Network
    /// application"), <c>ip</c> = <paramref name="host"/>, <c>port</c>, <c>contents</c>, and
    /// <c>log_all_contents</c> true only when every known category is listed. Every other key,
    /// <c>this_controller_encrypted_only</c> included, is left as the controller sent it.
    /// <para><b>Delivery was not tested</b>: only that the controller stores these values. For a
    /// remote target its web UI also sends <c>this_controller_encrypted_only</c> false; a row
    /// that had it true keeps it true here, a combination the UI does not produce. If logs do
    /// not arrive, check that key first.</para>
    /// </summary>
    /// <param name="setting">The <c>rsyslogd</c> row. Not modified.</param>
    /// <param name="host">IP address or host name; the controller's key for it is <c>ip</c>.</param>
    /// <param name="port">1 to 65535.</param>
    /// <param name="contents">What to send: <c>device</c>, <c>client</c>,
    /// <c>firewall_default_policy</c>, <c>triggers</c>, <c>updates</c>, <c>admin_activity</c>,
    /// <c>critical</c>, <c>security_detections</c>, <c>vpn</c>, <c>gateway</c>,
    /// <c>access_points</c>, <c>switches</c>. The controller rejects other values. The web UI offers
    /// <c>firewall_default_policy</c> only together with <c>gateway</c>; this is not enforced
    /// here, and what the controller does with it alone was not tested.</param>
    /// <exception cref="ArgumentException"><paramref name="setting"/> is not the <c>rsyslogd</c>
    /// row, a blank host, no contents or a blank entry.</exception>
    /// <exception cref="UnifiLegacyException">A key this writes is present but not the shape
    /// expected.</exception>
    public static JsonObject With(JsonObject setting, string host, int port, IReadOnlyList<string> contents)
    {
        ArgumentNullException.ThrowIfNull(setting);
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        ArgumentNullException.ThrowIfNull(contents);
        if (contents.Count == 0 || contents.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("List at least one category, none blank.", nameof(contents));
        }

        if (!(setting["key"] is { } key && key.GetValueKind() is JsonValueKind.String && key.GetValue<string>() == SettingKey))
        {
            throw new ArgumentException($"Not the '{SettingKey}' setting row.", nameof(setting));
        }

        // A key shaped differently means the API drifted; overwriting it would hide that.
        Expect(setting, "enabled", "a boolean", JsonValueKind.True, JsonValueKind.False);
        Expect(setting, "this_controller", "a boolean", JsonValueKind.True, JsonValueKind.False);
        Expect(setting, "log_all_contents", "a boolean", JsonValueKind.True, JsonValueKind.False);
        Expect(setting, "ip", "a string", JsonValueKind.String);
        // The controller stores the port as whatever it was sent, number or string.
        Expect(setting, "port", "a number or string", JsonValueKind.Number, JsonValueKind.String);
        Expect(setting, "contents", "an array", JsonValueKind.Array);

        var copy = setting.DeepClone().AsObject();
        copy["enabled"] = true;
        copy["this_controller"] = false;
        copy["ip"] = host;
        copy["port"] = port;
        copy["contents"] = new JsonArray([.. contents.Select(c => (JsonNode)JsonValue.Create(c))]);
        copy["log_all_contents"] = KnownContents.All(contents.Contains);
        return copy;
    }

    private static void Expect(JsonObject setting, string name, string shape, params JsonValueKind[] kinds)
    {
        if (setting.TryGetPropertyValue(name, out var node) && (node is null || !kinds.Contains(node.GetValueKind())))
        {
            throw new UnifiLegacyException($"{name} is {node?.ToJsonString() ?? "null"}, expected {shape}");
        }
    }
}
