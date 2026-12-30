using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace UnifiSharp.Dns;

/// <summary>
/// A static DNS record as the controller holds it. <see cref="Type"/> is the wire name (e.g.
/// A_RECORD); <see cref="Value"/> is empty for a type this library does not know. A field the
/// type does not have is null.
/// </summary>
public sealed record DnsRecord
{
    public required Guid Id { get; init; }
    public string Type { get; init; } = "";

    /// <summary><see cref="Type"/> as the enum a spec takes, or null for a type this library does not know.</summary>
    [JsonIgnore] public DnsRecordType? KnownType => DnsRecordJson.TypeOf(Type);

    public string Domain { get; init; } = "";
    public string Value { get; init; } = "";
    public bool Enabled { get; init; }
    public int? TtlSeconds { get; init; }
    public int? Priority { get; init; }
    public int? Weight { get; init; }
    public int? Port { get; init; }
    public string? Service { get; init; }
    public string? Protocol { get; init; }
    public string Origin { get; init; } = "";

    internal static DnsRecord FromJson(JsonObject o) => new()
    {
        Id = Guid.Parse(o["id"]!.GetValue<string>()),
        Type = o["type"]?.GetValue<string>() ?? "",
        Domain = o["domain"]?.GetValue<string>() ?? "",
        Value = DnsRecordJson.ReadValue(o) ?? "",
        Enabled = o["enabled"]?.GetValue<bool>() ?? false,
        TtlSeconds = o["ttlSeconds"]?.GetValue<int>(),
        Priority = o["priority"]?.GetValue<int>(),
        Weight = o["weight"]?.GetValue<int>(),
        Port = o["port"]?.GetValue<int>(),
        Service = o["service"]?.GetValue<string>(),
        Protocol = o["protocol"]?.GetValue<string>(),
        Origin = o["metadata"]?["origin"]?.GetValue<string>() ?? "",
    };
}

/// <summary>
/// Static DNS records through the OFFICIAL integration API
/// (<c>{BaseUrl}/v1/sites/{site}/dns/policies</c>, X-API-KEY).
/// <para>The same records as the legacy <c>static-dns</c> methods, under different ids: neither API
/// returns the other's, so match on type, domain and value when moving across.</para>
/// </summary>
public sealed class UnifiDnsClient : IDisposable
{
    private const string Resource = "dns/policies";
    private readonly IntegrationHttp _http;

    /// <param name="options">BaseUrl is the integration root, e.g. https://gw/proxy/network/integration.</param>
    /// <param name="siteName">Site to use by name; null = the controller's first (usually only) site.</param>
    public UnifiDnsClient(UnifiClientOptions options, string? siteName = null, HttpMessageHandler? handler = null)
        => _http = new IntegrationHttp(options, siteName, handler, m => new UnifiDnsException(m));

    public Task<Guid> GetSiteIdAsync(CancellationToken ct = default) => _http.GetSiteIdAsync(ct);

    public async Task<IReadOnlyList<DnsRecord>> ListAsync(CancellationToken ct = default)
    {
        var rows = await _http.ListAllAsync(await _http.UrlAsync(Resource, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return rows.Select(DnsRecord.FromJson).ToList();
    }

    public async Task<DnsRecord> GetAsync(Guid id, CancellationToken ct = default)
    {
        var url = await _http.UrlAsync(Resource, id, ct).ConfigureAwait(false);
        return DnsRecord.FromJson(await _http.SendForObjectAsync(HttpMethod.Get, url, null, ct).ConfigureAwait(false));
    }

    /// <summary>Create a record. The controller refuses an exact duplicate of an existing one.</summary>
    public async Task<DnsRecord> CreateAsync(DnsRecordSpec spec, CancellationToken ct = default)
    {
        var body = DnsRecordJson.ToCreateJson(spec);   // validates before any request
        var url = await _http.UrlAsync(Resource, ct).ConfigureAwait(false);
        return DnsRecord.FromJson(await _http.SendForObjectAsync(HttpMethod.Post, url, body, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Change the non-null properties of <paramref name="spec"/>. The API's update is a full
    /// replacement, so this reads the record first and sends all of it back; a change made by
    /// someone else between the two requests is overwritten.
    /// </summary>
    public async Task<DnsRecord> UpdateAsync(Guid id, DnsRecordSpec spec, CancellationToken ct = default)
    {
        var url = await _http.UrlAsync(Resource, id, ct).ConfigureAwait(false);
        var current = await _http.SendForObjectAsync(HttpMethod.Get, url, null, ct).ConfigureAwait(false);
        var body = DnsRecordJson.ToUpdateJson(current, spec);
        return DnsRecord.FromJson(await _http.SendForObjectAsync(HttpMethod.Put, url, body, ct).ConfigureAwait(false));
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
        => await _http.SendAsync(HttpMethod.Delete, await _http.UrlAsync(Resource, id, ct).ConfigureAwait(false), null, ct).ConfigureAwait(false);

    public void Dispose() => _http.Dispose();
}

public sealed class UnifiDnsException(string message) : Exception(message);
