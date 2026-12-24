using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using UnifiSharp.Wifi;

namespace UnifiSharp.Tests;

// Unit tests for wifi/broadcasts against a canned handler. They show what the client sends;
// nothing here shows what a controller accepts.
public class UnifiWifiClientTests
{
    private const string Psk = "correct-horse-battery-staple-9271";
    private const string Site = "11111111-1111-1111-1111-111111111111";
    private static readonly Guid Id = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Net = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly string Collection = $"/proxy/network/integration/v1/sites/{Site}/wifi/broadcasts";

    private static readonly WifiBroadcastSpec Spec = new()
    {
        Name = "Leapmotor C10 Hub",
        Security = WifiSecurity.Wpa2Personal,
        Passphrase = Psk,
        NetworkId = Net,
        FrequenciesGHz = [2.4, 5],
    };

    // A details response with settings this library does not model.
    private static string Current(string security = "WPA2_PERSONAL", string type = "STANDARD", string? filter = null) => $$$"""
        {"id":"{{{Id}}}","metadata":{"origin":"USER_DEFINED"},"type":"{{{type}}}","name":"old","enabled":true,
         "hideName":false,"clientIsolationEnabled":true,"network":{"type":"NATIVE"},
         "broadcastingFrequenciesGHz":[5],"mloEnabled":true,"clientFilteringPolicy":{"action":"BLOCK","macAddressFilter":["aa:bb:cc:dd:ee:ff"]},
         {{{(filter is null ? "" : $"\"broadcastingDeviceFilter\":{filter},")}}}
         "securityConfiguration":{"type":"{{{security}}}","passphrase":"{{{Psk}}}","fastRoamingEnabled":true,"pmfMode":"OPTIONAL"}}
        """;

    [Fact]
    public async Task Create_posts_every_required_field_and_omits_unset_optional_ones()
    {
        var h = new Handler();
        using var c = h.Client();

        var created = await c.CreateAsync(Spec);

        var (method, uri, body) = h.Requests[^1];
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal(Collection, uri.AbsolutePath);
        var json = JsonNode.Parse(body!)!.AsObject();
        // The "required" list of the STANDARD create schema, plus type.
        string[] required = ["advertiseDeviceName", "arpProxyEnabled", "broadcastingFrequenciesGHz", "bssTransitionEnabled",
            "channel2gLockedTo6", "clientIsolationEnabled", "dtimPeriod2gLockedTo3", "enabled", "hideName",
            "multicastToUnicastConversionEnabled", "name", "securityConfiguration", "uapsdEnabled", "type"];
        Assert.Equal(required.Append("network").Order(), json.Select(p => p.Key).Order());
        Assert.Equal("STANDARD", (string?)json["type"]);
        Assert.True((bool)json["enabled"]!);
        Assert.False((bool)json["arpProxyEnabled"]!);
        Assert.Equal([2.4, 5], json["broadcastingFrequenciesGHz"]!.AsArray().Select(n => (double)n!));
        Assert.Equal("SPECIFIC", (string?)json["network"]!["type"]);
        Assert.Equal(Net.ToString(), (string?)json["network"]!["networkId"]);
        var security = json["securityConfiguration"]!.AsObject();
        Assert.Equal(["fastRoamingEnabled", "passphrase", "type"], security.Select(p => p.Key).Order());
        Assert.False((bool)security["fastRoamingEnabled"]!);   // the controller insists; the schema does not
        Assert.Equal(Psk, (string?)security["passphrase"]);   // the wire carries it; nothing else may
        Assert.Equal(Id, created.Id);
    }

    [Fact]
    public void Create_defaults_to_the_native_network()
        => Assert.Equal("""{"type":"NATIVE"}""", WifiBroadcastJson.ToCreateJson(Spec with { NetworkId = null })["network"]!.ToJsonString());

    [Fact]
    public void Wpa3_types_send_the_settings_the_schema_requires()
    {
        var spec = Spec with { Security = WifiSecurity.Wpa2Wpa3Personal, Sae = new(5, 5), PmfMode = WifiPmfMode.Optional };

        var security = WifiBroadcastJson.ToCreateJson(spec)["securityConfiguration"]!;

        Assert.Equal("WPA2_WPA3_PERSONAL", (string?)security["type"]);
        Assert.Equal("OPTIONAL", (string?)security["pmfMode"]);
        Assert.False((bool)security["wpa3FastRoamingEnabled"]!);
        Assert.Equal("""{"anticloggingThresholdSeconds":5,"syncTimeSeconds":5}""", security["saeConfiguration"]!.ToJsonString());
    }

    public static TheoryData<WifiBroadcastSpec> Incomplete => new()
    {
        Spec with { Name = null },
        Spec with { Security = null },
        Spec with { FrequenciesGHz = null },
        Spec with { FrequenciesGHz = [] },
        Spec with { FrequenciesGHz = [3] },
        Spec with { Passphrase = null },
        Spec with { Passphrase = "short" },
        Spec with { Passphrase = new string('x', 64) },
        Spec with { Security = WifiSecurity.Open },                                        // takes no passphrase
        Spec with { Security = WifiSecurity.Wpa3Personal },                                // no SAE settings
        Spec with { Security = WifiSecurity.Wpa3Personal, Sae = new(0, 5) },
        Spec with { Security = WifiSecurity.Wpa2Wpa3Personal, Sae = new(5, 5) },           // no pmfMode
        Spec with { NativeNetwork = true },                                                // and networkId
    };

    [Theory]
    [MemberData(nameof(Incomplete))]
    public async Task Create_refuses_an_incomplete_or_contradictory_spec_before_any_request(WifiBroadcastSpec spec)
    {
        var h = new Handler();
        using var c = h.Client();

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => c.CreateAsync(spec));

        Assert.DoesNotContain(Psk, ex.ToString());
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Update_reads_then_puts_the_whole_object_with_only_the_set_keys_changed()
    {
        var h = new Handler(details: Current());
        using var c = h.Client();

        await c.UpdateAsync(Id, new WifiBroadcastSpec { HideName = true });

        Assert.Equal([HttpMethod.Get, HttpMethod.Get, HttpMethod.Put], h.Requests.Select(r => r.Method));   // sites, details, put
        Assert.All(h.Requests.Skip(1), r => Assert.Equal($"{Collection}/{Id}", r.Uri.AbsolutePath));
        var expected = JsonNode.Parse(Current())!.AsObject();
        expected.Remove("id");
        expected.Remove("metadata");
        expected["hideName"] = true;
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(h.Requests[^1].Body!)), h.Requests[^1].Body);
    }

    [Fact]
    public void A_change_of_security_type_keeps_only_what_the_new_type_declares()
    {
        var current = JsonNode.Parse(Current())!.AsObject();

        var open = WifiBroadcastJson.ToUpdateJson(current, new() { Security = WifiSecurity.Open });
        var wpa3 = WifiBroadcastJson.ToUpdateJson(current, new() { Security = WifiSecurity.Wpa3Personal, Sae = new(5, 5) });

        Assert.Equal("""{"type":"OPEN"}""", open["securityConfiguration"]!.ToJsonString());
        Assert.Equal(["fastRoamingEnabled", "passphrase", "saeConfiguration", "type"],
            wpa3["securityConfiguration"]!.AsObject().Select(p => p.Key).Order());
    }

    [Fact]
    public void Turning_an_open_broadcast_into_a_wpa_one_adds_the_fast_roaming_setting()
    {
        var open = WifiBroadcastJson.ToCreateJson(Spec with { Security = WifiSecurity.Open, Passphrase = null });
        Assert.Null(open["securityConfiguration"]!["fastRoamingEnabled"]);

        var wpa = WifiBroadcastJson.ToUpdateJson(open, new() { Security = WifiSecurity.Wpa2Personal, Passphrase = Psk });

        Assert.False((bool)wpa["securityConfiguration"]!["fastRoamingEnabled"]!);
    }

    [Fact]
    public void Narrowing_to_one_band_drops_band_steering()
    {
        var current = JsonNode.Parse(Current())!.AsObject();
        current["bandSteeringEnabled"] = false;

        Assert.False(WifiBroadcastJson.ToUpdateJson(current, new() { FrequenciesGHz = [5] }).ContainsKey("bandSteeringEnabled"));
        Assert.True(WifiBroadcastJson.ToUpdateJson(current, new() { FrequenciesGHz = [2.4, 5] }).ContainsKey("bandSteeringEnabled"));
    }

    [Theory]
    [InlineData("WPA2_ENTERPRISE", "STANDARD")]
    [InlineData("WPA2_PERSONAL", "IOT_OPTIMIZED")]
    public async Task Update_refuses_what_it_cannot_change_without_sending_a_put(string security, string type)
    {
        var h = new Handler(details: Current(security, type));
        using var c = h.Client();
        var change = type == "STANDARD" ? new WifiBroadcastSpec { Passphrase = Psk } : new WifiBroadcastSpec { FrequenciesGHz = [5] };

        await Assert.ThrowsAsync<ArgumentException>(() => c.UpdateAsync(Id, change));

        Assert.DoesNotContain(h.Requests, r => r.Method == HttpMethod.Put);
    }

    [Fact]
    public async Task Update_can_rename_an_enterprise_broadcast_and_leaves_its_security_alone()
    {
        var h = new Handler(details: Current("WPA2_ENTERPRISE"));
        using var c = h.Client();

        await c.UpdateAsync(Id, new WifiBroadcastSpec { Name = "new" });

        Assert.Equal("WPA2_ENTERPRISE", (string?)JsonNode.Parse(h.Requests[^1].Body!)!["securityConfiguration"]!["type"]);
    }

    [Fact]
    public async Task List_and_delete_use_the_broadcasts_paths_and_list_drops_the_passphrase()
    {
        var h = new Handler(details: Current());
        using var c = h.Client();

        var row = Assert.Single(await c.ListAsync());
        await c.DeleteAsync(Id);

        Assert.Equal(Id, row.Id);
        Assert.Equal("WPA2_PERSONAL", row.Security);
        Assert.Null(row.Passphrase);
        Assert.Equal([Collection, $"{Collection}/{Id}"], h.Requests.Skip(1).Select(r => r.Uri.AbsolutePath));
        Assert.Equal(HttpMethod.Delete, h.Requests[^1].Method);
    }

    [Fact]
    public async Task An_empty_id_is_refused()
    {
        var h = new Handler();
        using var c = h.Client();

        await Assert.ThrowsAsync<ArgumentException>(() => c.GetAsync(Guid.Empty));
        await Assert.ThrowsAsync<ArgumentException>(() => c.UpdateAsync(Guid.Empty, Spec));
        await Assert.ThrowsAsync<ArgumentException>(() => c.DeleteAsync(Guid.Empty));
        Assert.DoesNotContain(h.Requests, r => r.Uri.AbsolutePath.Contains("broadcasts"));
    }

    [Fact]
    public async Task The_passphrase_is_not_printed_or_serialized()
    {
        var h = new Handler(details: Current());
        using var c = h.Client();
        var live = await c.GetAsync(Id);

        Assert.Equal(Psk, live.Passphrase);
        Assert.Contains("Passphrase = ***", Spec.ToString());
        Assert.Contains("Passphrase = ***", live.ToString());
        Assert.Contains("Passphrase = (unset)", (Spec with { Passphrase = null }).ToString());
        foreach (var text in new[] { $"{Spec}", $"{live}", JsonSerializer.Serialize(Spec), JsonSerializer.Serialize(live) })
            Assert.DoesNotContain(Psk, text);
    }

    [Theory]
    [InlineData("""{"message":"bad","securityConfiguration":{"passphrase":"__PSK__"}}""")]
    [InlineData("""{"message":"bad: __PSK__ is too common"}""")]                        // free text
    [InlineData("""{"message":"bad","request":"{\"passphrase\":\"__PSK__\"}"}""")]      // request quoted as a string
    public async Task The_passphrase_is_not_in_the_exception_for_a_rejected_write(string template)
    {
        var h = new Handler(status: HttpStatusCode.BadRequest, error: template.Replace("__PSK__", Psk));
        using var c = h.Client();

        var ex = await Assert.ThrowsAsync<UnifiWifiException>(() => c.CreateAsync(Spec));

        Assert.DoesNotContain(Psk, ex.ToString());
        Assert.Contains("400", ex.Message);
        Assert.Contains("bad", ex.Message);   // the controller's message survives
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, """{"data":[{"passphrase":"__PSK__","name":""")]        // truncated JSON
    [InlineData(HttpStatusCode.BadGateway, """<html>{"passphrase": "__PSK__"}</html>""")]          // not JSON at all
    [InlineData(HttpStatusCode.OK, """<html>{"x_passphrase": "__PSK__"}</html>""")]                // not JSON, but 200
    [InlineData(HttpStatusCode.OK, """{"passphrase":"__PSK__"}""")]                                // JSON, wrong shape
    [InlineData(HttpStatusCode.BadGateway, """{"passphrase":"with \"quote\" __PSK__ tail"}""")]    // escapes inside the value
    public async Task The_passphrase_is_not_in_the_exception_for_an_unparseable_response(HttpStatusCode status, string template)
    {
        var h = new Handler(status: status, error: template.Replace("__PSK__", Psk));
        using var c = h.Client();

        var ex = await Assert.ThrowsAsync<UnifiWifiException>(() => c.GetAsync(Id));

        Assert.DoesNotContain(Psk, ex.ToString());
        Assert.DoesNotContain("tail", ex.ToString());
    }

    [Fact]
    public async Task A_response_that_is_cut_off_inside_the_passphrase_does_not_leak_a_prefix()
    {
        var h = new Handler(status: HttpStatusCode.BadGateway, error: $$"""{"passphrase":"{{Psk[..10]}}""");
        using var c = h.Client();

        var ex = await Assert.ThrowsAsync<UnifiWifiException>(() => c.GetAsync(Id));

        Assert.DoesNotContain(Psk[..10], ex.ToString());
    }

    [Theory]
    [InlineData("""{"message":"bad __ESC__"}""")]                                   // free text, escaped
    [InlineData("""{"request":"{\"passphrase\":\"__ESC__\"}"}""")]                  // escaped JSON, on a read
    public async Task A_passphrase_with_a_quote_in_it_is_not_in_the_exception(string template)
    {
        var h = new Handler(status: HttpStatusCode.BadRequest, error: template.Replace("__ESC__", "sec\\\"ret-tail"));
        using var c = h.Client();

        var write = await Assert.ThrowsAsync<UnifiWifiException>(() => c.CreateAsync(Spec with { Passphrase = "sec\"ret-tail" }));
        var read = await Assert.ThrowsAsync<UnifiWifiException>(() => c.GetAsync(Id));

        Assert.DoesNotContain("ret-tail", write.Message);
        if (template.Contains("passphrase")) Assert.DoesNotContain("ret-tail", read.Message);
    }

    [Fact]
    public void Update_refuses_to_drop_a_passphrase_the_read_did_not_return()
    {
        var current = JsonNode.Parse(Current())!.AsObject();
        current["securityConfiguration"]!.AsObject().Remove("passphrase");

        Assert.Throws<ArgumentException>(() => WifiBroadcastJson.ToUpdateJson(current, new() { HideName = true }));
        WifiBroadcastJson.ToUpdateJson(current, new() { Passphrase = Psk });
    }

    [Fact]
    public void Undefined_enum_values_and_pmf_on_iot_are_refused()
    {
        var iot = JsonNode.Parse(Current(type: "IOT_OPTIMIZED"))!.AsObject();

        Assert.Throws<ArgumentException>(() => WifiBroadcastJson.ToCreateJson(Spec with { PmfMode = (WifiPmfMode)5 }));
        Assert.Throws<ArgumentException>(() => WifiBroadcastJson.ToCreateJson(Spec with { Security = (WifiSecurity)9 }));
        Assert.Throws<ArgumentException>(() => WifiBroadcastJson.ToUpdateJson(iot, new() { PmfMode = WifiPmfMode.Required }));
    }

    // Answers the site list, then broadcasts from `details`; POST/PUT echo the body with an id.
    // `error`/`status`, when given, replace every broadcast response.
    private sealed class Handler(string? details = null, HttpStatusCode status = HttpStatusCode.OK, string? error = null) : HttpMessageHandler
    {
        public List<(HttpMethod Method, Uri Uri, string? Body)> Requests { get; } = [];

        public UnifiWifiClient Client() => new(
            new UnifiClientOptions { BaseUrl = new Uri("https://gw.lan/proxy/network/integration"), ApiKey = "k" }, handler: this);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add((request.Method, request.RequestUri, sent));

            static HttpResponseMessage Reply(string body, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(body) };
            if (path.EndsWith("/v1/sites")) return Reply($$"""{"totalCount":1,"data":[{"id":"{{Site}}","name":"Default"}]}""");
            if (error is not null) return Reply(error, status);
            if (request.Method == HttpMethod.Delete) return Reply("");
            if (request.Method == HttpMethod.Get)
                return Reply(path.EndsWith("/broadcasts") ? $$"""{"totalCount":1,"data":[{{details}}]}""" : details!);
            var echo = JsonNode.Parse(sent!)!.AsObject();
            echo["id"] = Id.ToString();
            return Reply(echo.ToJsonString());
        }
    }

    // ---- broadcastingDeviceFilter -------------------------------------------
    //
    // Why this exists: a broadcast with no filter is sent by EVERY AP-capable device, and an AP
    // has a limited number of broadcast slots. One unscoped SSID therefore consumes a slot on
    // every AP in the site, and the weakest AP decides how many SSIDs the whole site can have.
    // A real create was refused with 400 too-many-wifi-broadcasts for exactly that reason.

    private static readonly Guid Ap = Guid.Parse("c761cc2c-112f-305b-997e-460f0fd2fdcb");
    private static readonly Guid Ap2 = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public async Task Create_scoped_to_devices_sends_the_DEVICES_arm()
    {
        var h = new Handler();
        using var c = h.Client();

        await c.CreateAsync(Spec with { BroadcastingDeviceFilter = WifiBroadcastDeviceFilter.Devices(Ap, Ap2) });

        var filter = JsonNode.Parse(h.Requests[^1].Body!)!["broadcastingDeviceFilter"]!.AsObject();
        Assert.Equal("DEVICES", (string?)filter["type"]);
        Assert.Equal([Ap.ToString(), Ap2.ToString()], filter["deviceIds"]!.AsArray().Select(n => (string?)n));
        Assert.Null(filter["deviceTagIds"]);
    }

    [Fact]
    public async Task Create_scoped_to_tags_sends_the_DEVICE_TAGS_arm()
    {
        var h = new Handler();
        using var c = h.Client();

        await c.CreateAsync(Spec with { BroadcastingDeviceFilter = WifiBroadcastDeviceFilter.DeviceTags(Ap) });

        var filter = JsonNode.Parse(h.Requests[^1].Body!)!["broadcastingDeviceFilter"]!.AsObject();
        Assert.Equal("DEVICE_TAGS", (string?)filter["type"]);
        Assert.Equal([Ap.ToString()], filter["deviceTagIds"]!.AsArray().Select(n => (string?)n));
        Assert.Null(filter["deviceIds"]);
    }

    [Fact]
    public async Task An_unset_filter_adds_no_key_at_all()
    {
        // The create body's key set is asserted exactly elsewhere; this guards the same promise
        // from the other side, so an optional field cannot creep into every create.
        var h = new Handler();
        using var c = h.Client();

        await c.CreateAsync(Spec);

        Assert.False(JsonNode.Parse(h.Requests[^1].Body!)!.AsObject().ContainsKey("broadcastingDeviceFilter"));
    }

    [Fact]
    public async Task Clearing_a_scope_sends_an_explicit_null_not_a_missing_key()
    {
        // The update is a full replacement, so a REMOVED key leaves the controller's current
        // scope in place -- the opposite of asking for every AP. Null is the API's "no filter".
        var h = new Handler(Current(filter: $$"""{"type":"DEVICES","deviceIds":["{{Ap}}"]}"""));
        using var c = h.Client();

        await c.UpdateAsync(Id, new WifiBroadcastSpec { BroadcastingDeviceFilter = WifiBroadcastDeviceFilter.AllAccessPoints });

        var body = JsonNode.Parse(h.Requests[^1].Body!)!.AsObject();
        Assert.True(body.ContainsKey("broadcastingDeviceFilter"));
        Assert.Null(body["broadcastingDeviceFilter"]);
    }

    [Fact]
    public async Task An_update_that_says_nothing_about_scope_leaves_the_current_one()
    {
        var h = new Handler(Current(filter: """{"type":"DEVICES","deviceIds":["%ID%"]}""".Replace("%ID%", Ap.ToString())));
        using var c = h.Client();

        await c.UpdateAsync(Id, new WifiBroadcastSpec { Enabled = false });

        var filter = JsonNode.Parse(h.Requests[^1].Body!)!["broadcastingDeviceFilter"]!.AsObject();
        Assert.Equal([Ap.ToString()], filter["deviceIds"]!.AsArray().Select(n => (string?)n));
    }

    [Fact]
    public async Task A_scope_is_read_back_so_it_can_be_compared()
    {
        var h = new Handler(Current(filter: """{"type":"DEVICES","deviceIds":["%ID%"]}""".Replace("%ID%", Ap.ToString())));
        using var c = h.Client();

        var got = await c.GetAsync(Id);

        Assert.Equal(WifiDeviceFilterKind.Devices, got.BroadcastingDeviceFilter!.Kind);
        Assert.Equal([Ap], got.BroadcastingDeviceFilter.Ids);
    }

    [Fact]
    public async Task No_filter_on_the_wire_reads_back_as_null_meaning_every_ap()
    {
        var h = new Handler(Current());
        using var c = h.Client();

        Assert.Null((await c.GetAsync(Id)).BroadcastingDeviceFilter);
    }

    [Fact]
    public async Task An_unknown_filter_arm_reads_as_null_rather_than_making_the_broadcast_unreadable()
    {
        // A future arm must not turn an otherwise readable broadcast into an exception.
        var h = new Handler(Current(filter: """{"type":"SOMETHING_NEW","somethingIds":["x"]}"""));
        using var c = h.Client();

        var got = await c.GetAsync(Id);

        Assert.Null(got.BroadcastingDeviceFilter);
        Assert.Equal("old", got.Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_filter_that_could_not_mean_what_it_says_is_refused(int kind)
    {
        // Empty would silently CLEAR a scope when the caller meant to set one; a duplicate
        // breaks the schema's uniqueItems. Both are caught before any request.
        Assert.Throws<ArgumentException>(() => kind == 0
            ? WifiBroadcastDeviceFilter.Devices()
            : WifiBroadcastDeviceFilter.Devices(Ap, Ap));
    }

    [Fact]
    public void An_empty_guid_is_refused()
    {
        Assert.Throws<ArgumentException>(() => WifiBroadcastDeviceFilter.DeviceTags(Guid.Empty));
    }

    [Fact]
    public void A_scope_never_prints_as_a_bare_list_of_unexplained_guids()
    {
        Assert.Equal("all access points", WifiBroadcastDeviceFilter.AllAccessPoints.ToString());
        Assert.StartsWith("DEVICES [", WifiBroadcastDeviceFilter.Devices(Ap).ToString());
    }
}
