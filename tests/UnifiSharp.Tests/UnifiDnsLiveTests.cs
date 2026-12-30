using UnifiSharp.Dns;
using UnifiSharp.Legacy;

namespace UnifiSharp.Tests;

#pragma warning disable CS0618 // the legacy static-dns methods are the other view of the same records

/// <summary>dns/policies against the throwaway container, cross-checked through the legacy API.</summary>
[Collection(UnifiContainerCollection.Name)]
public class UnifiDnsLiveTests(UnifiContainerFixture fixture)
{
    [SkippableFact]
    public async Task A_wildcard_written_here_is_seen_changed_and_gone_through_the_legacy_api()
    {
        Skip.If(fixture.SkipReason is not null, fixture.SkipReason);
        const string domain = "*.official.unifisharp-test.invalid";
        using var dns = new UnifiDnsClient(fixture.Integration);

        var created = await dns.CreateAsync(new() { Type = DnsRecordType.A, Domain = domain, Value = "10.231.62.1" });
        try
        {
            var legacy = Assert.Single(await fixture.Client.ListStaticDnsAsync(), r => r.Key == domain);
            Assert.Equal(("A", "10.231.62.1", 300, true), (legacy.RecordType, legacy.Value, legacy.Ttl, legacy.Enabled));

            var updated = await dns.UpdateAsync(created.Id, new() { Value = "10.231.62.2" });
            Assert.Equal(created with { Value = "10.231.62.2" }, updated);
            legacy = Assert.Single(await fixture.Client.ListStaticDnsAsync(), r => r.Key == domain);
            Assert.Equal(("10.231.62.2", 300), (legacy.Value, legacy.Ttl));
        }
        finally
        {
            await dns.DeleteAsync(created.Id);
        }

        Assert.DoesNotContain(await fixture.Client.ListStaticDnsAsync(), r => r.Key == domain);
        Assert.DoesNotContain(await dns.ListAsync(), r => r.Id == created.Id);
    }

    [SkippableFact]
    public async Task A_wildcard_written_through_the_legacy_api_is_read_changed_and_deleted_here()
    {
        Skip.If(fixture.SkipReason is not null, fixture.SkipReason);
        const string domain = "*.legacy.unifisharp-test.invalid";
        using var dns = new UnifiDnsClient(fixture.Integration);

        await fixture.Client.CreateStaticDnsAsync(new UnifiStaticDnsRecord { Key = domain, Value = "10.231.62.3", Ttl = 120 });
        var record = Assert.Single(await dns.ListAsync(), r => r.Domain == domain);
        try
        {
            Assert.Equal(("A_RECORD", "10.231.62.3", 120, true), (record.Type, record.Value, record.TtlSeconds, record.Enabled));

            await dns.UpdateAsync(record.Id, new() { Enabled = false });

            var legacy = Assert.Single(await fixture.Client.ListStaticDnsAsync(), r => r.Key == domain);
            Assert.Equal((false, "10.231.62.3", 120), (legacy.Enabled, legacy.Value, legacy.Ttl));
        }
        finally
        {
            await dns.DeleteAsync(record.Id);
        }

        Assert.DoesNotContain(await fixture.Client.ListStaticDnsAsync(), r => r.Key == domain);
    }

    public static TheoryData<DnsRecordSpec> EveryType => new()
    {
        new() { Type = DnsRecordType.A, Domain = "a.unifisharp-test.invalid", Value = "10.231.62.4" },
        new() { Type = DnsRecordType.Aaaa, Domain = "*.aaaa.unifisharp-test.invalid", Value = "fd00:62::1" },
        new() { Type = DnsRecordType.Cname, Domain = "cname.unifisharp-test.invalid", Value = "a.unifisharp-test.invalid" },
        new() { Type = DnsRecordType.Mx, Domain = "mx.unifisharp-test.invalid", Value = "mail.unifisharp-test.invalid", Priority = 10 },
        new() { Type = DnsRecordType.Txt, Domain = "txt.unifisharp-test.invalid", Value = "unifisharp" },
        new()
        {
            Type = DnsRecordType.Srv, Domain = "srv.unifisharp-test.invalid", Value = "dc.unifisharp-test.invalid",
            Service = "_ldap", Protocol = "_tcp", Priority = 1, Weight = 2, Port = 389,
        },
        new() { Type = DnsRecordType.ForwardDomain, Domain = "forward.unifisharp-test.invalid", Value = "10.231.62.53" },
    };

    [SkippableTheory]
    [MemberData(nameof(EveryType))]
    public async Task Every_type_is_created_updated_and_read_back(DnsRecordSpec spec)
    {
        Skip.If(fixture.SkipReason is not null, fixture.SkipReason);
        using var dns = new UnifiDnsClient(fixture.Integration);

        var created = await dns.CreateAsync(spec);
        try
        {
            Assert.Equal((spec.Domain, spec.Value, true), (created.Domain, created.Value, created.Enabled));
            Assert.Equal((spec.Priority, spec.Weight, spec.Port, spec.Service, spec.Protocol),
                (created.Priority, created.Weight, created.Port, created.Service, created.Protocol));
            Assert.Equal(spec.Type is DnsRecordType.A or DnsRecordType.Aaaa or DnsRecordType.Cname ? 300 : null, created.TtlSeconds);

            await dns.UpdateAsync(created.Id, new() { Enabled = false });

            Assert.Equal(created with { Enabled = false }, await dns.GetAsync(created.Id));
        }
        finally
        {
            await dns.DeleteAsync(created.Id);
        }
    }

    [SkippableFact]
    public async Task A_refusal_carries_the_controllers_reason()
    {
        Skip.If(fixture.SkipReason is not null, fixture.SkipReason);
        using var dns = new UnifiDnsClient(fixture.Integration);

        var ex = await Assert.ThrowsAsync<UnifiDnsException>(() => dns.CreateAsync(
            new() { Type = DnsRecordType.Cname, Domain = "*.cname.unifisharp-test.invalid", Value = "a.unifisharp-test.invalid" }));

        Assert.Contains("domain must be valid domain", ex.Message);
    }
}
