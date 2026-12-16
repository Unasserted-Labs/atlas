using System.Text.Json;
using Atlas.Api.Providers;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record KnowledgeChange(string Specialist, string Kind, string Text, string? Basis = null,
    string? Limitations = null, string[]? Sources = null, string? Supersedes = null, string[]? Aliases = null,
    string[]? Paths = null, string? Description = null, string? Parent = null, string? RenameTo = null);
public sealed record CheckpointRequest(string ExpectedHead, string RetryKey, string? Summary = null,
    KnowledgeChange[]? Changes = null, bool NoChange = false, string? Handle = null);
public sealed record CheckpointResult(string Head, bool NoChange, string[]? Conflicts = null);
public sealed record MergeRequest(string ExpectedHead, string Source, string RetryKey,
    Dictionary<string, string>? Resolutions = null, string? SourceHead = null);
public sealed record KnowledgeRecord(string Id, string Specialist, string Kind, string Text,
    string? Basis, string? Limitations, string[] Sources, string? Supersedes, DateTime Created, bool Active,
    string Author, string? Revision);
public sealed record KnowledgeTopic(string Name, string Description, string[] Aliases, string[] Paths,
    string? Parent, string Revision, int Count, string Id, string? ParentRevision);
public sealed record KnowledgeCommit(string Id, string[] Parents, DateTime Created, string Author, string Summary, GitState Git);

/// <summary>Immutable objects are written before the single atomic publication of heads + retry receipts.
/// Only objects reachable through a trusted ref are ever addressable by a caller.</summary>
internal sealed partial class KnowledgeRepository
{
    private sealed record Receipt(string Fingerprint, CheckpointResult Result);
    private sealed record Refs(Dictionary<string,string> Branches, Dictionary<string,Receipt> Receipts);
    private sealed record Snapshot(string Project, string[] Parents, DateTime Created, string Author, string Summary,
        GitState Git, Dictionary<string,string> Topics);
    private sealed record Topic(string Id, string Name, string Description, string[] Aliases, string[] Paths,
        string? ParentId, string? ParentRevision, string[] Records);
    private const string Empty = "empty";
    private readonly string root;
    private readonly string project;
    private readonly string refs;
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    public KnowledgeRepository(string directory, string projectId)
    {
        project = projectId;
        root = Path.Combine(directory, "knowledge");
        refs = Path.Combine(root, "refs.json");
        Directory.CreateDirectory(root);
    }

    private Refs Load() => File.Exists(refs) ? LibraryText.Decode<Refs>(File.ReadAllText(refs))
        : new(new() { ["main"] = Empty }, []);
    private void Save(Refs state) => ProviderSettings.WritePrivate(refs, LibraryText.Encode(state));
    private FileStream Lease()
    {
        try { return File.Open(Path.Combine(root, "publish.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw AtlasProblem.Conflict("Publication in progress. Retry with the same key."); }
    }
    public Dictionary<string,string> Branches() => Load().Branches;
    public string Head(string branch) => Branches().GetValueOrDefault(branch) ?? throw AtlasProblem.NotFound("Branch");
    private string Put<T>(T value)
    {
        var json = LibraryText.Encode(value);
        var hash = LibraryText.Hash(json);
        var path = Path.Combine(root, hash + ".json");
        if (!File.Exists(path)) ProviderSettings.WritePrivate(path, json);
        else if (File.ReadAllText(path) != json) throw new InvalidDataException("Damaged knowledge object.");
        return hash;
    }
    private T Get<T>(string hash)
    {
        if (hash is not { Length: 64 } || !hash.All(char.IsAsciiHexDigitLower)) throw AtlasProblem.NotFound("Object");
        var json = File.ReadAllText(Path.Combine(root, hash + ".json"));
        if (LibraryText.Hash(json) != hash) throw new InvalidDataException("Damaged knowledge object.");
        return LibraryText.Decode<T>(json);
    }
    private Snapshot At(string id)
    {
        if (id == Empty) return new(project, [], DateTime.UnixEpoch, "", "", new(null,null,null), []);
        var snapshot = Get<Snapshot>(id);
        return snapshot.Project == project ? snapshot : throw AtlasProblem.NotFound("Checkpoint");
    }

    private IEnumerable<(string Id, Snapshot Value)> Walk(string head)
    {
        var seen = new HashSet<string>();
        var pending = new Stack<string>();
        pending.Push(head);
        while (pending.TryPop(out var id))
        {
            if (id == Empty || !seen.Add(id)) continue;
            var value = At(id);
            yield return (id, value);
            foreach (var parent in value.Parents.Reverse()) pending.Push(parent);
        }
    }

    // An agent may narrow its scope to an ancestor, never to another branch or a descendant of its pin.
    public string Resolve(string? pin, string? ceiling = null)
    {
        if (pin is null) return ceiling ?? throw AtlasProblem.Invalid("Specify a checkpoint.");
        if (pin == Empty || pin == ceiling) return pin;
        IEnumerable<string> roots = ceiling == null ? Branches().Values : [ceiling];
        return roots.Any(h => Walk(h).Any(x => x.Id == pin)) ? pin : throw AtlasProblem.NotFound("Checkpoint");
    }

    public void Fork(string name, string pin)
    {
        using var lease = Lease();
        name = Label(name);
        var state = Load();
        if (state.Branches.Keys.Contains(name, Names)) throw AtlasProblem.Conflict("Branch name already exists.");
        state.Branches.Add(name, Resolve(pin));
        Save(state);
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
    private static void ValidateTree(Dictionary<string,Topic> topics)
    {
        if (topics.Values.Select(t => t.Name).Distinct(Names).Count() != topics.Count)
            throw AtlasProblem.Conflict("Duplicate specialist name. Rename before merging.");
        foreach (var t in topics.Values)
        {
            var visited = new HashSet<string> { t.Id };
            for (var id = t.ParentId; id != null; id = topics[id].ParentId)
                if (!topics.ContainsKey(id) || !visited.Add(id))
                    throw AtlasProblem.Invalid("A parent must be present and cannot create a cycle.");
        }
    }

    private Dictionary<string,Topic> Topics(Snapshot snapshot) =>
        snapshot.Topics.ToDictionary(k => k.Key, k => Get<Topic>(k.Value));
    private static GitState SafeGit(GitState git)
    {
        try { if (git.Branch != null) LibraryText.Check(git.Branch); return git; }
        catch (AtlasProblem) { return git with { Branch = null }; }
    }
    public CheckpointResult Commit(string branch, string author, GitState git, CheckpointRequest request)
    {
        var changes = request.Changes ?? [];
        if (changes.Length > 4096 || request.NoChange != (changes.Length == 0) || changes.Any(c => c == null))
            throw AtlasProblem.Invalid("Supply changes or acknowledge noChange, exclusively.");
        return Publish(branch, author, request.ExpectedHead, request.RetryKey, request, (state, head) =>
        {
            if (request.NoChange) return new(head, true);
            var snapshot = At(head);
            var topics = Topics(snapshot);
            var revisions = snapshot.Topics;
            var now = DateTime.UtcNow;
            foreach (var c in changes)
            {
                var name = Label(c.Specialist);
                var topic = topics.Values.SingleOrDefault(t => Names.Equals(name, t.Name))
                    ?? new Topic(Guid.NewGuid().ToString("N"), name, "", [], [], null, null, []);
                if (c.Kind is not ("requirement" or "decision" or "hypothesis" or "failure" or "measurement"
                    or "procedure" or "question" or "discovery" or "correction" or "document"))
                    throw AtlasProblem.Invalid("Unknown record kind.");
                if (c.Kind == "correction" && c.Supersedes == null)
                    throw AtlasProblem.Invalid("A correction must reference the record it supersedes.");
                if (c.Supersedes != null && (!topic.Records.Contains(c.Supersedes) ||
                    topic.Records.Any(r => Get<KnowledgeRecord>(r).Supersedes == c.Supersedes)))
                    throw AtlasProblem.Conflict("Only an active record in this specialist may be superseded.");
                if (c.Parent != null)
                {
                    var parent = c.Parent == "" ? null : topics.Values.SingleOrDefault(t => Names.Equals(t.Name, c.Parent))
                        ?? throw AtlasProblem.NotFound("Parent specialist");
                    topic = topic with { ParentId = parent?.Id, ParentRevision = parent == null ? null : revisions[parent.Id] };
                }
                if (c.RenameTo != null && topics.Values.Any(t => t.Id != topic.Id && Names.Equals(t.Name, Label(c.RenameTo))))
                    throw AtlasProblem.Conflict("Specialist already exists.");
                var item = new KnowledgeRecord("", name, c.Kind, LibraryText.Required(c.Text, 32000), Optional(c.Basis),
                    Optional(c.Limitations), Terms(c.Sources, 128, 512), c.Supersedes, now, true, author, git.Revision);
                var record = Put(item);
                topic = topic with {
                    Name = c.RenameTo == null ? topic.Name : Label(c.RenameTo),
                    Description = c.Description == null ? topic.Description : Optional(c.Description) ?? "",
                    Aliases = c.Aliases == null ? topic.Aliases : Terms(c.Aliases, 20, 100),
                    Paths = c.Paths == null ? topic.Paths : Terms(c.Paths, 32, 300),
                    Records = topic.Records.Append(record).Distinct().ToArray()
                };
                topics[topic.Id] = topic;
                revisions[topic.Id] = Put(topic);
            }
            ValidateTree(topics);
            var summary = Optional(request.Summary) ?? $"Updated {changes[0].Specialist}";
            return new(Put(new Snapshot(project, head == Empty ? [] : [head], now, author, summary, SafeGit(git), revisions)), false);
        });
    }

    private CheckpointResult Publish(string branch, string author, string expected, string retryKey, object input,
        Func<Refs,string,CheckpointResult> build)
    {
        using var lease = Lease();
        var state = Load();
        var head = state.Branches.GetValueOrDefault(branch) ?? throw AtlasProblem.NotFound("Branch");
        var key = LibraryText.Hash(LibraryText.Encode(new { branch, author, key = LibraryText.Required(retryKey, 160) }));
        var fingerprint = LibraryText.Hash(LibraryText.Encode(input));
        if (state.Receipts.TryGetValue(key, out var prior))
            return prior.Fingerprint == fingerprint ? prior.Result : throw AtlasProblem.Conflict("Retry key already used with different content.");
        if (head != expected)
        {
            var changed = expected != null && (expected == Empty || Walk(head).Any(c => c.Id == expected))
                ? string.Join(", ", Diff(expected, head).Take(4)) : "unknown base";
            throw AtlasProblem.Conflict($"Stale checkpoint. Current head {head}. Changes: {LibraryText.Clip(changed, 500)}. Inspect atlas_history before retrying.");
        }
        var result = build(state, head);
        if (result.Conflicts is { Length: > 0 }) return result;
        state.Branches[branch] = result.Head;
        state.Receipts[key] = new(fingerprint, result);
        Save(state);
        return result;
    }
}
