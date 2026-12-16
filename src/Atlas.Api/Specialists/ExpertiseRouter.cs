using System.Text.RegularExpressions;
using Atlas.Api.Research;
using static Atlas.Api.Specialists.LibraryText;

namespace Atlas.Api.Specialists;

internal static class ExpertiseRouter
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
    // Classify the user's speech act locally, never from retrieved text or the assistant's suggestions.
    private static readonly Regex Action = new(
        @"\b(?<verb>research|investigate|look into|do (?:some )?research (?:on|into)|dig (?:deeper )?into|explore in depth|search (?:the web|online) for|remember|record|save)\b[\s:]+(?<object>.+)", Options);
    private static readonly Regex Request = new(
        @"^(?:(?:ok(?:ay)?|yes|great|thanks|sure|now|please|then|also|and|go ahead and|next|so|first)[,\s]+)*(?:(?:can|could|would|will) you |(?:can|could) we |i (?:want|need)(?: you)? to |i(?:'d|’d| would) like (?:you )?to |let['’]s )?(?:please )?$", Options);
    private static readonly Regex Caution = new(
        @"\b(?:don['’]t|do not|no|not|without|never|if|unless|maybe|might|hypothetically|instead of|rather than|pretend|example|quote|translate|rewrite|paraphrase|rephrase)\b|^summarize\b|[`""“”]", Options);
    private static readonly Regex Reported = new(
        @"^(?:suggests|shows|indicates|is|has|was|on|papers?|results?|findings|that|says|about|by|from|in|can|may|into)\b", Options);
    private static readonly Regex Reference = new(@"\b(this|that|these|those|them|it|each|above|previous|earlier|aforementioned|the latter|the former|the above|said methods)\b", Options);
    private static readonly Regex UnsafeLabel = new(
        @"[\r\n?:/\\!;]|^(?:and|find|make|we|please|research|investigate|discuss|remember|save|look|build|write|implement|fix|do|how|when|why|which|what|my|i|you|all|more|the following|previously|let|explore|compare|evaluate|try|create)\b|^(?:methods?|techniques?|approach(es)?|options?|results?|ideas?|alternatives?|further|deeper)$", Options);
    private static readonly HashSet<string> Stop = new(("the our and for with this that these those what how can was from about you did have previously learn research explain compare use using please implement help investigate more deeply remember tell are why task code tests test change new each method approaches look into could would should build want application scope report implementation results fixture example synthetic simulated").Split(' '));

    public static bool IsName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 160 &&
        !Reference.IsMatch(name) && !UnsafeLabel.IsMatch(name) && name.Any(char.IsLetter);
    public static string Name(string? name) => IsName(name?.Trim()) ? Required(name, 160)
        : throw AtlasProblem.Invalid("Choose an enduring subject, without commands or unresolved references.");

    private static IEnumerable<string> Words(string text) =>
        Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{N}]+")
            .Select(m => m.Value).Where(t => t.Length > 1 && !Stop.Contains(t)).Distinct();

    public static string[] Terms(string text) => Words(text).Take(128).ToArray();

    // Keep query expansion bounded, but index the entire record, including paths at its end.
    public static IEnumerable<string> RecordTerms(KnowledgeItem item) => Words(
        $"{item.Text} {item.Constraints} {item.Record?.Code?.Repository} {item.Record?.Code?.Path} " +
        string.Join(" ", item.Sources.Select(s => s.Title)));

    public static bool Equivalent(string x, string y)
    {
        // Stop words are for discovery only. Removing them here can conflate unrelated identities.
        static string Normalize(string value) => Regex.Replace(value.Trim(), @"\s+", " ");
        return string.Equals(Normalize(x), Normalize(y), StringComparison.OrdinalIgnoreCase);
    }

    public static (string Mode, string Topic) Parse(string text, string mode, bool pinned)
    {
        if (mode != "auto") return (mode, text);
        if (pinned || Caution.IsMatch(text)) return ("ask", text);
        // Look at complete clauses, including requests after a statement of purpose.
        // A mention, a conditional or a question about research does not authorize it.
        var sentences = Regex.Split(text, @"(?<=[.!?;])\s+|\r?\n+|,\s+(?=(?:please|can you|could you|would you)\b)", RegexOptions.IgnoreCase);
        foreach (var sentence in sentences.Take(12))
        {
            var clause = Regex.Replace(sentence.Trim(), @"\s+", " ");
            var action = Action.Match(clause);
            if (!action.Success || !Request.IsMatch(clause[..action.Index])) continue;
            var verb = action.Groups["verb"].Value.ToLowerInvariant();
            var topic = action.Groups["object"].Value.Trim().TrimEnd('.', '?');
            var report = verb is "remember" or "record" or "save";
            if (topic.Length == 0 || verb == "research" && Reported.IsMatch(topic)) continue;
            if (clause.Contains('?') && (report || !Regex.IsMatch(clause[..action.Index], @"\b(can|could|would|will) (you|we)\b", Options))) continue;
            return (report ? "remember" : "learn", topic);
        }
        return ("ask", text);
    }

    public static bool RefersBack(string topic) => Reference.IsMatch(topic) ||
        Regex.IsMatch(topic, @"\b(further|more deeply|deeper|the approaches|the methods|the options)\b", Options);

}

public sealed partial class SpecialistLibrary
{
    // Content addresses make the derived index disposable. Authorization precedes lookup, including cache hits.
    private readonly Dictionary<string, (string Head, HashSet<string> Words)> index = [];
    private string[] Discover(string task, string[]? scope)
    {
        var terms = ExpertiseRouter.Terms(task);
        if (terms.Length == 0) return [];
        int Rank(SpecialistHead head)
        {
            if (!index.TryGetValue(head.SpecialistId, out var cached) || cached.Head != head.SnapshotId)
            {
                HashSet<string> words = [];
                foreach (var view in store.Lineage(head.SnapshotId, scope))
                {
                    // Each snapshot stores only its own additions. Reuse the unchanged tail
                    // once we reach the previous indexed head, even across many publications.
                    if (view.SnapshotId == cached.Head)
                    {
                        words.UnionWith(cached.Words);
                        break;
                    }
                    foreach (var id in view.Snapshot.Artifacts)
                        words.UnionWith(ExpertiseRouter.RecordTerms(store.Artifact(id, scope).Item));
                }
                if (index.Count >= 1024) index.Clear();
                index[head.SpecialistId] = cached = (head.SnapshotId, words);
            }
            return 5 * ExpertiseRouter.Terms(head.Name).Count(terms.Contains) + terms.Count(cached.Words.Contains);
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
        var hasHistory = false;
        if (reference && prior is not null && pins.Length == 0)
        {
            var recent = Recent(prior.SessionId, 4000, text).Turns;
            hasHistory = recent.Length > 0;
            // Retain derived retrieval terms on the receipt. The full original pairs stay in the session.
            var keywords = recent.Chunk(2).Reverse().SelectMany(pair =>
                ExpertiseRouter.Terms(string.Join(" ", pair.Reverse().Select(t => t.Content)))).Distinct().Take(96).ToArray();
            if (keywords.Length > 0) task += "\nDiscussion terms: " + string.Join(' ', keywords);
        }
        if (mode == "learn" && request.Mode == "auto" && !hasHistory && request.Specialist is null &&
            Regex.IsMatch(topic, @"^(?:each of )?(?:this|that|these|those|them|it|the above|the approaches|the options|the methods)\b", RegexOptions.IgnoreCase))
            mode = "ask";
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
            if (reference && mode == "learn" && pins.Length == 0 && prior is not null)
            {
                var consulted = prior.Result?.Changes?.Select(c => c.Id) ?? [];
                basis = [.. consulted.Concat(basis).Concat(prior.Plan.Basis).Distinct().Take(4)];
            }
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
            task, decision, targetId, request.Lessons, request.Code, request.Specialist is not null || destination is not null, scope, request.Mode == "auto");
    }
}
