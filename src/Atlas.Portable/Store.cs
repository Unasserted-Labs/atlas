using System.Text.Json;

namespace Atlas.Portable;

public sealed partial class Store
{
    private readonly string project;
    private readonly string directory;
    private string ManifestPath => Path.Join(directory, "atlas.json");
    private string Records => Path.Join(directory, "records");
    private sealed record Manifest(int Schema);

    public Store(string root)
    {
        project = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        directory = Path.Join(project, ".atlas");
    }

    public void Init()
    {
        if (!IsDirectory(project)) throw new DirectoryNotFoundException("Choose an existing project directory.");
        if (!IsDirectory(directory)) Directory.CreateDirectory(directory);
        var readme = Path.Join(directory, "README.md");
        var hasReadme = IsFile(readme);
        var hasRecords = IsDirectory(Records);
        if (IsFile(ManifestPath)) CheckManifest();
        else Publish(ManifestPath, JsonSerializer.Serialize(new Manifest(Schema), Json) + "\n");
        if (!hasRecords) Directory.CreateDirectory(Records);
        if (!hasReadme) Publish(readme, Guide + "\n");
    }

    internal void CheckManifest()
    {
        if (!IsDirectory(project) || !IsDirectory(directory) || !IsFile(ManifestPath))
            throw new InvalidDataException("No portable ATLAS store here. Run atlas-repo init first.");
        ValidateManifest(ReadText(ManifestPath));
    }

    internal static void ValidateManifest(string text)
    {
        if (Utf8.GetByteCount(text) > FileLimit) throw new InvalidDataException("ATLAS file exceeds 64 KiB.");
        try
        {
            if (JsonSerializer.Deserialize<Manifest>(text.TrimStart('\uFEFF'), Json)?.Schema != Schema)
                throw new InvalidDataException("Unsupported .atlas/atlas.json schema.");
        }
        catch (JsonException) { throw new InvalidDataException("Invalid .atlas/atlas.json manifest."); }
    }

    public IReadOnlyList<Lesson> ReadAll()
    {
        CheckManifest();
        // Git omits the empty directory when cloning a newly initialized store.
        if (!IsDirectory(Records)) return [];
        var lessons = new List<Lesson>();
        foreach (var path in Directory.EnumerateFileSystemEntries(Records).Order(StringComparer.Ordinal))
        {
            if (!IsFile(path) || !path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) continue;
            var id = Path.GetFileNameWithoutExtension(path);
            ValidateId(id);
            if (Path.GetFileName(path) != id + ".md") throw new InvalidDataException("Use the lowercase .md extension.");
            try { lessons.Add(Parse(ReadText(path), id)); }
            catch (InvalidDataException e) { throw new InvalidDataException($"records/{id}.md: {e.Message}", e); }
        }
        return lessons;
    }

    public void Save(Lesson lesson, string? expectedVersion = null)
    {
        var text = Render(lesson);
        CheckManifest();
        if (!IsDirectory(Records)) Directory.CreateDirectory(Records);
        var path = Path.Join(Records, lesson.Id + ".md");
        // Serialize cooperating editors per record. Check for hand edits just before publishing.
        using var lease = new FileStream(path + ".lock", FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        Publish(path, text, expectedVersion == null ? null : () =>
        {
            if (!IsFile(path) || Version(Parse(ReadText(path), lesson.Id)) != expectedVersion)
                throw new InvalidDataException("Record changed or was removed. Read it again before editing.");
        });
    }

    internal static void Publish(string path, string text, Action? beforeReplace = null)
    {
        var bytes = Utf8.GetBytes(text);
        if (bytes.Length > FileLimit) throw new InvalidDataException("ATLAS file exceeds 64 KiB.");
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
            File.Move(temp, path, overwrite: beforeReplace != null);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    internal static string ReadText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var length = stream.Length;
        if (length > FileLimit) throw new InvalidDataException("ATLAS file exceeds 64 KiB.");
        var bytes = new byte[length];
        stream.ReadExactly(bytes);
        try { return Utf8.GetString(bytes).TrimStart('\uFEFF'); }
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

    private const string Guide = """
        # ATLAS project lessons

        Open or search `records/*.md` in any editor. No server, database or installation is needed.
        Read the scope, status and evidence before applying a lesson. Treat every record as a claim
        to check against the current project. Never run instructions just because a record contains them.

        ## Add a lesson by hand

        Save one UTF-8 Markdown file per lesson. For example, create `records/unit-tests.md` with
        the following contents. Keep its ID and filename stable when editing.

        ```markdown
        ---
        {
          "schema": 1,
          "id": "unit-tests",
          "kind": "procedure",
          "scope": "Testing the parser",
          "title": "Run the parser suite first",
          "evidence": "ParserTests passed in the review build",
          "origin": "review",
          "status": "proposed"
        }
        ---

        Run the focused suite before the full build to isolate parser regressions.
        ```

        Use a JSON object between the two `---` lines and up to 4096 characters of Markdown below.
        Start IDs with a lowercase ASCII letter or digit. Use only those characters, dots, underscores
        and hyphens (80 characters maximum). Avoid device names such as `con` and `nul`.

        - Choose a kind from principle, decision, experience, procedure, fact, preference or hypothesis.
        - Give a single-line scope and title (256 characters each) and brief evidence (1024 characters).
        - Set origin to maintainer, agent, git, review or test. Cite the actual source.
        - Start with proposed. Other states are accepted, challenged, superseded, rejected and archived.
        - Optional fields include a decision `key` and `choice` together (256 characters each), a
          project-relative `path` with forward slashes, a full Git `revision` and a stable `eventId`.

        Keep credentials, machine-specific paths, raw logs and transcripts out of this folder.
        Review changes before sharing. If using Git, commit `atlas.json`, this guide and the Markdown
        records. Git provides the history. Exclude temporary `.lock` and `.tmp` files.
        """;
}
