using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Atlas.Api.Providers;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record ProjectSpecialist(string Id, string Name, string Kind, string[] Aliases,
    bool Hidden, bool Named, int SessionCount, string[] TurnIds, string Version);
public sealed record ProjectTreeView(ProjectSpecialist[] Specialists, string Semantic);
public sealed record EditSpecialist(string? Id, string Name, string[] Aliases, bool Hidden, string[] TurnIds, string? Version = null);
public sealed record TurnRelation(string? Supersedes = null, string? Contradicts = null);

/// <summary>Project-local links only. Neither discovery nor editing publishes transcripts to the shared library.</summary>
internal sealed class ProjectTree
{
    private sealed record Override(string Name, string Kind, string[] Aliases, bool Hidden, string[] Include, string[] Exclude);
    private sealed record Curation(Dictionary<string, Override> Groups, Dictionary<string, TurnRelation> Links);
    private sealed record Seed(string Kind, string Label, HashSet<string> Ids);
    private readonly string path;
    private Curation edits;
    private readonly Dictionary<string, ProjectTurn> available = [];
    private readonly Dictionary<string, Seed> seeds = [];
    private readonly Dictionary<string, string[]> memberships = [];
    private ProjectTreeView? view;

    public ProjectTree(string directory)
    {
        path = Path.Combine(directory, "organization", "links.json");
        edits = File.Exists(path) ? JsonSerializer.Deserialize<Curation>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Invalid project links.") : new([], []);
    }

    private void Commit(Curation next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ProviderSettings.WritePrivate(path, JsonSerializer.Serialize(next));
        edits = next;
        view = null;
    }

    private static string Key(string kind, string label) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(kind + ":" + label)))[..32];

    // Use only explicit user topics and attributed edits. Repetition inside one session is insufficient.
    private static IEnumerable<(string Kind, string Label)> Topics(ProjectTurn turn)
    {
        foreach (var path in turn.Paths ?? [])
        {
            var parts = path.Split('/');
            var label = parts.Length > 1 ? string.Join('/', parts[..^1]) : path;
            if (label.Length <= 80 && label.ToLowerInvariant() is not ("src" or "lib" or "app" or "tests" or "source"))
                yield return ("path", label);
        }
        var words = ProjectRecall.Terms(turn.Prompt!).Where(x => x.Length <= 36 && x.Any(char.IsLetter)).Take(20).ToArray();
        for (int i = 0; i < words.Length; i++)
        {
            var word = words[i];
            if (i + 1 < words.Length)
                yield return ("topic", word + " " + words[i + 1]);
            if (ProjectRecall.Distinctive(word))
                yield return ("topic", word);
        }
    }

    public void Index(ProjectTurn turn)
    {
        if (turn.Status != "completed" || turn.Conflict)
        {
            if (!available.Remove(turn.Id)) return;
            foreach (var key in memberships[turn.Id])
                if (seeds[key].Ids.Remove(turn.Id) && seeds[key].Ids.Count == 0) seeds.Remove(key);
            memberships.Remove(turn.Id);
            view = null;
            return;
        }
        if (!available.TryAdd(turn.Id, turn)) return;
        var keys = new List<string>();
        foreach (var (kind, label) in Topics(turn).Distinct())
        {
            var key = Key(kind, label);
            if (!seeds.TryGetValue(key, out var seed)) seeds[key] = seed = new(kind, label, []);
            seed.Ids.Add(turn.Id);
            keys.Add(key);
        }
        memberships.Add(turn.Id, keys.ToArray());
        view = null;
    }

    public ProjectTreeView View()
    {
        if (view != null) return view;
        List<ProjectSpecialist> result = [];
        var signatures = new HashSet<string>();
        foreach (var key in seeds.Where(x => x.Value.Ids.Count >= 2).Select(x => x.Key).Union(edits.Groups.Keys))
        {
            var seed = seeds.GetValueOrDefault(key);
            var edit = edits.Groups.GetValueOrDefault(key);
            if (edit == null && seed!.Ids.Count < 2) continue;
            var ids = (seed?.Ids ?? []).Union(edit?.Include ?? []).Except(edit?.Exclude ?? []).Where(available.ContainsKey)
                .OrderByDescending(id => available[id].Created).ThenBy(id => id, StringComparer.Ordinal).ToArray();
            var sessions = ids.Select(id => available[id].SessionId).Distinct().Count();
            if (ids.Length == 0 || (edit == null && sessions < 2)) continue;
            // A lone general word needs more independent support than a phrase, identifier or path.
            if (edit == null && sessions < 3 && seed!.Kind == "topic"
                && !seed.Label.Contains(' ') && !seed.Label.Any(char.IsDigit)) continue;
            var kind = edit?.Kind ?? seed!.Kind;
            var name = edit?.Name ?? (kind == "path" ? seed!.Label : char.ToUpperInvariant(seed!.Label[0]) + seed.Label[1..]);
            var version = Key(key, JsonSerializer.Serialize(edit) + string.Join(',', ids));
            result.Add(new(key, name, kind, edit?.Aliases ?? [], edit?.Hidden ?? false, edit != null, sessions, ids, version));
        }
        // Collapse redundant adjacent phrases describing exactly the same set of turns.
        var groups = result.OrderByDescending(s => s.Named).ThenByDescending(s => s.SessionCount)
            .ThenByDescending(s => s.Name.Length).ThenBy(s => s.Name, StringComparer.Ordinal)
            .Where(s => s.Kind != "topic" || signatures.Add(string.Join(',', s.TurnIds)) || s.Named).ToArray();
        return view = new(groups, "Exact terms, paths and aliases");
    }

    private static string Label(string value)
    {
        var label = SpecialistStore.Check(value, 80, "Name or alias");
        if (label.Any(char.IsControl)) throw AtlasProblem.Invalid("Use one line for a name or alias.");
        return label;
    }

    public ProjectTreeView Edit(EditSpecialist edit)
    {
        if (edit.Aliases is null || edit.Aliases.Length > 12 || edit.TurnIds is not { Length: >= 1 and <= 4096 } ||
            edit.TurnIds.Any(id => id == null || !available.ContainsKey(id)))
            throw AtlasProblem.Invalid("Select completed source turns in this project and up to twelve aliases.");
        var current = edit.Id == null ? null : View().Specialists.SingleOrDefault(x => x.Id == edit.Id)
            ?? throw AtlasProblem.NotFound("Project specialist");
        if (current != null && current.Version != edit.Version)
            throw AtlasProblem.Conflict("This specialist changed. Refresh the timeline and reopen it before saving.");
        var key = current?.Id ?? Guid.NewGuid().ToString("N");
        var inferred = seeds.GetValueOrDefault(key)?.Ids ?? [];
        var aliases = edit.Aliases.Select(Label).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        // Store deltas, not a frozen membership. New matching sessions still join a curated topic.
        var groups = new Dictionary<string, Override>(edits.Groups)
        {
            [key] = new(Label(edit.Name), current?.Kind ?? "custom", aliases, edit.Hidden,
                edit.TurnIds.Except(inferred).ToArray(), inferred.Except(edit.TurnIds).ToArray())
        };
        Commit(edits with { Groups = groups });
        return View();
    }

    // Missing or quarantined evidence is filtered from View(). Include it in
    // migration diagnostics without exposing titles, text or private identifiers.
    internal int UnavailableReferences() => edits.Groups.Values.SelectMany(group => group.Include)
        .Concat(edits.Links.Keys)
        .Concat(edits.Links.Values.Select(link => link.Supersedes ?? link.Contradicts!))
        .Distinct().Count(id => id != null && !available.ContainsKey(id));

    public ProjectTurn Describe(ProjectTurn turn) => edits.Links.TryGetValue(turn.Id, out var link)
        ? turn with { Supersedes = link.Supersedes, Contradicts = link.Contradicts } : turn;

    public ProjectTurn Relate(string id, TurnRelation link)
    {
        if (!available.TryGetValue(id, out var turn)) throw AtlasProblem.NotFound("Completed source");
        if (link.Supersedes != null && link.Contradicts != null)
            throw AtlasProblem.Invalid("Choose one relationship.");
        var links = new Dictionary<string, TurnRelation>(edits.Links);
        if ((link.Supersedes ?? link.Contradicts) is { } target)
        {
            if (!available.TryGetValue(target, out var older) || older.Created >= turn.Created)
                throw AtlasProblem.Invalid("Choose an earlier completed turn in this project.");
            if (link.Supersedes != null && links.Any(x => x.Key != id && x.Value.Supersedes == target && available.ContainsKey(x.Key)))
                throw AtlasProblem.Invalid("Link to the current correction or mark a conflict.");
            links[id] = link;
        }
        else links.Remove(id);
        Commit(edits with { Links = links });
        return Describe(turn);
    }

    public Dictionary<string, string> Replacements() => edits.Links
        .Where(x => x.Value.Supersedes != null && available.ContainsKey(x.Key))
        .ToDictionary(x => x.Value.Supersedes!, x => x.Key);

    public HashSet<string> Conflicts(Dictionary<string, string> replacements) =>
        ConflictLinks(replacements).Select(link => link.From).ToHashSet();

    public IEnumerable<(string From, string To)> ConflictLinks(Dictionary<string, string> replacements) => edits.Links
        .Where(x => x.Value.Contradicts != null && available.ContainsKey(x.Key) && available.ContainsKey(x.Value.Contradicts)
            && !replacements.ContainsKey(x.Key) && !replacements.ContainsKey(x.Value.Contradicts))
        .SelectMany(x => new[] { (x.Key, x.Value.Contradicts!), (x.Value.Contradicts!, x.Key) });
}
