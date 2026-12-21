using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using UnifiSharp.Legacy;

namespace UnifiSharp.Tests;

#pragma warning disable CS0618 // UnifiLegacyClient is intentionally obsolete (ADR-0003)

// Unit tests for rest/wlanconf against a canned handler. What the real controller accepts is
// checked separately, against the container, in UnifiLegacyLiveTests.
public class UnifiWlanTests
{
    private const string Psk = "correct-horse-battery-staple-9271";

    private static readonly UnifiWlan Spec = new()
    {
        Name = "Leapmotor C10 Hub",
        Enabled = true,
        Security = "wpapsk",
        WpaMode = "wpa2",
        Wpa3Support = true,
        Wpa3Transition = true,
        PmfMode = "optional",
        Passphrase = Psk,
        NetworkConfId = "6a0000000000000000000001",
        UserGroupId = "6a0000000000000000000002",
        ApGroupIds = ["6a0000000000000000000003"],
        WlanBands = ["2g", "5g"],
        HideSsid = false,
    };

    [Fact]
    public async Task Create_posts_snake_case_to_wlanconf_and_omits_unset_fields()
    {
        var h = new Handler();
        using var c = h.Client();

        var created = await c.CreateWlanAsync(Spec);

        var (method, uri, body) = Assert.Single(h.Requests);
        Assert.Equal(HttpMethod.Post, method);
        Assert.EndsWith("/rest/wlanconf", uri.AbsolutePath);
        var json = JsonNode.Parse(body!)!.AsObject();
        Assert.Equal("Leapmotor C10 Hub", (string?)json["name"]);
        Assert.Equal("wpapsk", (string?)json["security"]);
        Assert.Equal(Psk, (string?)json["x_passphrase"]);   // the wire carries it; nothing else may
        Assert.Equal("6a0000000000000000000001", (string?)json["networkconf_id"]);
        Assert.Equal(["2g", "5g"], json["wlan_bands"]!.AsArray().Select(n => (string?)n));
        Assert.False(json.ContainsKey("_id"));
        Assert.False(json.ContainsKey("l2_isolation"));
        Assert.Equal("newid0000000000000000aa", created.Id);
    }

    [Fact]
    public async Task Update_sends_only_the_set_fields_to_the_id()
    {
        var h = new Handler();
        using var c = h.Client();

        await c.UpdateWlanAsync("abc123", new UnifiWlan { HideSsid = true });

        var (method, uri, body) = Assert.Single(h.Requests);
        Assert.Equal(HttpMethod.Put, method);
        Assert.EndsWith("/rest/wlanconf/abc123", uri.AbsolutePath);
        Assert.Equal("""{"hide_ssid":true}""", body);   // no x_passphrase: the key is left as it is
    }

    [Fact]
    public async Task List_and_delete_use_wlanconf()
    {
        var h = new Handler("""[{"_id":"w1","name":"a","x_passphrase":"p","wlan_bands":["5g"]}]""");
        using var c = h.Client();

        var rows = await c.ListWlansAsync();
        await c.DeleteWlanAsync("w1");

        Assert.Equal("w1", Assert.Single(rows).Id);
        Assert.Equal(["5g"], rows[0].WlanBands);
        Assert.Equal([HttpMethod.Get, HttpMethod.Delete], h.Requests.Select(r => r.Method));
        Assert.All(h.Requests, r => Assert.Contains("/rest/wlanconf", r.Uri.AbsolutePath));
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a?b")]
    public async Task Update_and_delete_refuse_an_id_that_is_not_a_plain_path_segment(string id)
    {
        var h = new Handler();
        using var c = h.Client();
        await Assert.ThrowsAsync<ArgumentException>(() => c.UpdateWlanAsync(id, Spec));
        await Assert.ThrowsAsync<ArgumentException>(() => c.DeleteWlanAsync(id));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public void The_passphrase_is_not_in_ToString_or_record_printing()
    {
        Assert.DoesNotContain(Psk, Spec.ToString());
        Assert.Contains("Passphrase = ***", Spec.ToString());
        Assert.Contains("Passphrase = (unset)", (Spec with { Passphrase = null }).ToString());
        Assert.DoesNotContain(Psk, $"{Spec}");
    }

    [Fact]
    public async Task The_passphrase_is_not_in_the_exception_for_a_controller_error()
    {
        // The controller's own error body, echoing the request back, as some validation errors do.
        var h = new Handler(status: HttpStatusCode.BadRequest,
            body: $$"""{"meta":{"rc":"error","msg":"api.err.Invalid"},"data":[{"name":"x","x_passphrase":"{{Psk}}"}]}""");
        using var c = h.Client();

        var ex = await Assert.ThrowsAsync<UnifiLegacyException>(() => c.CreateWlanAsync(Spec));

        Assert.DoesNotContain(Psk, ex.ToString());
        Assert.Contains("api.err.Invalid", ex.Message);
    }

    [Theory]
    [InlineData("""{"meta":{"rc":"ok"},"data":[{"x_passphrase":"__PSK__","name":""" )]            // truncated JSON
    [InlineData("""<html>{"x_passphrase": "__PSK__"}</html>""")]                                 // not JSON at all
    [InlineData("""{"x_passphrase":"__PSK__"}""")]                                               // JSON, wrong shape
    [InlineData("""{"x_passphrase":"with \"quote\" __PSK__ tail"}""")]                           // escapes inside the value
    public async Task The_passphrase_is_not_in_the_exception_for_an_unparseable_response(string template)
    {
        var h = new Handler(status: HttpStatusCode.BadGateway, body: template.Replace("__PSK__", Psk));
        using var c = h.Client();

        var ex = await Assert.ThrowsAsync<UnifiLegacyException>(() => c.ListWlansAsync());

        Assert.DoesNotContain(Psk, ex.ToString());
        Assert.DoesNotContain("tail", ex.ToString());
    }

    [Fact]
    public async Task A_response_that_is_cut_off_inside_the_passphrase_does_not_leak_a_prefix()
    {
        var h = new Handler(status: HttpStatusCode.BadGateway, body: $$"""{"x_passphrase":"{{Psk[..10]}}""");
        using var c = h.Client();

        var ex = await Assert.ThrowsAsync<UnifiLegacyException>(() => c.ListWlansAsync());

        Assert.DoesNotContain(Psk[..10], ex.ToString());
    }

    [Fact]
    public async Task Nothing_the_client_logs_or_throws_carries_the_passphrase_across_a_full_cycle()
    {
        var h = new Handler();
        using var c = h.Client();

        var created = await c.CreateWlanAsync(Spec);
        var text = JsonSerializer.Serialize(created.ToString()) + created;

        Assert.DoesNotContain(Psk, text);
    }

    // GET answers rows (or the canned body/status); POST/PUT echo the body; DELETE is ok with no rows.
    private sealed class Handler(string? rows = null, HttpStatusCode status = HttpStatusCode.OK, string? body = null) : HttpMessageHandler
    {
        public List<(HttpMethod Method, Uri Uri, string? Body)> Requests { get; } = [];

        public UnifiLegacyClient Client() => new(new UnifiLegacySession(
            new UnifiLegacyOptions { BaseUrl = new Uri("https://gw.lan:11443/proxy/network/api/s/default"), ApiKey = "k" }, this), ownsSession: true);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Requests.Add((request.Method, request.RequestUri!, sent));
            if (body is not null) return new(status) { Content = new StringContent(body) };
            const string ok = """{"meta":{"rc":"ok"},"data":""";
            if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK) { Content = new StringContent($"{ok}{rows ?? "[]"}}}") };
            if (request.Method == HttpMethod.Delete) return new(HttpStatusCode.OK) { Content = new StringContent($"{ok}[]}}") };
            var echo = JsonNode.Parse(sent!)!.AsObject();
            echo["_id"] ??= "newid0000000000000000aa";
            return new(HttpStatusCode.OK) { Content = new StringContent($"{ok}[{echo.ToJsonString()}]}}") };
        }
    }
}
