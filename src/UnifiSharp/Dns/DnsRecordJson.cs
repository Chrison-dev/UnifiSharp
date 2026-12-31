using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UnifiSharp.Dns;

/// <summary>
/// Maps <see cref="DnsRecordSpec"/> onto the integration API's JSON
/// (<c>/v1/sites/{site}/dns/policies</c>), from the published 11.0.97 schema.
/// </summary>
public static class DnsRecordJson
{
    /// <summary>
    /// Sent when a type needs <c>ttlSeconds</c> and none is given: the controller refuses a record
    /// without it. The same default as the legacy <c>UnifiStaticDnsRecord.Ttl</c>.
    /// </summary>
    public const int DefaultTtlSeconds = 300;

    // Where each type keeps its answer, and which other fields it takes.
    private static readonly Dictionary<DnsRecordType, (string ValueKey, string[] Fields)> Shapes = new()
    {
        [DnsRecordType.A] = ("ipv4Address", ["ttlSeconds"]),
        [DnsRecordType.Aaaa] = ("ipv6Address", ["ttlSeconds"]),
        [DnsRecordType.Cname] = ("targetDomain", ["ttlSeconds"]),
        [DnsRecordType.Mx] = ("mailServerDomain", ["priority"]),
        [DnsRecordType.Txt] = ("text", []),
        [DnsRecordType.Srv] = ("serverDomain", ["service", "protocol", "priority", "weight", "port"]),
        [DnsRecordType.ForwardDomain] = ("ipAddress", []),
    };

    /// <summary>A create body with every field the schema requires for the type.</summary>
    public static JsonObject ToCreateJson(DnsRecordSpec s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var type = s.Type ?? throw new ArgumentException("a new DNS record needs a type");
        if (!Shapes.TryGetValue(type, out var shape)) throw new ArgumentException("unknown DNS record type");
        if (s.Domain is null) throw new ArgumentException("a new DNS record needs a domain");
        if (s.Value is null) throw new ArgumentException("a new DNS record needs a value");

        var body = new JsonObject { ["type"] = WireName(type), ["enabled"] = true };
        Apply(body, s, type);
        foreach (var field in shape.Fields)
            if (body[field] is null) throw new ArgumentException($"a new {WireName(type)} needs {field}");
        return body;
    }

    /// <summary>
    /// Read-modify-write: a copy of <paramref name="current"/> with only the keys the spec sets
    /// changed, ready for the full-replacement PUT.
    /// </summary>
    public static JsonObject ToUpdateJson(JsonObject current, DnsRecordSpec s)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(s);
        var name = current["type"]?.GetValue<string>();
        var type = TypeOf(name) ?? throw new ArgumentException($"DNS record type {name} is not supported");
        if (s.Type is { } wanted && wanted != type)
            throw new ArgumentException($"the record is a {name}; its type cannot be changed, so delete it and create another");

        var body = current.DeepClone().AsObject();
        body.Remove("id");        // read-only: in the read schema, not in the update schema
        body.Remove("metadata");
        Apply(body, s, type);
        return body;
    }

    private static void Apply(JsonObject body, DnsRecordSpec s, DnsRecordType type)
    {
        var (valueKey, fields) = Shapes[type];
        if (s.Domain is { } domain)
            body["domain"] = string.IsNullOrWhiteSpace(domain) || domain.Length > 127
                ? throw new ArgumentException("domain must be 1 to 127 characters") : domain;
        if (s.Value is { } value) body[valueKey] = CheckValue(type, value);
        if (s.Enabled is { } enabled) body["enabled"] = enabled;

        // The schema allows a CNAME a week and an address a day.
        Set("ttlSeconds", s.TtlSeconds, type == DnsRecordType.Cname ? 604800 : 86400);
        Set("priority", s.Priority, 65535);
        Set("weight", s.Weight, 65535);
        Set("port", s.Port, 65535);
        SetText("service", s.Service);
        SetText("protocol", s.Protocol);

        if (fields.Contains("ttlSeconds") && body["ttlSeconds"] is null) body["ttlSeconds"] = DefaultTtlSeconds;

        void Set(string key, int? number, int max)
        {
            if (number is not { } n) return;
            Refuse(key);
            if (n < 0 || n > max) throw new ArgumentException($"{key} must be 0 to {max}");
            body[key] = n;
        }

        void SetText(string key, string? text)
        {
            if (text is null) return;
            Refuse(key);
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException($"{key} must not be blank");
            body[key] = text;
        }

        void Refuse(string key)
        {
            if (!fields.Contains(key)) throw new ArgumentException($"{WireName(type)} takes no {key}");
        }
    }

    private static string CheckValue(DnsRecordType type, string value)
    {
        IPAddress.TryParse(value, out var address);
        // Parsing is lenient ("10" is 0.0.0.10, "[fd00::1]" is fd00::1), so the address must also be
        // in canonical form. That form keeps an IPv6 zone ("fe80::1%1"), which no record can hold.
        var canonical = address?.ToString() == value && !value.Contains('%');
        var ipv4 = canonical && address!.AddressFamily == AddressFamily.InterNetwork;
        var ipv6 = canonical && address!.AddressFamily == AddressFamily.InterNetworkV6;
        var problem = type switch
        {
            DnsRecordType.A => ipv4 ? null : "an IPv4 address",
            DnsRecordType.Aaaa => ipv6 ? null : "an IPv6 address in canonical form, e.g. fd00::1",
            DnsRecordType.ForwardDomain => ipv4 || ipv6 ? null : "an IP address in canonical form",
            DnsRecordType.Txt => value.Length is >= 1 and <= 1024 ? null : "1 to 1024 characters",
            _ => !string.IsNullOrWhiteSpace(value) && value.Length <= 127 ? null : "a domain of 1 to 127 characters",
        };
        return problem is null ? value : throw new ArgumentException($"the value of a {WireName(type)} must be {problem}");
    }

    internal static string? ReadValue(JsonObject o)
        => TypeOf(o["type"]?.GetValue<string>()) is { } type ? o[Shapes[type].ValueKey]?.GetValue<string>() : null;

    internal static DnsRecordType? TypeOf(string? name)
        => Shapes.Keys.Where(k => WireName(k) == name).Select(k => (DnsRecordType?)k).FirstOrDefault();

    internal static string WireName(DnsRecordType t) => JsonSerializer.SerializeToNode(t)!.GetValue<string>();
}
