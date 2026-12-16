using System.Text.RegularExpressions;
using Atlas.Api.Research;
using static Atlas.Api.Specialists.LibraryText;

namespace Atlas.Api.Specialists;

internal static class ExpertiseRouter
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
    private static readonly Regex Intent = new(
        @"^(?:please[, ]+)?(?:(?:could|can|would) you (?:please )?|i (?:want|need) (?:you )?to |let['’]s )?(research|investigate|look into|do (?:some )?research on|dig (?:deeper )?into|explore in depth|remember|record|save)(?:\s*:\s*|\s+)(.+)$", Options | RegexOptions.Singleline);
    private static readonly Regex Reference = new(@"\b(this|that|these|those|them|it|each|above|previous|earlier|aforementioned|the latter|the former|the above|said methods)\b", Options);
    private static readonly Regex UnsafeLabel = new(
        @"[\r\n?:/\\!;]|^(?:and|find|make|we|please|research|investigate|discuss|remember|save|look|build|write|implement|fix|do|how|when|why|which|what|my|i|you|all|more|the following|previously|let|explore|compare|evaluate|try|create)\b|^(?:methods?|techniques?|approach(es)?|options?|results?|ideas?|alternatives?|further|deeper)$", Options);
    private static readonly HashSet<string> Stop = new(("the our and for with this that these those what how can was from about you did have previously learn research explain compare use using please implement help investigate more deeply remember tell are why task code tests test change new each method approaches look into could would should build want application scope report implementation results fixture example synthetic simulated").Split(' '));

    public static bool IsName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 160 &&
        !Reference.IsMatch(name) && !UnsafeLabel.IsMatch(name) && name.Any(char.IsLetter);
    public static string Name(string? name) => IsName(name?.Trim()) ? Required(name, 160)
        : throw AtlasProblem.Invalid("Choose an enduring subject, without commands or unresolved references.");

    public static string[] Terms(string text)
    {
        return Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{N}]+")
            .Select(m => m.Value).Where(t => t.Length > 1 && !Stop.Contains(t)).Distinct().Take(128).ToArray();
    }

    public static bool Equivalent(string x, string y)
    {
        // Stop words are for discovery only. Removing them here can conflate unrelated identities.
        static string Normalize(string value) => Regex.Replace(value.Trim(), @"\s+", " ");
        return string.Equals(Normalize(x), Normalize(y), StringComparison.OrdinalIgnoreCase);
    }

    public static (string Mode, string Topic) Parse(string text, string mode, bool pinned)
    {
        var match = Intent.Match(text);
        var topic = (match.Success ? match.Groups[2].Value : text).Trim().TrimEnd('.', '?');
        if (mode != "auto") return (mode, topic);
        var report = match.Groups[1].Value.ToLowerInvariant() is "remember" or "record" or "save";
        if (pinned || !match.Success || (text.Contains('?') && (report || !Regex.IsMatch(text, @"^(can|could|would) you ", Options))) ||
            Regex.IsMatch(text, @"^research\s+(suggests|shows|indicates|is|has|was|on|papers?|results?|findings|that)\b|\b(don['’]t|do not|without|never|if|unless|maybe|might)\b", Options))
            return ("ask", topic);
        return (report ? "remember" : "learn", topic);
    }

    public static bool RefersBack(string topic) => Reference.IsMatch(topic) ||
        Regex.IsMatch(topic, @"\b(further|more deeply|deeper|the approaches|the methods|the options)\b", Options);

}

public sealed partial class SpecialistLibrary
{
    // Content addresses make the derived index disposable. Authorization precedes lookup, including cache hits.
    private readonly Dictionary<string, HashSet<string>> index = [];
    private string[] Discover(string task, string[]? scope)
    {
        var terms = ExpertiseRouter.Terms(task);
        if (terms.Length == 0) return [];
        int Rank(SpecialistHead head)
        {
            if (!index.TryGetValue(head.SnapshotId, out var words))
            {
                words = [];
                foreach (var view in store.Lineage(head.SnapshotId, scope).Take(64))
                foreach (var id in view.Snapshot.Artifacts)
                {
                    var item = store.Artifact(id, scope).Item;
                    words.UnionWith(ExpertiseRouter.Terms($"{item.Text} {item.Record?.Code?.Repository} {item.Record?.Code?.Path}"));
                }
                if (index.Count >= 1024) index.Clear();
                index.Add(head.SnapshotId, words);
            }
            return 5 * ExpertiseRouter.Terms(head.Name).Count(terms.Contains) + terms.Count(words.Contains);
        }
        return store.List(scope).Select(h => (Head: h, Score: Rank(h)))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score)
            .ThenBy(x => x.Head.SpecialistId, StringComparer.Ordinal).Take(4).Select(x => x.Head.SnapshotId).ToArray();
    }

    private Plan Prepare(TurnRequest request, Execution? prior, EngineInfo info, string[]? scope, string? destination)
    {
        var text = Required(request.Text, 8000);
        if (request.Depth != 0 || request.Seconds is < 1 or > 300)
            throw AtlasProblem.Invalid("Authorize one direct call lasting 1–300 seconds. Recursive execution is disabled.");
        if (prior is not null && (request.Pins is { Length: > 0 }))
            throw AtlasProblem.Conflict("Start another chat to change pins.");
        var pins = prior?.Plan.Pins ?? ResolvePins(request.Pins, scope);
        var (mode, topic) = ExpertiseRouter.Parse(text, request.Mode, pins.Length > 0);
        if (mode == "remember" && request.Mode == "auto" && Regex.IsMatch(topic,
            @"^(this|that|it|these|those)( (results|findings|methods|ideas|approaches))?$", RegexOptions.IgnoreCase))
            mode = "ask";
        var reference = ExpertiseRouter.RefersBack(topic);
        var task = text;
        if (reference && prior is not null && pins.Length == 0)
        {
            var recent = Recent(prior.SessionId, 4000);
            // Retain derived retrieval terms on the receipt. Only the execution reads the complete original pairs.
            var keywords = recent.Chunk(2).Reverse().SelectMany(pair =>
                ExpertiseRouter.Terms(string.Join(" ", pair.Select(t => t.Content)))).Distinct().Take(96).ToArray();
            if (keywords.Length > 0) task += "\nDiscussion terms: " + string.Join(' ', keywords);
        }
        if (mode == "learn" && reference && task == text && request.Specialist is null && pins.Length == 0 && destination is null)
        {
            if (request.Mode != "auto") throw AtlasProblem.Invalid("Supply the subject of the investigation.");
            mode = "ask";
        }
        if (mode is not ("ask" or "learn" or "remember")) throw AtlasProblem.Invalid("Choose ask, learn or remember.");
        if (mode != "remember" && (request.Lessons is not null || request.Code is not null))
            throw AtlasProblem.Invalid("Only reports accept work evidence.");
        if (mode != "ask") store.RequireLearning();
        var basis = pins.Length > 0 ? pins : Discover(task, scope);
        var parent = request.Parent is null ? null : Resolve(request.Parent, scope).Id;
        string? target = null, targetId = null;
        var decision = basis.Length switch { 0 => "No relevant expertise", 1 => "Reuse", _ => "Compose" };
        if (mode != "ask")
        {
            ValidateReport(request);
            var heads = store.List(scope);
            var chosen = request.Specialist is null ? null : ExpertiseRouter.Name(request.Specialist);
            var anchor = pins.FirstOrDefault() ?? (reference && mode == "remember" ? prior?.Result?.Published?.Id : null);
            if (reference && mode == "learn" && pins.Length == 0 && prior?.Result?.Published is { } recent)
                basis = [.. basis.Prepend(recent.Id).Distinct().Take(4)];
            var anchorId = anchor is null ? null : store.Snapshot(anchor, scope).Snapshot.SpecialistId;
            var preferred = destination ?? (chosen is null ? anchorId : null);
            SpecialistHead? existing = null;
            if (preferred is not null)
            {
                existing = heads.SingleOrDefault(h => h.SpecialistId == preferred)
                    ?? throw AtlasProblem.Conflict("Restore the archived specialist before extending it.");
                if (chosen is not null && !ExpertiseRouter.Equivalent(existing.Name, chosen))
                    throw AtlasProblem.Invalid("This connection can contribute only to its selected specialist.");
            }
            else if (chosen is not null)
                existing = heads.FirstOrDefault(h => ExpertiseRouter.Equivalent(h.Name, chosen));
            else if (parent is null && mode == "remember")
            {
                // A strong name match is enough to reuse a specialist. A weak keyword hit is only a candidate.
                var terms = ExpertiseRouter.Terms(topic);
                var matches = heads.Where(h =>
                {
                    var name = ExpertiseRouter.Terms(h.Name);
                    return name.Length > 0 && name.All(terms.Contains);
                }).ToArray();
                if (matches.Length == 1) existing = matches[0];
            }
            target = existing?.Name ?? chosen;
            targetId = existing?.SpecialistId;
            if (existing is not null)
            {
                if (parent is not null && !Resolve(existing.SnapshotId, scope).Revision.Parents.SequenceEqual([parent]))
                    throw AtlasProblem.Conflict("Choose a new subject to specialize.");
                if (pins.Length == 0) basis = [.. basis.Prepend(existing.SnapshotId).Distinct().Take(4)];
                decision = "Extend";
            }
            else decision = parent is null ? "Knowledge gap" : "Specialize";
            if (parent is not null) basis = [.. basis.Prepend(parent).Distinct().Take(4)];
        }
        if (mode != "remember") { Check(info.Mode); Check(info.Model); }
        return new(text, mode, pins, basis, target, parent,
            request.Provenance is null ? null : Required(request.Provenance, 500),
            request.Limitations is null ? null : Required(request.Limitations, 1000),
            mode == "remember" ? "local" : info.Mode, mode == "remember" ? "none" : info.Model, request.Seconds,
            task, decision, targetId, request.Lessons, request.Code, request.Specialist is not null || destination is not null, scope);
    }
}
