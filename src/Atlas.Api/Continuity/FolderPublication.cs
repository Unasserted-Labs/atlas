using System.Text;
using Atlas.Portable;

namespace Atlas.Api.Continuity;

internal sealed partial class KnowledgeRepository
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static Dictionary<string,string> Collect(PortableCatalog local, Dictionary<string,string> dependencies)
    {
        var files = local.Lessons.ToDictionary(x => LessonFile(x.Id), Store.Render);
        foreach (var t in local.Specialists) files.Add(TopicFile(t.Id), Store.Render(t));
        foreach (var (alias, content) in dependencies)
            files.Add("dependencies/" + alias + ".md", content);
        return files;
    }

    // Hash only the normalized data consumed by this view. No object database,
    // checkout, index or on-disk cache needs to be updated on a read.
    private static string Version(Dictionary<string,string> files) => files.Count == 0 ? Empty :
        "working-" + LibraryText.Hash(LibraryText.Encode(files.OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new { x.Key, Hash = LibraryText.Hash(x.Value) })));

    private Dictionary<string,string> WorkingFiles(bool locked = false)
    {
        var folder = Path.Join(root, ".atlas");
        if (!Store.IsDirectory(folder)) return [];
        if (!locked && Path.Exists(Path.Join(folder, "graph.lock")))
            throw AtlasProblem.Conflict("Folder is being edited. Retry shortly.");
        if (!Store.IsFile(Path.Join(folder, "atlas.json")) && !Directory.EnumerateFileSystemEntries(folder).Any()) return [];
        var store = new Store(root);
        return Collect(store.LocalCatalog(), store.DependencyFiles());
    }

    private void EnsureStore()
    {
        if (Store.IsFile(Path.Join(root, ".atlas", "atlas.json"))) return;
        FolderBookmarks.CheckHistoryRoot(root);
        new Store(root).Init([], prepareGit);
    }

    private void PublishFiles(Dictionary<string,string> original, Dictionary<string,string> content, Action complete)
    {
        var folder = Path.Join(root, ".atlas");
        using var lease = new FileStream(Path.Join(folder, "graph.lock"), FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        if (Version(WorkingFiles(locked: true)) != Version(original))
            throw AtlasProblem.Conflict("Folder changed. Refresh before saving.");
        var files = new List<(string File,string Stage,byte[]? Before,byte[] After)>();
        var applied = 0;
        try
        {
            foreach (var (key, value) in content.OrderBy(x => x.Key))
            {
                if (original.TryGetValue(key, out var previous) && previous == value) continue;
                var file = Path.Join(folder, key);
                var dir = Path.GetDirectoryName(file)!;
                if (!Store.IsDirectory(dir)) Directory.CreateDirectory(dir);
                var before = Store.IsFile(file) ? File.ReadAllBytes(file) : null;
                if ((before != null) != (previous != null))
                    throw AtlasProblem.Conflict("Folder changed. Refresh before saving.");
                var stage = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var bytes = Utf8.GetBytes(value);
                using var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                files.Add((file, stage, before, bytes));
                if (before != null && !OperatingSystem.IsWindows())
                    File.SetUnixFileMode(stage, File.GetUnixFileMode(file));
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            foreach (var (file, stage, before, _) in files)
            {
                if (before != null && (!Store.IsFile(file) || !File.ReadAllBytes(file).SequenceEqual(before)))
                    throw AtlasProblem.Conflict("A record changed. Refresh and retry.");
                File.Move(stage, file, before != null);
                applied++;
            }
            if (Version(WorkingFiles(locked: true)) != Version(content))
                throw AtlasProblem.Conflict("Folder changed while saving. Refresh and retry.");
            complete();
        }
        catch
        {
            foreach (var (file, _, before, after) in files.Take(applied).Reverse())
            {
                if (!Store.IsFile(file) || !File.ReadAllBytes(file).SequenceEqual(after)) continue;
                if (before == null) File.Delete(file);
                else File.WriteAllBytes(file, before);
            }
            throw;
        }
        finally { foreach (var item in files) File.Delete(item.Stage); }
    }
}
