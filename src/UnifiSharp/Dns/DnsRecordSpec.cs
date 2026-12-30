using System.Text.Json.Serialization;

namespace UnifiSharp.Dns;

/// <summary>The record types <c>dns/policies</c> holds, by wire name.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DnsRecordType>))]
public enum DnsRecordType
{
    [JsonStringEnumMemberName("A_RECORD")] A,
    [JsonStringEnumMemberName("AAAA_RECORD")] Aaaa,
    [JsonStringEnumMemberName("CNAME_RECORD")] Cname,
    [JsonStringEnumMemberName("MX_RECORD")] Mx,
    [JsonStringEnumMemberName("TXT_RECORD")] Txt,
    [JsonStringEnumMemberName("SRV_RECORD")] Srv,

    /// <summary>Forwards queries for a domain to another DNS server. The legacy API calls it NS.</summary>
    [JsonStringEnumMemberName("FORWARD_DOMAIN")] ForwardDomain,
}

/// <summary>
/// The managed fields of a static DNS record. On update, a null property is left as the
/// controller holds it. On create, <see cref="Type"/>, <see cref="Domain"/> and
/// <see cref="Value"/> are required, plus what each type needs (see the properties).
/// </summary>
public sealed record DnsRecordSpec
{
    /// <summary>Cannot be changed on an existing record.</summary>
    [JsonPropertyName("type")] public DnsRecordType? Type { get; init; }

    /// <summary>
    /// The name, up to 127 characters. The controller accepts a wildcard (<c>*.lab.example.com</c>)
    /// for A and AAAA and refuses it for CNAME and TXT.
    /// </summary>
    [JsonPropertyName("domain")] public string? Domain { get; init; }

    /// <summary>
    /// The answer: an IPv4 address (A), an IPv6 address (AAAA), a domain (CNAME, MX, SRV), the
    /// text (TXT), or the DNS server's address (FORWARD_DOMAIN).
    /// </summary>
    [JsonPropertyName("value")] public string? Value { get; init; }

    /// <summary>Create default: true.</summary>
    [JsonPropertyName("enabled")] public bool? Enabled { get; init; }

    /// <summary>A, AAAA and CNAME only. Create default: <see cref="DnsRecordJson.DefaultTtlSeconds"/>.</summary>
    [JsonPropertyName("ttlSeconds")] public int? TtlSeconds { get; init; }

    /// <summary>MX and SRV only, and required to create one. Lower is preferred.</summary>
    [JsonPropertyName("priority")] public int? Priority { get; init; }

    /// <summary>SRV only, and required to create one.</summary>
    [JsonPropertyName("weight")] public int? Weight { get; init; }

    /// <summary>SRV only, and required to create one.</summary>
    [JsonPropertyName("port")] public int? Port { get; init; }

    /// <summary>SRV only, and required to create one, e.g. <c>_ldap</c>.</summary>
    [JsonPropertyName("service")] public string? Service { get; init; }

    /// <summary>SRV only, and required to create one, e.g. <c>_tcp</c>.</summary>
    [JsonPropertyName("protocol")] public string? Protocol { get; init; }
}
