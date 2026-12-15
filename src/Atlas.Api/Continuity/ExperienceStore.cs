using System.Text.Json;
using Atlas.Api.Providers;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record RecallReceipt(string[] Ids, int Omitted, int Tokens, string Reason, DateTime? FetchedAt = null);
public sealed record ProjectTurn(string Id, string SessionId, string TurnId, DateTime Created, string? Prompt,
    string? Answer, string Status, string? Branch, string? Revision, bool? Dirty, RecallReceipt? Recall,
    bool Conflict = false);

/// <summary>Simple per-checkout journal. The registry serializes mutations. Indexes are rebuilt from atomic turn files.</summary>
internal sealed class ExperienceStore
{
    private sealed record Entry(ProjectTurn Turn, bool Stopped, string? Receipt);
    private readonly ProjectRecall index = new();
    private readonly string directory;
    private readonly Dictionary<(string Session, string Turn), Entry> events = [];
    private readonly Dictionary<string, Entry> receipts = [];
    private readonly Dictionary<string, ProjectTurn> turns = [];

    public ExperienceStore(string directory)
    {
        this.directory = directory;
        Directory.CreateDirectory(directory);
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid project turn.");
            if (!Guid.TryParseExact(entry.Turn.Id, "N", out _) || Path.GetFileNameWithoutExtension(path) != entry.Turn.Id)
                throw new InvalidDataException("Invalid project turn ID.");
            Index(entry);
        }
    }

    private void Index(Entry entry)
    {
        var turn = entry.Turn;
        index.Index(turn);
        turns[turn.Id] = turn;
        events[(turn.SessionId, turn.TurnId)] = entry;
        if (entry.Receipt is { } receipt) receipts[receipt] = entry;
    }

    private void Save(Entry entry)
    {
        ProviderSettings.WritePrivate(Path.Combine(directory, entry.Turn.Id + ".json"), JsonSerializer.Serialize(entry));
        Index(entry);
    }

    public ProjectTurn[] Timeline() => turns.Values.OrderByDescending(t => t.Created).Take(100).ToArray();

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
                        : index.Select(session, prompt);
                    if (match?.Ids.Length > 0) receipt = Guid.NewGuid().ToString("N");
                    turn = turn with { Prompt = prompt, Recall = match };
                }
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
        var package = ProjectRecall.Package(sources.Select(t => t!).ToArray(), entry.Turn.Prompt!);
        if (recall.FetchedAt is null)
            Save(entry with { Turn = entry.Turn with { Recall = recall with { FetchedAt = DateTime.UtcNow } } });
        return package;
    }
}
