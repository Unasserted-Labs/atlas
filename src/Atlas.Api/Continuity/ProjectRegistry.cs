using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Atlas.Api.Integrations;
using Atlas.Api.Providers;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record Project(string Id, string Name, string Root, bool Paused, DateTime Created, int GrantVersion = 1,
    bool Writable = false, bool AutoContinue = false, bool CaptureText = false, string Branch = "main",
    string? Pin = null, string? RepositoryId = null);
public sealed record ProjectOptions(bool Writable = false, bool AutoContinue = false, bool CaptureText = false,
    string Branch = "main", string? Pin = null);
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

    public ProjectSetup Create(string name, string root, string url, ProjectOptions? options = null)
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
            var project = new Project(Guid.NewGuid().ToString("N"), name, root, false, DateTime.UtcNow,
                Writable: options?.Writable == true, AutoContinue: options is { AutoContinue: true, Writable: true },
                CaptureText: options?.CaptureText == true);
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
            if (List().Any(p => p.RepositoryId == id)) throw AtlasProblem.Conflict("Remove the linked ATLAS bindings first. Git worktrees will be preserved.");
            var project = Pause(id, true);
            repositories.Remove(id);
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
        Project project;
        lock (gate) project = Load().SingleOrDefault(e => !e.Project.Paused &&
            CryptographicOperations.FixedTimeEquals(Convert.FromHexString(e.Digest), hash))?.Project ?? throw Connections.Unauthorized();
        // A local MCP process in a different checkout can accidentally inherit this grant.
        // The header prevents misrouting. The bearer capability remains the authentication boundary.
        if (context.Request.Headers.TryGetValue("X-Atlas-Checkout", out var encoded))
        {
            try
            {
                var cwd = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.ToString()));
                if (!GitBinding.Contains(project.Root, cwd)) throw Connections.Unauthorized();
            }
            catch (FormatException) { throw Connections.Unauthorized(); }
        }
        return project;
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

    private readonly Dictionary<string,KnowledgeRepository> repositories = [];
    private KnowledgeRepository Knowledge(Project project)
    {
        var id = project.RepositoryId ?? project.Id;
        if (!repositories.TryGetValue(id, out var repo))
            repositories[id] = repo = new KnowledgeRepository(Path.Combine(directory, id), id);
        return repo;
    }

    internal T WithKnowledge<T>(string id, Project? grant, Func<Project,ExperienceStore,KnowledgeRepository,T> action)
    {
        lock (gate)
        {
            var project = List().SingleOrDefault(p => p.Id == id) ?? throw AtlasProblem.NotFound("Project");
            if (grant != null && (project != grant || project.Paused)) throw Connections.Unauthorized();
            return action(project, Store(id), Knowledge(project));
        }
    }

    public Project Configure(string id, ProjectOptions options)
    {
        lock (gate)
        {
            var entries = Load();
            var index = Array.FindIndex(entries, item => item.Project.Id == id);
            if (index < 0) throw AtlasProblem.NotFound("Project");
            var prior = entries[index].Project;
            var repo = Knowledge(prior);
            _ = repo.Head(LibraryText.Required(options.Branch, 100));
            if (options.Pin != null) repo.Resolve(options.Pin);
            var next = prior with { Writable = options.Writable, AutoContinue = options.Writable && options.AutoContinue,
                CaptureText = options.CaptureText, Branch = options.Branch.Trim(), Pin = options.Pin };
            if (next == prior) return prior;
            next = next with { GrantVersion = prior.GrantVersion + 1 };
            entries[index] = entries[index] with { Project = next };
            Save(entries);
            return next;
        }
    }

    private void CheckTarget(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw AtlasProblem.Invalid("Use an absolute worktree path.");
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        foreach (var existing in List().Select(p => p.Root).Append(Path.GetDirectoryName(directory)!))
        {
            var path = Path.TrimEndingDirectorySeparator(existing) + Path.DirectorySeparatorChar;
            if (path.StartsWith(target, StringComparison.OrdinalIgnoreCase) || target.StartsWith(path, StringComparison.OrdinalIgnoreCase))
                throw AtlasProblem.Invalid("Choose a separate checkout outside ATLAS data and existing bindings.");
        }
    }

    internal async Task<ProjectSetup> WorktreeAsync(string id, string root, string branch, string pin, bool existing,
        string url, CancellationToken ct)
    {
        var (source, revision) = WithKnowledge(id, null, (p, _, repo) =>
        {
            CheckTarget(root);
            if (repo.Head(LibraryText.Required(branch, 100)) != pin)
                throw AtlasProblem.Conflict("The selected branch must point at the requested checkpoint. Fork it first.");
            return (p, repo.Revision(pin));
        });
        if (!existing)
            await ProjectWorktree.CreateAsync(source.Root, root, revision ??
                throw AtlasProblem.Invalid("No Git revision is available. Use a knowledge-only pin."), ct);
        lock (gate)
        {
            root = GitBinding.ValidateRoot(root);
            CheckTarget(root);
            var entries = Load();
            if (!entries.Any(e => e.Project == source) || Knowledge(source).Head(branch) != pin)
                throw AtlasProblem.Conflict("Source changed. Any created checkout was preserved. Register it as an existing worktree.");
            if (!ProjectWorktree.SameRepository(source.Root, root)) throw AtlasProblem.Invalid("Select a worktree of this Git repository.");
            var project = new Project(Guid.NewGuid().ToString("N"), LibraryText.Clip(source.Name + " / " + branch, 100),
                root, false, DateTime.UtcNow, Branch: branch, RepositoryId: source.RepositoryId ?? source.Id);
            var token = Token();
            Save([..entries, new(project, Convert.ToHexString(Hash(token)))]);
            return new(project, token, url);
        }
    }
}
