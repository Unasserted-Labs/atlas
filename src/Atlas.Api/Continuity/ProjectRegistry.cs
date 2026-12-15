using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Atlas.Api.Integrations;
using Atlas.Api.Providers;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record Project(string Id, string Name, string Root, bool Paused, DateTime Created, int GrantVersion = 1);
public sealed record ProjectSetup(Project Project, string Token, string AgentUrl);

/// <summary>One credential per approved checkout. Project data never enters the specialist library or its grants.</summary>
public sealed class ProjectRegistry(ProviderSettings settings)
{
    public const string Prefix = "atlas_project_";
    private sealed record Entry(Project Project, string Digest);
    private readonly object gate = new();
    private readonly string directory = Path.Combine(settings.DataDirectory, "projects");
    private readonly Dictionary<string, ExperienceStore> open = [];
    private string Registry => Path.Combine(directory, "bindings.json");

    private Entry[] Load() => File.Exists(Registry)
        ? JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(Registry)) ?? throw new InvalidDataException("Invalid project registry.")
        : [];
    private void Save(Entry[] entries)
    {
        Directory.CreateDirectory(directory);
        ProviderSettings.WritePrivate(Registry, JsonSerializer.Serialize(entries));
    }
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public Project[] List()
    {
        lock (gate) return Load().Select(e => e.Project).ToArray();
    }

    private static string Token() => Prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public ProjectSetup Rotate(string id, string url)
    {
        lock (gate)
        {
            var entries = Load();
            var index = Array.FindIndex(entries, item => item.Project.Id == id);
            if (index < 0) throw AtlasProblem.NotFound("Project");
            var prior = entries[index].Project;
            var project = prior with { GrantVersion = prior.GrantVersion + 1 };
            var token = Token();
            entries[index] = new(project, Convert.ToHexString(Hash(token)));
            Save(entries);
            return new(project, token, url);
        }
    }

    public ProjectSetup Create(string name, string root, string url)
    {
        name = SpecialistStore.Check(name, 100, "Project name");
        root = GitBinding.ValidateRoot(root);
        var data = Path.GetDirectoryName(directory)!;
        if (data.Equals(root, StringComparison.OrdinalIgnoreCase) ||
            data.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            root.StartsWith(data + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw AtlasProblem.Invalid("Choose a checkout outside the ATLAS data folder and keep ATLAS data outside your checkout.");
        lock (gate)
        {
            var entries = Load();
            if (entries.Any(e => string.Equals(e.Project.Root, root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                throw AtlasProblem.Conflict("This checkout already has a binding.");
            var project = new Project(Guid.NewGuid().ToString("N"), name, root, false, DateTime.UtcNow);
            var token = Token();
            Save([..entries, new(project, Convert.ToHexString(Hash(token)))]);
            return new(project, token, url);
        }
    }

    public Project Pause(string id, bool paused)
    {
        lock (gate)
        {
            var entries = Load();
            var index = Array.FindIndex(entries, item => item.Project.Id == id);
            if (index < 0) throw AtlasProblem.NotFound("Project");
            var project = entries[index].Project with { Paused = paused };
            entries[index] = entries[index] with { Project = project };
            Save(entries);
            return project;
        }
    }

    public void Delete(string id)
    {
        lock (gate)
        {
            // Disable access first. If removal fails, the paused entry remains visible for retry.
            var project = Pause(id, true);
            open.Remove(id);
            var path = Path.Combine(directory, project.Id);
            if (Directory.Exists(path)) Directory.Delete(path, true);
            Save(Load().Where(e => e.Project.Id != id).ToArray());
        }
    }

    public Project Authenticate(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer " + Prefix, StringComparison.OrdinalIgnoreCase) || header.Length != 7 + Prefix.Length + 43)
            throw Connections.Unauthorized();
        var hash = Hash(header[7..]);
        lock (gate) return Load().SingleOrDefault(e => !e.Project.Paused &&
            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(e.Digest), hash))?.Project ?? throw Connections.Unauthorized();
    }

    private ExperienceStore Store(string id)
    {
        if (!open.TryGetValue(id, out var store)) open[id] = store = new ExperienceStore(Path.Combine(directory, id));
        return store;
    }

    internal T Owner<T>(string id, Func<ExperienceStore, T> action)
    {
        lock (gate)
        {
            var project = List().SingleOrDefault(x => x.Id == id) ?? throw AtlasProblem.NotFound("Project");
            return action(Store(project.Id));
        }
    }

    // Serialize the final authorization check and persistence with pause and deletion.
    internal T Access<T>(Project grant, Func<ExperienceStore, T> action)
    {
        lock (gate)
        {
            if (!List().Any(p => p == grant && !p.Paused)) throw Connections.Unauthorized();
            return action(Store(grant.Id));
        }
    }
}
