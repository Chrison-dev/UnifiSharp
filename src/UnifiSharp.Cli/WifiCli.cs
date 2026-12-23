using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using UnifiSharp;
using UnifiSharp.Wifi;

// WiFi broadcast (SSID) commands over the official integration API.
internal static class WifiCli
{
    private const string Usage =
        """
        Usage: unifisharp wifi <list|create|update|delete> [id] [--json '<body>'] [--passphrase-env VAR]
          --json keys: name, enabled, security (OPEN | WPA2_PERSONAL | WPA3_PERSONAL | WPA2_WPA3_PERSONAL),
                       frequenciesGHz, networkId, nativeNetwork, hideName, clientIsolation, pmfMode,
                       sae {anticloggingThresholdSeconds, syncTimeSeconds}
          The passphrase is read from the environment variable named by --passphrase-env, never from --json.
          Checked against Network 10.5.67 and 10.6.109.
        """;

    private static readonly JsonSerializerOptions Output = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly JsonSerializerOptions Input = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static async Task<int> RunAsync(string[] args)
    {
        var verb = args.ElementAtOrDefault(0)?.ToLowerInvariant();
        if (verb is not ("list" or "create" or "update" or "delete"))
        {
            Console.Error.WriteLine(Usage);
            return verb is "-h" or "--help" ? 0 : 2;
        }

        var id = Guid.Empty;
        if (verb is "update" or "delete" && !Guid.TryParse(args.ElementAtOrDefault(1), out id))
        {
            Console.Error.WriteLine($"{verb} requires an <id> (a UUID, as shown by 'wifi list').");
            return 2;
        }

        // Anything unrecognised is refused: a misspelt --passphrase-env would otherwise be ignored and
        // the command would report success. It is not echoed, as it may be the passphrase itself.
        if (!OnlyKnownOptions(args, verb))
        {
            Console.Error.WriteLine($"{verb}: unknown, repeated or incomplete argument.");
            Console.Error.WriteLine(Usage);
            return 2;
        }

        WifiBroadcastSpec? spec = null;
        if (verb is "create" or "update")
        {
            var json = Option(args, "--json");
            if (json is null)
            {
                Console.Error.WriteLine($"{verb} requires --json '<body>'.");
                return 2;
            }
            spec = WithPassphrase(ParseSpec(json), args);
        }

        var options = UnifiClientOptions.TryFromEnvironment();
        if (options is null)
        {
            Console.Error.WriteLine("Missing config. Set UNIFI_BASE_URL and UNIFI_API_KEY (UNIFI_VERIFY_TLS=false for self-signed).");
            return 2;
        }

        using var client = new UnifiWifiClient(options);
        switch (verb)
        {
            case "list":
                Dump(await client.ListAsync());
                break;
            case "create":
                Dump(await client.CreateAsync(spec!));
                break;
            case "update":
                Dump(await client.UpdateAsync(id, spec!));
                break;
            default:
                await client.DeleteAsync(id);
                Console.WriteLine($"deleted wifi/{id}");
                break;
        }
        return 0;
    }

    // Each option is "--name value", at most once, after the verb (and the id, where there is one).
    private static bool OnlyKnownOptions(string[] args, string verb)
    {
        var seen = new HashSet<string>();
        for (var i = verb is "update" or "delete" ? 2 : 1; i < args.Length; i += 2)
        {
            if (verb is not ("create" or "update") || args[i] is not ("--json" or "--passphrase-env")
                || !seen.Add(args[i]) || i + 1 == args.Length)
                return false;
        }
        return true;
    }

    // A key inside --json would sit in shell history and argv, so it is refused. Unknown keys are
    // refused too: silently ignoring a misspelt one would look like a successful change.
    private static WifiBroadcastSpec ParseSpec(string json)
    {
        var node = JsonNode.Parse(json) as JsonObject ?? throw new ArgumentException("--json must be an object");
        if (node.Any(p => p.Key.Contains("passphrase", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("a passphrase must not be passed in --json; use --passphrase-env <VAR>.");
        return node.Deserialize<WifiBroadcastSpec>(Input)!;
    }

    private static WifiBroadcastSpec WithPassphrase(WifiBroadcastSpec spec, string[] args)
    {
        if (!args.Contains("--passphrase-env")) return spec;
        var name = Option(args, "--passphrase-env");
        var value = name is null ? null : Environment.GetEnvironmentVariable(name);
        // The argument is not echoed: it may be the passphrase itself, passed by mistake.
        return string.IsNullOrEmpty(value)
            ? throw new ArgumentException("--passphrase-env: the named environment variable is not set.")
            : spec with { Passphrase = value };
    }

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    // WifiBroadcast never serializes its passphrase.
    private static void Dump(object value) => Console.WriteLine(JsonSerializer.Serialize(value, Output));
}
