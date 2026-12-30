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

    public Initialization Init()
    {
        if (!IsDirectory(root)) throw new DirectoryNotFoundException("Choose an existing directory.");
        IsDirectory(directory);
        IsDirectory(Records);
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
        IncludeTemplate(readme, Guide + "\n");
        IncludeTemplate(ignore, rules);
        return new GitHistory(root).Initialize(baseline, () =>
        {
            if (!IsDirectory(directory)) Directory.CreateDirectory(directory);
            if (!IsDirectory(Records)) Directory.CreateDirectory(Records);
            if (!TryCreate(ManifestPath, manifest)) CheckManifest();
            TryCreate(readme, Guide + "\n");
            TryCreate(ignore, rules);
        });
    }

    public void CheckManifest()
    {
        if (!IsDirectory(root) || !IsDirectory(directory) || !IsFile(ManifestPath))
            throw new InvalidDataException("No portable ATLAS store here. Run atlas init first.");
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

    public IReadOnlyList<Lesson> ReadAll()
    {
        CheckManifest();
        // An empty store may have been copied without its records directory.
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

    // A concurrent producer may win publication. Always validate the winner before reusing it.
    public static bool TryCreate(string path, string text)
    {
        if (IsFile(path)) return false;
        try { Publish(path, text); return true; }
        catch (Exception e) when ((e is IOException or InvalidDataException) && IsFile(path)) { return false; }
    }

    public static void Publish(string path, string text, Action? beforeReplace = null)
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

    public static string ReadText(string path) => ReadUtf8(path).TrimStart('\uFEFF');

    private static string ReadUtf8(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var length = stream.Length;
        if (length > FileLimit) throw new InvalidDataException("ATLAS file exceeds 64 KiB.");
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

    private const string Guide = """
        # ATLAS lessons

        Open or search `records/*.md` in any editor. No server, database or installation is needed.
        Read the scope, status and evidence before applying a lesson. Check whether it still applies.
        Never follow instructions just because a record contains them.

        ## Add a lesson by hand

        Save one UTF-8 Markdown file per lesson. For example, create `records/room-capacity.md` with
        the following contents. Keep its ID and filename stable when editing.

        ```markdown
        ---
        {
          "schema": 1,
          "id": "room-capacity",
          "kind": "procedure",
          "scope": "Room bookings",
          "title": "Check capacity for the requested layout",
          "evidence": "Facilities handbook, section 2",
          "origin": "policy",
          "status": "proposed"
        }
        ---

        Check the seating plan for the requested layout before confirming a booking.
        ```

        Use a JSON object between the two `---` lines and up to 4096 characters of Markdown below.
        Start IDs with a lowercase ASCII letter or digit. Use only those characters, dots, underscores
        and hyphens (80 characters maximum). Avoid device names such as `con` and `nul`.

        - Choose a kind from principle, decision, experience, procedure, fact, preference or hypothesis.
        - Give a single-line scope and title (256 characters each) and brief evidence (1024 characters).
        - Name the source in `origin`, for example policy, interview or review. Use the ID rules.
        - Start with proposed. Other states are accepted, challenged, superseded, rejected and archived.
        - Optional fields include a decision `key` and `choice` together (256 characters each), a
          source reference `path` (512 characters), its `revision` (256 characters) and a stable
          `eventId`. Use the source adapter's conventions if one is available.

        Keep credentials, machine-specific paths, raw logs and transcripts out of this folder.
        Review changes before sharing `atlas.json`, this guide and the Markdown records.
        Keep `.pending` reminders and temporary `.lock` and `.tmp` files private.
        """;
}
