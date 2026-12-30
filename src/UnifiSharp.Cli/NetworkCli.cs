using System.Text.Json;
using System.Text.Json.Serialization;
using UnifiSharp;
using UnifiSharp.Networks;

// VLAN-only network commands over the official integration API.
internal static class NetworkCli
{
    private const string Usage =
        """
        Usage: unifisharp network <list|create|delete> [id] [--json '<body>']
          --json keys: name, vlanId (2-4009), enabled (default true)
          Creates and deletes VLAN-only networks; delete refuses any other kind.
        """;

    private static readonly JsonSerializerOptions Output = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    // Unknown keys are refused: silently ignoring a misspelt one would look like a successful change.
    private static readonly JsonSerializerOptions Input = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static async Task<int> RunAsync(string[] args)
    {
        var verb = args.ElementAtOrDefault(0)?.ToLowerInvariant();
        if (verb is not ("list" or "create" or "delete"))
        {
            Console.Error.WriteLine(Usage);
            return verb is "-h" or "--help" ? 0 : 2;
        }

        var id = Guid.Empty;
        if (verb is "delete" && !Guid.TryParse(args.ElementAtOrDefault(1), out id))
        {
            Console.Error.WriteLine("delete requires an <id> (a UUID, as shown by 'network list').");
            return 2;
        }

        // What is left after the verb and the id: exactly "--json <body>" for create, else nothing.
        var rest = args[(verb is "delete" ? 2 : 1)..];
        if (verb is "create" ? rest is not ["--json", _] : rest.Length > 0)
        {
            Console.Error.WriteLine(verb is "create" ? "create requires --json '<body>' and nothing else." : $"{verb}: unknown argument.");
            Console.Error.WriteLine(Usage);
            return 2;
        }

        var spec = verb is "create"
            ? JsonSerializer.Deserialize<VlanOnlyNetworkSpec>(rest[1], Input) ?? throw new ArgumentException("--json must be an object")
            : null;

        var options = UnifiClientOptions.TryFromEnvironment();
        if (options is null)
        {
            Console.Error.WriteLine("Missing config. Set UNIFI_BASE_URL and UNIFI_API_KEY (UNIFI_VERIFY_TLS=false for self-signed).");
            return 2;
        }

        using var client = new UnifiNetworkClient(options);
        switch (verb)
        {
            case "list":
                Dump(await client.ListAsync());
                break;
            case "create":
                Dump(await client.CreateAsync(spec!));
                break;
            default:
                await client.DeleteAsync(id);
                Console.WriteLine($"deleted network/{id}");
                break;
        }
        return 0;
    }

    private static void Dump(object value) => Console.WriteLine(JsonSerializer.Serialize(value, Output));
}
