using System.Text;
using Atlas.Portable;
using static Atlas.Api.Continuity.FolderJournal;

namespace Atlas.Api.Continuity;

internal sealed partial class KnowledgeRepository
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static bool Editable(string key) => key.StartsWith("records/") || key.StartsWith("specialists/") ||
        key.StartsWith("dependencies/");

    private Dictionary<string,string> WorkingFiles()
    {
        var store = new Store(root!);
        var local = store.LocalCatalog();
        var files = local.Lessons.ToDictionary(x => LessonFile(x.Id), Store.Render);
        foreach (var t in local.Specialists) files.Add(TopicFile(t.Id), Store.Render(t));
        foreach (var (alias, content) in store.DependencyFiles())
            files.Add("dependencies/" + alias + ".md", content);
        return files;
    }

    private static bool Matches(Dictionary<string,string> working, Dictionary<string,Entry> committed) =>
        working.Count == committed.Keys.Count(Editable) &&
        working.All(x => committed.TryGetValue(x.Key, out var e) && e.Content == x.Value);

    // The main tool view always follows the folder, including external edits. Checkpoint refs
    // are local to this Git repository. Neither source HEAD nor the user's index is updated.
    private Dictionary<string,string> Current()
    {
        var refs = gitStore.Branches();
        if (root == null || !gitStore.HasManifest) return refs;
        // Do not capture a partial set of files while the CLI or another connection
        // is publishing. Stable reads of an unchanged checkout require no file writes.
        var busy = Path.Join(root, ".atlas", "graph.lock");
        if (Path.Exists(busy)) throw AtlasProblem.Conflict("Folder is being edited. Retry shortly.");
        var files = WorkingFiles();
        var previous = gitStore.Read(refs["main"]);
        if (Matches(files, previous)) return refs;
        var info = Initial with { Created = DateTime.UtcNow, Author = "files", Summary = "Read changed ATLAS files" };
        files["atlas.json"] = "{\"schema\":1}\n";
        files["checkpoint.json"] = LibraryText.Encode(info) + "\n";
        var next = gitStore.Write(refs["main"], info.Summary, previous, files);
        using var lease = new FileStream(busy, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        if (!Matches(WorkingFiles(), files.ToDictionary(x => x.Key, x => new Entry("", x.Value))))
            throw AtlasProblem.Conflict("Folder changed during refresh. Retry with the new version.");
        gitStore.Publish("main", refs["main"], next);
        refs["main"] = next;
        return refs;
    }

    private void EnsureStore()
    {
        if (root == null || gitStore.HasManifest) return;
        var dir = Path.Join(root, ".atlas");
        if (Store.IsDirectory(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
            throw AtlasProblem.Invalid("Invalid folder. Check the .atlas manifest before connecting.");
        new Store(root).Init([], prepareGit);
    }

    private void PublishFiles(string branch, string head, string next, Dictionary<string,Entry> original,
        Dictionary<string,string> content, bool import = false)
    {
        if (root == null || branch != "main") { gitStore.Publish(branch, head, next); return; }
        var folder = Path.Join(root, ".atlas");
        using var lease = new FileStream(Path.Join(folder, "graph.lock"), FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        if (!Matches(WorkingFiles(), original))
            throw AtlasProblem.Conflict("Folder changed during the checkpoint. Refresh before saving.");
        var files = new List<(string File,string Stage,byte[]? Before,byte[] After)>();
        var applied = 0;
        try
        {
            foreach (var (key, value) in content.Where(e => Editable(e.Key)).OrderBy(x => x.Key))
            {
                if (original.TryGetValue(key, out var previous) && previous.Content == value) continue;
                var file = Path.Join(folder, key);
                var dir = Path.GetDirectoryName(file)!;
                if (!Store.IsDirectory(dir)) Directory.CreateDirectory(dir);
                var before = Store.IsFile(file) ? File.ReadAllBytes(file) : null;
                if ((before != null) != (previous != null))
                    throw AtlasProblem.Conflict("Folder changed. Refresh before saving.");
                var stage = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var bytes = Utf8.GetBytes(value);
                files.Add((file, stage, before, bytes));
                File.WriteAllBytes(stage, bytes);
            }
            foreach (var (file, stage, before, _) in files)
            {
                if (before != null && (!Store.IsFile(file) || !File.ReadAllBytes(file).SequenceEqual(before)))
                    throw AtlasProblem.Conflict("A record changed. Refresh and retry.");
                File.Move(stage, file, before != null);
                applied++;
            }
            if (!import) gitStore.Publish(branch, head, next);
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
