using Atlas.Portable;
using System.Text.Json.Serialization;

namespace Atlas.Api.Continuity;

public sealed record KnowledgeChange(string Specialist, string Kind, string Text, string? Basis = null,
    string? Limitations = null, string[]? Sources = null, string? Supersedes = null, string[]? Aliases = null,
    string[]? Paths = null, string? Description = null, string? Parent = null, string? RenameTo = null,
    string? AppliesWhen = null, string? Check = null, string? LinkId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Decision = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Outcome = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, string[]>? When = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Origin = null);
public sealed record SaveRequest(string ExpectedHead, string RetryKey,
    KnowledgeChange[]? Changes = null, bool NoChange = false, string? Handle = null);
public sealed record SaveResult(string Head, bool NoChange);
public sealed record KnowledgeRecord(string Id, string Specialist, string Kind, string Text,
    string? Basis, string? Limitations, string[] Sources, string? Supersedes, DateTime Created, bool Active,
    string Author, string? Revision, string? AppliesWhen, string? Check, bool? Dirty,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string[]? MissingSources = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] bool? SourceChanged = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Decision = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Outcome = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, string[]>? When = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Origin = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Status = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? MissingFacts = null, string? ReviewStatus = null, string? Scope = null, string? Title = null);
public sealed record KnowledgeTopic(string Name, string Description, string[] Aliases, string[] Paths,
    string? Parent, string Revision, int Count, string Id);
public sealed record KnowledgeCommit(string Id, string[] Parents, DateTime Created, string Author, string Summary, GitState Git);

internal sealed partial class KnowledgeRepository
{
    private sealed record Receipt(string Fingerprint, SaveResult Result);
    private sealed record Contribution(DateTime Created, string Author, GitState Git);
    private sealed record Topic(string Id, string Name, string Description, string[] Aliases,
        string[] Paths, string? ParentId, string[] Records);
    private sealed record Snapshot(Dictionary<string,Topic> Topics,
        Dictionary<string,KnowledgeRecord> Lessons, Dictionary<string,string> Files);
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private readonly string directory;
    private readonly string project;
    private const string Empty = "empty";
    private readonly string root;
    private readonly Action<string>? prepareGit;
    public string RepositoryPath => root;

    public KnowledgeRepository(string directory, string projectId, string folder, Action<string>? prepare = null)
    {
        this.directory = directory;
        project = projectId;
        root = folder;
        prepareGit = prepare;
    }

    private FileStream Lease()
    {
        Directory.CreateDirectory(directory);
        try { return File.Open(Path.Combine(directory, "publish.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw AtlasProblem.Conflict("Publication in progress. Retry with the same key."); }
    }

    public void Initialize()
    {
        GitBinding.ValidateRoot(root);
        _ = Head();
    }

    public string Head() => Version(WorkingFiles());

    // Only a current working version or a commit visible from this checkout
    // can authorize a read. An opaque version is never a Git revision.
    public string Resolve(string? pin, string? ceiling = null)
    {
        if (pin is null or "latest") return ceiling ?? Head();
        if (pin == Empty || pin.StartsWith("working-", StringComparison.Ordinal))
        {
            if (pin == (ceiling ?? Head())) return pin;
            throw AtlasProblem.Conflict("Working files changed. Refresh to read the current version.");
        }
        var tip = ceiling != null && GitHistory.IsCommitId(ceiling) ? ceiling : "HEAD";
        if (!GitHistory.IsCommitId(pin) || !FolderBookmarks.CheckHistoryRoot(root) ||
            !new GitHistory(root).IsAncestor(pin, tip)) throw AtlasProblem.NotFound("Git revision");
        return pin;
    }

    private static string Label(string value)
    {
        value = LibraryText.Required(value, 100);
        if (value.Any(char.IsControl)) throw AtlasProblem.Invalid("Use a single line for names.");
        return value;
    }
    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : LibraryText.Required(value, 1000);
    private static string[] Terms(string[]? terms, int max, int length)
    {
        if (terms == null) return [];
        if (terms.Length > max) throw AtlasProblem.Invalid($"Specify at most {max} values.");
        return terms.Select(x => LibraryText.Required(x, length)).Distinct(Names).ToArray();
    }
    private static bool IsStructured(KnowledgeRecord lesson) =>
        lesson.When != null || lesson.Decision != null || lesson.Outcome != null || lesson.Origin != null;

    private static void Validate(Snapshot snapshot)
    {
        var topics = snapshot.Topics;
        if (topics.Values.Select(t => t.Name).Distinct(Names).Count() != topics.Count)
            throw AtlasProblem.Conflict("Duplicate specialist name.");
        foreach (var t in topics.Values)
        {
            var visited = new HashSet<string> { t.Id };
            for (var id = t.ParentId; id != null; id = topics[id].ParentId)
                if (!topics.ContainsKey(id) || !visited.Add(id))
                    throw AtlasProblem.Invalid("A parent must be present and cannot create a cycle.");
            if (t.Records.Distinct().Count() != t.Records.Length || t.Records.Any(id => !snapshot.Lessons.ContainsKey(id)))
                throw AtlasProblem.Invalid("Invalid lesson reference.");
        }
        var visitedLessons = new HashSet<string>();
        var replacements = new Dictionary<string,string>();
        foreach (var lesson in snapshot.Lessons.Values)
        {
            if (lesson.Status != null || lesson.MissingFacts != null)
                throw AtlasProblem.Invalid("Computed fields cannot be stored.");
            if (lesson.ReviewStatus == null) Applicability.Validate(lesson);
            if (lesson.Supersedes != null && lesson.ReviewStatus is not ("rejected" or "archived") && !replacements.TryAdd(lesson.Supersedes, lesson.Id))
                throw AtlasProblem.Invalid("Conflicting corrections.");
            var path = new HashSet<string>();
            for (var current = lesson.Id; current != null && !visitedLessons.Contains(current); current = snapshot.Lessons[current].Supersedes)
                if (!path.Add(current) || !snapshot.Lessons.ContainsKey(current))
                    throw AtlasProblem.Invalid("Missing or cyclic correction.");
            visitedLessons.UnionWith(path);
        }

        // Store.ValidateGraph checks explicit shared memberships in the serialized files.
        // A display group inferred from an older scope is not an explicit membership.
        if (topics.Values.SelectMany(t => t.Records).Distinct().Count() != snapshot.Lessons.Count)
            throw AtlasProblem.Invalid("Every lesson must belong to a specialist.");
    }

    private static string[] References(string[]? terms, int max, int length)
    {
        var items = Terms(terms, max, length);
        if (items.Any(t => t.StartsWith('/') || t.StartsWith('\\') || (t.Length >= 2 && t[1] == ':')
            || t.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || t.Replace('\\', '/').Split('/').Contains("..")))
            throw AtlasProblem.Invalid("Use relative project paths or public URLs for evidence.");
        return items;
    }

    private static void Apply(Snapshot snapshot, KnowledgeChange c, Contribution info)
    {
        var topics = snapshot.Topics;
        Topic? Find(string label) => topics.Values.SingleOrDefault(t => Names.Equals(label, t.Name));
        foreach (var value in new[] { c.Specialist, c.Text, c.Basis, c.Limitations, c.Description, c.RenameTo,
            c.AppliesWhen, c.Check }.Concat(c.Aliases ?? [])) LibraryText.CheckPortable(value);
        var name = Label(c.Specialist);
        var current = Find(name);
        // Proposing a lesson does not grant permission to rewrite existing specialist metadata
        // or silently change which specialists recommend an accepted lesson.
        if (info.Author == "agent" && (current != null && (c.Parent != null || c.RenameTo != null ||
            c.Description != null || c.Paths != null || c.Aliases != null) ||
            c.LinkId != null && snapshot.Lessons.TryGetValue(c.LinkId, out var linked) && linked.ReviewStatus != "proposed"))
            throw AtlasProblem.Invalid("Only an owner can edit existing specialists or link reviewed lessons.");
        var topic = current ?? new Topic(Guid.NewGuid().ToString("N"), name, "", [], [], null, []);
        if (c.Parent != null)
            topic = topic with { ParentId = c.Parent == "" ? null : Find(Label(c.Parent))?.Id
                ?? throw AtlasProblem.NotFound("Parent specialist") };
        if (c.RenameTo != null && Find(Label(c.RenameTo)) is { } existing && existing.Id != topic.Id)
            throw AtlasProblem.Conflict("Specialist already exists.");
        var replaced = snapshot.Lessons.Values.Where(r => r.ReviewStatus is not ("rejected" or "archived")).Select(r => r.Supersedes).OfType<string>().ToHashSet();
        string id;
        if (c.Kind == "link")
        {
            if (c.Decision != null || c.Outcome != null || c.Origin != null || c.When != null
                || c.LinkId == null || !snapshot.Lessons.TryGetValue(c.LinkId, out var source) || !source.Active || replaced.Contains(c.LinkId)
                || topic.Records.Contains(c.LinkId) || c.Supersedes != null || !string.IsNullOrWhiteSpace(c.Text))
                throw AtlasProblem.Invalid("Link one active, unlinked lesson ID without adding text.");
            id = c.LinkId;
        }
        else
        {
            if (c.LinkId != null || !Store.IsKind(c.Kind))
                throw AtlasProblem.Invalid("Unknown lesson kind or unexpected link.");
            if (c.Kind == "correction" && c.Supersedes == null)
                throw AtlasProblem.Invalid("A correction must reference the lesson it supersedes.");
            if (c.Supersedes != null && (!topic.Records.Contains(c.Supersedes) || !snapshot.Lessons[c.Supersedes].Active || replaced.Contains(c.Supersedes)))
                throw AtlasProblem.Conflict("Only an active lesson in this specialist may be superseded.");
            if (c.Supersedes != null)
            {
                // An older client correcting prose must never upgrade a conditional claim to a universal one.
                var prior = snapshot.Lessons[c.Supersedes];
                if (prior.When != null && c.When == null || prior.Decision != null && c.Decision == null)
                    throw AtlasProblem.Invalid("Restate the conditions and decision of the lesson you are correcting.");
            }
            id = Guid.NewGuid().ToString("N");
            snapshot.Lessons.Add(id, new(id, name, c.Kind, LibraryText.Required(c.Text, 32000), Optional(c.Basis),
                Optional(c.Limitations), References(c.Sources, 128, 512), c.Supersedes, info.Created, true,
                info.Author, info.Git.Revision, Optional(c.AppliesWhen), Optional(c.Check), info.Git.Dirty,
                Decision: c.Decision, Outcome: c.Outcome, When: c.When, Origin: c.Origin));
            // Every specialist that shares this lesson follows its correction at the new pin.
            if (c.Supersedes != null)
                foreach (var other in topics.Values.Where(t => t.Id != topic.Id && t.Records.Contains(c.Supersedes)).ToArray())
                    topics[other.Id] = other with { Records = [..other.Records, id] };
        }
        topics[topic.Id] = topic with
        {
            Name = c.RenameTo == null ? topic.Name : Label(c.RenameTo),
            Description = c.Description == null ? topic.Description : Optional(c.Description) ?? "",
            Aliases = c.Aliases == null ? topic.Aliases : Terms(c.Aliases, 20, 100),
            Paths = c.Paths == null ? topic.Paths : References(c.Paths, 32, 300),
            Records = [..topic.Records, id]
        };
    }

    public SaveResult Save(string author, GitState git, SaveRequest request)
    {
        var changes = request.Changes ?? [];
        if (changes.Length > 32 || request.NoChange != (changes.Length == 0) || changes.Any(c => c == null))
            throw AtlasProblem.Invalid("Supply changes or acknowledge noChange, exclusively.");
        using var lease = Lease();
        var head = Head();
        var key = LibraryText.Hash(LibraryText.Encode(new { project, author, key = LibraryText.Required(request.RetryKey, 160) }));
        Directory.CreateDirectory(Path.Join(directory, "receipts"));
        var receipt = Path.Join(directory, "receipts", key + ".json");
        var fingerprint = LibraryText.Hash(LibraryText.Encode(request));
        if (File.Exists(receipt))
        {
            var prior = LibraryText.Decode<Receipt>(File.ReadAllText(receipt));
            if (prior.Fingerprint != fingerprint) throw AtlasProblem.Conflict("Retry key already used with different content.");
            // Replaying a successful request must never duplicate a proposal, even
            // after another edit, deletion or branch switch.
            return prior.Result;
        }
        if (head != request.ExpectedHead)
            throw AtlasProblem.Conflict($"Working files changed. Current head {head}. Refresh before retrying.");
        if (request.NoChange)
        {
            var ack = new SaveResult(head, true);
            AtlasData.WritePrivate(receipt, LibraryText.Encode(new Receipt(fingerprint, ack)));
            return ack;
        }
        var info = new Contribution(DateTime.UtcNow, author.StartsWith("owner", StringComparison.Ordinal) ? "owner" : "agent", git);
        var snapshot = At(head);
        foreach (var change in changes) Apply(snapshot, change, info);
        Validate(snapshot);
        var files = Files(snapshot);
        EnsureStore();
        var result = new SaveResult(Version(files), false);
        // Persist the receipt last, under the same lock and rollback boundary as the edits.
        PublishFiles(snapshot.Files, files, () =>
            AtlasData.WritePrivate(receipt, LibraryText.Encode(new Receipt(fingerprint, result))));
        return result;
    }
}
