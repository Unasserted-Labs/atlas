using System.Text.Json;
using System.Text.Json.Serialization;
using Atlas.Portable;

namespace Atlas.Api.Continuity;

/// <summary>Private shortcuts to working folders. No cached lessons, grants or managed repositories.</summary>
internal sealed class FolderBookmarks(AtlasData data, ProjectRegistry projects)
{
    private readonly object gate = new();
    private readonly string file = Path.Join(data.DataDirectory, "folders.json");
    private static readonly StringComparison Comparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private sealed record Bookmark(string Id, string Root)
    {
        [JsonIgnore] public object Info => new { Id, Root, Name = Path.GetFileName(Root) };
    }

    private static Bookmark Find(Bookmark[] folders, string id) =>
        folders.FirstOrDefault(f => f.Id == id) ?? throw AtlasProblem.NotFound("Folder");

    private void Save(Bookmark[] folders) => AtlasData.WritePrivate(file, JsonSerializer.Serialize(folders));

    // Serialize removal with any in-flight edit. Missing folders can still be
    // listed and forgotten without resolving or recreating anything on disk.
    private object Run(Func<Bookmark[], object> action)
    {
        lock (gate)
        {
            try
            {
                var folders = Store.IsFile(file)
                    ? JsonSerializer.Deserialize<Bookmark[]>(File.ReadAllText(file), JsonSerializerOptions.Strict)
                    : [];
                if (folders == null || folders.Any(f => f == null || !Guid.TryParseExact(f.Id, "N", out _) ||
                    string.IsNullOrWhiteSpace(f.Root) || !Path.IsPathFullyQualified(f.Root)))
                    throw new JsonException();
                return action(folders);
            }
            catch (JsonException) { throw AtlasProblem.Conflict("Cannot read the private ATLAS registry. Check the local data directory."); }
            catch (InvalidDataException e) { throw AtlasProblem.Invalid(e.Message); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                throw AtlasProblem.Invalid("Cannot access this ATLAS folder. Check file permissions and retry.");
            }
        }
    }

    internal object List() => Run(folders => new { Folders = folders.Select(f => f.Info) });

    internal object Remove(string id) => Run(folders =>
    {
        var removed = Find(folders, id);
        Save(folders.Where(f => f != removed).ToArray());
        return new { Removed = true };
    });

    private string ValidateRoot(string path, bool selection)
    {
        // Validate the *selection* before stripping a final .atlas component.
        var root = GitBinding.ValidateRoot(path);
        if (selection && Path.GetFileName(root).Equals(".atlas", Comparison))
            root = GitBinding.ValidateRoot(Path.GetDirectoryName(root)!);
        GitBinding.EnsureSeparateData(root, data.DataDirectory);
        for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
            if (dir.Name.Equals(".atlas", Comparison))
                throw AtlasProblem.Invalid("Choose the project folder or its .atlas directory.");
        return root;
    }

    internal object Add(string path, bool initialize) => Run(folders =>
    {
        var root = ValidateRoot(path, selection: true);
        return projects.InPortableFolder(root, () =>
        {
            string? warning = null;
            var directory = Path.Join(root, ".atlas");
            if (!Store.IsFile(Path.Join(directory, "atlas.json")))
            {
                if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
                    throw AtlasProblem.Invalid("Missing .atlas/atlas.json. Check the existing files before initializing.");
                if (!initialize) return new { NeedsInit = true, Root = root };
                CheckHistoryRoot(root);
                warning = Guidance.Initialize(root, Guidance.DefaultGuides(root), automatic: true,
                    git => projects.ProtectLocalConfigs(root, git)).Warning;
            }
            _ = new Store(root).ReadAll();
            var current = folders.FirstOrDefault(f => f.Root.Equals(root, Comparison)) ??
                new Bookmark(Guid.NewGuid().ToString("N"), root);
            if (folders.FirstOrDefault() != current)
                Save([current, ..folders.Where(f => f != current)]);
            return new { NeedsInit = false, Folder = current.Info, Warning = warning };
        });
    });

    internal object Access(string id, Func<string, object> action) => Run(folders =>
    {
        var root = ValidateRoot(Find(folders, id).Root, selection: false);
        return projects.InPortableFolder(root, () =>
        {
            new Store(root).CheckManifest();
            return action(root);
        });
    });

    // Git can discover a containing checkout above a selected subfolder.
    internal static bool CheckHistoryRoot(string root)
    {
        for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
        {
            if (!GitBinding.HasGitMarker(dir.FullName)) continue;
            // Match GitHistory's allowance for an empty ancestor placeholder.
            var marker = Path.Join(dir.FullName, ".git");
            var type = File.GetAttributes(marker) & (FileAttributes.Directory | FileAttributes.ReparsePoint);
            if (dir.FullName != root && type == FileAttributes.Directory &&
                !Directory.EnumerateFileSystemEntries(marker).Any()) continue;
            _ = GitBinding.Checkout(dir.FullName);
            return true;
        }
        return false;
    }
}

public sealed partial class ProjectRegistry
{
    // Prevent concurrent managed setup from moving a boundary or exposing a
    // local Codex file while Desktop initializes the containing Git history.
    internal object InPortableFolder(string root, Func<object> action)
    {
        lock (gate)
        {
            var entries = Load();
            PortableEndpoints.CheckBoundary(root, RegisteredRoots(entries));
            if (entries.Any(e => e.Project.RepositoryMode && string.Equals(e.Project.Root, root,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) ||
                Store.IsDirectory(Path.Join(root, ".atlas", "knowledge"))) throw LegacyStore();
            return action();
        }
    }
}
