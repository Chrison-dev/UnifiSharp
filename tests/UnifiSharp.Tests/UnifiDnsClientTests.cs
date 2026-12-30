using System.Net;
using System.Text.Json.Nodes;
using UnifiSharp.Dns;

namespace UnifiSharp.Tests;

// What the client sends, against a canned handler. What a controller accepts is in UnifiDnsLiveTests.
public class UnifiDnsClientTests
{
    private static readonly Guid Id = IntegrationStub.Id;
    private static readonly string Collection = $"/proxy/network/integration/v1/sites/{IntegrationStub.Site}/dns/policies";
    private static readonly DnsRecordSpec A = new() { Type = DnsRecordType.A, Domain = "*.lab.example.com", Value = "10.10.0.13" };
    private static readonly DnsRecordSpec Srv = new()
    {
        Type = DnsRecordType.Srv, Domain = "example.com", Value = "dc.example.com",
        Service = "_ldap", Protocol = "_tcp", Priority = 0, Weight = 5, Port = 389,
    };

    private static JsonObject Current(string type = "A_RECORD", string rest = "\"ipv4Address\":\"10.0.0.1\",\"ttlSeconds\":60") => JsonNode.Parse(
        $$"""{"id":"{{Id}}","metadata":{"origin":"USER_DEFINED"},"type":"{{type}}","enabled":false,"domain":"old.example.com","futureKey":[1],{{rest}}}""")!.AsObject();

    [Fact]
    public async Task Create_posts_the_record_with_the_default_ttl()
    {
        var h = new IntegrationStub();
        using var c = new UnifiDnsClient(IntegrationStub.Options, handler: h);

        var created = await c.CreateAsync(A);

        var (method, uri, body) = h.Requests[^1];
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal(Collection, uri.AbsolutePath);
        Assert.Equal("""{"type":"A_RECORD","enabled":true,"domain":"*.lab.example.com","ipv4Address":"10.10.0.13","ttlSeconds":300}""", body);
        Assert.Equal(Id, created.Id);
        Assert.Equal("10.10.0.13", created.Value);
    }

    public static TheoryData<DnsRecordSpec, string> Bodies => new()
    {
        { new() { Type = DnsRecordType.Aaaa, Domain = "a.x", Value = "fd00::1", TtlSeconds = 0 }, """{"type":"AAAA_RECORD","enabled":true,"domain":"a.x","ipv6Address":"fd00::1","ttlSeconds":0}""" },
        { new() { Type = DnsRecordType.Cname, Domain = "a.x", Value = "b.x", TtlSeconds = 604800 }, """{"type":"CNAME_RECORD","enabled":true,"domain":"a.x","targetDomain":"b.x","ttlSeconds":604800}""" },
        { new() { Type = DnsRecordType.Mx, Domain = "a.x", Value = "m.x", Priority = 10, Enabled = false }, """{"type":"MX_RECORD","enabled":false,"domain":"a.x","mailServerDomain":"m.x","priority":10}""" },
        { new() { Type = DnsRecordType.Txt, Domain = "a.x", Value = "hello" }, """{"type":"TXT_RECORD","enabled":true,"domain":"a.x","text":"hello"}""" },
        { Srv, """{"type":"SRV_RECORD","enabled":true,"domain":"example.com","serverDomain":"dc.example.com","priority":0,"weight":5,"port":389,"service":"_ldap","protocol":"_tcp"}""" },
        { new() { Type = DnsRecordType.ForwardDomain, Domain = "a.x", Value = "8.8.4.4" }, """{"type":"FORWARD_DOMAIN","enabled":true,"domain":"a.x","ipAddress":"8.8.4.4"}""" },
    };

    [Theory]
    [MemberData(nameof(Bodies))]
    public async Task A_record_reads_back_with_the_type_its_spec_was_written_with(DnsRecordSpec spec, string body)
    {
        using var c = new UnifiDnsClient(IntegrationStub.Options, handler: new IntegrationStub());

        var record = await c.CreateAsync(spec);

        Assert.Equal(spec.Type, record.KnownType);
        Assert.Equal((string?)JsonNode.Parse(body)!["type"], record.Type);
    }

    [Theory]
    [InlineData("fd00:62::1")]
    [InlineData("2001:db8:0:1:1:1:1:1")]
    [InlineData("::ffff:10.0.0.1")]
    public void A_canonical_ipv6_address_is_accepted(string address)
        => Assert.Equal(address, (string?)DnsRecordJson.ToCreateJson(A with { Type = DnsRecordType.Aaaa, Value = address })["ipv6Address"]);

    [Theory]
    [MemberData(nameof(Bodies))]
    public void Each_type_sends_exactly_the_fields_its_schema_has(DnsRecordSpec spec, string expected)
        => Assert.Equal(expected, DnsRecordJson.ToCreateJson(spec).ToJsonString());

    public static TheoryData<DnsRecordSpec> Refused => new()
    {
        A with { Type = null },
        A with { Type = (DnsRecordType)99 },
        A with { Domain = null },
        A with { Domain = " " },
        A with { Domain = new string('x', 128) },
        A with { Value = null },
        A with { Value = "fd00::1" },
        A with { Value = "10" },                          // parses as 0.0.0.10
        A with { TtlSeconds = -1 },
        A with { TtlSeconds = 86401 },
        A with { Priority = 1 },                          // A has no priority
        A with { Type = DnsRecordType.Aaaa },             // an IPv4 value
        A with { Type = DnsRecordType.Aaaa, Value = "[fd00::1]" },
        A with { Type = DnsRecordType.Aaaa, Value = "fe80::1%1" },
        A with { Type = DnsRecordType.Aaaa, Value = "FD00:0:0::1" },
        A with { Type = DnsRecordType.ForwardDomain, Value = "[fd00::1]" },
        A with { Type = DnsRecordType.Mx, Value = "m.x" },   // no priority
        A with { Type = DnsRecordType.Txt, Value = "t", TtlSeconds = 300 },
        A with { Type = DnsRecordType.ForwardDomain, Value = "dns.x" },
        Srv with { Service = null },
        Srv with { Port = 65536 },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task Create_refuses_an_incomplete_or_contradictory_spec_before_any_request(DnsRecordSpec spec)
    {
        var h = new IntegrationStub();
        using var c = new UnifiDnsClient(IntegrationStub.Options, handler: h);

        await Assert.ThrowsAsync<ArgumentException>(() => c.CreateAsync(spec));

        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Update_reads_then_puts_the_whole_object_with_only_the_set_keys_changed()
    {
        var h = new IntegrationStub(Current().ToJsonString());
        using var c = new UnifiDnsClient(IntegrationStub.Options, handler: h);

        await c.UpdateAsync(Id, new() { Value = "10.0.0.2" });

        Assert.Equal([HttpMethod.Get, HttpMethod.Get, HttpMethod.Put], h.Requests.Select(r => r.Method));   // site, record, write
        Assert.Equal($"{Collection}/{Id}", h.Requests[^1].Uri.AbsolutePath);
        var expected = Current();
        expected.Remove("id");
        expected.Remove("metadata");
        expected["ipv4Address"] = "10.0.0.2";
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(h.Requests[^1].Body!)));
    }

    [Fact]
    public void Update_fills_in_a_ttl_the_read_did_not_return()
        => Assert.Equal(300, (int)DnsRecordJson.ToUpdateJson(Current(rest: "\"ipv4Address\":\"10.0.0.1\""), new() { Enabled = true })["ttlSeconds"]!);

    [Fact]
    public void Update_refuses_a_change_of_type_and_a_type_it_does_not_know()
    {
        Assert.Throws<ArgumentException>(() => DnsRecordJson.ToUpdateJson(Current(), new() { Type = DnsRecordType.Txt }));
        Assert.Throws<ArgumentException>(() => DnsRecordJson.ToUpdateJson(Current(type: "NEW_RECORD"), new() { Enabled = true }));
    }

    [Fact]
    public async Task List_reads_an_unknown_type_with_an_empty_value()
    {
        using var c = new UnifiDnsClient(IntegrationStub.Options, handler: new IntegrationStub(Current(type: "NEW_RECORD").ToJsonString()));

        var record = Assert.Single(await c.ListAsync());

        Assert.Null(record.KnownType);
        Assert.Equal(("NEW_RECORD", "old.example.com", "", "USER_DEFINED"), (record.Type, record.Domain, record.Value, record.Origin));
    }

    [Fact]
    public async Task Delete_uses_the_record_path_and_an_empty_id_is_refused()
    {
        var h = new IntegrationStub();
        using var c = new UnifiDnsClient(IntegrationStub.Options, handler: h);

        await c.DeleteAsync(Id);
        Assert.Equal((HttpMethod.Delete, $"{Collection}/{Id}"), (h.Requests[^1].Method, h.Requests[^1].Uri.AbsolutePath));

        await Assert.ThrowsAsync<ArgumentException>(() => c.DeleteAsync(Guid.Empty));
    }

    [Fact]
    public async Task A_refused_write_carries_the_controllers_message()
    {
        var h = new IntegrationStub(status: HttpStatusCode.BadRequest, error: """{"message":"domain must be valid domain"}""");
        using var c = new UnifiDnsClient(IntegrationStub.Options, handler: h);

        var ex = await Assert.ThrowsAsync<UnifiDnsException>(() => c.CreateAsync(A));

        Assert.Contains("400", ex.Message);
        Assert.Contains("domain must be valid domain", ex.Message);
    }
}
