using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using UnifiSharp.Firewall;

namespace UnifiSharp.Tests;

public class UnifiFirewallClientTests
{
    private static readonly Guid Site = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Zone = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid Policy = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000003");

    private static readonly FirewallNames Names = new(
        new Dictionary<string, Guid> { ["Internal"] = Zone }, new Dictionary<string, Guid>());

    private static readonly FirewallPolicySpec Spec = new()
    {
        Name = "renamed", Source = new() { Zone = "Internal" }, Destination = new() { Zone = "Internal" },
    };

    // The PUT replaces the policy and the API defaults reportFlowEnabled to true when omitted.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_keeps_the_live_flow_reporting_setting(bool live)
    {
        var sent = await UpdateAsync($$"""{"id":"{{Policy}}","reportFlowEnabled":{{(live ? "true" : "false")}}}""");

        Assert.Equal(live, sent["reportFlowEnabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Update_sends_no_flow_reporting_setting_to_a_controller_without_one()
    {
        var sent = await UpdateAsync($$"""{"id":"{{Policy}}"}""");

        Assert.False(sent.ContainsKey("reportFlowEnabled"));
    }

    private static async Task<JsonObject> UpdateAsync(string livePolicy)
    {
        var handler = new Controller(livePolicy);
        using var client = new UnifiFirewallClient(
            new UnifiClientOptions { BaseUrl = new Uri("https://unifi.test/integration"), ApiKey = "k" }, handler: handler);

        await client.UpdateAsync(Policy, Spec, Names);

        return Assert.IsType<JsonObject>(handler.Put);
    }

    private sealed class Controller(string livePolicy) : HttpMessageHandler
    {
        public JsonNode? Put { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            string body;
            if (path.EndsWith("/v1/sites"))
                body = $$"""{"totalCount":1,"data":[{"id":"{{Site}}","name":"Default"}]}""";
            else
            {
                Assert.EndsWith($"/firewall/policies/{Policy}", path);
                if (request.Method == HttpMethod.Put) Put = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct));
                body = livePolicy;
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
