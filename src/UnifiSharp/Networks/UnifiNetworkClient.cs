using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace UnifiSharp.Networks;

/// <summary>
/// A network as the integration API lists it. <see cref="Management"/> is UNMANAGED (VLAN-only),
/// GATEWAY or SWITCH.
/// </summary>
public sealed record SiteNetwork
{
    /// <summary>The integration-API id. The legacy network document holds it as <c>external_id</c>.</summary>
    public required Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string Management { get; init; } = "";
    public int VlanId { get; init; }
    public bool Enabled { get; init; }
    public bool IsDefault { get; init; }
    public string Origin { get; init; } = "";

    /// <summary>True for a network this client can create and delete.</summary>
    public bool IsVlanOnly => Management == UnifiNetworkClient.VlanOnly;

    internal static SiteNetwork FromJson(JsonObject o) => new()
    {
        Id = Guid.Parse(o["id"]!.GetValue<string>()),
        Name = o["name"]?.GetValue<string>() ?? "",
        Management = o["management"]?.GetValue<string>() ?? "",
        VlanId = o["vlanId"]?.GetValue<int>() ?? 0,
        Enabled = o["enabled"]?.GetValue<bool>() ?? false,
        IsDefault = o["default"]?.GetValue<bool>() ?? false,
        Origin = o["metadata"]?["origin"]?.GetValue<string>() ?? "",
    };
}

/// <summary>A VLAN-only network to create: a VLAN id with no subnet, DHCP or gateway behind it.</summary>
public sealed record VlanOnlyNetworkSpec
{
    [JsonPropertyName("name")] public required string Name { get; init; }

    /// <summary>2 to 4009; 1 is the default network.</summary>
    [JsonPropertyName("vlanId")] public required int VlanId { get; init; }

    [JsonPropertyName("enabled")] public bool Enabled { get; init; } = true;

    internal JsonObject ToJson()
    {
        if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("a network needs a name");
        if (VlanId is < 2 or > 4009) throw new ArgumentException("vlanId must be 2 to 4009");
        return new JsonObject
        {
            ["management"] = UnifiNetworkClient.VlanOnly,
            ["name"] = Name,
            ["enabled"] = Enabled,
            ["vlanId"] = VlanId,
        };
    }
}

/// <summary>
/// Creates and deletes VLAN-only networks through the OFFICIAL integration API
/// (<c>{BaseUrl}/v1/sites/{site}/networks</c>, X-API-KEY).
/// <para>There is no update here on purpose: the official one rebuilds the network and drops
/// settings its schema does not model, DHCP DNS among them. Updates, and networks with a gateway,
/// stay on <see cref="Legacy.UnifiLegacyClient"/>.</para>
/// </summary>
public sealed class UnifiNetworkClient : IDisposable
{
    internal const string VlanOnly = "UNMANAGED";
    private const string Resource = "networks";
    private readonly IntegrationHttp _http;

    /// <param name="options">BaseUrl is the integration root, e.g. https://gw/proxy/network/integration.</param>
    /// <param name="siteName">Site to use by name; null = the controller's first (usually only) site.</param>
    public UnifiNetworkClient(UnifiClientOptions options, string? siteName = null, HttpMessageHandler? handler = null)
        => _http = new IntegrationHttp(options, siteName, handler, m => new UnifiNetworkException(m));

    public Task<Guid> GetSiteIdAsync(CancellationToken ct = default) => _http.GetSiteIdAsync(ct);

    /// <summary>Every network on the site, VLAN-only or not.</summary>
    public async Task<IReadOnlyList<SiteNetwork>> ListAsync(CancellationToken ct = default)
    {
        var rows = await _http.ListAllAsync(await _http.UrlAsync(Resource, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return rows.Select(SiteNetwork.FromJson).ToList();
    }

    public async Task<SiteNetwork> GetAsync(Guid id, CancellationToken ct = default)
    {
        var url = await _http.UrlAsync(Resource, id, ct).ConfigureAwait(false);
        return SiteNetwork.FromJson(await _http.SendForObjectAsync(HttpMethod.Get, url, null, ct).ConfigureAwait(false));
    }

    public async Task<SiteNetwork> CreateAsync(VlanOnlyNetworkSpec spec, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var body = spec.ToJson();   // validates before any request
        var url = await _http.UrlAsync(Resource, ct).ConfigureAwait(false);
        return SiteNetwork.FromJson(await _http.SendForObjectAsync(HttpMethod.Post, url, body, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Delete a VLAN-only network. Reads it first and refuses any other kind. The controller refuses
    /// while something, such as an SSID, still uses the network; that is not overridden here.
    /// </summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var network = await GetAsync(id, ct).ConfigureAwait(false);
        if (!network.IsVlanOnly)
            throw new UnifiNetworkException($"network '{network.Name}' is {network.Management}, not VLAN-only; it was not deleted");
        await _http.SendAsync(HttpMethod.Delete, await _http.UrlAsync(Resource, id, ct).ConfigureAwait(false), null, ct).ConfigureAwait(false);
    }

    public void Dispose() => _http.Dispose();
}

public sealed class UnifiNetworkException(string message) : Exception(message);
