using System.Text.Json;
using System.Text.Json.Serialization;
using static Atlas.Api.Continuity.GitExpertiseStore;

namespace Atlas.Api.Continuity;

// Each batch is a single publication. No checkout Git commands, generated index or shared manifest.
internal sealed partial class KnowledgeRepository
{
    private readonly string? repositoryRoot;
    private sealed record Batch(string Id, int Generation, DateTime Created, string Author,
        string Summary, KnowledgeChange[] Changes);
    private sealed record Step(string Previous, string Head, Batch Data);
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    private string KnowledgeFolder => Path.Join(RepositoryPath, "knowledge");

    private static void Plain(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw AtlasProblem.Invalid("Repository knowledge cannot contain links.");
    }

    private const long MaxRepositoryBytes = 32L * 1024 * 1024;

    private Step[] Batches(string? pin = null, long pendingBytes = 0)
    {
        if (pin == Empty) return [];
        try
        {
            GitBinding.ValidateRoot(repositoryRoot!);
            Plain(RepositoryPath);
            var marker = Path.Join(RepositoryPath, "atlas.json");
            Plain(marker);
            var config = JsonSerializer.Deserialize<Dictionary<string,int>>(File.ReadAllText(marker), Format);
            if (config?.Count != 1 || config.GetValueOrDefault("format") != 1)
                throw AtlasProblem.Invalid("Expected repository format 1.");
            var batches = new List<(Batch Data, string Hash)>();
            long size = pendingBytes;
            if (Directory.Exists(KnowledgeFolder))
            {
                Plain(KnowledgeFolder);
                foreach (var path in Directory.EnumerateFileSystemEntries(KnowledgeFolder))
                {
                    Plain(path);
                    if ((size += new FileInfo(path).Length) > MaxRepositoryBytes)
                        throw AtlasProblem.Invalid("Repository knowledge exceeds 32 MiB.");
                    var raw = File.ReadAllText(path).Replace("\r\n", "\n").Replace('\r', '\n');
                    var data = JsonSerializer.Deserialize<Batch>(raw, Format);
                    if (data?.Id is not { Length: 32 } || !data.Id.All(char.IsAsciiHexDigitLower)
                        || Path.GetFileName(path) != data.Id + ".json" || data.Generation < 1
                        || data.Author is not ("owner" or "agent") || data.Created.Kind != DateTimeKind.Utc
                        || data.Changes is not { Length: >= 1 and <= 32 })
                        throw AtlasProblem.Invalid("Invalid repository batch.");
                    batches.Add((data, LibraryText.Hash(raw)));
                }
            }
            var steps = new List<Step>();
            var current = Empty;
            foreach (var item in batches.OrderBy(b => b.Data.Generation).ThenBy(b => b.Data.Id, StringComparer.Ordinal))
            {
                var next = LibraryText.Hash(current + item.Hash);
                steps.Add(new(current, next, item.Data));
                current = next;
                if (pin == current) break;
            }
            if (pin != null && current != pin) throw AtlasProblem.Conflict("Repository changed. Refresh context.");
            return [..steps];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            throw AtlasProblem.Invalid("Check .atlas/atlas.json and the repository knowledge files.");
        }
    }

    private Snapshot Replay(IEnumerable<Step> steps)
    {
        var snapshot = At(Empty);
        foreach (var step in steps)
        {
            var data = step.Data;
            LibraryText.CheckPortable(data.Summary);
            var info = new Checkpoint(1, data.Created, data.Author, LibraryText.Required(data.Summary, 1000),
                new(null, null, null));
            snapshot = snapshot with { Info = info };
            for (int i = 0; i < data.Changes.Length; i++)
            {
                var c = data.Changes[i];
                if (c == null || c.Text == null || c.RenameTo != null)
                    throw AtlasProblem.Invalid("Missing text or unsupported repository rename.");
                Apply(snapshot, c, info, $"{data.Id}-{i}");
            }
        }
        Validate(snapshot);
        foreach (var topic in snapshot.Topics.Values)
            snapshot.Files[$"specialists/{topic.Id}.json"] = new(LibraryText.Hash(LibraryText.Encode(topic)), "");
        return snapshot;
    }

    private CheckpointResult Append(string head, Checkpoint info, KnowledgeChange[] changes)
    {
        var steps = Batches();
        if ((steps.LastOrDefault()?.Head ?? Empty) != head) throw AtlasProblem.Conflict("Refresh repository context.");
        int generation = steps.LastOrDefault()?.Data.Generation ?? 0;
        if (generation == int.MaxValue) throw AtlasProblem.Invalid("Generation limit reached.");
        // Blank form inputs are absent optional fields in the portable wire format.
        changes = changes.Select(c => c with
        {
            Basis = Optional(c.Basis), Check = Optional(c.Check), Limitations = Optional(c.Limitations),
            AppliesWhen = Optional(c.AppliesWhen), Description = Optional(c.Description),
            Parent = string.IsNullOrWhiteSpace(c.Parent) ? null : Label(c.Parent)
        }).ToArray();
        var batch = new Batch(Guid.NewGuid().ToString("N"), generation + 1, info.Created, info.Author, info.Summary, changes);
        var raw = JsonSerializer.Serialize(batch, Format).ReplaceLineEndings("\n") + "\n";
        var bytes = System.Text.Encoding.UTF8.GetBytes(raw);
        if (bytes.Length > MaxRepositoryBytes) throw AtlasProblem.Invalid("Repository knowledge exceeds 32 MiB.");
        var next = LibraryText.Hash(head + LibraryText.Hash(raw));
        _ = Replay(steps.Append(new(head, next, batch)));
        Directory.CreateDirectory(KnowledgeFolder);
        Plain(KnowledgeFolder);
        var temp = Path.Join(RepositoryPath, batch.Id + ".tmp");
        using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write))
            stream.Write(bytes);
        try
        {
            if ((Batches(pendingBytes: bytes.Length).LastOrDefault()?.Head ?? Empty) != head)
                throw AtlasProblem.Conflict("Refresh repository context.");
            File.Move(temp, Path.Join(KnowledgeFolder, batch.Id + ".json"));
        }
        finally { File.Delete(temp); }
        return new(next, false);
    }
}
