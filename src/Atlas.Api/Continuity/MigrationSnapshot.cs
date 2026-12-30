using System.Text.Json;
using Atlas.Portable;

namespace Atlas.Api.Continuity;

/// <summary>The v0.5 wire format ends here. Never load a source project, run a hook or replay an agent request.</summary>
internal sealed record MigrationSnapshot(DateTime Created, string Author, string Summary, string Metadata,
    Lesson[] Lessons, Specialist[] Specialists)
{
    private sealed record SourceGit(string? Branch, string? Revision, bool? Dirty);
    private sealed record Checkpoint(int Format, DateTime Created, string Author, string Summary, SourceGit Git);
    private sealed record Topic(string Id, string Name, string Description, string[] Aliases,
        string[] Paths, string? ParentId, string[] Records);
    private sealed record Record(string Id, string Specialist, string Kind, string Text, string? Basis,
        string? Limitations, string[] Sources, string? Supersedes, DateTime Created, bool Active,
        string Author, string? Revision, string? AppliesWhen, string? Check, bool? Dirty,
        string? Decision = null, string? Outcome = null, Dictionary<string, string[]>? When = null, string? Origin = null);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true, NewLine = "\n"
    };

    private static T Read<T>(string text) => JsonSerializer.Deserialize<T>(text, Json)
        ?? throw new InvalidDataException("Missing checkpoint data.");

    private static bool ValidId(string id) => Guid.TryParseExact(id, "N", out _) && id.All(char.IsAsciiHexDigitLower);

    private static void ValidateProvenance(string author, DateTime created, string? revision)
    {
        if (author is not ("agent" or "owner") || created.Kind != DateTimeKind.Utc || created < DateTime.UnixEpoch ||
            revision != null && !GitHistory.IsCommitId(revision))
            throw new InvalidDataException("Invalid checkpoint author, date or source revision.");
    }

    public static MigrationSnapshot Read(GitHistory git, string pin, Dictionary<string, string> originalSpecialists)
    {
        try
        {
            var root = git.Tree(pin).ToArray();
            if (root.Length != 3 || root.Count(e => e is { File: "checkpoint.json", Mode: "100644" }) != 1 ||
                root.Count(e => e is { File: "lessons" or "specialists", Mode: "040000" }) != 2)
                throw new InvalidDataException("Expected a v0.5 checkpoint with lessons and specialists.");
            var files = git.Tree(pin, "lessons/", "specialists/").ToArray();
            var records = new Dictionary<string, Record>();
            var topics = new List<Topic>();
            foreach (var (file, text) in git.ReadBlobs(files))
            {
                var id = Path.GetFileNameWithoutExtension(file.File);
                if (file.Mode != "100644" || !ValidId(id))
                    throw new InvalidDataException("Invalid file in the checkpoint tree.");
                if (file.File == $"lessons/{id}.json" && Read<Record>(text) is { } record && record.Id == id)
                    records.Add(id, record);
                else if (file.File == $"specialists/{id}.json" && Read<Topic>(text) is { } topic && topic.Id == id)
                    topics.Add(topic);
                else throw new InvalidDataException("Expected a regular file named for its lesson or specialist ID.");
            }
            var info = Read<Checkpoint>(git.GitRead("cat-file", "blob", pin + ":checkpoint.json"));
            if (info.Format is not (1 or 2) || info.Summary.Length is 0 or > 1000 || info.Summary.Contains('\0') ||
                info.Git.Branch?.Any(char.IsControl) == true || records.Count == 0 || topics.Count == 0)
                throw new InvalidDataException("Unsupported or incomplete checkpoint.");
            ValidateProvenance(info.Author, info.Created, info.Git.Revision);
            LibraryText.CheckPortable(info.Summary);
            LibraryText.CheckPortable(info.Git.Branch);

            var links = records.Keys.ToDictionary(id => id, _ => new List<string>());
            foreach (var topic in topics)
                foreach (var id in topic.Records)
                {
                    if (id == null || !links.TryGetValue(id, out var members))
                        throw new InvalidDataException("Specialist refers to a missing lesson.");
                    members.Add(topic.Id);
                }

            // The old writer stored active=true even on replaced records. Rebuild the view at *this* pin.
            var replaced = records.Values.Select(r => r.Supersedes).OfType<string>().ToHashSet();
            var lessons = records.Values.Select(r => Convert(r, info.Format, links[r.Id], replaced.Contains(r.Id))).ToArray();
            var specialists = topics.Select(t => new Specialist(t.Id, t.Name, Normalize(t.Description)!,
                t.Aliases, t.Paths, t.ParentId)).ToArray();
            Store.ValidateGraph(lessons, specialists);
            foreach (var record in records.Values.Where(r => r.Decision != null))
                originalSpecialists.TryAdd(record.Id, record.Specialist);
            return new(info.Created, info.Author, info.Summary, JsonSerializer.Serialize(info, Json) + "\n", lessons, specialists);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or ArgumentException or AtlasProblem)
        {
            var reason = e is InvalidDataException or AtlasProblem ? e.Message : "Malformed or unsupported v0.5 data.";
            throw new InvalidDataException($"Checkpoint {pin} failed validation. {reason}", e);
        }
    }

    private static string? Normalize(string? value) => value?.Replace("\r\n", "\n");

    private static Lesson Convert(Record r, int format, List<string> links, bool replaced)
    {
        ValidateProvenance(r.Author, r.Created, r.Revision);
        LibraryText.CheckPortable(r.Specialist);
        if (links.Count == 0 || string.IsNullOrWhiteSpace(r.Specialist) || r.Specialist.Length > 100 ||
            r.Specialist.Any(char.IsControl) || !r.Active && !replaced ||
            r.Kind is not ("requirement" or "decision" or "hypothesis" or "failure" or "measurement" or
                "procedure" or "question" or "discovery" or "correction") ||
            format == 1 && (r.Decision != null || r.Outcome != null || r.Origin != null || r.When != null) ||
            r.Decision != null && r.Kind is "question" or "hypothesis")
            throw new InvalidDataException("Invalid legacy lesson or specialist membership.");
        foreach (var key in new[] { r.Decision, r.Outcome }.OfType<string>())
            if (key.Length is 0 or > 100 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && !"._-".Contains(c)))
                throw new InvalidDataException("Invalid decision or outcome.");
        var body = Normalize(r.Text)!;
        var title = LibraryText.Clip(body.Split('\n', 2)[0].Replace('\t', ' ').Trim(), 255);
        return new(r.Id, r.Kind, r.Decision == null ? r.Specialist : "ATLAS", title, body, Normalize(r.Basis) ?? "No basis recorded in v0.5.",
            "migration", replaced ? "superseded" : "proposed", r.Decision, r.Outcome, Revision: r.Revision,
            Specialists: [.. links], Supersedes: r.Supersedes, When: r.When, Sources: r.Sources,
            Limitations: Normalize(r.Limitations), AppliesWhen: Normalize(r.AppliesWhen), Check: Normalize(r.Check),
            Author: r.Author, Created: r.Created, Dirty: r.Dirty, SourceOrigin: r.Origin);
    }
}
