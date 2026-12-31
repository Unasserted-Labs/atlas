using System.Text.Json;

namespace Atlas.Portable;

public sealed partial class Store
{
    private readonly string root;
    private readonly string directory;
    private string ManifestPath => Path.Join(directory, "atlas.json");
    private string Records => Path.Join(directory, "records");
    private sealed record Manifest(int Schema);

    public Store(string root)
    {
        this.root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        directory = Path.Join(this.root, ".atlas");
    }

    public Initialization Init() => Init([]);

    internal Initialization Init(IReadOnlyList<string> companions)
    {
        if (!IsDirectory(root)) throw new DirectoryNotFoundException("Choose an existing directory.");
        IsDirectory(directory);
        IsDirectory(Records);
        IsDirectory(Specialists);
        IsDirectory(Dependencies);
        var readme = Path.Join(directory, "README.md");
        var ignore = Path.Join(directory, ".gitignore");
        const string rules = ".pending/\n*.lock\n*.tmp\n";
        var manifest = JsonSerializer.Serialize(new Manifest(Schema), Json) + "\n";
        if (IsFile(ManifestPath))
        {
            manifest = ReadUtf8(ManifestPath);
            ValidateManifest(manifest);
        }
        // A pre-existing standalone store can have private, hand-written content.
        // Only the validated schema and known template bytes belong in a new history.
        var baseline = new Dictionary<string, string> { ["atlas.json"] = manifest };
        void IncludeTemplate(string path, string text)
        {
            if (!IsFile(path) || new FileInfo(path).Length == Utf8.GetByteCount(text) &&
                File.ReadAllBytes(path).SequenceEqual(Utf8.GetBytes(text)))
                baseline.Add(Path.GetFileName(path), text);
        }
        var guide = Guidance.Template("AtlasGuide");
        var previous = Guidance.PreviousGuide(readme);
        if (previous != null)
            baseline.Add("README.md", guide.ReplaceLineEndings(previous.Contains("\r\n") ? "\r\n" : "\n"));
        else IncludeTemplate(readme, guide);
        IncludeTemplate(ignore, rules);
        return new GitHistory(root).Initialize(baseline, companions, () =>
        {
            if (!IsDirectory(directory)) Directory.CreateDirectory(directory);
            if (!IsDirectory(Records)) Directory.CreateDirectory(Records);
            if (!TryCreate(ManifestPath, manifest)) CheckManifest();
            if (previous != null)
                Publish(readme, baseline["README.md"], () =>
                {
                    if (Guidance.PreviousGuide(readme) != previous) throw new InvalidDataException("Guide changed during upgrade. Retry initialization.");
                });
            else TryCreate(readme, guide);
            TryCreate(ignore, rules);
        });
    }

    public void CheckManifest()
    {
        if (!IsDirectory(root) || !IsDirectory(directory) || !IsFile(ManifestPath))
            throw new InvalidDataException("Missing .atlas/atlas.json. Copy the starter files or initialize the folder.");
        ValidateManifest(ReadText(ManifestPath));
    }

    public static void ValidateManifest(string text)
    {
        if (Utf8.GetByteCount(text) > FileLimit) throw new InvalidDataException("ATLAS file exceeds 64 KiB.");
        try
        {
            if (JsonSerializer.Deserialize<Manifest>(text.TrimStart('\uFEFF'), Json)?.Schema != Schema)
                throw new InvalidDataException("Unsupported .atlas/atlas.json schema.");
        }
        catch (JsonException) { throw new InvalidDataException("Invalid .atlas/atlas.json manifest."); }
    }

    public IReadOnlyList<Lesson> ReadAll() => LocalCatalog().Lessons;

    private static IEnumerable<(string Id, string Path)> Files(string folder, string extension)
    {
        if (!IsDirectory(folder)) yield break;
        foreach (var path in Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal))
        {
            if (!IsFile(path) || !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) continue;
            var id = Path.GetFileNameWithoutExtension(path);
            ValidateId(id);
            if (Path.GetFileName(path) != id + extension)
                throw new InvalidDataException($"Use the lowercase {extension} extension.");
            yield return (id, path);
        }
    }

    internal PortableCatalog LocalCatalog()
    {
        CheckManifest();
        var topics = Files(Specialists, ".json").Select(x => ParseSpecialist(ReadText(x.Path), x.Id)).ToArray();
        var lessons = new List<Lesson>();
        foreach (var (id, path) in Files(Records, ".md"))
        {
            try { lessons.Add(Parse(ReadUtf8(path, RecordLimit), id)); }
            catch (InvalidDataException e) { throw new InvalidDataException($"records/{id}.md: {e.Message}", e); }
        }
        ValidateGraph(lessons, topics);
        return new(lessons, topics, []);
    }

    public void Save(Lesson lesson, string? expectedVersion = null)
    {
        var text = Render(lesson);
        CheckManifest();
        if (!IsDirectory(Records)) Directory.CreateDirectory(Records);
        var path = Path.Join(Records, lesson.Id + ".md");
        using var graph = GraphLease();
        var catalog = LocalCatalog();
        Lesson[] rows = [.. catalog.Lessons.Where(x => x.Id != lesson.Id), lesson];
        ValidateGraph(rows, catalog.Specialists);
        // Only compare current lessons. A reversal may restore an earlier decision verbatim.
        var replaced = rows.Select(x => x.Supersedes).OfType<string>().ToHashSet();
        if (!replaced.Contains(lesson.Id) && rows.Any(x => x.Id != lesson.Id && !replaced.Contains(x.Id) &&
            x.Scope == lesson.Scope && x.Body.Trim() == lesson.Body.Trim() && SameConditions(x, lesson)))
            throw new InvalidDataException("That guidance already exists in this scope.");
        // Honor record leases and check for hand edits just before publishing.
        using var lease = new FileStream(path + ".lock", FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        Publish(path, text, expectedVersion == null ? null : () =>
        {
            if (!IsFile(path) || Version(Parse(ReadUtf8(path, RecordLimit), lesson.Id)) != expectedVersion)
                throw new InvalidDataException("Record changed or was removed. Read it again before editing.");
        }, RecordLimit);
    }

    // A concurrent producer may win publication. Always validate the winner before reusing it.
    public static bool TryCreate(string path, string text)
    {
        if (IsFile(path)) return false;
        try { Publish(path, text); return true; }
        catch (Exception e) when ((e is IOException or InvalidDataException) && IsFile(path)) { return false; }
    }

    public static void Publish(string path, string text, Action? beforeReplace = null) =>
        Publish(path, text, beforeReplace, FileLimit);

    private static void Publish(string path, string text, Action? beforeReplace, int limit)
    {
        var bytes = Utf8.GetBytes(text);
        if (bytes.Length > limit) throw new InvalidDataException($"ATLAS file exceeds {limit / 1024} KiB.");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (beforeReplace == null && IsFile(path))
                throw new InvalidDataException("File already exists. Use its current version to edit it.");
            beforeReplace?.Invoke();
            if (beforeReplace != null && !OperatingSystem.IsWindows())
                File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
            File.Move(temp, path, overwrite: beforeReplace != null);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    public static string ReadText(string path) => ReadUtf8(path).TrimStart('\uFEFF');

    private static string ReadUtf8(string path, int limit = FileLimit)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var length = stream.Length;
        if (length > limit) throw new InvalidDataException($"ATLAS file exceeds {limit / 1024} KiB.");
        var bytes = new byte[length];
        stream.ReadExactly(bytes);
        try { return Utf8.GetString(bytes); }
        catch (System.Text.DecoderFallbackException) { throw new InvalidDataException("Use UTF-8 for ATLAS files."); }
    }

    public static bool IsFile(string path) => Exists(path, directory: false);
    public static bool IsDirectory(string path) => Exists(path, directory: true);

    private static bool Exists(string path, bool directory)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return false; }
        if (attributes.HasFlag(FileAttributes.ReparsePoint) || attributes.HasFlag(FileAttributes.Directory) != directory)
            throw new InvalidDataException("Refusing a symbolic link or unexpected file type.");
        return true;
    }
}
