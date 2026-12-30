using UnifiSharp.Networks;
using UnifiSharp.Wifi;

namespace UnifiSharp.Tests;

/// <summary>Official network create and delete against the throwaway container.</summary>
[Collection(UnifiContainerCollection.Name)]
public class UnifiNetworkLiveTests(UnifiContainerFixture fixture)
{
    [SkippableFact]
    public async Task A_vlan_is_created_bound_to_an_ssid_and_deleted()
    {
        Skip.If(fixture.SkipReason is not null, fixture.SkipReason);
        using var networks = new UnifiNetworkClient(fixture.Integration);
        using var wifi = new UnifiWifiClient(fixture.Integration);

        var created = await networks.CreateAsync(new() { Name = "unifisharp-test-official-vlan", VlanId = 3963 });
        try
        {
            Assert.Equal(("unifisharp-test-official-vlan", 3963, true, true), (created.Name, created.VlanId, created.Enabled, created.IsVlanOnly));
            Assert.Contains(created, await networks.ListAsync());

            // The legacy adapter sees the same network, and ties the two ids together.
            var raw = Assert.Single(await fixture.Client.ListNetworksRawAsync(), n => (string?)n["external_id"] == created.Id.ToString());
            Assert.Equal("vlan-only", (string?)raw["purpose"]);
            Assert.Equal("3963", raw["vlan"]!.ToString());

            var ssid = await wifi.CreateAsync(new()
            {
                Name = "unifisharp-test-ssid", Security = WifiSecurity.Open, NetworkId = created.Id, FrequenciesGHz = [2.4, 5],
            });
            try
            {
                Assert.Equal(created.Id, ssid.NetworkId);

                // Still in use: refused with the controller's reason, and the network stays.
                var ex = await Assert.ThrowsAsync<UnifiNetworkException>(() => networks.DeleteAsync(created.Id));
                Assert.Contains("referenced", ex.Message);
                Assert.Equal(created, await networks.GetAsync(created.Id));
            }
            finally
            {
                await wifi.DeleteAsync(ssid.Id);
            }
        }
        finally
        {
            await networks.DeleteAsync(created.Id);
        }

        Assert.DoesNotContain(await networks.ListAsync(), n => n.Id == created.Id);
    }

    [SkippableFact]
    public async Task The_default_network_is_not_vlan_only_and_is_not_deleted()
    {
        Skip.If(fixture.SkipReason is not null, fixture.SkipReason);
        using var networks = new UnifiNetworkClient(fixture.Integration);
        var before = Assert.Single(await networks.ListAsync(), n => n.IsDefault);

        var ex = await Assert.ThrowsAsync<UnifiNetworkException>(() => networks.DeleteAsync(before.Id));

        Assert.Contains("not VLAN-only", ex.Message);
        Assert.Equal(before, await networks.GetAsync(before.Id));
    }
}
