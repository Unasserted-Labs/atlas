using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Atlas.Api.Hosting;
using Atlas.Api.Providers;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Integrations;

public sealed record ConnectionRequest(string Name, string[] Specialists, bool ReadAll = false,
    string? ContributeTo = null, bool Inference = false);
public sealed record Connection(string Id, ConnectionRequest Permissions, DateTime Created)
{
    internal string[]? Readable => Permissions.ReadAll ? null : Permissions.Specialists;
    internal string Actor => "agent:" + Id;
}

public sealed class Connections(SpecialistStore store, ProviderSettings settings)
{
    public const string Prefix = "atlas_agent_";
    private sealed record Stored(Connection Grant, string Digest);
    private readonly string path = Path.Combine(settings.DataDirectory, "connections.json");
    private Stored[] Load() => !File.Exists(path) ? [] :
        JsonSerializer.Deserialize<Stored[]>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid connection file.");
    private void Save(Stored[] entries) => ProviderSettings.WritePrivate(path, JsonSerializer.Serialize(entries));
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
    public Connection[] List()
    {
        lock (store.Sync) return Load().Select(x => x.Grant).ToArray();
    }

    public (Connection Grant, string Token) Create(ConnectionRequest request)
    {
        lock (store.Sync)
        {
            var name = SpecialistStore.Check(request.Name, 100, "Connection name");
            var ids = request.Specialists;
            if (ids is null || ids.Length > 256 || ids.Distinct().Count() != ids.Length ||
                (request.ReadAll ? ids.Length > 0 : ids.Length == 0))
                throw AtlasProblem.Invalid("Select individual specialists or explicitly choose all specialists.");
            var allowed = store.List().Select(h => h.SpecialistId).ToHashSet();
            if (ids.Any(id => !allowed.Contains(id)) ||
                (request.ContributeTo is { } target && (!allowed.Contains(target) || (!request.ReadAll && !ids.Contains(target)))))
                throw AtlasProblem.Invalid("Choose an active specialist within this connection's read access.");
            var grant = new Connection(Guid.NewGuid().ToString(), request with { Name = name }, DateTime.UtcNow);
            var token = Prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            Save([.. Load(), new(grant, Convert.ToHexString(Hash(token)))]);
            return (grant, token);
        }
    }

    public void Revoke(string id)
    {
        lock (store.Sync) Save(Load().Where(s => s.Grant.Id != id).ToArray());
    }

    public static AtlasProblem Unauthorized() => new(401, "Connection required", "Use an active ATLAS connection.");
    public Connection Authenticate(HttpContext context)
    {
        var value = context.Request.Headers.Authorization.ToString();
        if (!value.StartsWith("Bearer " + Prefix, StringComparison.OrdinalIgnoreCase) || value.Length != 62)
            throw Unauthorized();
        var hash = Hash(value[7..]);
        lock (store.Sync) return Load().FirstOrDefault(x =>
            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(x.Digest), hash))?.Grant ?? throw Unauthorized();
    }

    // A connection is immutable until revoked. Serialize permission checks with acceptance and publication.
    internal T WithAccess<T>(string actor, string action, Func<Connection, T> call)
    {
        lock (store.Sync)
        {
            var grant = List().SingleOrDefault(g => g.Actor == actor) ?? throw Unauthorized();
            if ((action is "learn" or "ask" && !grant.Permissions.Inference) ||
                (action is "remember" or "learn" && grant.Permissions.ContributeTo is null))
                throw new AtlasProblem(403, "Permission denied", "This connection cannot perform that action.");
            return call(grant);
        }
    }
}

public static class ConnectionEndpoints
{
    public static void MapConnections(this WebApplication app)
    {
        app.MapGet("/api/connections", (Connections connections, AgentApiHost host) =>
            new { Connections = connections.List(), host.Error, host.Url });
        app.MapPost("/api/connections", async (ConnectionRequest request, Connections connections,
            AgentApiHost host, HttpContext context, CancellationToken ct) =>
        {
            await host.EnsureStartedAsync(ct);
            context.Response.Headers.CacheControl = "no-store";
            var (grant, token) = connections.Create(request);
            var (command, arguments) = LocalAppHost.McpCommand();
            return new { Grant = grant, Token = token, host.Url, Command = command, Arguments = arguments };
        });
        app.MapPost("/api/connections/{id}/revoke", (string id, Connections connections) =>
        {
            connections.Revoke(id);
            return Results.NoContent();
        });
    }
}
