using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Atlas.Api.Providers;
using Atlas.Api.Research;

namespace Atlas.Api.Specialists;

public sealed record KnowledgeItem(string Kind, string Text, string Provenance, string Constraints, EvidenceSource[] Sources,
    Claim[]? Findings = null, RecordMetadata? Record = null);
public sealed record KnowledgeArtifact(string SpecialistId, KnowledgeItem Item, string Origin, string Actor, DateTime CreatedAt);
public sealed record SpecialistRevision(string SpecialistId, string Name, string Description, string Instructions,
    string? Previous, string[] Parents, string[] Artifacts, int Revision, DateTime CreatedAt, string[]? Basis = null);
public sealed record SnapshotView(string SnapshotId, SpecialistRevision Snapshot);
public sealed record SpecialistHead(string SpecialistId, string Name, string Description, string SnapshotId, int Revision, CatalogEntry? Catalog = null);
public sealed record Publication(string SnapshotId, string SpecialistId, int Revision);
public sealed record PublicationReceipt(string Fingerprint, Publication Result, Publication[]? Changes = null, ChangeSummary? Knowledge = null);
public sealed record SpecialistManifest(Dictionary<string, string> Heads, Dictionary<string, PublicationReceipt> Receipts)
{
    public Dictionary<string, CatalogEntry> Catalog { get; init; } = [];
    public LearningPolicy Policy { get; init; } = new();
}
public sealed record SpecialistRun(string Id, string Actor, string Fingerprint, string SessionId,
    DateTime CreatedAt, string Status, Plan Plan, string? Answer = null,
    Publication? Publication = null, string? Error = null, ResearchUsage? Usage = null, Publication[]? Changes = null,
    ContextDiagnostics? Context = null, ChangeSummary? Knowledge = null, bool OfferResearch = false);

/// <summary>Single local owner, append-only content-addressed objects and atomic manifest publication.
/// No execution receives a filesystem capability. The lease prevents concurrent API hosts sharing a library.</summary>
public sealed partial class SpecialistStore : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly Regex Secret = new(@"(?i)(atlas_agent_[a-z0-9_-]{20,}|sk-(?:proj-)?[a-z0-9_-]{20,}|gh[pousr]_[a-z0-9]{20,}|Bearer\s+[a-z0-9_.-]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----)", RegexOptions.Compiled);
    private static readonly HashSet<string> Kinds = new(["fact", "failure", "finding", "benchmark", "observation", "rejectedApproach", "hypothesis", "decision", "correction", "procedure", "limitation", "source", "interpretation", "recommendation", "risk"], StringComparer.Ordinal);
    private readonly object gate = new();
    internal object Sync => gate;
    private readonly string root;
    private readonly FileStream lease;

    public SpecialistStore(string directory)
    {
        root = Path.GetFullPath(directory);
        foreach (var path in new[] { root, Dir("snapshots"), Dir("artifacts"), Dir("runs") })
        {
            Directory.CreateDirectory(path);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        try { lease = new FileStream(Path.Combine(root, "library.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { throw AtlasProblem.Conflict("The specialist library is already open by another process. Close it before sharing the data directory."); }
        try
        {
            // Uncertain work is never automatically replayed, even if no answer was persisted.
            foreach (var path in Directory.EnumerateFiles(Dir("runs"), "*.json"))
            {
                var run = Load<SpecialistRun>(path);
                if (run.Status is "running" or "queued") Write(path, RecoverPublication(run) ??
                    run with { Status = "interrupted", Error = "The previous process ended. Inspect usage before authorizing new work." });
            }
        }
        catch { lease.Dispose(); throw; }
    }

    private string Dir(string name) => Path.Combine(root, name);
    private string ManifestPath => Path.Combine(root, "manifest.json");
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private static string Serialize<T>(T item) => JsonSerializer.Serialize(item, Json);
    private static T Load<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("Invalid specialist library object.");
    private static void Write<T>(string path, T item) => ProviderSettings.WritePrivate(path, Serialize(item));
    private static string Id(string value)
    {
        if (value is null || value.Length != 64 || value.Any(c => !char.IsAsciiHexDigitLower(c))) throw AtlasProblem.Invalid("Use an Atlas snapshot, artifact, or execution identifier.");
        return value;
    }
    private string ObjectPath(string kind, string id) => Path.Combine(Dir(kind), Id(id) + ".json");
    private string Put<T>(string kind, T item)
    {
        var body = Serialize(item); var id = Hash(body); var path = ObjectPath(kind, id);
        if (File.Exists(path))
        {
            if (Hash(File.ReadAllText(path)) != id) throw new InvalidDataException("Specialist object integrity failure.");
        }
        else ProviderSettings.WritePrivate(path, body);
        return id;
    }
    private T Get<T>(string kind, string id)
    {
        var path = ObjectPath(kind, id);
        if (!File.Exists(path)) throw AtlasProblem.NotFound("Specialist " + kind + " object");
        var body = File.ReadAllText(path);
        if (Hash(body) != id) throw new InvalidDataException("Specialist object integrity failure.");
        return JsonSerializer.Deserialize<T>(body, Json) ?? throw new InvalidDataException("Invalid specialist object.");
    }
    private SpecialistManifest Manifest() => File.Exists(ManifestPath) ? Load<SpecialistManifest>(ManifestPath) : new([], []);
    internal static string Check(string? text, int maximum, string label, bool required = true)
    {
        text = text?.Trim() ?? "";
        if ((required && text.Length == 0) || text.Length > maximum) throw AtlasProblem.Invalid(label + " must fit within " + maximum + " characters.");
        LibraryText.Check(text);
        if (Secret.IsMatch(text) || Regex.IsMatch(text, @"(?i)[?&](?:access_token|api_key|token|client_secret)=[^&#\s]+")) throw AtlasProblem.Invalid("Remove credential-like material before storing specialist knowledge or conversations.");
        return text;
    }
    internal static string RunId(string actor, string key) => Hash(Serialize(new[] { actor, Check(key, 128, "Idempotency key") }));
    // A null filter means the local owner or explicit access to all specialists.
    internal static bool Visible(string id, string[]? scope) => scope is null || scope.Contains(id);

    public SnapshotView Snapshot(string id, string[]? scope = null)
    {
        lock (gate)
        {
            var s = Get<SpecialistRevision>("snapshots", id);
            if (!Visible(s.SpecialistId, scope)) throw AtlasProblem.NotFound("Snapshot");
            return new(id, s);
        }
    }

    public KnowledgeArtifact Artifact(string id, string[]? scope = null)
    {
        lock (gate)
        {
            var a = Get<KnowledgeArtifact>("artifacts", id);
            if (!Visible(a.SpecialistId, scope)) throw AtlasProblem.NotFound("Artifact");
            return a;
        }
    }

    internal KnowledgeArtifact? FindArtifact(string id, string[]? scope)
    {
        lock (gate) return File.Exists(ObjectPath("artifacts", id)) ? Artifact(id, scope) : null;
    }

    private IEnumerable<SpecialistHead> Catalog(SpecialistManifest manifest, string[]? scope = null)
    {
        foreach (var (key, id) in manifest.Heads)
        {
            if (!Visible(key, scope)) continue;
            var head = Get<SpecialistRevision>("snapshots", id);
            var entry = manifest.Catalog.GetValueOrDefault(key) ?? new(head.Name);
            yield return new(key, entry.Name, head.Description, id, head.Revision, entry);
        }
    }

    public SpecialistHead[] List(string[]? scope = null, bool archived = false)
    {
        lock (gate) return Catalog(Manifest(), scope).Where(h => archived || !h.Catalog!.Archived)
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal IEnumerable<SnapshotView> Lineage(string head, string[]? scope = null)
    {
        HashSet<string> seen = [];
        for (string? id = head; id is not null;)
        {
            if (!seen.Add(id)) throw new InvalidDataException("Cyclic specialist history.");
            var view = Snapshot(id, scope);
            yield return view;
            id = view.Snapshot.Previous;
        }
    }

    internal SpecialistRun? FindRun(string id)
    {
        var path = ObjectPath("runs", id);
        return File.Exists(path) ? Load<SpecialistRun>(path) : null;
    }

    internal void SaveRun(SpecialistRun run) => Write(ObjectPath("runs", run.Id), run);

    // The manifest can be durable before the session checkpoint. Recover without rerunning a provider.
    internal SpecialistRun? RecoverPublication(SpecialistRun run)
    {
        if (run.Plan.Mode is not ("learn" or "remember")) return null;
        var receiptId = RunId(run.Actor, "learn:" + run.Id);
        if (!Manifest().Receipts.TryGetValue(receiptId, out var receipt) || receipt.Fingerprint != run.Fingerprint) return null;
        var revision = Snapshot(receipt.Result.SnapshotId, run.Plan.Readable);
        var item = Artifact(revision.Snapshot.Artifacts[0], run.Plan.Readable);
        return run with { Status = "completed", Publication = receipt.Result, Changes = receipt.Changes, Knowledge = receipt.Knowledge, Answer = item.Item.Text, Error = null };
    }

    internal IEnumerable<SpecialistRun> Runs() => Directory.EnumerateFiles(Dir("runs"), "*.json").Select(Load<SpecialistRun>);
    public void Dispose() => lease.Dispose();
}
