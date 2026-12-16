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
    private static readonly HashSet<string> Stop = new(("the our and for with this that these those what how can was from about you did have previously learn research explain compare use using please implement help investigate software patterns failed more deeply remember tell are why task code tests test change new each method approaches look into could would should build want application project report implementation results fixture example synthetic simulated").Split(' '));

    public static bool IsName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 160 &&
        !Reference.IsMatch(name) && !UnsafeLabel.IsMatch(name) && name.Any(char.IsLetter);
    public static string Name(string? name) => IsName(name?.Trim()) ? Required(name, 160)
        : throw AtlasProblem.Invalid("Choose an enduring subject, without commands or unresolved references.");

    public static string[] Terms(string text)
    {
        var expanded = Regex.Replace(text.ToLowerInvariant(), @"\b(ca|mpm|fem|rigid bodies|cellular automaton)\b",
            m => m.Value switch { "mpm" => "material point method", "fem" => "finite element method",
                "rigid bodies" => "rigid body", _ => "cellular automata" });
        return Regex.Matches(expanded, @"[\p{L}\p{N}]+").Select(m => m.Value)
            .Where(t => t.Length > 2 && !Stop.Contains(t)).Distinct().Take(128).ToArray();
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

    // A small local vocabulary for discovery and fallback in offline mode. Unknown domains
    // can supply a durable subject through structured findings or an explicit caller selection.
    public static string? Concept(string text)
    {
        var subjects = new List<string>();
        void Recognize(string pattern, string label)
        {
            if (Regex.IsMatch(text, pattern, Options)) subjects.Add(label);
        }
        Recognize(@"\bcellular automata\b|\bcellular automaton\b|\bCA\b", "cellular automata");
        Recognize(@"\bgranular (matter|media|materials?|simulation)\b", "granular matter");
        Recognize(@"\bmaterial point method\b|\bMPM\b", "material point method");
        Recognize(@"\bfinite element|\bFEM\b", "finite element methods");
        Recognize(@"\brigid bod(y|ies)\b", "rigid body dynamics");
        if (subjects.Count > 1 || Regex.IsMatch(text, @"\bmatter simulation\b", Options))
            return Regex.IsMatch(text, @"computational matter simulation", Options) ? "computational matter simulation" : "matter simulation";
        return subjects.FirstOrDefault();
    }

    public static string? Subject(string topic)
    {
        var noun = Regex.Replace(topic.Trim(), @"^(?:the |a |an )| (?:more deeply|in depth|further)$", "", Options);
        return Concept(topic) ?? (IsName(noun) && noun.Length <= 75 && noun.Split(' ').Length <= 7 ? noun : null);
    }

    public static bool ParentOf(string broad, string narrow)
    {
        var parent = Concept(broad);
        var child = Concept(narrow);
        if (child is "cellular automata" && parent == "granular matter") return true;
        if (child is not null && parent?.EndsWith("matter simulation") == true && !child.EndsWith("matter simulation")) return true;
        var general = Terms(broad);
        var specific = Terms(narrow);
        return general.Length > 0 && general.Length < specific.Length && general.All(specific.Contains);
    }
}

public sealed partial class SpecialistLibrary
{
    // Content addresses make the derived index disposable. Authorization precedes lookup, including cache hits.
    private readonly Dictionary<string, HashSet<string>> index = [];
    private string[] Discover(string task, string? project)
    {
        var terms = ExpertiseRouter.Terms(task);
        if (terms.Length == 0) return [];
        int Rank(SpecialistHead head)
        {
            if (!index.TryGetValue(head.SnapshotId, out var words))
            {
                words = [];
                foreach (var view in store.Lineage(head.SnapshotId, project).Take(64))
                foreach (var id in view.Snapshot.Artifacts)
                {
                    var item = store.Artifact(id, project).Item;
                    words.UnionWith(ExpertiseRouter.Terms(item.Text + " " + string.Join(" ", item.Findings?.Select(f => f.Text) ?? [])));
                }
                if (index.Count >= 1024) index.Clear();
                index.Add(head.SnapshotId, words);
            }
            return 5 * ExpertiseRouter.Terms(head.Name).Count(terms.Contains) + terms.Count(words.Contains);
        }
        return store.List(project).Select(h => (Head: h, Score: Rank(h)))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).ThenByDescending(x => x.Head.Project == project)
            .ThenBy(x => x.Head.SpecialistId, StringComparer.Ordinal).Take(4).Select(x => x.Head.SnapshotId).ToArray();
    }

    private Plan Prepare(TurnRequest request, Execution? prior, EngineInfo info)
    {
        var text = Required(request.Text, 8000);
        if (request.Depth != 0 || request.Seconds is < 1 or > 300)
            throw AtlasProblem.Invalid("Authorize one direct call lasting 1–300 seconds. Recursive execution is disabled.");
        var project = request.Project;
        if (prior is not null && (request.Pins is { Length: > 0 } || project != prior.Plan.Project))
            throw AtlasProblem.Conflict("Start another chat to change pins or project.");
        var pins = prior?.Plan.Pins ?? ResolvePins(request.Pins, project);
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
        if (mode == "learn" && reference && task == text && request.Specialist is null && pins.Length == 0 &&
            ExpertiseRouter.Subject(topic) is null)
        {
            if (request.Mode != "auto") throw AtlasProblem.Invalid("Supply the subject of the investigation.");
            mode = "ask";
        }
        if (mode is not ("ask" or "learn" or "remember")) throw AtlasProblem.Invalid("Choose ask, learn or remember.");
        if (mode != "remember" && (request.Lessons is not null || request.Code is not null || request.Routine))
            throw AtlasProblem.Invalid("Only reports accept work evidence.");
        if (mode != "ask") store.RequireLearning(project, request.Routine);
        var basis = pins.Length > 0 ? pins : Discover(task, project);
        var parent = request.Parent is null ? null : Resolve(request.Parent, project).Id;
        string? target = null, targetId = null;
        var decision = basis.Length switch { 0 => "No relevant expertise", 1 => "Reuse", _ => "Compose" };
        if (mode != "ask")
        {
            ValidateReport(request);
            var heads = store.List(project);
            var local = heads.Where(h => h.Project == project).ToArray();
            var focus = pins.FirstOrDefault() ?? ((reference || mode == "remember") && ExpertiseRouter.Concept(topic) is null
                ? prior?.Result?.Published?.Id : null);
            var subject = ExpertiseRouter.Subject(topic);
            if (reference && subject is null)
                subject = ExpertiseRouter.Concept(task) ?? prior?.Plan.Target;
            var anchor = focus is null ? null : Resolve(focus, project);
            var anchorHead = heads.FirstOrDefault(h => h.SpecialistId == anchor?.Revision.SpecialistId);
            var explicitName = request.Specialist is null ? null : ExpertiseRouter.Name(request.Specialist);
            if (anchor is not null && anchorHead is null && explicitName is null)
                throw AtlasProblem.Conflict("Restore the archived specialist before extending it.");
            var exact = local.FirstOrDefault(h => subject is not null &&
                (Key(h.Name) == Key(subject) || ExpertiseRouter.Terms(subject).SequenceEqual(ExpertiseRouter.Terms(h.Name))));
            var candidate = heads.FirstOrDefault(h => h.SnapshotId == basis.FirstOrDefault());
            if (exact is null && subject is not null && candidate is not null)
            {
                var terms = ExpertiseRouter.Terms(subject);
                var priorTerms = ExpertiseRouter.Terms(candidate.Name);
                if (terms.Length > 0 && terms.All(priorTerms.Contains) && candidate.Project == project)
                    exact = candidate;
            }
            var fallback = mode == "remember" ? candidate?.Name ?? (project is null ? "Observations" : "Project engineering")
                : "Research findings";
            target = explicitName ?? anchorHead?.Name ?? exact?.Name ??
                (mode == "remember" ? ExpertiseRouter.Concept(topic) : subject) ?? fallback;
            var existing = local.FirstOrDefault(h => Key(h.Name) == Key(target));
            targetId = existing?.SpecialistId;
            if (existing is not null)
            {
                if (parent is not null && !Resolve(existing.SnapshotId, project).Revision.Parents.SequenceEqual([parent]))
                    throw AtlasProblem.Conflict("Choose a new subject to specialize.");
                if (pins.Length == 0) basis = [.. basis.Prepend(existing.SnapshotId).Distinct().Take(4)];
                decision = "Extend";
            }
            else
            {
                if (parent is null && anchor is not null && anchor.Revision.Project != project && explicitName is null)
                    parent = anchor.Id;
                if (parent is null && pins.Length == 0)
                    parent = heads.Where(h => ExpertiseRouter.ParentOf(h.Name, target) ||
                            (h.Project != project && Key(h.Name) == Key(target)))
                        .OrderByDescending(h => ExpertiseRouter.Concept(h.Name) == "granular matter")
                        .ThenByDescending(h => h.Project == project).ThenByDescending(h => h.Name.Length)
                        .FirstOrDefault()?.SnapshotId;
                decision = parent is null ? "Knowledge gap" : "Specialize";
            }
            if (parent is not null) basis = [.. basis.Prepend(parent).Distinct().Take(4)];
        }
        if (mode != "remember") { Check(info.Mode); Check(info.Model); }
        return new(text, mode, pins, basis, target, parent,
            request.Provenance is null ? null : Required(request.Provenance, 500),
            request.Limitations is null ? null : Required(request.Limitations, 1000),
            mode == "remember" ? "local" : info.Mode, mode == "remember" ? "none" : info.Model, request.Seconds,
            project, task, decision, targetId, request.Lessons, request.Code, request.Routine, request.Specialist is not null);
    }
}
