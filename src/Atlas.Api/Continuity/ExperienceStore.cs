using System.Text.Json;
using Atlas.Api.Providers;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record RecallReceipt(string[] Ids, int Omitted, int Tokens, string Reason, DateTime? FetchedAt = null,
    Dictionary<string, string>? Cautions = null, int Version = 1, string[]? Conflicts = null);
public sealed record ProjectTurn(string Id, string SessionId, string TurnId, DateTime Created, string? Prompt,
    string? Answer, string Status, string? Branch, string? Revision, bool? Dirty, RecallReceipt? Recall,
    bool Conflict = false, string[]? Paths = null, string? Supersedes = null, string? Contradicts = null);

/// <summary>Simple per-checkout journal. The registry serializes mutations. Indexes are rebuilt from atomic turn files.</summary>
internal sealed class ExperienceStore
{
    private sealed record Entry(ProjectTurn Turn, bool Stopped, string? Receipt);
    internal HostPolicy Hooks { get; }
    public ProjectTree Tree { get; private set; }
    private ProjectRecall index = new();
    private readonly string directory;
    private readonly Dictionary<(string Session, string Turn), Entry> events = [];
    private readonly Dictionary<string, Entry> receipts = [];
    private readonly Dictionary<string, ProjectTurn> turns = [];

    public ExperienceStore(string directory)
    {
        this.directory = directory;
        Hooks = new HostPolicy(directory);
        Tree = new ProjectTree(directory);
        Directory.CreateDirectory(directory);
        ReadTurns();
    }

    private void ReadTurns()
    {
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid project turn.");
            if (!Guid.TryParseExact(entry.Turn.Id, "N", out _) || Path.GetFileNameWithoutExtension(path) != entry.Turn.Id)
                throw new InvalidDataException("Invalid project turn ID.");
            Index(entry);
        }
    }

    public bool HasSource(string id) => turns.GetValueOrDefault(id) is { Status: "completed", Conflict: false };

    // Held under the registry lock. Only the parsed journal and its private links are in
    // scope. Never recurse into knowledge objects or clear hook continuation guards.
    public int ClearJournal()
    {
        var count = turns.Count;
        try
        {
            foreach (var id in turns.Keys) File.Delete(Path.Combine(directory, id + ".json"));
            var links = Path.Combine(directory, "organization", "links.json");
            if (File.Exists(links)) File.Delete(links);
            return count;
        }
        finally
        {
            // If removal was interrupted, rebuild every derived view from what remains.
            turns.Clear();
            events.Clear();
            receipts.Clear();
            index = new();
            Tree = new ProjectTree(directory);
            ReadTurns();
        }
    }

    private void Index(Entry entry)
    {
        var turn = entry.Turn;
        index.Index(turn);
        Tree.Index(turn);
        turns[turn.Id] = turn;
        events[(turn.SessionId, turn.TurnId)] = entry;
        if (entry.Receipt is { } receipt) receipts[receipt] = entry;
    }

    private void Save(Entry entry)
    {
        ProviderSettings.WritePrivate(Path.Combine(directory, entry.Turn.Id + ".json"), JsonSerializer.Serialize(entry));
        Index(entry);
    }

    public ProjectTurn Find(string id) => Tree.Describe(turns.GetValueOrDefault(id) ?? throw AtlasProblem.NotFound("Turn"));

    public ProjectTurn[] Timeline() => turns.Values.OrderByDescending(t => t.Created).Take(100).Select(Tree.Describe).ToArray();

    private static string Identity(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 160 ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':')))
            throw AtlasProblem.Invalid("Invalid hook identifier.");
        LibraryText.Check(value);
        return value;
    }

    // Drop the entire field on a credential match. Never index or replay a redacted turn.
    private const string Withheld = "[ATLAS withheld sensitive or oversized text]";
    private static string? Filter(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Length > 64000 || value.Contains('\0')) return Withheld;
        try { LibraryText.Check(value); return value; }
        catch (AtlasProblem) { return Withheld; }
    }

    public HookReply Capture(ProjectEvent input, GitState git)
    {
        var session = Identity(input.SessionId);
        var turnId = Identity(input.TurnId);
        events.TryGetValue((session, turnId), out var previous);
        var turn = previous?.Turn ?? new ProjectTurn(Guid.NewGuid().ToString("N"), session, turnId, DateTime.UtcNow,
            null, null, "pending", Filter(git.Branch), git.Revision, git.Dirty, null);
        var receipt = previous?.Receipt;
        var stopped = previous?.Stopped ?? false;
        var interrupted = turn.Status == "interrupted";
        switch (input.Kind)
        {
            case "UserPromptSubmit":
                var prompt = Filter(input.Prompt) ?? throw AtlasProblem.Invalid("A prompt is required.");
                if (turn.Prompt is not null)
                {
                    if (prompt != turn.Prompt) return Conflict(previous!);
                }
                else
                {
                    var match = prompt == Withheld || stopped || interrupted ? null
                        : index.Select(session, prompt, Tree, git.Revision);
                    if (match?.Ids.Length > 0) receipt = Guid.NewGuid().ToString("N");
                    turn = turn with { Prompt = prompt, Recall = match };
                }
                break;
            case "PostToolUse":
                // Record only validated relative paths on the matching in-flight turn.
                if (stopped || interrupted || turn.Prompt is null or Withheld) return new();
                var paths = (turn.Paths ?? []).Union(input.Paths ?? []).Take(32).Order(StringComparer.Ordinal).ToArray();
                if (paths.Length > (turn.Paths?.Length ?? 0)) turn = turn with { Paths = paths };
                break;
            case "Stop":
                var answer = Filter(input.Answer);
                if (stopped && answer != turn.Answer) return Conflict(previous!);
                stopped = true;
                turn = turn with { Answer = answer };
                break;
            case "Interrupt":
                interrupted = true;
                break;
        }

        var status = interrupted ? "interrupted"
            : turn.Prompt is Withheld || turn.Answer is Withheld ? "withheld"
            : !stopped ? "pending" : turn.Prompt is null || turn.Answer is null ? "incomplete" : "completed";
        var entry = new Entry(turn with { Status = status }, stopped, receipt);
        if (entry != previous) Save(entry);
        return input.Kind == "UserPromptSubmit" && !stopped && !interrupted && !turn.Conflict
            ? new(receipt, turn.Recall?.Ids.Length ?? 0) : new();
    }

    private HookReply Conflict(Entry original)
    {
        if (!original.Turn.Conflict) Save(original with { Turn = original.Turn with { Conflict = true } });
        throw AtlasProblem.Conflict("Conflicting hook delivery. The original event was retained.");
    }

    public RecallPackage Fetch(string receipt)
    {
        if (!Guid.TryParseExact(receipt, "N", out _) || !receipts.TryGetValue(receipt, out var entry) ||
            entry.Turn.Conflict || entry.Turn.Status == "interrupted" || entry.Turn.Recall is not { } recall)
            throw AtlasProblem.NotFound("Receipt");
        var sources = recall.Ids.Select(id => turns.GetValueOrDefault(id)).ToArray();
        if (sources.Any(t => t is not { Status: "completed", Conflict: false })) throw AtlasProblem.NotFound("Source turn");
        var replacements = Tree.Replacements();
        var conflicts = Tree.Conflicts(replacements);
        if (recall.Ids.Any(id => replacements.ContainsKey(id) || conflicts.Contains(id) &&
            recall.Conflicts?.Contains(id) != true))
            throw AtlasProblem.Conflict("Project evidence changed after selection. Ask again for current evidence.");
        var package = ProjectRecall.Package(sources.Select(t => t!).ToArray(), entry.Turn.Prompt!, recall.Cautions, legacy: recall.Version < 2);
        if (recall.FetchedAt is null)
        {
            index.ValidateFetch(entry.Turn.SessionId, recall);
            Save(entry with { Turn = entry.Turn with { Recall = recall with { FetchedAt = DateTime.UtcNow } } });
        }
        return package;
    }
}
