using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace UnifiSharp.Wifi;

/// <summary>
/// A WiFi broadcast as the controller holds it. <see cref="Type"/> is STANDARD or IOT_OPTIMIZED;
/// <see cref="Security"/> is the wire name (e.g. WPA2_PERSONAL, including the enterprise types);
/// <see cref="NetworkType"/> is NATIVE, SPECIFIC or empty. <see cref="Passphrase"/> is populated
/// only by get, create and update, and is never printed or serialized.
/// </summary>
public sealed record WifiBroadcast
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public string Type { get; init; } = "";
    public bool Enabled { get; init; }
    public string Security { get; init; } = "";
    public string NetworkType { get; init; } = "";
    public Guid? NetworkId { get; init; }
    public IReadOnlyList<double> FrequenciesGHz { get; init; } = [];
    public bool? HideName { get; init; }
    public bool? ClientIsolation { get; init; }
    public string Origin { get; init; } = "";
    [JsonIgnore] public string? Passphrase { get; init; }

    /// <summary>
    /// Which access points broadcast this SSID, or null when every AP-capable device does.
    /// Returned by get, list, create and update, so a scope can be compared and reconciled
    /// rather than only written.
    /// </summary>
    public WifiBroadcastDeviceFilter? BroadcastingDeviceFilter { get; init; }

    private bool PrintMembers(StringBuilder sb)
    {
        sb.Append($"Id = {Id}, Name = {Name}, Type = {Type}, Enabled = {Enabled}, Security = {Security}, ")
          .Append($"NetworkType = {NetworkType}, NetworkId = {NetworkId}, ")
          .Append($"FrequenciesGHz = [{string.Join(", ", FrequenciesGHz)}], HideName = {HideName}, ")
          .Append($"ClientIsolation = {ClientIsolation}, Origin = {Origin}, ")
          .Append($"BroadcastingDeviceFilter = {BroadcastingDeviceFilter?.ToString() ?? "all access points"}, ")
          .Append($"Passphrase = {(Passphrase is null ? "(unset)" : "***")}");
        return true;
    }

    internal static WifiBroadcast FromJson(JsonObject o) => new()
    {
        Id = Guid.Parse(o["id"]!.GetValue<string>()),
        Name = o["name"]?.GetValue<string>() ?? "",
        Type = o["type"]?.GetValue<string>() ?? "",
        Enabled = o["enabled"]?.GetValue<bool>() ?? false,
        Security = o["securityConfiguration"]?["type"]?.GetValue<string>() ?? "",
        NetworkType = o["network"]?["type"]?.GetValue<string>() ?? "",
        NetworkId = o["network"]?["networkId"]?.GetValue<string>() is { } n ? Guid.Parse(n) : null,
        FrequenciesGHz = (o["broadcastingFrequenciesGHz"] as JsonArray ?? []).Select(f => f!.GetValue<double>()).ToList(),
        HideName = o["hideName"]?.GetValue<bool>(),
        ClientIsolation = o["clientIsolationEnabled"]?.GetValue<bool>(),
        Origin = o["metadata"]?["origin"]?.GetValue<string>() ?? "",
        Passphrase = o["securityConfiguration"]?["passphrase"]?.GetValue<string>(),
        BroadcastingDeviceFilter = ReadDeviceFilter(o["broadcastingDeviceFilter"] as JsonObject),
    };

    /// <summary>
    /// The filter as the controller returned it, or null for "every AP". An unknown
    /// discriminator is null rather than an exception: a future arm must not make an otherwise
    /// readable broadcast unreadable.
    /// </summary>
    private static WifiBroadcastDeviceFilter? ReadDeviceFilter(JsonObject? o)
    {
        if (o?["type"]?.GetValue<string>() is not { } type) return null;

        var (kind, property) = type switch
        {
            "DEVICES" => (WifiDeviceFilterKind.Devices, "deviceIds"),
            "DEVICE_TAGS" => (WifiDeviceFilterKind.DeviceTags, "deviceTagIds"),
            _ => default,
        };
        if (property is null) return null;

        var ids = (o[property] as JsonArray ?? [])
            .Select(n => n?.GetValue<string>())
            .Where(v => Guid.TryParse(v, out _))
            .Select(v => Guid.Parse(v!))
            .ToArray();

        return ids.Length == 0 ? null
            : kind == WifiDeviceFilterKind.Devices
                ? WifiBroadcastDeviceFilter.Devices(ids)
                : WifiBroadcastDeviceFilter.DeviceTags(ids);
    }
}

/// <summary>
/// WiFi broadcasts (SSIDs) through the OFFICIAL integration API
/// (<c>{BaseUrl}/v1/sites/{site}/wifi/broadcasts</c>, X-API-KEY). Built from the published
/// 11.0.97 schema and checked against Network 10.5.67 and 10.6.109 with no AP.
/// </summary>
public sealed partial class UnifiWifiClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _base;
    private readonly string? _siteName;
    private Guid? _siteId;

    /// <param name="options">BaseUrl is the integration root, e.g. https://gw/proxy/network/integration.</param>
    /// <param name="siteName">Site to use by name; null = the controller's first (usually only) site.</param>
    public UnifiWifiClient(UnifiClientOptions options, string? siteName = null, HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        handler ??= options.VerifyTls ? new HttpClientHandler()
            : new HttpClientHandler { ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.Add("X-API-KEY", options.ApiKey);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _base = options.BaseUrl.AbsoluteUri.TrimEnd('/');
        _siteName = siteName;
    }

    public async Task<Guid> GetSiteIdAsync(CancellationToken ct = default)
    {
        if (_siteId is { } id) return id;
        var sites = await ListAllAsync($"{_base}/v1/sites", ct).ConfigureAwait(false);
        var site = _siteName is null ? sites.FirstOrDefault()
            : sites.FirstOrDefault(s => string.Equals(s["name"]?.GetValue<string>(), _siteName, StringComparison.OrdinalIgnoreCase));
        _siteId = site?["id"]?.GetValue<string>() is { } sid ? Guid.Parse(sid)
            : throw new UnifiWifiException($"site '{_siteName ?? "(first)"}' not found");
        return _siteId.Value;
    }

    /// <summary>List broadcasts. The list is an overview: no passphrase, hideName or isolation.</summary>
    public async Task<IReadOnlyList<WifiBroadcast>> ListAsync(CancellationToken ct = default)
    {
        var rows = await ListAllAsync(await CollectionAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return rows.Select(r => WifiBroadcast.FromJson(r) with { Passphrase = null }).ToList();
    }

    public async Task<WifiBroadcast> GetAsync(Guid id, CancellationToken ct = default)
        => WifiBroadcast.FromJson(await GetRawAsync(await ItemAsync(id, ct).ConfigureAwait(false), ct).ConfigureAwait(false));

    /// <summary>Create a STANDARD broadcast.</summary>
    public async Task<WifiBroadcast> CreateAsync(WifiBroadcastSpec spec, CancellationToken ct = default)
    {
        var body = WifiBroadcastJson.ToCreateJson(spec);   // validates before any request
        var url = await CollectionAsync(ct).ConfigureAwait(false);
        return Parse(await SendAsync(HttpMethod.Post, url, body, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Change the non-null properties of <paramref name="spec"/>. The API's update is a full
    /// replacement, so this reads the broadcast first and sends all of it back; a change made by
    /// someone else between the two requests is overwritten.
    /// </summary>
    public async Task<WifiBroadcast> UpdateAsync(Guid id, WifiBroadcastSpec spec, CancellationToken ct = default)
    {
        var url = await ItemAsync(id, ct).ConfigureAwait(false);
        var current = await GetRawAsync(url, ct).ConfigureAwait(false);
        var body = WifiBroadcastJson.ToUpdateJson(current, spec);
        return Parse(await SendAsync(HttpMethod.Put, url, body, ct).ConfigureAwait(false));
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
        => await SendAsync(HttpMethod.Delete, await ItemAsync(id, ct).ConfigureAwait(false), null, ct).ConfigureAwait(false);

    private async Task<string> CollectionAsync(CancellationToken ct)
        => $"{_base}/v1/sites/{await GetSiteIdAsync(ct).ConfigureAwait(false)}/wifi/broadcasts";

    private async Task<string> ItemAsync(Guid id, CancellationToken ct)
        => id == Guid.Empty ? throw new ArgumentException("id must not be empty", nameof(id))
            : $"{await CollectionAsync(ct).ConfigureAwait(false)}/{id}";

    private async Task<JsonObject> GetRawAsync(string url, CancellationToken ct)
        => await SendAsync(HttpMethod.Get, url, null, ct).ConfigureAwait(false) is JsonObject o && o["id"] is not null
            ? o : throw new UnifiWifiException($"GET {url}: controller returned no WiFi broadcast");

    private static WifiBroadcast Parse(JsonNode? n) => n is JsonObject o && o["id"] is not null
        ? WifiBroadcast.FromJson(o)
        : throw new UnifiWifiException("controller returned no WiFi broadcast");

    // The integration API pages every list: {offset, limit, count, totalCount, data}.
    private async Task<List<JsonObject>> ListAllAsync(string url, CancellationToken ct)
    {
        var all = new List<JsonObject>();
        for (var offset = 0; ;)
        {
            var page = await SendAsync(HttpMethod.Get, $"{url}?offset={offset}&limit=200", null, ct).ConfigureAwait(false);
            var data = page?["data"] as JsonArray ?? throw new UnifiWifiException($"GET {url}: response has no data array");
            all.AddRange(data.OfType<JsonObject>());
            var total = page!["totalCount"]?.GetValue<int>() ?? all.Count;
            offset += data.Count;
            if (data.Count == 0 || offset >= total) return all;
        }
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string url, JsonObject? body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method, url);
        if (body is not null) req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new UnifiWifiException($"{method} {url} → {(int)resp.StatusCode}: {Quote(text, body)}");
        try
        {
            return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            throw new UnifiWifiException($"{method} {url}: response is not JSON: {Quote(text, body)}");
        }
    }

    // A response body safe to put in an exception. Redacts by field name, and also by value for
    // the keys just sent, since an error message can repeat one as free text. Redact before
    // truncating, so a cut can't split a secret into something that no longer matches.
    private static string Quote(string text, JsonObject? sent)
    {
        var security = sent?["securityConfiguration"];
        var keys = (security?["presharedKeys"] as JsonArray ?? []).Select(k => k?["passphrase"]).Append(security?["passphrase"]);
        foreach (var key in keys)
        {
            if (key?.GetValue<string>() is not { Length: > 0 } secret) continue;
            // As is, and as either of the two common JSON escapings would write it.
            text = text.Replace(secret, "***")
                .Replace(JsonEncodedText.Encode(secret).ToString(), "***")
                .Replace(JsonEncodedText.Encode(secret, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString(), "***");
        }
        text = SecretField().Replace(text, "$1\"***\"");
        return text.Length > 300 ? text[..300] : text;
    }

    // A value opening with \" is JSON quoted inside a string: everything after it goes.
    [GeneratedRegex("(\\\\?\"(?:x_)?(?:passphrase|password)\\\\?\"\\s*:\\s*)(?:\\\\\"[\\s\\S]*|\"(?:[^\"\\\\]|\\\\.)*\"?|[^,}\\s]*)")]
    private static partial Regex SecretField();

    public void Dispose() => _http.Dispose();
}

public sealed class UnifiWifiException(string message) : Exception(message);
