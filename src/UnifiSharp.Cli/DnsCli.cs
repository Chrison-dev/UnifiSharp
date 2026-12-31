using System.Text.Json;
using System.Text.Json.Serialization;
using UnifiSharp;
using UnifiSharp.Dns;

// Static DNS record commands over the official integration API.
internal static class DnsCli
{
    private const string Usage =
        """
        Usage: unifisharp dns <list|create|update|delete> [id] [--json '<body>']
          --json keys: type (A_RECORD | AAAA_RECORD | CNAME_RECORD | MX_RECORD | TXT_RECORD | SRV_RECORD |
                       FORWARD_DOMAIN), domain, value, enabled, ttlSeconds (A, AAAA, CNAME; default 300),
                       priority (MX, SRV), weight, port, service, protocol (SRV)
        """;

    private static readonly JsonSerializerOptions Output = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    // Unknown keys are refused: silently ignoring a misspelt one would look like a successful change.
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
            Console.Error.WriteLine($"{verb} requires an <id> (a UUID, as shown by 'dns list').");
            return 2;
        }

        // What is left after the verb and the id: exactly "--json <body>", or nothing.
        var rest = args[(verb is "update" or "delete" ? 2 : 1)..];
        var takesJson = verb is "create" or "update";
        if (takesJson ? rest is not ["--json", _] : rest.Length > 0)
        {
            Console.Error.WriteLine(takesJson ? $"{verb} requires --json '<body>' and nothing else." : $"{verb}: unknown argument.");
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var spec = takesJson
            ? JsonSerializer.Deserialize<DnsRecordSpec>(rest[1], Input) ?? throw new ArgumentException("--json must be an object")
            : null;

        var options = UnifiClientOptions.TryFromEnvironment();
        if (options is null)
        {
            Console.Error.WriteLine("Missing config. Set UNIFI_BASE_URL and UNIFI_API_KEY (UNIFI_VERIFY_TLS=false for self-signed).");
            return 2;
        }

        using var client = new UnifiDnsClient(options);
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
                Console.WriteLine($"deleted dns/{id}");
                break;
        }
        return 0;
    }

    private static void Dump(object value) => Console.WriteLine(JsonSerializer.Serialize(value, Output));
}
