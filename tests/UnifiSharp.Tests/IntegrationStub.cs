using System.Net;
using System.Text.Json.Nodes;

namespace UnifiSharp.Tests;

// A canned integration API: answers the site list, then `details` for any read; POST and PUT echo
// the body with an id. `error`/`status`, when given, replace every other response.
internal sealed class IntegrationStub(string? details = null, HttpStatusCode status = HttpStatusCode.OK, string? error = null) : HttpMessageHandler
{
    public const string Site = "11111111-1111-1111-1111-111111111111";
    public static readonly Guid Id = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly UnifiClientOptions Options = new() { BaseUrl = new Uri("https://gw.lan/proxy/network/integration"), ApiKey = "k" };

    public List<(HttpMethod Method, Uri Uri, string? Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        Requests.Add((request.Method, request.RequestUri!, sent));
        Assert.Equal("k", request.Headers.GetValues("X-API-KEY").Single());

        static HttpResponseMessage Reply(string body, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(body) };
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/v1/sites")) return Reply($$"""{"totalCount":1,"data":[{"id":"{{Site}}","name":"Default"}]}""");
        if (error is not null) return Reply(error, status);
        if (request.Method == HttpMethod.Delete) return Reply("");
        if (request.Method == HttpMethod.Get)
            return Reply(path.EndsWith(Id.ToString()) ? details! : $$"""{"totalCount":1,"data":[{{details}}]}""");
        var echo = JsonNode.Parse(sent!)!.AsObject();
        echo["id"] = Id.ToString();
        return Reply(echo.ToJsonString());
    }
}
