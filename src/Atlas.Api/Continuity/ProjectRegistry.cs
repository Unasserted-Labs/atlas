using System.Text.Json.Serialization;
using System.Security.Cryptography;
using Atlas.Portable;
using System.Text;
using System.Text.Json;

namespace Atlas.Api.Continuity;

public sealed record Project(string Id, string Name, string Root, bool Paused, DateTime Created, int GrantVersion = 1,
    bool Writable = false, bool AutoContinue = false);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProjectOptions(bool Writable = false, bool AutoContinue = false);
public sealed record ProjectSetup(Project Project, string Token, string AgentUrl);

/// <summary>One credential and hook scope per approved project folder, including linked worktrees.</summary>
public sealed partial class ProjectRegistry(AtlasData settings)
{
    public const string Prefix = "atlas_project_";
    private sealed record Entry(Project Project, string Digest, string? CodexBlock = null);
    private readonly object gate = new();
    // A grant to a private fork or pinned view must never silently authorize folder writes.
    private readonly string directory = Path.Combine(settings.DataDirectory, "folder-connections");
    private string Registry => Path.Combine(directory, "bindings.json");

    private Entry[] Load() => File.Exists(Registry)
        ? JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(Registry)) ?? throw new InvalidDataException("Invalid project registry.")
        : [];
    private void Save(Entry[] entries)
    {
        Directory.CreateDirectory(directory);
        AtlasData.WritePrivate(Registry, JsonSerializer.Serialize(entries));
    }
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    // v0.5 registrations cannot imply permission to edit a shared folder.
    internal object MigrationSources()
    {
        var old = Path.Join(settings.DataDirectory, "projects");
        var bindings = Path.Join(old, "bindings.json");
        var list = new List<object>();
        if (File.Exists(bindings))
        {
            var entries = JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(bindings)) ?? [];
            foreach (var p in entries.Select(e => e.Project))
            {
                if (!Guid.TryParseExact(p.Id, "N", out _)) continue;
                var source = Path.Join(old, p.Id, "expertise.git");
                if (Directory.Exists(source)) list.Add(new { p.Name, p.Root, Source = source });
            }
        }
        return new { Projects = list };
    }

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
            entries[index] = entries[index] with { Project = project, Digest = Convert.ToHexString(Hash(token)) };
            Save(entries);
            return new(project, token, url);
        }
    }

    public ProjectSetup Create(string name, string root, string url, ProjectOptions? options = null)
    {
        name = LibraryText.Required(name, 100);
        root = GitBinding.ValidateRoot(root);
        GitBinding.EnsureSeparateData(root, Path.GetDirectoryName(directory)!);
        lock (gate)
        {
            var entries = Load();
            PortableEndpoints.CheckBoundary(root, RegisteredRoots(entries));
            if (Store.IsDirectory(Path.Join(root, ".atlas", "knowledge"))) throw LegacyStore();
            if (entries.Any(e => string.Equals(e.Project.Root, root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                throw AtlasProblem.Conflict("This folder is already connected.");
            var project = new Project(Guid.NewGuid().ToString("N"), name, root, false, DateTime.UtcNow,
                Writable: options?.Writable == true, AutoContinue: options is { AutoContinue: true, Writable: true });
            var token = Token();
            try
            {
                Knowledge(project).Initialize();
                Save([..entries, new(project, Convert.ToHexString(Hash(token)))]);
                return new(project, token, url);
            }
            catch (InvalidDataException ex)
            {
                RemoveLocalData(project.Id);
                throw AtlasProblem.Invalid(ex.Message);
            }
            catch
            {
                RemoveLocalData(project.Id);
                throw;
            }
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
            RemoveCodex(id);
            RemoveLocalData(project.Id);
            Save(Load().Where(e => e.Project.Id != id).ToArray());
        }
    }

    private void RemoveLocalData(string id)
    {
        repositories.Remove(id);
        RemoveTree(Path.Combine(directory, id));
    }

    internal static void RemoveTree(string path)
    {
        if (!Directory.Exists(path)) return;
        // Bare Git object files may be marked read-only on Windows. Never follow links during cleanup.
        if (OperatingSystem.IsWindows() && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false
            };
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", options))
                if (file.IsReadOnly) file.IsReadOnly = false;
        }
        Directory.Delete(path, true);
    }

    public Project Authenticate(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer " + Prefix, StringComparison.OrdinalIgnoreCase) || header.Length != 7 + Prefix.Length + 43)
            throw AtlasProblem.Unauthorized();
        var hash = Hash(header[7..]);
        Entry[] entries;
        Project project;
        lock (gate)
        {
            entries = Load();
            project = entries.SingleOrDefault(e => !e.Project.Paused &&
                (CryptographicOperations.FixedTimeEquals(Convert.FromHexString(e.Digest), hash) ||
                 e.CodexBlock != null && desktopGrants.TryGetValue(e.Project.Id, out var digest) &&
                 CryptographicOperations.FixedTimeEquals(digest, hash)))?.Project ?? throw AtlasProblem.Unauthorized();
        }
        // A local MCP process in a different checkout can accidentally inherit this grant.
        // The header prevents misrouting. The bearer capability remains the authentication boundary.
        if (context.Request.Headers.TryGetValue("X-Atlas-Checkout", out var encoded))
        {
            try
            {
                var cwd = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.ToString()));
                if (!GitBinding.Contains(project.Root, cwd, RegisteredRoots(entries))) throw AtlasProblem.Unauthorized();
            }
            catch (FormatException) { throw AtlasProblem.Unauthorized(); }
        }
        return project;
    }

    private HostPolicy Hooks(string id) => new(Path.Combine(directory, id));

    // Paused child projects still fence off their folders from an inherited parent credential.
    private static HashSet<string> RegisteredRoots(Entry[] entries) => entries.Select(e => e.Project.Root)
        .ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    // Serialize the final authorization check and persistence with pause and deletion.
    internal T Access<T>(Project grant, Func<HostPolicy, IReadOnlySet<string>, T> action)
    {
        lock (gate)
        {
            var entries = Load();
            if (!entries.Any(e => e.Project == grant && !e.Project.Paused)) throw AtlasProblem.Unauthorized();
            return action(Hooks(grant.Id), RegisteredRoots(entries));
        }
    }

    private readonly Dictionary<string,KnowledgeRepository> repositories = [];
    internal static AtlasProblem LegacyStore() => AtlasProblem.Conflict(
        "This project uses the experimental JSON store. Keep the original .atlas/knowledge files and Git history. " +
        "Initialize a separate folder and review selected lessons as Markdown proposals. There is no automatic conversion.");

    private KnowledgeRepository Knowledge(Project project)
    {
        var id = project.Id;
        if (!repositories.TryGetValue(id, out var repo))
            repositories[id] = repo = new KnowledgeRepository(Path.Combine(directory, id), id, project.Root,
                git => ProtectLocalConfigs(project.Root, git));
        return repo;
    }

    internal T WithKnowledge<T>(string id, Project? grant, Func<Project, HostPolicy, KnowledgeRepository, IReadOnlySet<string>, T> action)
    {
        lock (gate)
        {
            var entries = Load();
            var project = entries.SingleOrDefault(e => e.Project.Id == id)?.Project ?? throw AtlasProblem.NotFound("Project");
            if (grant != null && (project != grant || project.Paused)) throw AtlasProblem.Unauthorized();
            var roots = RegisteredRoots(entries);
            var repo = Knowledge(project);
            try
            {
                GitBinding.ValidateRoot(repo.RepositoryPath);
                PortableEndpoints.CheckBoundary(repo.RepositoryPath, roots);
                return action(project, Hooks(id), repo, roots);
            }
            catch (InvalidDataException error) { throw AtlasProblem.Invalid(error.Message); }
            catch (IOException) { throw AtlasProblem.Conflict("Cannot read or save the folder. Check for concurrent changes."); }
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
            var next = prior with { Writable = options.Writable, AutoContinue = options.Writable && options.AutoContinue };
            if (next == prior) return prior;
            next = next with { GrantVersion = prior.GrantVersion + 1 };
            entries[index] = entries[index] with { Project = next };
            Save(entries);
            return next;
        }
    }
}
