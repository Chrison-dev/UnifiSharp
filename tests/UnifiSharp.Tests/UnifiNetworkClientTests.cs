using System.Net;
using UnifiSharp.Networks;

namespace UnifiSharp.Tests;

// What the client sends, against a canned handler. What a controller accepts is in UnifiNetworkLiveTests.
public class UnifiNetworkClientTests
{
    private static readonly Guid Id = IntegrationStub.Id;
    private static readonly string Collection = $"/proxy/network/integration/v1/sites/{IntegrationStub.Site}/networks";

    private static string Current(string management) =>
        $$"""{"id":"{{Id}}","metadata":{"origin":"USER_DEFINED"},"management":"{{management}}","name":"iot","enabled":true,"vlanId":60,"default":false}""";

    [Fact]
    public async Task Create_posts_an_unmanaged_network()
    {
        var h = new IntegrationStub();
        using var c = new UnifiNetworkClient(IntegrationStub.Options, handler: h);

        var created = await c.CreateAsync(new() { Name = "iot", VlanId = 60 });

        var (method, uri, body) = h.Requests[^1];
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal(Collection, uri.AbsolutePath);
        Assert.Equal("""{"management":"UNMANAGED","name":"iot","enabled":true,"vlanId":60}""", body);
        Assert.Equal(Id, created.Id);
        Assert.True(created.IsVlanOnly);
    }

    [Theory]
    [InlineData("", 60)]
    [InlineData("iot", 1)]
    [InlineData("iot", 4010)]
    public async Task Create_refuses_a_bad_spec_before_any_request(string name, int vlan)
    {
        var h = new IntegrationStub();
        using var c = new UnifiNetworkClient(IntegrationStub.Options, handler: h);

        await Assert.ThrowsAsync<ArgumentException>(() => c.CreateAsync(new() { Name = name, VlanId = vlan }));

        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task List_reads_every_kind_of_network()
    {
        using var c = new UnifiNetworkClient(IntegrationStub.Options, handler: new IntegrationStub(Current("GATEWAY")));

        var n = Assert.Single(await c.ListAsync());

        Assert.Equal((Id, "iot", "GATEWAY", 60, true, false, "USER_DEFINED", false),
            (n.Id, n.Name, n.Management, n.VlanId, n.Enabled, n.IsDefault, n.Origin, n.IsVlanOnly));
    }

    [Fact]
    public async Task Delete_removes_a_vlan_only_network()
    {
        var h = new IntegrationStub(Current("UNMANAGED"));
        using var c = new UnifiNetworkClient(IntegrationStub.Options, handler: h);

        await c.DeleteAsync(Id);

        Assert.Equal((HttpMethod.Delete, $"{Collection}/{Id}", ""), (h.Requests[^1].Method, h.Requests[^1].Uri.AbsolutePath, h.Requests[^1].Uri.Query));
    }

    [Theory]
    [InlineData("GATEWAY")]
    [InlineData("SWITCH")]
    public async Task Delete_refuses_any_other_kind(string management)
    {
        var h = new IntegrationStub(Current(management));
        using var c = new UnifiNetworkClient(IntegrationStub.Options, handler: h);

        await Assert.ThrowsAsync<UnifiNetworkException>(() => c.DeleteAsync(Id));

        Assert.DoesNotContain(h.Requests, r => r.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task A_refused_write_carries_the_controllers_message()
    {
        var h = new IntegrationStub(status: HttpStatusCode.BadRequest, error: """{"message":"vlan already used"}""");
        using var c = new UnifiNetworkClient(IntegrationStub.Options, handler: h);

        var ex = await Assert.ThrowsAsync<UnifiNetworkException>(() => c.CreateAsync(new() { Name = "iot", VlanId = 60 }));

        Assert.Contains("vlan already used", ex.Message);
    }
}
