using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UnifiSharp;

/// <summary>
/// The JSON transport the DNS and network clients share: API key, site lookup, paging, and the
/// controller's error body in the exception. The error factory makes the caller's own
/// exception type.
/// </summary>
internal sealed class IntegrationHttp : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _base;
    private readonly string? _siteName;
    private readonly Func<string, Exception> _error;
    private Guid? _siteId;

    public IntegrationHttp(UnifiClientOptions options, string? siteName, HttpMessageHandler? handler, Func<string, Exception> error)
    {
        ArgumentNullException.ThrowIfNull(options);
        handler ??= options.VerifyTls ? new HttpClientHandler()
            : new HttpClientHandler { ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.Add("X-API-KEY", options.ApiKey);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _base = options.BaseUrl.AbsoluteUri.TrimEnd('/');
        _siteName = siteName;
        _error = error;
    }

    public async Task<Guid> GetSiteIdAsync(CancellationToken ct)
    {
        if (_siteId is { } id) return id;
        var sites = await ListAllAsync($"{_base}/v1/sites", ct).ConfigureAwait(false);
        var site = _siteName is null ? sites.FirstOrDefault()
            : sites.FirstOrDefault(s => string.Equals(s["name"]?.GetValue<string>(), _siteName, StringComparison.OrdinalIgnoreCase));
        _siteId = site?["id"]?.GetValue<string>() is { } sid ? Guid.Parse(sid)
            : throw _error($"site '{_siteName ?? "(first)"}' not found");
        return _siteId.Value;
    }

    /// <summary>The url of a site resource, e.g. <c>dns/policies</c>, or of one item in it.</summary>
    public async Task<string> UrlAsync(string resource, CancellationToken ct)
        => $"{_base}/v1/sites/{await GetSiteIdAsync(ct).ConfigureAwait(false)}/{resource}";

    public async Task<string> UrlAsync(string resource, Guid id, CancellationToken ct)
        => id == Guid.Empty ? throw new ArgumentException("id must not be empty", nameof(id))
            : $"{await UrlAsync(resource, ct).ConfigureAwait(false)}/{id}";

    // The integration API pages every list: {offset, limit, count, totalCount, data}.
    public async Task<List<JsonObject>> ListAllAsync(string url, CancellationToken ct)
    {
        var all = new List<JsonObject>();
        for (var offset = 0; ;)
        {
            var page = await SendAsync(HttpMethod.Get, $"{url}?offset={offset}&limit=200", null, ct).ConfigureAwait(false);
            var data = page?["data"] as JsonArray ?? throw _error($"GET {url}: response has no data array");
            all.AddRange(data.OfType<JsonObject>());
            var total = page!["totalCount"]?.GetValue<int>() ?? all.Count;
            offset += data.Count;
            if (data.Count == 0 || offset >= total) return all;
        }
    }

    /// <summary>Send a request whose answer must be one object with an id.</summary>
    public async Task<JsonObject> SendForObjectAsync(HttpMethod method, string url, JsonObject? body, CancellationToken ct)
        => await SendAsync(method, url, body, ct).ConfigureAwait(false) is JsonObject o && o["id"] is not null
            ? o : throw _error($"{method} {url}: controller returned no object");

    public async Task<JsonNode?> SendAsync(HttpMethod method, string url, JsonObject? body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method, url);
        if (body is not null) req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw _error($"{method} {url} → {(int)resp.StatusCode}: {Truncate(text)}");
        try
        {
            return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            throw _error($"{method} {url}: response is not JSON: {Truncate(text)}");
        }
    }

    private static string Truncate(string s) => s.Length > 300 ? s[..300] : s;

    public void Dispose() => _http.Dispose();
}
